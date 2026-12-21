using System.Net;
using System.Net.Sockets;
using TelaDois.Core.Android;
using TelaDois.Core.Tests.Fakes;

namespace TelaDois.Core.Tests.Android;

public class AdbServerClientTests
{
    [Fact]
    public void Request_tem_tamanho_em_hexadecimal()
    {
        Assert.Equal("0014host:track-devices-l"u8.ToArray(), AdbServerClient.Request("host:track-devices-l"));
    }

    [Fact]
    public void Parse_le_serial_estado_e_modelo()
    {
        var devices = AdbServerClient.Parse(
            "RXCX20804BA            device product:a54xnsxx model:SM_A546E device:a54x transport_id:3\n" +
            "ZY22ABC                unauthorized usb:1-2 transport_id:4\n" +
            "emulator-5554          offline\n" +
            "abc                    recovery\n");
        Assert.Equal(
            [
                new AdbDevice("RXCX20804BA", AdbDeviceState.Device, "SM A546E"),
                new AdbDevice("ZY22ABC", AdbDeviceState.Unauthorized, null),
                new AdbDevice("emulator-5554", AdbDeviceState.Offline, null),
                new AdbDevice("abc", AdbDeviceState.Other, null),
            ],
            devices);
    }

    [Fact]
    public void Parse_lista_vazia() => Assert.Empty(AdbServerClient.Parse(""));

    [Fact]
    public async Task Track_entrega_cada_lista_ate_o_servidor_fechar()
    {
        await using var server = new FakeAdbServer();
        var client = new AdbServerClient(server.Endpoint);
        var lists = new List<IReadOnlyList<AdbDevice>>();
        server.Push("");
        server.Push("RXCX20804BA\tdevice product:a model:SM_A546E device:b\n");
        server.Push(null);
        await Assert.ThrowsAnyAsync<IOException>(() => client.TrackDevicesAsync(l => { lists.Add(l); return Task.CompletedTask; }, CancellationToken.None));
        Assert.Equal("host:track-devices-l", await server.Request.Task);
        Assert.Equal(2, lists.Count);
        Assert.Empty(lists[0]);
        Assert.Equal("RXCX20804BA", Assert.Single(lists[1]).Serial);
    }

    [Fact]
    public async Task Sem_servidor_lanca_SocketException()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var endpoint = (IPEndPoint)listener.LocalEndpoint;
        listener.Stop();
        var client = new AdbServerClient(endpoint);
        await Assert.ThrowsAnyAsync<SocketException>(() => client.TrackDevicesAsync(_ => Task.CompletedTask, CancellationToken.None));
    }
}
