using System.Net;
using System.Text;
using TelaDois.Core.Video.Podcast;

namespace TelaDois.Core.Tests.Podcast;

public class YouTubeClientTests
{
    private const string Key = "chave-inventada";
    private const string Found = """{"items":[{"id":{"videoId":"aaaaaaaaaaa"}},{"id":{"videoId":"bbbbbbbbbbb"}}]}""";

    private sealed class Handler(params (HttpStatusCode Status, string Body)[] replies) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Seen { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add(request);
            var (status, body) = replies[Math.Min(Seen.Count, replies.Length) - 1];
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static string Video(string id, string duration, string embeddable = "true", string privacy = "public") =>
        $$$"""{"id":"{{{id}}}","snippet":{"title":"Título {{{id}}}","channelId":"canal","channelTitle":"Programa Fictício"},"contentDetails":{"duration":"{{{duration}}}"},"status":{"embeddable":{{{embeddable}}},"privacyStatus":"{{{privacy}}}"}}""";

    private static async Task<SearchOutcome> Outcome(HttpStatusCode status, string body)
    {
        using var client = new YouTubeClient(new Handler((status, body)));
        return (await client.SearchAsync(Key, "Título", default)).Outcome;
    }

    [Fact]
    public async Task Busca_pelo_titulo_le_as_duracoes_e_manda_a_chave_so_no_cabecalho()
    {
        var handler = new Handler((HttpStatusCode.OK, Found), (HttpStatusCode.OK,
            $$"""{"items":[{{Video("a", "PT1H26M6S")}},{{Video("b", "PT45M", "false")}},{{Video("c", "PT45M", privacy: "private")}},{{Video("d", "P1DT2H")}}]}"""));
        using var client = new YouTubeClient(handler);
        var reply = await client.SearchAsync(Key, "Ciência & Café #1", default);
        Assert.Equal(SearchOutcome.Ok, reply.Outcome);
        Assert.Equal([("a", new TimeSpan(1, 26, 6)), ("d", new TimeSpan(26, 0, 0))], reply.Videos.Select(v => (v.Id, v.Duration)));
        Assert.Equal(2, handler.Seen.Count);
        var search = handler.Seen[0].RequestUri!;
        Assert.Equal("www.googleapis.com", search.Host);
        foreach (var part in new[] { "type=video", "videoEmbeddable=true", "maxResults=10", "q=Ci%C3%AAncia%20%26%20Caf%C3%A9%20%231" })
        {
            Assert.Contains(part, search.AbsoluteUri);
        }
        Assert.All(handler.Seen, r => Assert.DoesNotContain(Key, r.RequestUri!.AbsoluteUri));
        Assert.All(handler.Seen, r => Assert.Equal([Key], r.Headers.GetValues("X-Goog-Api-Key")));
    }

    [Fact]
    public async Task Busca_vazia_nao_gasta_a_segunda_chamada()
    {
        var handler = new Handler((HttpStatusCode.OK, "{}"));
        using var client = new YouTubeClient(handler);
        var reply = await client.SearchAsync(Key, new string('é', 900), default);
        Assert.Equal((SearchOutcome.Ok, 0, 1), (reply.Outcome, reply.Videos.Count, handler.Seen.Count));
    }

    [Theory]
    [InlineData(400, """{"error":{"errors":[{"reason":"badRequest"}],"details":[{"reason":"API_KEY_INVALID"}]}}""", SearchOutcome.BadKey)]
    [InlineData(403, """{"error":{"errors":[{"reason":"accessNotConfigured"}]}}""", SearchOutcome.BadKey)]
    [InlineData(403, """{"error":{"errors":[{"reason":"quotaExceeded"}]}}""", SearchOutcome.Quota)]
    [InlineData(403, """{"error":{"errors":[{"reason":"rateLimitExceeded"}]}}""", SearchOutcome.Quota)]
    [InlineData(429, "", SearchOutcome.Quota)]
    [InlineData(403, """{"error":"outro"}""", SearchOutcome.BadKey)]
    [InlineData(403, "<html>portal do Wi-Fi", SearchOutcome.Unavailable)]
    [InlineData(500, "erro", SearchOutcome.Unavailable)]
    [InlineData(200, "<html>", SearchOutcome.Unavailable)]
    [InlineData(200, """{"items":[{"id":5}]}""", SearchOutcome.Unavailable)]
    public async Task Cada_erro_vira_a_situacao_certa(int status, string body, SearchOutcome expected) =>
        Assert.Equal(expected, await Outcome((HttpStatusCode)status, body));

    [Fact]
    public async Task Se_so_a_leitura_das_duracoes_falha_a_busca_nao_se_repete()
    {
        var handler = new Handler((HttpStatusCode.OK, Found), (HttpStatusCode.InternalServerError, ""), (HttpStatusCode.OK, $$"""{"items":[{{Video("a", "PT1H")}}]}"""));
        using var client = new YouTubeClient(handler);
        Assert.Equal(SearchOutcome.Unavailable, (await client.SearchAsync(Key, "Título", default)).Outcome);
        Assert.Equal("a", Assert.Single((await client.SearchAsync(Key, "Título", default)).Videos).Id);
        Assert.Equal(["search", "videos", "videos"], handler.Seen.Select(r => r.RequestUri!.Segments[^1]));
    }

    [Fact]
    public async Task Resposta_enorme_e_indisponivel() =>
        Assert.Equal(SearchOutcome.Unavailable, await Outcome(HttpStatusCode.OK, "{}" + new string(' ', YouTubeClient.MaxBytes)));
}
