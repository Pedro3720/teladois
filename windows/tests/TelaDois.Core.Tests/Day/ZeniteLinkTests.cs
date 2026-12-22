using TelaDois.Core.Day;

namespace TelaDois.Core.Tests.Day;

public class ZeniteLinkTests
{
    private const string Key = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"; // 43

    [Fact]
    public void Le_o_codigo_e_separa_a_chave_do_endereco()
    {
        var link = ZeniteLink.Parse($"  https://exemplo.test/api/painel#{Key}\n");
        Assert.Equal("https://exemplo.test/api/painel", link!.Address.AbsoluteUri);
        Assert.Equal(Key, link.Key);
        Assert.Equal(link, ZeniteLink.Parse(link.ToCode()));
        Assert.DoesNotContain(Key, link.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("qualquer coisa")]
    [InlineData("http://exemplo.test/api/painel#" + Key)]
    [InlineData("https://exemplo.test/outra#" + Key)]
    [InlineData("https://exemplo.test/api/painel?x=1#" + Key)]
    [InlineData("https://usuario@exemplo.test/api/painel#" + Key)]
    [InlineData("https://exemplo.test/api/painel#curta")]
    [InlineData("https://exemplo.test/api/painel")]
    public void Recusa_o_resto(string? text) => Assert.Null(ZeniteLink.Parse(text));
}
