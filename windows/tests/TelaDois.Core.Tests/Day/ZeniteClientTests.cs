using System.Net;
using System.Text;
using TelaDois.Core.Day;

namespace TelaDois.Core.Tests.Day;

public class ZeniteClientTests
{
    private const string Key = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    private const string Body = """{"date":"2026-12-22","events":[{"title":"Dentista","start":"2026-12-22T18:00:00-03:00","end":null,"allDay":false}],"tasks":[{"title":"Tarefa","priority":"high","dueOn":null}],"taskCount":5}""";
    private static readonly ZeniteLink Link = ZeniteLink.Parse("https://exemplo.test/api/painel#" + Key)!;

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        public HttpRequestMessage? Seen { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen = request;
            return reply(request, ct);
        }
    }

    private static Handler Replying(HttpStatusCode status, string body) => new((_, _) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") }));

    [Fact]
    public async Task Le_o_dia_e_manda_a_chave_so_no_cabecalho()
    {
        var handler = Replying(HttpStatusCode.OK, Body);
        using var client = new ZeniteClient(handler);
        var reply = await client.GetAsync(Link, default);
        Assert.Equal(ZeniteOutcome.Ok, reply.Outcome);
        var only = Assert.Single(reply.Day!.Events);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 21, 0, 0, TimeSpan.Zero), only.Start);
        Assert.Equal(("Tarefa", 5), (Assert.Single(reply.Day.Tasks).Title, reply.Day.TaskCount));
        Assert.Equal("Bearer " + Key, handler.Seen!.Headers.Authorization!.ToString());
        Assert.Equal("https://exemplo.test/api/painel", handler.Seen.RequestUri!.AbsoluteUri);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{}", ZeniteOutcome.Revoked)]
    [InlineData(HttpStatusCode.Found, "", ZeniteOutcome.Unavailable)]
    [InlineData(HttpStatusCode.TooManyRequests, "{}", ZeniteOutcome.Unavailable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}", ZeniteOutcome.Unavailable)]
    [InlineData(HttpStatusCode.OK, "<html>", ZeniteOutcome.Unavailable)]
    [InlineData(HttpStatusCode.OK, "null", ZeniteOutcome.Unavailable)]
    [InlineData(HttpStatusCode.OK, """{"date":"2026-12-22","tasks":[],"taskCount":0}""", ZeniteOutcome.Unavailable)]
    public async Task So_o_401_cancela(HttpStatusCode status, string body, ZeniteOutcome expected)
    {
        using var client = new ZeniteClient(Replying(status, body));
        Assert.Equal(expected, (await client.GetAsync(Link, default)).Outcome);
    }

    [Fact]
    public async Task Resposta_grande_demais_ou_sem_internet_e_indisponivel()
    {
        using var big = new ZeniteClient(Replying(HttpStatusCode.OK, Body + new string(' ', ZeniteClient.MaxBytes)));
        Assert.Equal(ZeniteOutcome.Unavailable, (await big.GetAsync(Link, default)).Outcome);
        using var offline = new ZeniteClient(new Handler((_, _) => throw new HttpRequestException("sem rede")));
        Assert.Equal(ZeniteOutcome.Unavailable, (await offline.GetAsync(Link, default)).Outcome);
    }

    [Fact]
    public async Task Cancelar_quem_chama_lanca()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        using var client = new ZeniteClient(new Handler(async (_, ct) => { await Task.Delay(-1, ct); return new HttpResponseMessage(); }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync(Link, cts.Token));
    }
}
