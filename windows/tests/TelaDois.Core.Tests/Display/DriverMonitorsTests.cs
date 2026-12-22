using TelaDois.Core.Display;
using TelaDois.Core.Tests.Fakes;

namespace TelaDois.Core.Tests.Display;

public class DriverMonitorsTests
{
    private const string Physical = @"\\.\DISPLAY1";
    private const string First = @"\\.\DISPLAY5";
    private const string Second = @"\\.\DISPLAY6";
    private const string Third = @"\\.\DISPLAY7";

    private static FakeDisplayApi Windows(bool attached = false)
    {
        var api = new FakeDisplayApi();
        api.DeviceList.Add(new(Physical, "AMD Radeon(TM) Graphics", true, true));
        api.ModeList[Physical] = [new(1600, 900, 60)];
        api.BoundsList[Physical] = new(0, 0, 1600, 900);
        foreach (var name in new[] { First, Second, Third })
        {
            api.DeviceList.Add(new(name, VirtualDisplay.AdapterName, attached, false));
            api.ModeList[name] = [new(1338, 618, 30), new(1338, 618, 60), new(1334, 600, 60)];
        }
        return api;
    }

    [Fact]
    public void Lista_so_os_monitores_do_driver() =>
        Assert.Equal([First, Second, Third], new DriverMonitors(Windows()).List().Select(d => d.DeviceName));

    [Fact]
    public void Saida_sem_nenhum_modo_nao_e_um_monitor()
    {
        var api = Windows();
        api.ModeList.Remove(Third);

        Assert.Equal([First, Second], new DriverMonitors(api).List().Select(d => d.DeviceName));
    }

    [Fact]
    public void Liga_cada_um_a_direita_do_anterior()
    {
        var api = Windows();
        var monitors = new DriverMonitors(api);

        Assert.Equal(new DisplayModeInfo(1338, 618, 60), monitors.Attach(First, 1338, 618));
        api.BoundsList[First] = new(1600, 0, 1338, 618);
        monitors.Attach(Second, 1334, 600);

        Assert.Equal([(First, 1600, 0, 1338, 618, 60), (Second, 2938, 0, 1334, 600, 60)], api.Applied);
    }

    [Fact]
    public void Recusa_tamanho_que_o_driver_nao_tem()
    {
        var api = Windows();

        Assert.Throws<InvalidOperationException>(() => new DriverMonitors(api).Attach(First, 1000, 500));
        Assert.Empty(api.Applied);
    }

    [Theory]
    [InlineData(Physical)]
    [InlineData(@"\\.\DISPLAY99")]
    public void Nunca_liga_um_monitor_que_nao_e_do_driver(string name)
    {
        var api = Windows();

        Assert.Throws<InvalidOperationException>(() => new DriverMonitors(api).Attach(name, 1600, 900));
        Assert.Empty(api.Applied);
    }

    [Fact]
    public void Tira_do_desktop_os_que_ninguem_usa_e_deixa_o_fisico()
    {
        var api = Windows(attached: true);

        Assert.Equal([Second, Third], new DriverMonitors(api).DetachExcept([First]));
        Assert.Equal([(Second, 0, 0, 0, 0, 0), (Third, 0, 0, 0, 0, 0)], api.Applied);
        Assert.True(api.Devices().Single(d => d.DeviceName == Physical).AttachedToDesktop);
    }

    [Fact]
    public void Nao_mexe_em_quem_ja_esta_fora()
    {
        var api = Windows();

        Assert.Empty(new DriverMonitors(api).DetachExcept([]));
        Assert.Empty(api.Applied);
    }

    [Fact]
    public void Recusa_do_windows_vira_excecao()
    {
        var api = Windows();
        api.Result = -1;

        Assert.Throws<DisplayChangeException>(() => new DriverMonitors(api).Attach(First, 1338, 618));
    }
}
