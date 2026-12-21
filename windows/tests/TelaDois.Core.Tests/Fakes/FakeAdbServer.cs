using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

namespace TelaDois.Core.Tests.Fakes;

/// <summary>Servidor do ADB de mentira: responde OKAY ao track-devices-l e manda as listas postas em <see cref="Push"/>.</summary>
internal sealed class FakeAdbServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Channel<string?> _payloads = Channel.CreateUnbounded<string?>();
    private readonly Task _serving;

    public FakeAdbServer()
    {
        _listener.Start();
        _serving = ServeAsync();
    }

    public IPEndPoint Endpoint => (IPEndPoint)_listener.LocalEndpoint;
    public TaskCompletionSource<string> Request { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Uma lista de aparelhos no formato do adb (linhas). <c>null</c> fecha a conexão.</summary>
    public void Push(string? payload) => _payloads.Writer.TryWrite(payload);

    private async Task ServeAsync()
    {
        using var client = await _listener.AcceptTcpClientAsync();
        var stream = client.GetStream();
        var header = new byte[4];
        await stream.ReadExactlyAsync(header);
        var body = new byte[Convert.ToInt32(Encoding.ASCII.GetString(header), 16)];
        await stream.ReadExactlyAsync(body);
        Request.TrySetResult(Encoding.ASCII.GetString(body));
        await stream.WriteAsync("OKAY"u8.ToArray());
        await foreach (var payload in _payloads.Reader.ReadAllAsync())
        {
            if (payload is null)
            {
                return;
            }
            var bytes = Encoding.UTF8.GetBytes(payload);
            await stream.WriteAsync(Encoding.ASCII.GetBytes(bytes.Length.ToString("X4")));
            await stream.WriteAsync(bytes);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _payloads.Writer.TryComplete();
        _listener.Stop();
        try
        {
            await _serving.WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception)
        {
            // Conexão já fechada pelo teste ou nunca aceita: o servidor de mentira só precisa parar.
        }
    }
}
