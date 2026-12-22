using TelaDois.LatencyBench;

namespace TelaDois.LatencyBench.Tests;

public class HoldMonitorsTests
{
    [Fact]
    public void Le_os_tamanhos_e_a_duracao()
    {
        var options = HoldMonitors.Parse(["1338x618,1334x600", "--seconds", "400"]);

        Assert.Equal([(1338, 618), (1334, 600)], options.Sizes);
        Assert.Equal(TimeSpan.FromSeconds(400), options.Duration);
    }

    [Fact]
    public void Sem_duracao_segura_por_dez_minutos() =>
        Assert.Equal(TimeSpan.FromMinutes(10), HoldMonitors.Parse(["1338x618"]).Duration);

    [Theory]
    [InlineData("")]
    [InlineData("1338")]
    [InlineData("0x618")]
    [InlineData("1x1,2x2,3x3,4x4")]
    [InlineData("1338x618 --seconds")]
    [InlineData("1338x618 --seconds 0")]
    [InlineData("1338x618 --outra 5")]
    public void Recusa_pedido_invalido(string line) =>
        Assert.Throws<ArgumentException>(() => HoldMonitors.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
}
