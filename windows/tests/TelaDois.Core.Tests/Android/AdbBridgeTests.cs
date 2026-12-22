using System.Net;
using System.Net.Sockets;
using TelaDois.Core.Android;
using TelaDois.Core.Tests.Fakes;

namespace TelaDois.Core.Tests.Android;

public class AdbBridgeTests
{
    private const string A54 = "SERIAL0A54\tdevice product:a54 model:SM_A546E device:a54x\n";

    private static async Task<AndroidStatus> WaitForAsync(AdbBridge bridge, Func<AndroidStatus, bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition(bridge.Status))
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"estado ficou em {bridge.Status}");
            }
            await Task.Delay(10);
        }
        return bridge.Status;
    }

    [Fact]
    public async Task Sem_adb_avisa_e_termina()
    {
        var bridge = new AdbBridge(null, new AdbServerClient(AdbServerClient.DefaultEndpoint), 7101, _ => { });
        await bridge.RunAsync(CancellationToken.None);
        Assert.Equal(AndroidLinkKind.AdbMissing, bridge.Status.Kind);
        Assert.Equal("Android: adb não encontrado", bridge.Status.Text);
    }

    [Fact]
    public async Task Celular_autorizado_ganha_reverse_uma_vez()
    {
        await using var server = new FakeAdbServer();
        var runner = new FakeAdbRunner();
        var bridge = new AdbBridge(runner, new AdbServerClient(server.Endpoint), 7101, _ => { });
        using var cts = new CancellationTokenSource();
        var running = bridge.RunAsync(cts.Token);
        server.Push(A54);
        var status = await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.Connected);
        Assert.Equal("Android: SM A546E conectado", status.Text);
        server.Push(A54);
        await Task.Delay(100);
        Assert.Equal(["-s SERIAL0A54 reverse tcp:7101 tcp:7101"], runner.Calls);
        await cts.CancelAsync();
        await running;
    }

    [Fact]
    public async Task Avisa_a_lista_inteira_a_cada_mudanca_e_vazia_quando_o_servidor_cai()
    {
        await using var server = new FakeAdbServer();
        var lists = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var bridge = new AdbBridge(new FakeAdbRunner(), new AdbServerClient(server.Endpoint), 7101, _ => { }, (_, _) =>
        {
            cts.Cancel();
            return Task.CompletedTask;
        });
        bridge.DevicesChanged += list => lists.Enqueue(string.Join(',', list.Select(d => d.Serial)));
        server.Push(A54 + "SERIAL0A12\tdevice model:SM_A125M\n");
        server.Push(null);
        await bridge.RunAsync(cts.Token);
        Assert.Equal(["SERIAL0A54,SERIAL0A12", ""], lists);
    }

    [Fact]
    public async Task Celular_que_volta_ganha_reverse_de_novo()
    {
        await using var server = new FakeAdbServer();
        var runner = new FakeAdbRunner();
        var bridge = new AdbBridge(runner, new AdbServerClient(server.Endpoint), 7101, _ => { });
        using var cts = new CancellationTokenSource();
        var running = bridge.RunAsync(cts.Token);
        server.Push(A54);
        await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.Connected);
        server.Push("");
        await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.NoDevice);
        server.Push(A54);
        await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.Connected);
        Assert.Equal(2, runner.Calls.Count);
        await cts.CancelAsync();
        await running;
    }

    [Fact]
    public async Task Nao_autorizado_pede_para_aceitar_a_depuracao()
    {
        await using var server = new FakeAdbServer();
        var runner = new FakeAdbRunner();
        var bridge = new AdbBridge(runner, new AdbServerClient(server.Endpoint), 7101, _ => { });
        using var cts = new CancellationTokenSource();
        var running = bridge.RunAsync(cts.Token);
        server.Push("SERIAL0A54\tunauthorized usb:1-1\n");
        var status = await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.Unauthorized);
        Assert.Equal("Android: aceite a depuração USB no celular", status.Text);
        Assert.Empty(runner.Calls);
        await cts.CancelAsync();
        await running;
    }

    [Fact]
    public async Task Reverse_que_falha_vira_estado_e_tenta_na_proxima_lista()
    {
        await using var server = new FakeAdbServer();
        var fail = true;
        var runner = new FakeAdbRunner(_ => fail ? 1 : 0);
        var bridge = new AdbBridge(runner, new AdbServerClient(server.Endpoint), 7101, _ => { });
        using var cts = new CancellationTokenSource();
        var running = bridge.RunAsync(cts.Token);
        server.Push(A54);
        await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.ReverseFailed);
        fail = false;
        server.Push(A54);
        await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.Connected);
        await cts.CancelAsync();
        await running;
    }

    [Fact]
    public async Task Sem_servidor_roda_start_server_e_espera_antes_de_tentar()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var endpoint = (IPEndPoint)listener.LocalEndpoint;
        listener.Stop();
        var runner = new FakeAdbRunner();
        var waits = new List<TimeSpan>();
        using var cts = new CancellationTokenSource();
        var bridge = new AdbBridge(runner, new AdbServerClient(endpoint), 7101, _ => { }, (wait, ct) =>
        {
            waits.Add(wait);
            if (waits.Count == 4)
            {
                cts.Cancel();
            }
            return Task.CompletedTask;
        });
        await bridge.RunAsync(cts.Token);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10)], waits);
        Assert.All(runner.Calls, c => Assert.Equal("start-server", c));
        Assert.Equal(AndroidLinkKind.Waiting, bridge.Status.Kind);
    }

    [Fact]
    public async Task Sem_o_modelo_o_registro_nao_mostra_o_serial()
    {
        await using var server = new FakeAdbServer();
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var bridge = new AdbBridge(new FakeAdbRunner(), new AdbServerClient(server.Endpoint), 7101, log.Enqueue);
        using var cts = new CancellationTokenSource();
        var running = bridge.RunAsync(cts.Token);
        server.Push("SERIAL0A54\tdevice\n");
        await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.Connected);
        Assert.Contains(log, line => line.Contains("painel ligado no celular"));
        Assert.DoesNotContain(log, line => line.Contains("SERIAL0A54"));
        await cts.CancelAsync();
        await running;
    }
}
