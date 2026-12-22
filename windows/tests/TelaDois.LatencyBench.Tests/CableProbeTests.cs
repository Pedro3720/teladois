using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using TelaDois.LatencyBench;

namespace TelaDois.LatencyBench.Tests;

public class CableProbeTests
{
    /// <summary>Um celular de mentira com o mesmo protocolo do app: código, depois E (devolve) e S (descarta e confirma).</summary>
    private static async Task PhoneAsync(TcpListener listener, byte[] code)
    {
        using var client = await listener.AcceptTcpClientAsync();
        client.NoDelay = true;
        var stream = client.GetStream();
        await stream.WriteAsync(code);
        var header = new byte[5];
        while (await stream.ReadAtLeastAsync(header, 5, throwOnEndOfStream: false) == 5)
        {
            var data = new byte[BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(1))];
            await stream.ReadExactlyAsync(data);
            await stream.WriteAsync(header[0] == (byte)'E' ? data : [1]);
        }
    }

    private static async Task<CableResult> MeasureAsync(byte[] sent, byte[] expected)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var phone = PhoneAsync(listener, sent);
        CableResult result;
        using (var client = new TcpClient())
        {
            await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
            result = await CableProbe.MeasureAsync(client.GetStream(), expected, echoes: 20, megabytes: 2, CancellationToken.None);
        }
        await phone;
        return result;
    }

    [Fact]
    public async Task Mede_ida_e_volta_e_velocidade()
    {
        byte[] code = [.. Enumerable.Range(0, 16).Select(i => (byte)i)];

        var result = await MeasureAsync(code, code);

        Assert.True(result.MedianMs > 0 && result.P95Ms >= result.MedianMs);
        Assert.True(result.MegabitsPerSecond > 0);
    }

    [Fact]
    public async Task Codigo_errado_nao_segue()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => MeasureAsync(new byte[16], [.. Enumerable.Repeat((byte)7, 16)]));

        Assert.Equal("o código do app não confere", error.Message);
    }
}
