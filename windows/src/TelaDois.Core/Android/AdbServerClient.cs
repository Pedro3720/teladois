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

    /// <summary>
    /// Abre um serviço do celular (ex.: <c>localabstract:teladois</c>) sem criar porta no PC. Descartar o fluxo fecha o
    /// canal. Lança <see cref="IOException"/> se o adb recusar; o serial nunca vai na mensagem, que pode ir ao registro.
    /// </summary>
    public async Task<NetworkStream> OpenServiceAsync(string serial, string service, CancellationToken ct)
    {
        var socket = new Socket(endpoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        var stream = default(NetworkStream);
        try
        {
            await socket.ConnectAsync(endpoint, ct);
            stream = new NetworkStream(socket, ownsSocket: true);
            foreach (var request in new[] { $"host:transport:{serial}", service })
            {
                await stream.WriteAsync(Request(request), ct);
                var status = await ReadAsync(stream, 4, ct);
                if (status == "OKAY")
                {
                    continue;
                }
                var length = status == "FAIL"
                    ? int.Parse(await ReadAsync(stream, 4, ct), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                    : 0;
                var reason = length == 0 ? status : await ReadAsync(stream, length, ct);
                throw new IOException($"o adb recusou: {reason.Replace(serial, "celular", StringComparison.Ordinal)}");
            }
            return stream;
        }
        catch
        {
            if (stream is not null)
            {
                await stream.DisposeAsync();
            }
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Roda um comando no celular e devolve tudo que ele escreveu. Não há código de saída: confira o texto.</summary>
    public async Task<string> ShellAsync(string serial, string command, CancellationToken ct)
    {
        await using var stream = await OpenServiceAsync(serial, $"shell:{command}", ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync(ct);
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
