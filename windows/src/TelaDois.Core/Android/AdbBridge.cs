using System.Net.Sockets;

namespace TelaDois.Core.Android;

/// <summary>
/// Acompanha os celulares pelo servidor do ADB e faz <c>adb reverse tcp:{port} tcp:{port}</c> em cada aparelho
/// autorizado, para o Chrome do celular chegar ao painel do PC em <c>localhost:{port}</c>.
/// </summary>
public sealed class AdbBridge
{
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];

    private readonly IAdbRunner? _runner;
    private readonly AdbServerClient _server;
    private readonly int _port;
    private readonly Action<string> _log;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly HashSet<string> _reversed = [];
    private int _failures;

    public AdbBridge(IAdbRunner? runner, AdbServerClient server, int port, Action<string> log, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _runner = runner;
        _server = server;
        _port = port;
        _log = log;
        _delay = delay ?? Task.Delay;
    }

    public AndroidStatus Status { get; private set; } = new(AndroidLinkKind.Waiting);

    /// <summary>Chega na thread da ponte.</summary>
    public event Action<AndroidStatus>? StatusChanged;

    /// <summary>A lista inteira a cada mudança, vazia quando o servidor do adb cai. Chega na thread da ponte: quem assina não pode demorar.</summary>
    public event Action<IReadOnlyList<AdbDevice>>? DevicesChanged;

    /// <summary>Roda até cancelar. Nunca lança por falha do adb.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        if (_runner is null)
        {
            Set(new AndroidStatus(AndroidLinkKind.AdbMissing));
            _log("adb não encontrado: o painel do Android abre só pelo cache do celular");
            return;
        }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _server.TrackDevicesAsync(devices => OnDevicesAsync(devices, ct), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) when (e is SocketException or IOException)
            {
                _log($"adb: servidor indisponível ({e.Message}); iniciando");
                _reversed.Clear();
                DevicesChanged?.Invoke([]);
                Set(new AndroidStatus(AndroidLinkKind.Waiting));
                await _runner.RunAsync(["start-server"], ct);
                var wait = RetryDelays[Math.Min(_failures++, RetryDelays.Length - 1)];
                try
                {
                    await _delay(wait, ct);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private async Task OnDevicesAsync(IReadOnlyList<AdbDevice> devices, CancellationToken ct)
    {
        _failures = 0;
        DevicesChanged?.Invoke(devices);
        _reversed.IntersectWith(devices.Where(d => d.State == AdbDeviceState.Device).Select(d => d.Serial));
        var status = new AndroidStatus(AndroidLinkKind.NoDevice);
        void Consider(AndroidStatus candidate)
        {
            if (Rank(candidate.Kind) > Rank(status.Kind))
            {
                status = candidate;
            }
        }
        foreach (var device in devices)
        {
            if (device.State == AdbDeviceState.Unauthorized)
            {
                Consider(new AndroidStatus(AndroidLinkKind.Unauthorized, device.Model));
                continue;
            }
            if (device.State != AdbDeviceState.Device)
            {
                continue;
            }
            if (!_reversed.Contains(device.Serial))
            {
                var code = await _runner!.RunAsync(["-s", device.Serial, "reverse", $"tcp:{_port}", $"tcp:{_port}"], ct);
                if (code != 0)
                {
                    _log($"adb: reverse falhou no {device.Model ?? device.Serial} (código {code})");
                    Consider(new AndroidStatus(AndroidLinkKind.ReverseFailed, device.Model));
                    continue;
                }
                _reversed.Add(device.Serial);
                _log($"adb: painel ligado no {device.Model ?? device.Serial} (reverse tcp:{_port})");
            }
            Consider(new AndroidStatus(AndroidLinkKind.Connected, device.Model));
        }
        Set(status);
    }

    private static int Rank(AndroidLinkKind kind) => kind switch
    {
        AndroidLinkKind.Connected => 3,
        AndroidLinkKind.ReverseFailed => 2,
        AndroidLinkKind.Unauthorized => 1,
        _ => 0,
    };

    private void Set(AndroidStatus status)
    {
        if (status == Status)
        {
            return;
        }
        Status = status;
        StatusChanged?.Invoke(status);
    }
}
