using System.Collections.Concurrent;
using TelaDois.Core.Android;

namespace TelaDois.Core.Tests.Android;

public sealed class AndroidScreensTests : IAsyncLifetime
{
    private static readonly AdbDevice A54 = new("SERIAL0A54", AdbDeviceState.Device, "SM A546E");
    private static readonly AdbDevice A12 = new("SERIAL0A12", AdbDeviceState.Device, "SM A125M");

    private sealed class FakePhoneApp : IPhoneApp
    {
        public ConcurrentDictionary<string, int> Versions { get; } = new() { ["SERIAL0A54"] = 2, ["SERIAL0A12"] = 2 };
        public string? InstallProblem { get; set; }
        public TaskCompletionSource InstallGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Failures;

        public int RequiredVersion => 2;

        public Task<int> InstalledVersionAsync(string serial, CancellationToken ct) =>
            Interlocked.Decrement(ref Failures) >= 0 ? Task.FromException<int>(new IOException("ocupado")) : Task.FromResult(Versions[serial]);

        public async Task<string?> InstallAsync(string serial, CancellationToken ct)
        {
            await InstallGate.Task;
            if (InstallProblem is null)
            {
                Versions[serial] = 2;
            }
            return InstallProblem;
        }
    }

    private readonly FakePhoneApp _app = new();
    private readonly ConcurrentQueue<string> _events = new();
    private readonly ConcurrentQueue<string?> _saved = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<PhoneStatus>> _ends = new();
    private Task _releases = Task.CompletedTask;
    private int _simultaneous;
    private AndroidScreens _screens = null!;
    private Task _running = Task.CompletedTask;

    public Task InitializeAsync()
    {
        Start(null);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _cts.CancelAsync();
        await _running.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private void Start(string? chosen)
    {
        _screens = new AndroidScreens(_app, SessionAsync, chosen, _saved.Enqueue, _ => { }) { CheckRetry = TimeSpan.FromMilliseconds(10) };
        _running = _screens.RunAsync(_cts.Token);
    }

    /// <summary>Sessão de mentira: fica ligada até o teste terminar com <see cref="End"/> ou ser cancelada; soltar o monitor pode demorar.</summary>
    private async Task<PhoneStatus> SessionAsync(AdbDevice device, Action<PhoneStatus> report, CancellationToken ct)
    {
        Assert.Equal(1, Interlocked.Increment(ref _simultaneous));
        _events.Enqueue($"+{device.Model}");
        var end = _ends[device.Serial] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        report(new PhoneStatus(PhoneState.On));
        try
        {
            return await end.Task.WaitAsync(ct);
        }
        finally
        {
            await _releases;
            _events.Enqueue($"-{device.Model}");
            Interlocked.Decrement(ref _simultaneous);
        }
    }

    private void End(AdbDevice device, PhoneState state) => _ends[device.Serial].SetResult(new PhoneStatus(state));

    private async Task WaitAsync(AdbDevice device, PhoneState state)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (_screens.Phones().FirstOrDefault(p => p.Id == device.Serial)?.State != state)
        {
            Assert.True(DateTime.UtcNow < deadline, $"esperava {state}: {string.Join("; ", _screens.Phones().Select(p => $"{p.Model} {p.State} {p.Message}"))}");
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Celular_novo_comeca_desligado()
    {
        _screens.UpdateDevices([A54, A12]);
        await WaitAsync(A54, PhoneState.Off);
        await Task.Delay(50);
        Assert.Empty(_events);
        Assert.All(_screens.Phones(), p => Assert.False(p.SecondScreen));
    }

    [Fact]
    public async Task Ligar_um_desliga_o_outro_por_completo_antes()
    {
        _screens.UpdateDevices([A54, A12]);
        Assert.True(_screens.Select(A54.Serial, true));
        await WaitAsync(A54, PhoneState.On);
        var release = new TaskCompletionSource();
        _releases = release.Task;
        Assert.True(_screens.Select(A12.Serial, true));
        await Task.Delay(50);
        Assert.Equal(["+SM A546E"], _events); // o segundo espera o monitor sair do primeiro
        Assert.Equal([PhoneState.Off, PhoneState.Opening], _screens.Phones().Select(p => p.State));

        release.SetResult();
        await WaitAsync(A12, PhoneState.On);
        Assert.Equal(["+SM A546E", "-SM A546E", "+SM A125M"], _events);
        Assert.Equal([A54.Serial, A12.Serial], _saved);
    }

    [Fact]
    public async Task Trocas_rapidas_terminam_no_ultimo_pedido()
    {
        _screens.UpdateDevices([A54, A12]);
        for (var i = 0; i < 20; i++)
        {
            _screens.Select(A54.Serial, true);
            _screens.Select(A12.Serial, true);
        }
        await WaitAsync(A12, PhoneState.On);
        await WaitAsync(A54, PhoneState.Off);
        Assert.Equal("+SM A125M", _events.Last());
    }

    [Fact]
    public async Task Desligar_e_ligar_o_mesmo_recomeca()
    {
        _screens.UpdateDevices([A54]);
        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.On);
        _screens.Select(A54.Serial, false);
        _screens.Select(A54.Serial, true);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (_events.Count < 3 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
        Assert.Equal(["+SM A546E", "-SM A546E", "+SM A546E"], _events);
    }

    [Fact]
    public async Task App_fechado_nao_reabre_sozinho_e_ligar_de_novo_abre()
    {
        _screens.UpdateDevices([A54]);
        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.On);
        End(A54, PhoneState.Closed);
        await WaitAsync(A54, PhoneState.Closed);
        _screens.UpdateDevices([A54]);
        await Task.Delay(50);
        Assert.Equal(["+SM A546E", "-SM A546E"], _events);
        Assert.True(_screens.Phones()[0].SecondScreen);

        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.On);
        Assert.Equal([A54.Serial], _saved);
    }

    [Fact]
    public async Task Cabo_que_volta_liga_sozinho_mesmo_depois_de_a_sessao_cair()
    {
        _screens.UpdateDevices([A54]);
        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.On);
        End(A54, PhoneState.Closed); // o canal cai antes de o adb avisar que o celular saiu
        await WaitAsync(A54, PhoneState.Closed);
        _screens.UpdateDevices([]);
        Assert.Empty(_screens.Phones());
        _screens.UpdateDevices([A54]);
        await WaitAsync(A54, PhoneState.On);
    }

    [Fact]
    public async Task Tirar_o_cabo_do_outro_nao_mexe_na_sessao()
    {
        _screens.UpdateDevices([A54, A12]);
        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.On);
        _screens.UpdateDevices([A54]);
        await Task.Delay(50);
        Assert.Equal(["+SM A546E"], _events);
    }

    [Fact]
    public async Task Escolha_salva_liga_ao_abrir()
    {
        await DisposeAsync();
        using var cts = new CancellationTokenSource();
        var screens = new AndroidScreens(_app, SessionAsync, A12.Serial, _saved.Enqueue, _ => { });
        var running = screens.RunAsync(cts.Token);
        screens.UpdateDevices([A54, A12]);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (_events.IsEmpty && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
        await cts.CancelAsync();
        await running.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["+SM A125M", "-SM A125M"], _events);
        Assert.Empty(_saved);
    }

    [Fact]
    public async Task Sem_app_antigo_e_sem_autorizacao_nao_abrem()
    {
        _app.Versions[A54.Serial] = 0;
        _app.Versions[A12.Serial] = 1;
        _screens.UpdateDevices([A54, A12, new("SERIAL0XXX", AdbDeviceState.Unauthorized, null), new("SERIAL0YYY", AdbDeviceState.Offline, null)]);
        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.NoApp);
        await WaitAsync(A12, PhoneState.OldApp);
        Assert.Equal(PhoneState.Unauthorized, _screens.Phones()[2].State);
        Assert.Equal(3, _screens.Phones().Count);
        Assert.False(_screens.Install("SERIAL0XXX"));
        await Task.Delay(50);
        Assert.Empty(_events);
    }

    [Fact]
    public async Task Instalar_mostra_o_andamento_e_abre_se_ja_estava_escolhido()
    {
        _app.Versions[A54.Serial] = 0;
        _screens.UpdateDevices([A54]);
        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.NoApp);
        Assert.True(_screens.Install(A54.Serial));
        await WaitAsync(A54, PhoneState.Installing);
        _app.InstallGate.SetResult();
        await WaitAsync(A54, PhoneState.On);
    }

    [Fact]
    public async Task Instalacao_que_falha_diz_o_motivo_e_deixa_tentar_de_novo()
    {
        _app.Versions[A54.Serial] = 0;
        _app.InstallProblem = "recusado";
        _app.InstallGate.SetResult();
        _screens.UpdateDevices([A54]);
        await WaitAsync(A54, PhoneState.NoApp);
        _screens.Install(A54.Serial);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (_screens.Phones()[0].Message != "recusado" && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
        Assert.Equal((PhoneState.NoApp, "recusado"), (_screens.Phones()[0].State, _screens.Phones()[0].Message));
    }

    [Theory]
    [InlineData(2, PhoneState.Off)]
    [InlineData(3, PhoneState.Error)]
    public async Task Conferencia_tenta_tres_vezes(int failures, PhoneState expected)
    {
        _app.Failures = failures;
        _screens.UpdateDevices([A54]);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while ((_screens.Phones()[0].State != expected || _screens.Phones()[0].Message == "Conferindo o app") && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
        Assert.Equal(expected, _screens.Phones()[0].State);
    }

    [Fact]
    public void Celular_fora_do_cabo_e_recusado()
    {
        Assert.False(_screens.Select(A54.Serial, true));
        Assert.False(_screens.Install(A54.Serial));
        Assert.Empty(_saved);
    }

    [Theory]
    [InlineData("192.0.2.10:5555")]
    [InlineData("adb-SERIAL0A54-AbCdEf._adb-tls-connect._tcp")]
    public void Celular_sem_fio_nao_aparece(string serial)
    {
        _screens.UpdateDevices([A12, A54 with { Serial = serial }]);
        Assert.Equal([A12.Serial], _screens.Phones().Select(p => p.Id));
    }
}
