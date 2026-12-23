using TelaDois.Core.Media;

namespace TelaDois.Core.Video.Podcast;

public interface IVideoSettings
{
    bool Enabled { get; }
    string? Key { get; }
}

/// <summary>O vídeo do episódio que está tocando; <see cref="Title"/> é o título no PC, para o celular conferir.
/// <paramref name="Rough"/>: o ajuste é só um palpite pela duração, e a pessoa ainda não acertou.</summary>
public sealed record PodcastVideo(string Title, string VideoId, int OffsetMs, bool Rough = false)
{
    public const int MaxOffsetMs = 1_800_000;

    public static bool IsId(string? id) => id is { Length: 11 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
}

/// <summary>Acha o vídeo do podcast que o PC está tocando. Cada episódio é procurado uma vez e guardado.</summary>
public sealed class VideoHub
{
    /// <summary>Ao trocar de faixa, o Windows pode mandar o título novo ainda com a duração velha.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan NotFoundFor = TimeSpan.FromHours(24);

    /// <summary>O mesmo título com outra duração (transmissão ao vivo) reaproveita a busca por este tempo.</summary>
    public static readonly TimeSpan ReuseFor = TimeSpan.FromHours(6);

    /// <summary>O YouTube dá 100 por dia; o resto fica para conferir a chave.</summary>
    public const int MaxSearchesPerDay = 80;

    private readonly MediaHub _media;
    private readonly IVideoSearch _search;
    private readonly IVideoSettings _settings;
    private readonly VideoMemory _memory;
    private readonly Action<string> _log;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private TaskCompletionSource _wake = NewWake();
    private string? _episodeKey;
    private string _title = "";
    private TimeSpan _duration;
    private PodcastVideo? _current;
    private string? _channel;
    private DateTimeOffset _blockedUntil = DateTimeOffset.MinValue;
    private SearchOutcome? _problem;
    private int _viewers;

    // Só no laço de RunAsync.
    private readonly Dictionary<string, (IReadOnlyList<VideoCandidate> Videos, DateTimeOffset At)> _recent = [];
    private DateTimeOffset _dayEnds = DateTimeOffset.MinValue;
    private int _searchesToday;

    public VideoHub(MediaHub media, IVideoSearch search, IVideoSettings settings, VideoMemory memory, Action<string> log, TimeProvider? time = null) =>
        (_media, _search, _settings, _memory, _log, _time) = (media, search, settings, memory, log, time ?? TimeProvider.System);

    /// <summary>Mudou o vídeo, o ajuste ou a situação. Chega fora da trava, em qualquer thread.</summary>
    public event Action? Changed;

    private static TaskCompletionSource NewWake() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public PodcastVideo? Snapshot()
    {
        lock (_gate)
        {
            return _current;
        }
    }

    /// <summary>O último problema com o YouTube; <c>null</c> quando a última busca deu certo.</summary>
    public SearchOutcome? Problem
    {
        get
        {
            lock (_gate)
            {
                return _problem;
            }
        }
    }

    /// <summary>Um celular chegou. Sem nenhum, nada é procurado nem enviado ao Google.</summary>
    public void Attach()
    {
        Interlocked.Increment(ref _viewers);
        OnMedia();
    }

    public void Detach()
    {
        Interlocked.Decrement(ref _viewers);
        OnMedia();
    }

    /// <summary>A chave ou a opção mudou: esquece os bloqueios e recomeça.</summary>
    public void Restart()
    {
        lock (_gate)
        {
            (_blockedUntil, _problem, _episodeKey) = (DateTimeOffset.MinValue, null, "");
        }
        OnMedia();
    }

    /// <summary>Só vale para o vídeo atual.</summary>
    public void SetOffset(string videoId, int ms)
    {
        lock (_gate)
        {
            if (_current is null || _current.VideoId != videoId || (_current.OffsetMs == ms && !_current.Rough))
            {
                return;
            }
            _current = _current with { OffsetMs = ms, Rough = false };
            _memory.SetOffset(videoId, _channel, ms);
        }
        Changed?.Invoke();
    }

    /// <summary>Um laço só: procura no máximo um episódio por vez.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        _media.Changed += OnMedia;
        try
        {
            OnMedia();
            while (true)
            {
                TaskCompletionSource wake;
                lock (_gate)
                {
                    wake = _wake = NewWake();
                }
                TimeSpan? wait;
                try
                {
                    wait = await LookUpAsync(wake.Task, ct);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    _log($"vídeo: a busca falhou ({e.GetType().Name})");
                    wait = RetryAfter;
                }
                await WaitAsync(wake.Task, wait, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        finally
        {
            _media.Changed -= OnMedia;
        }
    }

    private async Task WaitAsync(Task wake, TimeSpan? wait, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await Task.WhenAny(wake, Task.Delay(wait ?? Timeout.InfiniteTimeSpan, _time, limit.Token));
        await limit.CancelAsync();
        ct.ThrowIfCancellationRequested();
    }

    private void OnMedia()
    {
        var state = _media.Snapshot().State;
        var key = Volatile.Read(ref _viewers) > 0 && _settings.Enabled && !string.IsNullOrEmpty(_settings.Key) && state.Duration >= VideoMatcher.MinDuration
            ? VideoMemory.KeyFor(state) : null;
        bool cleared;
        lock (_gate)
        {
            if (key == _episodeKey)
            {
                return;
            }
            (_episodeKey, _title, _duration) = (key, state.Title, state.Duration);
            cleared = _current is not null;
            (_current, _channel) = (null, null);
            _wake.TrySetResult();
        }
        if (cleared)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Devolve quanto esperar antes de tentar de novo; <c>null</c> = só quando algo mudar.</summary>
    private async Task<TimeSpan?> LookUpAsync(Task wake, CancellationToken ct)
    {
        var (key, title, duration, blockedUntil) = Episode();
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }
        var now = _time.GetUtcNow();
        if (_memory.Find(key) is { } known && (known.VideoId is not null || now - known.At < NotFoundFor))
        {
            Publish(key, title, known.VideoId, known.ChannelId, known.OpeningMs);
            return known.VideoId is null ? NotFoundFor - (now - known.At) : null;
        }
        if (now < blockedUntil)
        {
            return blockedUntil == DateTimeOffset.MaxValue ? null : blockedUntil - now;
        }
        await WaitAsync(wake, Settle, ct);
        if (wake.IsCompleted || _settings.Key is not { Length: > 0 } apiKey)
        {
            return null;
        }
        now = _time.GetUtcNow();
        foreach (var old in _recent.Where(r => now - r.Value.At >= ReuseFor).Select(r => r.Key).ToList())
        {
            _recent.Remove(old);
        }
        if (_recent.TryGetValue(title, out var recent))
        {
            if (VideoMatcher.Pick(title, duration, recent.Videos) is not { } again)
            {
                return ReuseFor - (now - recent.At);
            }
            var ahead = VideoMatcher.OpeningMs(duration, again);
            _memory.Remember(key, again, now, ahead);
            Publish(key, title, again.Id, again.ChannelId, ahead);
            return null;
        }
        if (now >= _dayEnds)
        {
            (_dayEnds, _searchesToday) = (NextQuotaReset(now), 0);
        }
        if (_searchesToday >= MaxSearchesPerDay)
        {
            Report(SearchOutcome.Quota, now, apiKey);
            return _dayEnds - now;
        }
        _searchesToday++;
        var reply = await _search.SearchAsync(apiKey, title, ct);
        now = _time.GetUtcNow();
        Report(reply.Outcome, now, apiKey);
        switch (reply.Outcome)
        {
            case SearchOutcome.Ok:
                _recent[title] = (reply.Videos, now);
                var video = VideoMatcher.Pick(title, duration, reply.Videos);
                var opening = video is null ? 0 : VideoMatcher.OpeningMs(duration, video);
                _memory.Remember(key, video, now, opening);
                _log(video is null ? "vídeo: episódio não achado no YouTube" : opening == 0 ? "vídeo: episódio achado no YouTube" : "vídeo: episódio achado no YouTube, com duração diferente");
                Publish(key, title, video?.Id, video?.ChannelId, opening);
                return video is null ? NotFoundFor : null;
            case SearchOutcome.Quota:
                return NextQuotaReset(now) - now;
            case SearchOutcome.BadKey:
                return null;
            default:
                return RetryAfter;
        }
    }

    private (string? Key, string Title, TimeSpan Duration, DateTimeOffset BlockedUntil) Episode()
    {
        lock (_gate)
        {
            return (_episodeKey, _title, _duration, _blockedUntil);
        }
    }

    private void Report(SearchOutcome outcome, DateTimeOffset now, string apiKey)
    {
        SearchOutcome? problem = outcome == SearchOutcome.Ok ? null : outcome;
        lock (_gate)
        {
            if (apiKey != _settings.Key)
            {
                return; // a chave mudou no meio: a resposta não diz nada sobre a nova
            }
            _blockedUntil = outcome switch
            {
                SearchOutcome.Quota => NextQuotaReset(now),
                SearchOutcome.BadKey => DateTimeOffset.MaxValue,
                _ => DateTimeOffset.MinValue,
            };
            if (_problem == problem)
            {
                return;
            }
            _problem = problem;
        }
        _log(outcome switch
        {
            SearchOutcome.Ok => "vídeo: YouTube respondendo",
            SearchOutcome.Quota => "vídeo: as buscas de hoje acabaram",
            SearchOutcome.BadKey => "vídeo: o Google recusou a chave",
            _ => "vídeo: o YouTube não respondeu",
        });
        Changed?.Invoke();
    }

    private void Publish(string key, string title, string? videoId, string? channel, int openingMs)
    {
        lock (_gate)
        {
            if (key != _episodeKey || !PodcastVideo.IsId(videoId) || _current?.VideoId == videoId)
            {
                return; // trocou de episódio durante a busca, ou não há vídeo
            }
            // A abertura muda a cada episódio: o ajuste dela não serve de sugestão para o canal.
            _channel = openingMs == 0 ? channel : null;
            _current = openingMs != 0 && _memory.OwnOffset(videoId!) is null
                ? new PodcastVideo(title, videoId!, Math.Max(0, openingMs), Rough: true) // mais curto: negativo, ele nem apareceria no começo
                : new PodcastVideo(title, videoId!, _memory.OffsetFor(videoId!, _channel));
        }
        Changed?.Invoke();
    }

    /// <summary>A cota do YouTube volta à meia-noite do Pacífico.</summary>
    public static DateTimeOffset NextQuotaReset(DateTimeOffset now)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");
        var midnight = TimeZoneInfo.ConvertTime(now, zone).Date.AddDays(1);
        return new DateTimeOffset(midnight, zone.GetUtcOffset(midnight)).ToUniversalTime();
    }
}
