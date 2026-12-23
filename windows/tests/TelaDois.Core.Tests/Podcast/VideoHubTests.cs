using Microsoft.Extensions.Time.Testing;
using TelaDois.Core.Media;
using TelaDois.Core.Tests.Fakes;
using TelaDois.Core.Video.Podcast;

namespace TelaDois.Core.Tests.Podcast;

public sealed class VideoHubTests : IAsyncLifetime
{
    private const string A = "aaaaaaaaaaa";
    private const string B = "bbbbbbbbbbb";

    private sealed class Search : IVideoSearch
    {
        public List<string> Titles { get; } = [];
        public Func<string, Task<SearchReply>> Reply { get; set; } = title => Found(title);

        public static Task<SearchReply> Found(string title) => Task.FromResult(new SearchReply(SearchOutcome.Ok,
            [new VideoCandidate(title.Contains("Ana") ? A : B, "canal", title, TimeSpan.FromHours(1))]));

        public static Task<SearchReply> Fail(SearchOutcome outcome) => Task.FromResult(new SearchReply(outcome, []));

        public Task<SearchReply> SearchAsync(string key, string title, CancellationToken ct)
        {
            lock (Titles)
            {
                Titles.Add(title);
            }
            return Reply(title);
        }

        public int Count
        {
            get
            {
                lock (Titles)
                {
                    return Titles.Count;
                }
            }
        }
    }

    private sealed class Settings : IVideoSettings
    {
        public bool Enabled { get; set; } = true;
        public string? Key { get; set; } = "chave-inventada";
    }

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeMediaSource _source = new();
    private readonly Search _search = new();
    private readonly Settings _settings = new();
    private readonly VideoMemory _memory = new(null, _ => { });
    private readonly List<string> _log = [];
    private readonly CancellationTokenSource _cts = new();
    private VideoHub _hub = null!;
    private Task _running = null!;

    public Task InitializeAsync()
    {
        _hub = NewHub();
        _hub.Attach();
        _running = _hub.RunAsync(_cts.Token);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _cts.CancelAsync();
        await _running.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private VideoHub NewHub() => new(new MediaHub(_source, _ => { }), _search, _settings, _memory, line => { lock (_log) { _log.Add(line); } }, _time);

    private static MediaState Episode(string who, double minutes = 60) =>
        new(MediaPlayback.Playing, $"Ciência e Café: {who} Exemplo", "Programa", "Spotify", TimeSpan.Zero, TimeSpan.FromMinutes(minutes), DateTimeOffset.MinValue, null);

    /// <summary>Anda o relógio falso aos poucos até a condição valer, dando tempo real para o laço reagir.</summary>
    private async Task Until(Func<bool> condition, TimeSpan? step = null)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            _time.Advance(step ?? TimeSpan.FromMilliseconds(100));
            await Task.Delay(5);
        }
        Assert.True(condition());
    }

    private async Task Pass(TimeSpan total)
    {
        for (var i = 0; i < 20; i++)
        {
            _time.Advance(total / 20);
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Acha_uma_vez_e_pausar_nao_procura_de_novo()
    {
        var changes = 0;
        _hub.Changed += () => Interlocked.Increment(ref changes);
        _source.Raise(Episode("Ana"));
        await Until(() => _hub.Snapshot() is not null);
        Assert.Equal(new PodcastVideo("Ciência e Café: Ana Exemplo", A, 0), _hub.Snapshot());
        _source.Raise(Episode("Ana") with { Playback = MediaPlayback.Paused, Position = TimeSpan.FromMinutes(9), Cover = [1] });
        await Pass(TimeSpan.FromMinutes(10));
        Assert.Equal((1, 1), (_search.Count, changes));
        Assert.DoesNotContain(_log, l => l.Contains("Ana") || l.Contains(A) || l.Contains("chave-inventada"));
    }

    [Fact]
    public async Task Musica_opcao_desligada_ou_sem_chave_nao_procuram()
    {
        _source.Raise(Episode("Ana", 4));
        await Pass(TimeSpan.FromSeconds(10));
        _settings.Enabled = false;
        _source.Raise(Episode("Ana"));
        await Pass(TimeSpan.FromSeconds(10));
        (_settings.Enabled, _settings.Key) = (true, null);
        _source.Raise(Episode("Bia"));
        await Pass(TimeSpan.FromSeconds(10));
        Assert.Equal(0, _search.Count);

        _settings.Key = "chave-inventada";
        _hub.Restart();
        await Until(() => _hub.Snapshot()?.VideoId == B);
        _settings.Enabled = false;
        _hub.Restart();
        Assert.Null(_hub.Snapshot());
    }

    [Fact]
    public async Task Trocar_no_meio_da_busca_descarta_a_resposta_velha()
    {
        var slow = new TaskCompletionSource<SearchReply>();
        _search.Reply = title => title.Contains("Ana") ? slow.Task : Search.Found(title);
        _source.Raise(Episode("Ana"));
        await Until(() => _search.Count == 1);
        _source.Raise(Episode("Bia"));
        slow.SetResult(await Search.Found("Ciência e Café: Ana Exemplo"));
        await Until(() => _hub.Snapshot() is not null);
        Assert.Equal(B, _hub.Snapshot()!.VideoId);

        _source.Raise(Episode("Caio", 5));
        Assert.Null(_hub.Snapshot());
        _source.Raise(Episode("Ana"));
        await Until(() => _hub.Snapshot()?.VideoId == A);
        Assert.Equal(2, _search.Count);
    }

    [Fact]
    public async Task Duracao_velha_na_troca_de_faixa_nao_gasta_busca()
    {
        _source.Raise(Episode("Ana", 90));
        _source.Raise(Episode("Ana"));
        await Until(() => _hub.Snapshot() is not null);
        Assert.Equal(1, _search.Count);
    }

    [Fact]
    public async Task Sem_celular_nada_e_procurado()
    {
        _hub.Detach();
        _source.Raise(Episode("Ana"));
        await Pass(TimeSpan.FromSeconds(30));
        Assert.Equal(0, _search.Count);
        _hub.Attach();
        await Until(() => _hub.Snapshot()?.VideoId == A);
        _hub.Detach();
        Assert.Null(_hub.Snapshot());
    }

    [Fact]
    public async Task Duracao_que_cresce_gasta_uma_busca_so()
    {
        for (var i = 0; i < 6; i++)
        {
            _source.Raise(Episode("Ana", 30 + i));
            await Pass(TimeSpan.FromSeconds(4));
        }
        Assert.Equal(1, _search.Count);
        _source.Raise(Episode("Ana")); // a duração certa acha com a busca já feita
        await Until(() => _hub.Snapshot()?.VideoId == A);
        Assert.Equal(1, _search.Count);
    }

    [Fact]
    public async Task Teto_de_buscas_por_dia()
    {
        for (var i = 0; i < VideoHub.MaxSearchesPerDay + 2; i++)
        {
            _source.Raise(Episode($"Bia {i}"));
            var wanted = Math.Min(i + 1, VideoHub.MaxSearchesPerDay);
            await Until(() => _search.Count == wanted && (i < VideoHub.MaxSearchesPerDay || _hub.Problem == SearchOutcome.Quota), TimeSpan.FromSeconds(1));
        }
        await Pass(TimeSpan.FromMinutes(10));
        Assert.Equal(VideoHub.MaxSearchesPerDay, _search.Count);
        await Until(() => _search.Count > VideoHub.MaxSearchesPerDay, TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task Nao_achado_vale_24_horas()
    {
        _search.Reply = _ => Search.Fail(SearchOutcome.Ok);
        _source.Raise(Episode("Ana"));
        await Until(() => _search.Count == 1);
        await Pass(TimeSpan.FromHours(23));
        Assert.Equal(1, _search.Count);
        await Until(() => _search.Count == 2, TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task Sem_resposta_tenta_em_5_min_so_se_ainda_toca()
    {
        _search.Reply = _ => Search.Fail(SearchOutcome.Unavailable);
        _source.Raise(Episode("Ana"));
        await Until(() => _hub.Problem == SearchOutcome.Unavailable);
        await Pass(TimeSpan.FromMinutes(4));
        Assert.Equal(1, _search.Count);
        await Until(() => _search.Count == 2, TimeSpan.FromSeconds(10));
        _source.Raise(MediaState.None);
        await Pass(TimeSpan.FromMinutes(20));
        Assert.Equal(2, _search.Count);
    }

    [Fact]
    public async Task Cota_para_ate_a_meia_noite_do_Pacifico_e_chave_ruim_ate_recomecar()
    {
        Assert.Equal(new DateTimeOffset(2026, 12, 23, 8, 0, 0, TimeSpan.Zero), VideoHub.NextQuotaReset(_time.GetUtcNow()));
        Assert.Equal(new DateTimeOffset(2026, 7, 2, 7, 0, 0, TimeSpan.Zero), VideoHub.NextQuotaReset(new DateTimeOffset(2026, 7, 1, 12, 0, 0, TimeSpan.Zero)));

        _search.Reply = _ => Search.Fail(SearchOutcome.Quota);
        _source.Raise(Episode("Ana"));
        await Until(() => _hub.Problem == SearchOutcome.Quota);
        _source.Raise(Episode("Bia"));
        await Pass(TimeSpan.FromHours(19));
        Assert.Equal(1, _search.Count);
        _search.Reply = _ => Search.Fail(SearchOutcome.BadKey);
        await Until(() => _hub.Problem == SearchOutcome.BadKey, TimeSpan.FromMinutes(5));
        await Pass(TimeSpan.FromHours(50));
        Assert.Equal(2, _search.Count);

        _search.Reply = Search.Found;
        _hub.Restart();
        await Until(() => _hub.Snapshot()?.VideoId == B);
        Assert.Null(_hub.Problem);
    }

    [Fact]
    public async Task Erro_inesperado_nao_para_o_laco()
    {
        _search.Reply = _ => throw new InvalidOperationException("x");
        _source.Raise(Episode("Ana"));
        await Until(() => _search.Count == 1);
        _search.Reply = Search.Found;
        _source.Raise(Episode("Bia"));
        await Until(() => _hub.Snapshot()?.VideoId == B);
    }

    [Fact]
    public async Task Duracao_diferente_comeca_com_um_palpite_e_nao_ensina_o_canal()
    {
        _source.Raise(Episode("Ana Maria", 47));
        await Until(() => _hub.Snapshot() is not null);
        Assert.Equal((A, 780_000, true), (_hub.Snapshot()!.VideoId, _hub.Snapshot()!.OffsetMs, _hub.Snapshot()!.Rough));
        _hub.SetOffset(A, 780_000); // o palpite estava certo
        Assert.False(_hub.Snapshot()!.Rough);
        _hub.SetOffset(A, 761_000);
        _source.Raise(Episode("Bia"));
        await Until(() => _hub.Snapshot()?.VideoId == B);
        Assert.Equal(0, _hub.Snapshot()!.OffsetMs);
        _source.Raise(Episode("Ana Maria", 47));
        await Until(() => _hub.Snapshot()?.VideoId == A);
        Assert.Equal((761_000, false), (_hub.Snapshot()!.OffsetMs, _hub.Snapshot()!.Rough));
    }

    [Fact]
    public async Task Video_mais_curto_comeca_em_zero_para_aparecer_logo()
    {
        _source.Raise(Episode("Ana Maria", 70));
        await Until(() => _hub.Snapshot() is not null);
        Assert.Equal((0, true), (_hub.Snapshot()!.OffsetMs, _hub.Snapshot()!.Rough));
        _hub.SetOffset(A, 500);
        _source.Raise(Episode("Bia"));
        await Until(() => _hub.Snapshot()?.VideoId == B);
        Assert.Equal(0, _hub.Snapshot()!.OffsetMs);
    }

    [Fact]
    public async Task Ajuste_fica_no_video_e_vira_sugestao_para_o_canal()
    {
        _source.Raise(Episode("Ana"));
        await Until(() => _hub.Snapshot() is not null);
        _hub.SetOffset(B, 9000);
        Assert.Equal(0, _hub.Snapshot()!.OffsetMs);
        _hub.SetOffset(A, 1500);
        Assert.Equal(1500, _hub.Snapshot()!.OffsetMs);
        _source.Raise(Episode("Bia"));
        await Until(() => _hub.Snapshot()?.VideoId == B);
        Assert.Equal(1500, _hub.Snapshot()!.OffsetMs);
        _hub.SetOffset(B, -500);
        _source.Raise(Episode("Ana"));
        await Until(() => _hub.Snapshot()?.VideoId == A);
        Assert.Equal(1500, _hub.Snapshot()!.OffsetMs);
    }
}
