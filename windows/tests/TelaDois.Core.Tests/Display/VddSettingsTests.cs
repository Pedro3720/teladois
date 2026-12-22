using System.Xml.Linq;

namespace TelaDois.Core.Tests.Display;

/// <summary>O vdd_settings.xml que o instalador grava: quantos monitores e quais tamanhos o driver oferece.</summary>
public class VddSettingsTests
{
    private static XElement Settings()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "tools", "vdd", "vdd_settings.xml");
            if (File.Exists(file))
            {
                return XDocument.Load(file).Root!;
            }
        }
        throw new FileNotFoundException("tools/vdd/vdd_settings.xml não achado a partir da pasta dos testes");
    }

    [Fact]
    public void Tem_um_monitor_so_porque_ha_uma_segunda_tela_por_vez() =>
        Assert.Equal("1", Settings().Element("monitors")!.Element("count")!.Value);

    [Theory]
    [InlineData(1338, 618)]
    [InlineData(1560, 720)]
    [InlineData(1872, 864)]
    [InlineData(2340, 1080)]
    [InlineData(1334, 600)]
    [InlineData(1600, 720)]
    [InlineData(1460, 674)]
    public void Oferece_o_tamanho_a_60_hz_uma_vez(int width, int height) =>
        Assert.Single(Settings().Element("resolutions")!.Elements("resolution"), r =>
            r.Element("width")!.Value == $"{width}" &&
            r.Element("height")!.Value == $"{height}" &&
            r.Element("refresh_rate")!.Value == "60");
}
