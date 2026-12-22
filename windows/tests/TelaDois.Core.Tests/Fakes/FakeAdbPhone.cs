using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TelaDois.Core.Tests.Fakes;

/// <summary>
/// Servidor do adb com um celular: responde aos comandos <c>shell:</c> com <paramref name="shell"/> e entrega cada canal
/// <c>localabstract:</c> a <paramref name="app"/>, que recebe o último código do <c>am start</c> (null = canal recusado).
/// </summary>
internal sealed class FakeAdbPhone : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<string, string> _shell;
    private readonly Func<Stream, byte[], CancellationToken, Task>? _app;
    private readonly Task _accepting;
    private volatile byte[] _code = new byte[16];

    public FakeAdbPhone(Func<string, string>? shell = null, Func<Stream, byte[], CancellationToken, Task>? app = null)
    {
        _shell = shell ?? (_ => "Starting: Intent\n");
        _app = app;
        _listener.Start();
        _accepting = AcceptAsync();
    }

    public IPEndPoint Endpoint => (IPEndPoint)_listener.LocalEndpoint;

    private async Task AcceptAsync()
    {
        while (true)
        {
            var client = await _listener.AcceptTcpClientAsync(_stop.Token);
            _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                await ReadAsync(stream);
                await stream.WriteAsync("OKAY"u8.ToArray());
                var service = await ReadAsync(stream);
                if (service.StartsWith("shell:", StringComparison.Ordinal))
                {
                    var command = service["shell:".Length..];
                    if (command.Split("--es codigo ") is [_, var hex])
                    {
                        _code = Convert.FromHexString(hex);
                    }
                    await stream.WriteAsync("OKAY"u8.ToArray());
                    await stream.WriteAsync(Encoding.UTF8.GetBytes(_shell(command)));
                }
                else if (_app is null)
                {
                    await stream.WriteAsync("FAIL0006closed"u8.ToArray());
                }
                else
                {
                    await stream.WriteAsync("OKAY"u8.ToArray());
                    await _app(stream, _code, _stop.Token);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException)
            {
                // O PC fechou ou o teste acabou.
            }
        }
    }

    private static async Task<string> ReadAsync(Stream stream)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header);
        var body = new byte[Convert.ToInt32(Encoding.ASCII.GetString(header), 16)];
        await stream.ReadExactlyAsync(body);
        return Encoding.ASCII.GetString(body);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        try
        {
            await _accepting;
        }
        catch (Exception)
        {
            // Parar de aceitar sai como exceção.
        }
        _stop.Dispose();
    }
}
