using System.Net;
using TelaDois.Core;
using TelaDois.Core.Android;
using TelaDois.Core.Commands;
using TelaDois.Core.Day;
using TelaDois.Core.Display;
using TelaDois.Core.Link;
using TelaDois.Core.Media;
using TelaDois.Core.Panel;
using TelaDois.Core.Usbmux;
using TelaDois.Core.Video;
using TelaDois.Core.Video.Podcast;

namespace TelaDois.Tray;

/// <summary>Ícone na bandeja: estado do túnel, Modo monitor (Win+Shift+]), tela preta (Win+Shift+[) e o monitor duplicado sem driver.</summary>
internal sealed class TrayContext : ApplicationContext, ICommandTarget
{
    /// <summary>Ao sair, quanto esperar a sessão descartar o vídeo e mandar BYE.</summary>
    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(6);

    /// <summary>Ao sair, quanto esperar o dispositivo do driver ser desativado.</summary>
    private static readonly TimeSpan PowerOffExitWait = TimeSpan.FromSeconds(5);

    private readonly NotifyIcon _icon;
    private readonly FileLog _log = FileLog.Default();
    private readonly CancellationTokenSource _cts = new();
    private readonly TraySettings _settings = TraySettings.Load();
    private readonly MonitorMode _monitor = new();
    private readonly VirtualDisplay _virtualDisplay;
    private readonly ToolStripMenuItem _monitorItem;
    private readonly ToolStripMenuItem _darkItem;
    private readonly SynchronizationContext _ui;
    private readonly Hotkey _hotkey;
    private readonly Hotkey _darkHotkey;
    private readonly Task _running;
    private readonly ToolStripMenuItem _androidItem;
    private readonly Task _android;
    private readonly SecondScreenLease _lease = new();
    private readonly VideoFeedFactory _video;

    /// <summary>null até o adb ser encontrado.</summary>
    private volatile AndroidScreens? _screens;

    /// <summary>Completa quando o monitor que sobrou de antes já foi desativado: só então alguém pode ligar um novo.</summary>
    private readonly Task _cleaned;
    /// <summary>O dia do Zênite, para a página Meu dia do painel.</summary>
    private readonly DayHub _day;
    private readonly ZeniteClient _zenite = new();
    private readonly Task _dayRunning;
    private DayWindow? _dayWindow;

    /// <summary>O vídeo do podcast, para a página Música; null até o painel abrir.</summary>
    private volatile VideoHub? _podcast;
    private Task _podcastRunning = Task.CompletedTask;
    private readonly YouTubeClient _youTube = new();
    private readonly VideoSettings _podcastSettings;
    private PanelServer? _panel;
    private WindowsMediaSource? _media;
    private readonly CommandServer _commands;

    /// <summary>Último estado do painel do Android, para o canal da Central; null = o painel parou.</summary>
    private volatile AndroidStatus? _androidStatus = new(AndroidLinkKind.Waiting);
    private volatile bool _closing;
    private TunnelState? _lastState;
    private int _ffmpegWarned;
    private int _driverWarned;
    private int _switchWarned;
    private int _scaleWarned;
    private int _modesWarned;

    public TrayContext(TrayOptions options)
    {
        _virtualDisplay = new VirtualDisplay(Win32DisplayApi.ForVirtualMonitor(), new DriverPipe(),
            new ScheduledTaskSwitch(new SystemProcessRunner(), _log.Write), _log.Write);
        var menu = new ContextMenuStrip();
        _androidItem = new ToolStripMenuItem("Android: iniciando") { Enabled = false };
        menu.Items.Add(_androidItem);
        var phones = new ToolStripMenuItem("Segunda tela no Android");
        phones.DropDownItems.Add("(carregando)");
        phones.DropDownOpening += (_, _) => FillPhones(phones);
        menu.Items.Add(phones);
        menu.Items.Add(new ToolStripSeparator());
        _monitorItem = new ToolStripMenuItem("Modo monitor (Win+Shift+])") { Enabled = false };
        _monitorItem.Click += (_, _) => ToggleMonitor();
        menu.Items.Add(_monitorItem);
        _darkItem = new ToolStripMenuItem("Tela preta no iPhone (Win+Shift+[)") { Enabled = false };
        _darkItem.Click += (_, _) => ToggleDark();
        menu.Items.Add(_darkItem);
        var monitors = new ToolStripMenuItem("Monitor transmitido");
        monitors.DropDownItems.Add("(carregando)");
        monitors.DropDownOpening += (_, _) => FillMonitors(monitors);
        menu.Items.Add(monitors);
        menu.Items.Add("Painel do celular...", null, (_, _) => ShowDayWindow());
        menu.Items.Add("Abrir registro", null, (_, _) => _log.Open());
        menu.Items.Add("Sair", null, (_, _) => ExitThread());
        _icon = new NotifyIcon
        {
            Icon = AppIcon.ForTray(),
            Text = "TelaDois: iniciando",
            ContextMenuStrip = menu,
            Visible = options.ShowIcon,
        };
        _log.Write($"TelaDois {Application.ProductVersion} iniciado{(options.ShowIcon ? "" : " sem ícone (aberto pela Central do Celular)")}");
        DetachLeftover("ao abrir");

        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        var ffmpegPath = FfmpegLocator.Find();
        _log.Write(ffmpegPath is null ? "FFmpeg: não encontrado" : $"FFmpeg: {ffmpegPath}");
        var video = new VideoFeedFactory(ffmpegPath, new SystemProcessRunner(), DisplayCatalog.Enumerate, () => _settings.Monitor, _log.Write, _virtualDisplay);
        _video = video;
        video.FfmpegMissing += () =>
        {
            // Uma vez por execução: a fábrica avisa a cada conexão, o balão não precisa repetir.
            if (Interlocked.Exchange(ref _ffmpegWarned, 1) == 0)
            {
                PostToUi(() => _icon.ShowBalloonTip(10000, "TelaDois",
                    "Falta o FFmpeg: instale o TelaDois de novo (o instalador traz o FFmpeg).", ToolTipIcon.Warning));
            }
        };
        video.DriverMissing += () =>
        {
            // Também uma vez por execução: sem o driver, toda abertura do vídeo avisa.
            if (Interlocked.Exchange(ref _driverWarned, 1) == 0)
            {
                PostToUi(() => _icon.ShowBalloonTip(10000, "TelaDois",
                    "Monitor virtual não instalado: a tela do iPhone só duplica um monitor. Para estender, rode o instalador do TelaDois de novo, com \"Instalar o monitor virtual\" marcado.", ToolTipIcon.Info));
            }
        };
        video.DeviceSwitchMissing += () =>
        {
            // Também uma vez por execução: a fábrica avisa a cada conexão.
            if (Interlocked.Exchange(ref _switchWarned, 1) == 0)
            {
                PostToUi(() => _icon.ShowBalloonTip(10000, "TelaDois",
                    "Rode o instalador do TelaDois de novo, com \"Instalar o monitor virtual\" marcado, para o Windows esconder o monitor quando ele não estiver em uso.", ToolTipIcon.Info));
            }
        };
        video.DriverModesOutdated += () =>
        {
            // Uma vez por execução: a fábrica avisa a cada vez que liga o monitor.
            if (Interlocked.Exchange(ref _modesWarned, 1) == 0)
            {
                PostToUi(() => _icon.ShowBalloonTip(15000, "TelaDois",
                    "Rode o instalador do TelaDois de novo, com \"Instalar o monitor virtual\" marcado, para o monitor extra usar a resolução nova em 100%.", ToolTipIcon.Info));
            }
        };
        video.ScaleNotNative += percent =>
        {
            // Uma vez por execução: a fábrica avisa a cada vez que liga o monitor; o TelaDois não muda a escala sozinho.
            if (Interlocked.Exchange(ref _scaleWarned, 1) == 0)
            {
                PostToUi(() => _icon.ShowBalloonTip(15000, "TelaDois",
                    $"O monitor extra está em {percent}%. Para o programa do trabalho funcionar em todas as telas, deixe o monitor extra em 100%: " +
                    "Configurações → Tela → monitor extra → Escala 100%", ToolTipIcon.Warning));
            }
        };
        // Os eventos chegam de threads diferentes e fora da trava (podem chegar fora de ordem): na thread da bandeja,
        // relê o estado atual em vez de confiar nos argumentos.
        _monitor.StateChanged += (_, _) => PostToUi(RefreshMenu);
        // DarkChanged chega na thread que lê o socket do iPhone (toque na tela): só posta, nunca bloqueia nem lança.
        _monitor.DarkChanged += _ => PostToUi(RefreshMenu);

        _hotkey = new Hotkey(']', ToggleMonitor);
        if (!_hotkey.Registered)
        {
            _log.Write("atalho Win+Shift+] indisponível (outro programa já usa ou a tecla não existe neste teclado)");
            _icon.ShowBalloonTip(10000, "TelaDois", "O atalho Win+Shift+] está em uso por outro programa. Use o item \"Modo monitor\" da bandeja.", ToolTipIcon.Warning);
        }

        _darkHotkey = new Hotkey('[', ToggleDark);
        if (!_darkHotkey.Registered)
        {
            _log.Write("atalho Win+Shift+[ não está disponível (outro programa já usa ou a tecla não existe neste teclado)");
            _icon.ShowBalloonTip(10000, "TelaDois", "O atalho Win+Shift+[ não está disponível. Use o item \"Tela preta no iPhone\" da bandeja.", ToolTipIcon.Warning);
        }

        var service = new UsbTunnelService(new UsbmuxClient(UsbmuxClient.DefaultEndpoint), LinkSessionOptions.Default, _log.Write,
            (hello, ct) => _lease.OpenAsync("iPhone", open => video.OpenAsync(hello, open),
                other =>
                {
                    _log.Write($"a segunda tela está em uso no {other}: o iPhone fica no relógio");
                    PostToUi(() => _icon.ShowBalloonTip(5000, "TelaDois", $"A segunda tela está em uso no {other}. Desligue-a para usar o iPhone.", ToolTipIcon.Info));
                }, ct), _monitor);
        service.StatusChanged += status => PostToUi(() => Show(status));
        // O desligamento de abrir termina antes do túnel começar: senão ele desativaria o dispositivo no meio de uma
        // sessão (iPhone já plugado e monitor que sobrou ativo: o PowerOnAsync da sessão acharia o monitor e seguiria).
        _cleaned = Task.Run(PowerOffOnOpenAsync);
        _running = Task.Run(async () =>
        {
            await _cleaned;
            await service.RunAsync(_cts.Token);
        });
        _podcastSettings = new VideoSettings(_settings, () => SaveSettings("a opção do vídeo"), _log.Write);
        _day = new DayHub(_zenite, new DpapiZeniteStore(_log.Write), _log.Write);
        _dayRunning = Task.Run(() => _day.RunAsync(_cts.Token));
        _android = Task.Run(() => RunAndroidAsync(_cts.Token));
        _commands = new CommandServer(CommandServer.DefaultName, this, _log.Write);
        try
        {
            _commands.Start();
            _log.Write($@"canal de comandos em \\.\pipe\{CommandServer.DefaultName}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Write($"canal de comandos indisponível: {e.Message}");
        }
    }

    /// <summary>
    /// Painel do Android, ponte com o ADB e segunda tela. Roda numa tarefa de fundo; nunca lança (o motivo de cada falha
    /// vai ao registro e ao menu). A segunda tela não depende do painel: continua sem ele.
    /// </summary>
    private async Task RunAndroidAsync(CancellationToken ct)
    {
        try
        {
            var panel = await StartPanelAsync();
            var adb = AdbLocator.Find(_settings.AdbPath);
            _log.Write(adb is null ? "adb: não encontrado" : $"adb: {adb}");
            var client = new AdbServerClient(AdbServerClient.DefaultEndpoint);
            var bridge = new AdbBridge(adb is null ? null : new SystemAdbRunner(adb), client, PanelServer.DefaultPort, _log.Write);
            var screens = adb is null ? null : CreateScreens(adb, client);
            if (screens is not null)
            {
                bridge.DevicesChanged += screens.UpdateDevices;
                _screens = screens;
            }
            if (panel)
            {
                bridge.StatusChanged += status =>
                {
                    _androidStatus = status;
                    PostToUi(() => _androidItem.Text = status.Text);
                };
                _androidStatus = bridge.Status;
                PostToUi(() => _androidItem.Text = bridge.Status.Text);
            }
            await Task.WhenAll(RunBridgeAsync(bridge, screens, ct), RunScreensAsync(screens, ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            AndroidStopped(e);
        }
    }

    /// <summary><c>false</c> = sem painel (motivo no registro e no menu).</summary>
    private async Task<bool> StartPanelAsync()
    {
        try
        {
            _media = await WindowsMediaSource.CreateAsync(_log.Write);
            var hub = new MediaHub(_media, _log.Write);
            var memory = new VideoMemory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TelaDois", "videos.json"), _log.Write);
            var podcast = new VideoHub(hub, _youTube, _podcastSettings, memory, _log.Write);
            _panel = new PanelServer(PanelServer.DefaultPort, Path.Combine(AppContext.BaseDirectory, "web"), hub, _log.Write, day: _day, video: podcast);
            _panel.Start();
            _podcast = podcast;
            _podcastRunning = Task.Run(() => podcast.RunAsync(_cts.Token));
            _log.Write($"painel do Android em http://localhost:{PanelServer.DefaultPort}/");
            return true;
        }
        catch (HttpListenerException e)
        {
            _log.Write($"painel do Android indisponível: porta {PanelServer.DefaultPort} em uso ({e.Message})");
            PostToUi(() => _androidItem.Text = $"Android: porta {PanelServer.DefaultPort} em uso");
        }
        catch (Exception e)
        {
            _log.Write($"painel do Android indisponível: {e.Message}");
            PostToUi(() => _androidItem.Text = "Android: painel indisponível (veja o registro)");
        }
        _androidStatus = null;
        return false;
    }

    /// <summary>Uma falha da ponte aparece na hora: a tarefa da segunda tela só termina ao sair e a esconderia.</summary>
    private async Task RunBridgeAsync(AdbBridge bridge, AndroidScreens? screens, CancellationToken ct)
    {
        try
        {
            await bridge.RunAsync(ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            AndroidStopped(e);
            screens?.UpdateDevices([]);
        }
    }

    private void AndroidStopped(Exception e)
    {
        _log.Write($"conexão com o Android parou: {e.Message}");
        _androidStatus = null;
        PostToUi(() => _androidItem.Text = "Android: parado (veja o registro)");
    }

    private AndroidScreens CreateScreens(string adb, AdbServerClient client)
    {
        // Instalar pode esperar a confirmação no celular: limite maior que o dos outros comandos.
        var app = new PhoneApp(new SystemAdbRunner(adb, TimeSpan.FromMinutes(3)), client, Path.Combine(AppContext.BaseDirectory, "android"));
        var session = new AndroidScreenSession(client, _lease, _video.OpenAsync, LinkSessionOptions.Default, _log.Write);
        return new AndroidScreens(app, session.RunAsync, _settings.SecondScreenPhone, SavePhone, _log.Write);
    }

    private async Task RunScreensAsync(AndroidScreens? screens, CancellationToken ct)
    {
        if (screens is null)
        {
            return;
        }
        await _cleaned;
        await screens.RunAsync(ct);
    }

    private void SavePhone(string? id)
    {
        _settings.SecondScreenPhone = id;
        SaveSettings("a escolha do celular");
    }

    private void SaveSettings(string what)
    {
        try
        {
            _settings.Save();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Write($"não deu para salvar {what}: {e.Message}");
        }
    }

    /// <summary>Um item por celular no cabo: clicar liga, desliga ou instala o app.</summary>
    private void FillPhones(ToolStripMenuItem menu)
    {
        menu.DropDownItems.Clear();
        var screens = _screens;
        foreach (var phone in screens?.Phones() ?? [])
        {
            var needsApp = phone.State is PhoneState.NoApp or PhoneState.OldApp;
            var item = new ToolStripMenuItem($"{phone.Model}: {PhoneText(phone)}")
            {
                Checked = phone.SecondScreen && !needsApp,
                Enabled = phone.State is not (PhoneState.Unauthorized or PhoneState.Installing),
            };
            item.Click += (_, _) => _ = needsApp
                ? screens!.Install(phone.Id)
                : screens!.Select(phone.Id, !phone.SecondScreen || phone.State == PhoneState.Closed);
            menu.DropDownItems.Add(item);
        }
        if (menu.DropDownItems.Count == 0)
        {
            menu.DropDownItems.Add(new ToolStripMenuItem("nenhum celular no cabo") { Enabled = false });
        }
    }

    private static string PhoneText(PhoneInfo phone) => phone.Message ?? phone.State switch
    {
        PhoneState.NoApp => "instalar o app",
        PhoneState.OldApp => "atualizar o app",
        PhoneState.Installing => "instalando (confirme no celular, se ele pedir)",
        PhoneState.Off => "desligada",
        PhoneState.Opening => "abrindo",
        PhoneState.On => "ligada",
        PhoneState.Closed => "app fechado no celular (clique para abrir)",
        PhoneState.Unauthorized => "autorize a depuração USB no celular",
        PhoneState.NoDriver => "falta o monitor virtual no PC",
        _ => "erro",
    };

    /// <summary>
    /// Leva <paramref name="action"/> para a thread da bandeja. Nunca lança: quem chama é o túnel (ou o
    /// <see cref="MonitorMode"/> dentro dele), e uma exceção aqui derrubaria a sessão. Depois de fechar, não faz nada.
    /// </summary>
    private void PostToUi(Action action)
    {
        if (_closing)
        {
            return;
        }
        try
        {
            _ui.Post(_ =>
            {
                if (_closing)
                {
                    return;
                }
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    _log.Write($"falha ao atualizar a bandeja: {e.Message}");
                }
            }, null);
        }
        catch (Exception e)
        {
            // A janela da bandeja já foi destruída (saindo): não há o que atualizar.
            _log.Write($"bandeja indisponível: {e.Message}");
        }
    }

    /// <summary>Na thread da bandeja: relê o estado do <see cref="MonitorMode"/> e acerta os dois itens do menu.</summary>
    private void RefreshMenu()
    {
        _monitorItem.Enabled = _monitor.IsConnected;
        _monitorItem.Checked = _monitor.WantsVideo;
        _darkItem.Enabled = _monitor.IsConnected && _monitor.WantsVideo;
        _darkItem.Checked = _monitor.WantsDark;
    }

    private void ToggleMonitor()
    {
        var result = _monitor.Toggle();
        _log.Write(result switch
        {
            ToggleResult.TurnedOn => "Modo monitor: ligado",
            ToggleResult.TurnedOff => "Modo monitor: desligado",
            _ => "Modo monitor: nenhum iPhone conectado",
        });
        if (result == ToggleResult.NoPhone)
        {
            _icon.ShowBalloonTip(3000, "TelaDois", "Conecte o iPhone pelo cabo com o TelaDois aberto", ToolTipIcon.Info);
        }
    }

    private void ToggleDark()
    {
        _log.Write(_monitor.ToggleDark() switch
        {
            DarkToggleResult.TurnedDark => "tela preta: ligada",
            DarkToggleResult.TurnedLit => "tela preta: desligada",
            _ => "tela preta: modo monitor desligado",
        });
    }

    /// <summary>
    /// Tira do desktop o monitor virtual que ficou ligado (queda anterior, recém-instalado ou a sessão que não terminou
    /// a tempo ao sair). O <see cref="VirtualDisplay.Detach"/> não avisa se o Windows ignorou: confere e registra.
    /// </summary>
    private void DetachLeftover(string when)
    {
        try
        {
            if (_virtualDisplay.DetachLeftover() is { } leftover)
            {
                _log.Write(_virtualDisplay.IsAttached(leftover)
                    ? $"{when}: o monitor virtual {leftover} continua no desktop depois de desligar"
                    : $"{when}: monitor virtual que sobrou ligado foi desligado ({leftover})");
            }
        }
        catch (Exception e) when (e is DisplayChangeException or InvalidOperationException)
        {
            _log.Write($"{when}: não deu para desligar o monitor virtual que sobrou: {e.Message}");
        }
    }

    /// <summary>
    /// Desativa o dispositivo do driver que ficou ativo (queda anterior ou instalação recém-feita). Roda numa tarefa de
    /// fundo (a tarefa do Windows e a espera pelo monitor sumir levam segundos, não prende a thread da bandeja) e o túnel
    /// só começa depois dela. Nunca lança; o resultado vai ao registro.
    /// </summary>
    private async Task PowerOffOnOpenAsync()
    {
        try
        {
            // O próprio VirtualDisplay registra o resultado (desativou, não desativou, tarefa recusada).
            await _virtualDisplay.PowerOffAsync(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            _log.Write("ao abrir: desativar o monitor virtual foi interrompido (saindo)");
        }
        catch (Exception e)
        {
            _log.Write($"ao abrir: não deu para desativar o monitor virtual: {e.Message}");
        }
    }

    /// <summary>
    /// Ao sair, deixa o dispositivo do driver desativado (o Windows esconde o monitor). Limitado a
    /// <see cref="PowerOffExitWait"/> para não prender o encerramento. Não usa o <c>_cts</c>, já cancelado. Nunca lança.
    /// </summary>
    private void PowerOffOnExit()
    {
        try
        {
            using var limit = new CancellationTokenSource(PowerOffExitWait + TimeSpan.FromSeconds(1));
            var task = Task.Run(() => _virtualDisplay.PowerOffAsync(limit.Token));
            if (!task.Wait(PowerOffExitWait))
            {
                _log.Write($"ao sair: o monitor virtual não foi desativado em {PowerOffExitWait.TotalSeconds:0} s; o próximo início tenta de novo");
                limit.Cancel();
                // Ninguém vai esperar o resultado: observa a falha para não virar exceção não observada.
                _ = task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            }
        }
        catch (Exception e)
        {
            _log.Write($"ao sair: não deu para desativar o monitor virtual: {(e as AggregateException)?.GetBaseException().Message ?? e.Message}");
        }
    }

    private void Show(TunnelStatus status)
    {
        var text = TunnelStatusText.For(status);
        _icon.Text = text;
        if (status.State == _lastState)
        {
            return;
        }
        _lastState = status.State;
        _log.Write(text);
        if (status.State == TunnelState.Connected)
        {
            _icon.ShowBalloonTip(3000, "TelaDois", "iPhone conectado pelo cabo", ToolTipIcon.Info);
        }
        else if (status.State == TunnelState.ServiceMissing)
        {
            _icon.ShowBalloonTip(10000, "TelaDois",
                "Instale o iTunes baixado do site da Apple (não o da Microsoft Store) para o PC enxergar o iPhone.",
                ToolTipIcon.Warning);
        }
    }

    /// <summary>Monitores que podem ser transmitidos: todos menos o monitor virtual (duplicá-lo seria transmitir o próprio iPhone).</summary>
    private IReadOnlyList<DisplayOutput> StreamableMonitors()
    {
        string? virtualMonitor;
        try
        {
            virtualMonitor = _virtualDisplay.Find();
        }
        catch (Exception e)
        {
            _log.Write($"não deu para procurar o monitor virtual: {e.Message}");
            virtualMonitor = null;
        }
        return DisplayCatalog.Without(DisplayCatalog.Enumerate(), virtualMonitor);
    }

    private void SaveMonitor(DisplayOutput output)
    {
        _settings.Monitor = output.DeviceName;
        SaveSettings("a escolha do monitor");
        _log.Write($"monitor transmitido: {output.DeviceName} (vale na próxima conexão)");
    }

    private void FillMonitors(ToolStripMenuItem menu)
    {
        menu.DropDownItems.Clear();
        var outputs = StreamableMonitors();
        var current = DisplayCatalog.Choose(outputs, _settings.Monitor);
        foreach (var output in outputs)
        {
            var item = new ToolStripMenuItem(DisplayCatalog.Label(output)) { Checked = output == current };
            item.Click += (_, _) => SaveMonitor(output);
            menu.DropDownItems.Add(item);
        }
        if (outputs.Count == 0)
        {
            menu.DropDownItems.Add(new ToolStripMenuItem("nenhum monitor encontrado") { Enabled = false });
        }
    }

    // Canal de comandos da Central do Celular. Os pedidos chegam na thread do pipe e rodam na thread da bandeja,
    // como um clique no menu; com o TelaDois saindo, viram {"erro":"falha no TelaDois"}.

    private T OnUi<T>(Func<T> action)
    {
        if (_closing)
        {
            throw new InvalidOperationException("o TelaDois está saindo");
        }
        T result = default!;
        _ui.Send(_ => result = action(), null);
        return result;
    }

    CommandState ICommandTarget.State() => OnUi(() => new CommandState(
        _monitor.IsConnected,
        AndroidStateText.For(_androidStatus),
        _androidStatus?.Model,
        _monitor.WantsVideo,
        _monitor.WantsDark,
        DisplayCatalog.Choose(StreamableMonitors(), _settings.Monitor)?.DeviceName)
    {
        Phones = _screens?.Phones() ?? [],
    });

    bool ICommandTarget.SetSecondScreen(string id, bool on) => OnUi(() => _screens?.Select(id, on) ?? false);

    bool ICommandTarget.InstallApp(string id) => OnUi(() => _screens?.Install(id) ?? false);

    bool ICommandTarget.SetMonitor(bool on) => OnUi(() =>
    {
        if (!_monitor.IsConnected)
        {
            return false;
        }
        if (_monitor.WantsVideo != on)
        {
            ToggleMonitor();
        }
        return true;
    });

    bool ICommandTarget.SetDark(bool on) => OnUi(() =>
    {
        if (!_monitor.IsConnected || !_monitor.WantsVideo)
        {
            return false;
        }
        if (_monitor.WantsDark != on)
        {
            ToggleDark();
        }
        return true;
    });

    IReadOnlyList<MonitorChoice> ICommandTarget.Monitors() =>
        OnUi(() => StreamableMonitors().Select(o => new MonitorChoice(o.DeviceName, DisplayCatalog.Label(o))).ToList());

    bool ICommandTarget.ChooseMonitor(string id) => OnUi(() =>
    {
        var output = StreamableMonitors().FirstOrDefault(o => o.DeviceName == id);
        if (output is null)
        {
            return false;
        }
        SaveMonitor(output);
        return true;
    });

    /// <summary>Posta e volta: o canal da Central responde na hora.</summary>
    void ICommandTarget.OpenDayWindow() => PostToUi(ShowDayWindow);

    private void ShowDayWindow()
    {
        if (_dayWindow is null || _dayWindow.IsDisposed)
        {
            _dayWindow = new DayWindow(_day, _podcastSettings, _youTube, () => _podcast);
            _dayWindow.Show();
        }
        // Aberta pela Central, que tem o foco: o Windows pode negar o Activate, e isto ao menos a põe na frente.
        _dayWindow.WindowState = FormWindowState.Normal;
        _dayWindow.TopMost = true;
        _dayWindow.TopMost = false;
        _dayWindow.Activate();
    }

    void ICommandTarget.OpenLog() => OnUi(() =>
    {
        _log.Open();
        return true;
    });

    void ICommandTarget.Quit()
    {
        _log.Write("a Central do Celular pediu para sair");
        PostToUi(ExitThread);
    }
    protected override void ExitThreadCore()
    {
        // Ao sair, a sessão descarta o vídeo e o monitor virtual sai do desktop: espera por isso. 6 s cobre o limite do
        // descarte dos feeds na sessão (5 s, com o FFmpeg tendo até 3 s para sair) mais o BYE (0,5 s).
        _closing = true;
        try
        {
            _commands.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException e)
        {
            _log.Write($"ao sair: canal de comandos não fechou: {e.GetBaseException().Message}");
        }
        _cts.Cancel();
        try
        {
            if (!_running.Wait(ExitWait))
            {
                _log.Write($"a sessão não terminou em {ExitWait.TotalSeconds:0} s ao sair: desligando o monitor virtual daqui");
            }
        }
        catch (AggregateException)
        {
        }
        try
        {
            // Inclui a segunda tela no Android, que solta o monitor antes de terminar.
            _android.Wait(ExitWait);
        }
        catch (AggregateException)
        {
        }
        Task.WaitAll([_dayRunning, _podcastRunning], TimeSpan.FromSeconds(2)); // nunca lançam: o cancelamento encerra os laços
        try
        {
            _panel?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException e)
        {
            _log.Write($"ao sair: painel do Android não fechou: {e.GetBaseException().Message}");
        }
        _dayWindow?.Dispose();
        _zenite.Dispose();
        _youTube.Dispose();
        _media?.Dispose();
        DetachLeftover("ao sair");
        PowerOffOnExit();
        _hotkey.Dispose();
        _darkHotkey.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        _log.Write("TelaDois encerrado");
        base.ExitThreadCore();
    }
}
