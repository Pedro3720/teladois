using TelaDois.Core.Video.Podcast;

namespace TelaDois.Core.Tests.Podcast;

public class VideoMatcherTests
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);
    private static VideoCandidate V(string id, string title, double extraSeconds = 0, string channel = "canal") =>
        new(id, channel, title, Hour + TimeSpan.FromSeconds(extraSeconds));
    private static string? Pick(string title, params VideoCandidate[] all) => VideoMatcher.Pick(title, Hour, all)?.Id;

    [Fact]
    public void Aceita_acento_pontuacao_e_nome_do_programa_a_mais() =>
        Assert.Equal("a", Pick("Ciência e Café: Ana Exemplo", V("a", "CIENCIA E CAFE - ANA EXEMPLO | Programa Fictício #12", -40)));

    [Fact]
    public void Recusa_duracao_diferente_outro_assunto_e_corte()
    {
        Assert.Null(Pick("Ciência e Café: Ana Exemplo", V("a", "Ciência e Café: Ana Exemplo com Beto", 61)));
        Assert.Null(Pick("Ciência e Café: Ana Exemplo", V("a", "Receita de bolo com Ana")));
        Assert.Null(VideoMatcher.Pick("Ciência e Café", TimeSpan.FromMinutes(14), [new("a", "c", "Ciência e Café", TimeSpan.FromMinutes(14))]));
    }

    [Fact]
    public void Numero_de_episodio_diferente_recusa()
    {
        Assert.Null(Pick("Programa Fictício #12 Ana Exemplo", V("a", "Programa Fictício #13 Ana Exemplo")));
        Assert.Equal("b", Pick("Programa Fictício #12 Ana Exemplo", V("a", "Programa Fictício #13 Ana Exemplo"), V("b", "Programa Fictício #12 Ana Exemplo", 5)));
    }

    [Theory]
    [InlineData("Programa Fictício: conversa com Ana Exemplo", "Programa Fictício: conversa com Beto Modelo")]
    [InlineData("Resumo da Manhã 21/12/2026", "Resumo da Manhã 22/12/2026")]
    [InlineData("Programa Fictício #12 (2026)", "Programa Fictício #13 (2026)")]
    public void Outro_episodio_do_mesmo_programa_recusa(string ours, string theirs)
    {
        Assert.Null(Pick(ours, V("a", theirs, 20)));
        Assert.Equal("a", Pick(ours, V("a", ours + " | Podcast", 20)));
    }

    [Fact]
    public void Titulo_igual_aceita_abertura_de_ate_20_minutos()
    {
        const string title = "Notícias e Jogos: a semana inteira #259";
        Assert.Equal("a", Pick(title, V("a", "NOTICIAS E JOGOS - A SEMANA INTEIRA! #259", 785)));
        Assert.Equal("a", Pick(title, V("a", title, -300)));
        Assert.Equal("b", Pick(title, V("a", title, 785), V("b", title, 20)));
        Assert.Null(Pick(title, V("a", title, 1201)));
        Assert.Null(Pick(title, V("a", "Notícias e Jogos: a semana inteira #258", 785)));
        Assert.Null(Pick(title, V("a", title + " com Ana", 785)));
        Assert.Null(Pick(title, V("a", title, 785, "x"), V("b", title, 700, "y")));
        Assert.Null(Pick("Boletim 259", V("a", "Boletim 259", 785)));
    }

    [Fact]
    public void Nome_do_canal_no_titulo_nao_conta_como_diferenca()
    {
        const string title = "EP 853 - ANA E BETO";
        static VideoCandidate In(string channel, string title, double extra = 463) => V("a", title, extra) with { Channel = channel };
        Assert.Equal("a", Pick(title, In("PROGRAMACAST", "ANA E BETO - PROGRAMACAST | EP 853")));
        Assert.Equal("a", Pick("Programacast: Ana e Beto 853", In("Programacast", "ANA E BETO | EP 853")));
        Assert.Null(Pick(title, In("Outro Canal", "ANA E BETO - PROGRAMACAST | EP 853")));
        Assert.Null(Pick(title, In("PROGRAMACAST", "ANA E BETO - PROGRAMACAST | EP 852")));
        Assert.Null(Pick(title, In("PROGRAMACAST", "ANA E CARLA - PROGRAMACAST | EP 853")));
        Assert.Null(Pick(title, In("PROGRAMACAST 853", "ANA E BETO - PROGRAMACAST")));
        Assert.Null(Pick("Ana Beto Carla", In("Ana Beto Carla", "Ana Beto Carla: outro assunto")));
    }

    [Fact]
    public void A_sobra_vira_o_primeiro_ajuste()
    {
        Assert.Equal(785_000, VideoMatcher.OpeningMs(TimeSpan.FromSeconds(8859.827), new VideoCandidate("a", "c", "T", TimeSpan.FromSeconds(9645))));
        Assert.Equal(0, VideoMatcher.OpeningMs(Hour, V("a", "T", 60)));
        Assert.Equal(-300_000, VideoMatcher.OpeningMs(Hour, V("a", "T", -300)));
    }

    [Fact]
    public void Entre_dois_escolhe_o_titulo_mais_parecido_e_na_duvida_nenhum()
    {
        Assert.Equal("b", Pick("Ciência e Café: Ana Exemplo", V("a", "Ciência, Ana Exemplo", 1), V("b", "Ciência e Café: Ana Exemplo", 9)));
        Assert.Null(Pick("Ciência e Café: Ana Exemplo", V("a", "Ciência e Café: Ana Exemplo", 1, "x"), V("b", "Ciência e Café: Ana Exemplo", 2, "y")));
    }
}
