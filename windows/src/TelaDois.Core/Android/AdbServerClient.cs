using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TelaDois.Core.Android;

public enum AdbDeviceState
{
    Device,
    Unauthorized,
    Offline,
    Other,
}

public sealed record AdbDevice(string Serial, AdbDeviceState State, string? Model);

/// <summary>Fala com o servidor do ADB (protocolo de texto em 127.0.0.1:5037) para acompanhar os aparelhos.</summary>
public sealed class AdbServerClient(IPEndPoint endpoint)
{
    public static readonly IPEndPoint DefaultEndpoint = new(IPAddress.Loopback, 5037);

    /// <summary>
    /// Chama <paramref name="onChange"/> com a lista inteira a cada mudança, até cancelar. Lança
    /// <see cref="SocketException"/> sem servidor e <see cref="IOException"/> quando o servidor fecha a conexão.
    /// </summary>
    public async Task TrackDevicesAsync(Func<IReadOnlyList<AdbDevice>, Task> onChange, CancellationToken ct)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(endpoint, ct);
        var stream = client.GetStream();
        await stream.WriteAsync(Request("host:track-devices-l"), ct);
        var status = await ReadAsync(stream, 4, ct);
        if (status != "OKAY")
        {
            throw new IOException($"servidor do ADB respondeu {status}");
        }
        while (true)
        {
            var header = await ReadAsync(stream, 4, ct);
            if (!int.TryParse(header, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var length))
            {
                throw new IOException($"tamanho inválido do servidor do ADB: {header}");
            }
            var payload = length == 0 ? "" : await ReadAsync(stream, length, ct);
            await onChange(Parse(payload));
        }
    }

    internal static byte[] Request(string command) => Encoding.ASCII.GetBytes($"{command.Length:X4}{command}");

    internal static IReadOnlyList<AdbDevice> Parse(string payload)
    {
        var devices = new List<AdbDevice>();
        foreach (var line in payload.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tokens = line.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2)
            {
                continue;
            }
            var state = tokens[1] switch
            {
                "device" => AdbDeviceState.Device,
                "unauthorized" => AdbDeviceState.Unauthorized,
                "offline" => AdbDeviceState.Offline,
                _ => AdbDeviceState.Other,
            };
            var model = tokens.FirstOrDefault(t => t.StartsWith("model:", StringComparison.Ordinal))?["model:".Length..].Replace('_', ' ');
            devices.Add(new AdbDevice(tokens[0], state, model));
        }
        return devices;
    }

    private static async Task<string> ReadAsync(Stream stream, int count, CancellationToken ct)
    {
        var buffer = new byte[count];
        await stream.ReadExactlyAsync(buffer, ct);
        return Encoding.UTF8.GetString(buffer);
    }
}
