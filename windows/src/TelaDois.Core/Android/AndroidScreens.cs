namespace TelaDois.Core.Android;

/// <summary>
/// Os celulares no cabo e a segunda tela em no máximo um deles. Um único laço conduz as sessões: a próxima só começa
/// depois que a anterior terminou, então o monitor virtual nunca é disputado. As chamadas públicas só mudam o que se quer
/// e voltam na hora; podem vir de qualquer thread.
/// </summary>
public sealed class AndroidScreens(
    IPhoneApp app,
    Func<AdbDevice, Action<PhoneStatus>, CancellationToken, Task<PhoneStatus>> session,
    string? chosen,
    Action<string?> save,
    Action<string> log)
{
    private const int CheckAttempts = 3;

    private readonly Lock _gate = new();
    private readonly List<Phone> _phones = [];
    private string? _chosen = chosen;
    private TaskCompletionSource _changed = NewSignal();
    private Phone? _activePhone;
    private CancellationTokenSource? _active;

    /// <summary>Limite de cada conversa com o celular fora das sessões.</summary>
    public TimeSpan CheckLimit { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan CheckRetry { get; init; } = TimeSpan.FromSeconds(1);

    private sealed class Phone(AdbDevice device)
    {
        public AdbDevice Device => device;
        public string Name => device.Model ?? "celular";

        /// <summary><c>null</c> = ainda não conferida; 0 = sem o app.</summary>
        public int? Version { get; set; }
        public bool Installing { get; set; }

        /// <summary>Motivo da última conferência ou instalação que falhou.</summary>
        public string? Problem { get; set; }

        /// <summary>Sessão em andamento.</summary>
        public PhoneStatus? Running { get; set; }

        /// <summary>Como a última sessão terminou sozinha: não recomeça até o usuário pedir.</summary>
        public PhoneStatus? Ended { get; set; }
    }

    public IReadOnlyList<PhoneInfo> Phones()
    {
        lock (_gate)
        {
            return [.. _phones.Select(p =>
            {
                var status = StatusOf(p);
                return new PhoneInfo(p.Device.Serial, p.Name, p.Device.Serial == _chosen, status.State, status.Message);
            })];
        }
    }

    /// <summary>A lista inteira do adb. Um celular que saiu e voltou começa do zero, então a escolha salva abre o app de novo.</summary>
    public void UpdateDevices(IReadOnlyList<AdbDevice> devices)
    {
        var added = new List<Phone>();
        Change(() =>
        {
            var listed = devices.Where(d => (d.State is AdbDeviceState.Device or AdbDeviceState.Unauthorized) && !IsWireless(d.Serial)).ToList();
            _phones.RemoveAll(p => !listed.Any(d => d.Serial == p.Device.Serial && d.State == p.Device.State));
            foreach (var device in listed.Where(d => _phones.All(p => p.Device.Serial != d.Serial)))
            {
                var phone = new Phone(device);
                _phones.Add(phone);
                if (device.State == AdbDeviceState.Device)
                {
                    added.Add(phone);
                }
            }
        });
        foreach (var phone in added)
        {
            _ = Task.Run(() => CheckAsync(phone));
        }
    }

    /// <summary>Liga ou desliga; ligar um desliga o outro. <c>false</c> = esse celular não está no cabo.</summary>
    public bool Select(string id, bool on)
    {
        var found = false;
        var changed = false;
        string? now = null;
        Change(() =>
        {
            if (_phones.FirstOrDefault(p => p.Device.Serial == id) is not { } phone)
            {
                return;
            }
            found = true;
            var before = _chosen;
            if (on)
            {
                _chosen = id;
                phone.Ended = null;
            }
            else if (_chosen == id)
            {
                _chosen = null;
                phone.Ended = null;
            }
            now = _chosen;
            changed = before != now;
        });
        if (changed)
        {
            save(now);
        }
        return found;
    }

    /// <summary>Instala ou atualiza em segundo plano. <c>false</c> = esse celular não está no cabo ou não foi autorizado.</summary>
    public bool Install(string id)
    {
        Phone? phone = null;
        var start = false;
        Change(() =>
        {
            phone = _phones.FirstOrDefault(p => p.Device.Serial == id && p.Device.State == AdbDeviceState.Device);
            if (phone is { Installing: false })
            {
                phone.Installing = true;
                phone.Problem = null;
                start = true;
            }
        });
        if (start)
        {
            _ = Task.Run(() => InstallAsync(phone!));
        }
        return phone is not null;
    }

    /// <summary>Conduz as sessões até cancelar; volta só depois que a última soltou o monitor.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            Phone? phone;
            Task changed;
            using var active = CancellationTokenSource.CreateLinkedTokenSource(ct);
            lock (_gate)
            {
                changed = _changed.Task;
                phone = Target();
                if (phone is not null)
                {
                    _activePhone = phone;
                    _active = active;
                    phone.Running = new PhoneStatus(PhoneState.Opening);
                }
            }
            if (phone is null)
            {
                try
                {
                    await changed.WaitAsync(ct);
                }
                catch (OperationCanceledException)
                {
                }
                continue;
            }
            PhoneStatus end;
            try
            {
                end = await session(phone.Device, status => Report(phone, status), active.Token);
            }
            catch (OperationCanceledException) when (active.IsCancellationRequested)
            {
                end = new PhoneStatus(PhoneState.Off);
            }
            catch (Exception e)
            {
                log($"segunda tela no {phone.Name} falhou: {e.Message}");
                end = new PhoneStatus(PhoneState.Error, "Falha na segunda tela. Veja o registro");
            }
            lock (_gate)
            {
                _active = null;
                _activePhone = null;
                phone.Running = null;
                // Cancelada = o usuário mudou de ideia, trocou de celular ou o cabo saiu: nada a mostrar.
                if (!active.IsCancellationRequested)
                {
                    phone.Ended = end;
                }
            }
        }
    }

    private void Report(Phone phone, PhoneStatus status)
    {
        lock (_gate)
        {
            if (_activePhone == phone)
            {
                phone.Running = status;
            }
        }
    }

    /// <summary>O celular que deveria ter uma sessão agora.</summary>
    private Phone? Target() => _phones.FirstOrDefault(p =>
        p.Device.Serial == _chosen && p.Device.State == AdbDeviceState.Device && !p.Installing && p.Ended is null && p.Version >= app.RequiredVersion);

    private PhoneStatus StatusOf(Phone phone)
    {
        if (phone.Device.State == AdbDeviceState.Unauthorized)
        {
            return new PhoneStatus(PhoneState.Unauthorized);
        }
        if (phone.Installing)
        {
            return new PhoneStatus(PhoneState.Installing);
        }
        if (phone.Version is not { } version)
        {
            return phone.Problem is null ? new PhoneStatus(PhoneState.Off, "Conferindo o app") : new PhoneStatus(PhoneState.Error, phone.Problem);
        }
        if (version < app.RequiredVersion)
        {
            return new PhoneStatus(version == 0 ? PhoneState.NoApp : PhoneState.OldApp, phone.Problem);
        }
        return phone.Device.Serial == _chosen
            ? phone.Ended ?? phone.Running ?? new PhoneStatus(PhoneState.Opening)
            : new PhoneStatus(PhoneState.Off);
    }

    /// <summary>Muda o estado, acorda o laço e cancela a sessão que deixou de ser a desejada.</summary>
    private void Change(Action change)
    {
        TaskCompletionSource signal;
        CancellationTokenSource? stop = null;
        lock (_gate)
        {
            change();
            if (_active is not null && Target() != _activePhone)
            {
                stop = _active;
            }
            signal = _changed;
            _changed = NewSignal();
        }
        try
        {
            stop?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // A sessão terminou sozinha entre a trava e aqui.
        }
        signal.TrySetResult();
    }

    private async Task CheckAsync(Phone phone)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var version = await VersionAsync(phone);
                Change(() => phone.Version ??= version);
                return;
            }
            catch (Exception e)
            {
                // O celular recém-conectado pode demorar a responder.
                if (attempt == CheckAttempts)
                {
                    log($"não deu para conferir o app no {phone.Name}: {e.Message}");
                    Change(() => phone.Problem = "O celular não respondeu. Tire e ponha o cabo");
                    return;
                }
            }
            await Task.Delay(CheckRetry);
        }
    }

    private async Task InstallAsync(Phone phone)
    {
        string? problem;
        int? version = null;
        try
        {
            log($"instalando o app no {phone.Name}");
            problem = await app.InstallAsync(phone.Device.Serial, CancellationToken.None);
            version = await VersionAsync(phone);
        }
        catch (Exception e)
        {
            log($"instalar o app no {phone.Name} falhou: {e.Message}");
            problem = "O celular não respondeu durante a instalação";
        }
        log(problem is null ? $"app instalado no {phone.Name}" : $"app não instalado no {phone.Name}");
        Change(() =>
        {
            phone.Installing = false;
            phone.Problem = problem;
            phone.Version = version ?? phone.Version;
            phone.Ended = null;
        });
    }

    private async Task<int> VersionAsync(Phone phone)
    {
        using var limit = new CancellationTokenSource(CheckLimit);
        return await app.InstalledVersionAsync(phone.Device.Serial, limit.Token);
    }

    /// <summary>Depuração sem fio (<c>endereço:porta</c> ou o nome do serviço na rede): a segunda tela é só pelo cabo.</summary>
    private static bool IsWireless(string serial) => serial.Contains(':') || serial.Contains("._adb-tls-connect", StringComparison.Ordinal);

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
