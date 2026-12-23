using TelaDois.Core.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace TelaDois.Tray;

/// <summary>Mídia do Windows (o mesmo controle de mídia da barra de volume): Spotify, navegador, players.</summary>
internal sealed class WindowsMediaSource : IMediaSource, IDisposable
{
    private readonly GlobalSystemMediaTransportControlsSessionManager _manager;
    private readonly Action<string> _log;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly SeekGuard _seekGuard = new(); // só dentro de _refreshGate
    private readonly SpeedGuess _speed = new(); // só dentro de _refreshGate
    private GlobalSystemMediaTransportControlsSession? _session;
    private volatile MediaState _current = MediaState.None;

    private WindowsMediaSource(GlobalSystemMediaTransportControlsSessionManager manager, Action<string> log)
    {
        _manager = manager;
        _log = log;
    }

    public MediaState Current => _current;
    public event Action<MediaState>? Changed;

    public static async Task<WindowsMediaSource> CreateAsync(Action<string> log)
    {
        var source = new WindowsMediaSource(await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), log);
        source._manager.CurrentSessionChanged += (_, _) => source.Attach();
        source.Attach();
        return source;
    }

    private void Attach()
    {
        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnSessionChanged;
            _session.PlaybackInfoChanged -= OnSessionChanged;
            _session.TimelinePropertiesChanged -= OnSessionChanged;
        }
        _session = _manager.GetCurrentSession();
        if (_session is not null)
        {
            _session.MediaPropertiesChanged += OnSessionChanged;
            _session.PlaybackInfoChanged += OnSessionChanged;
            _session.TimelinePropertiesChanged += OnSessionChanged;
        }
        _ = RefreshAsync();
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args) => _ = RefreshAsync();

    /// <summary>Nunca lança: uma sessão que some no meio da leitura só vira "nada tocando".</summary>
    private async Task RefreshAsync()
    {
        await _refreshGate.WaitAsync();
        try
        {
            var state = _session is { } session ? await ReadAsync(session) : MediaState.None;
            state = _seekGuard.Apply(state, DateTimeOffset.UtcNow);
            _current = state;
            Changed?.Invoke(state);
        }
        catch (Exception e)
        {
            _log($"mídia: não deu para ler a sessão: {e.Message}");
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private async Task<MediaState> ReadAsync(GlobalSystemMediaTransportControlsSession session)
    {
        var info = session.GetPlaybackInfo();
        var playback = info.PlaybackStatus switch
        {
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => MediaPlayback.Playing,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => MediaPlayback.Paused,
            _ => MediaPlayback.None,
        };
        if (playback == MediaPlayback.None)
        {
            return MediaState.None;
        }
        var props = await session.TryGetMediaPropertiesAsync();
        var timeline = session.GetTimelineProperties();
        var cover = props.Thumbnail is null ? null : await ReadCoverAsync(props.Thumbnail);
        var previous = _current;
        if (cover is null && previous.Title == props.Title && previous.Artist == props.Artist)
        {
            cover = previous.Cover;
        }
        var state = new MediaState(
            playback,
            props.Title ?? "",
            props.Artist ?? "",
            AppName(session.SourceAppUserModelId),
            timeline.Position - timeline.StartTime,
            timeline.EndTime - timeline.StartTime,
            timeline.LastUpdatedTime,
            cover,
            CanSeek: info.Controls.IsPlaybackPositionEnabled && timeline.EndTime > timeline.StartTime);
        var guess = _speed.Observe(state);
        return state with { Rate = info.PlaybackRate is > 0 and var rate ? rate : guess };
    }

    private static async Task<byte[]?> ReadCoverAsync(IRandomAccessStreamReference reference)
    {
        using var stream = await reference.OpenReadAsync();
        if (stream.Size == 0 || stream.Size > MediaHub.MaxCoverBytes)
        {
            return null;
        }
        using var reader = new DataReader(stream);
        await reader.LoadAsync((uint)stream.Size);
        var bytes = new byte[stream.Size];
        reader.ReadBytes(bytes);
        return bytes;
    }

    private static string AppName(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return "";
        }
        var name = id.Split('!')[0];
        name = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
        return name.Contains('_') ? name.Split('_')[0].Split('.').Last() : name;
    }

    public async Task SendAsync(MediaCommand command, CancellationToken ct)
    {
        var session = _session ?? throw new InvalidOperationException("nenhuma mídia aberta no PC");
        var ok = command switch
        {
            MediaCommand.Toggle => await session.TryTogglePlayPauseAsync(),
            MediaCommand.Next => await SkipAsync(session.TrySkipNextAsync),
            MediaCommand.Previous => await SkipAsync(session.TrySkipPreviousAsync),
            MediaCommand.Back15 => await SeekAsync(session, -MediaSeek.Step),
            MediaCommand.Forward15 => await SeekAsync(session, MediaSeek.Step),
            _ => false,
        };
        if (!ok)
        {
            _log($"mídia: o app recusou o comando {command}");
        }
    }

    private async Task<bool> SkipAsync(Func<Windows.Foundation.IAsyncOperation<bool>> skip)
    {
        await _refreshGate.WaitAsync();
        try
        {
            _seekGuard.RecordSkip(_current, DateTimeOffset.UtcNow);
        }
        finally
        {
            _refreshGate.Release();
        }
        return await skip();
    }

    private async Task<bool> SeekAsync(GlobalSystemMediaTransportControlsSession session, TimeSpan delta)
    {
        await _refreshGate.WaitAsync();
        try
        {
            var state = _seekGuard.Apply(await ReadAsync(session), DateTimeOffset.UtcNow);
            var now = DateTimeOffset.UtcNow;
            if (!ReferenceEquals(session, _session) || !_seekGuard.Allows(state, _current, now))
            {
                return false;
            }
            var target = MediaSeek.Target(state, delta, now);
            // Depois da leitura da capa, o código continua numa thread do Windows que não pode mandar comandos
            // (RPC_E_WRONG_THREAD): o pedido sai de uma thread comum.
            var accepted = await Task.Run(async () =>
                await session.TryChangePlaybackPositionAsync((session.GetTimelineProperties().StartTime + target).Ticks));
            if (!accepted)
            {
                return false;
            }
            _seekGuard.RecordSeek(state, target, now);
            // Lê de novo: a pessoa pode ter pausado enquanto o tocador atendia o pulo.
            _current = _seekGuard.Apply(await ReadAsync(session), DateTimeOffset.UtcNow);
            Changed?.Invoke(_current);
            return true;
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    public void Dispose()
    {
        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnSessionChanged;
            _session.PlaybackInfoChanged -= OnSessionChanged;
            _session.TimelinePropertiesChanged -= OnSessionChanged;
        }
        _refreshGate.Dispose();
    }
}
