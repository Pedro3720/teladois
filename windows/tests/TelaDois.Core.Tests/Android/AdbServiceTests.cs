using System.Net;
using System.Net.Sockets;
using System.Text;
using TelaDois.Core.Android;

namespace TelaDois.Core.Tests.Android;

public class AdbServiceTests
{
    /// <summary>Atende uma conexão: lê cada pedido, manda a resposta combinada e devolve os pedidos.</summary>
    private static async Task<List<string>> ServeAsync(TcpListener listener, params string[] replies)
    {
        using var client = await listener.AcceptTcpClientAsync();
        var stream = client.GetStream();
        var requests = new List<string>();
        foreach (var reply in replies)
        {
            var header = new byte[4];
            await stream.ReadExactlyAsync(header);
            var body = new byte[Convert.ToInt32(Encoding.ASCII.GetString(header), 16)];
            await stream.ReadExactlyAsync(body);
            requests.Add(Encoding.ASCII.GetString(body));
            await stream.WriteAsync(Encoding.ASCII.GetBytes(reply));
        }
        return requests;
    }

    private static (TcpListener Listener, AdbServerClient Client) Start()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return (listener, new AdbServerClient((IPEndPoint)listener.LocalEndpoint));
    }

    [Fact]
    public async Task Escolhe_o_celular_e_depois_abre_o_servico()
    {
        var (listener, client) = Start();
        using (listener)
        {
            var serving = ServeAsync(listener, "OKAY", "OKAYoi");
            await using var stream = await client.OpenServiceAsync("SERIAL0A54", "localabstract:teladois", CancellationToken.None);
            var bytes = new byte[2];
            await stream.ReadExactlyAsync(bytes);

            Assert.Equal("oi"u8.ToArray(), bytes);
            Assert.Equal(["host:transport:SERIAL0A54", "localabstract:teladois"], await serving);
        }
    }

    [Theory]
    [InlineData("FAIL001Bdevice 'SERIAL0A54' missing", null)]
    [InlineData("OKAY", "FAIL0006closed")]
    public async Task Recusa_vira_erro_sem_o_serial(string first, string? second)
    {
        var (listener, client) = Start();
        using (listener)
        {
            var serving = ServeAsync(listener, second is null ? [first] : [first, second]);
            var error = await Assert.ThrowsAsync<IOException>(() =>
                client.OpenServiceAsync("SERIAL0A54", "localabstract:teladois", CancellationToken.None));

            Assert.StartsWith("o adb recusou", error.Message);
            Assert.DoesNotContain("SERIAL0A54", error.Message);
            await serving;
        }
    }
}
