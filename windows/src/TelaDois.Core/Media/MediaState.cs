namespace TelaDois.Core.Media;

public enum MediaPlayback
{
    None,
    Playing,
    Paused,
}

public enum MediaCommand
{
    Toggle,
    Next,
    Previous,
    Back15,
    Forward15,
}

/// <summary>
/// O que está tocando no PC. <see cref="Position"/> vale no instante <see cref="PositionAt"/>; tocando, a posição
/// atual é <c>Position + (agora - PositionAt)</c>. <see cref="Cover"/> são os bytes da imagem como vieram do Windows.
/// <see cref="CanSeek"/> diz se o tocador aceita mudar a posição e <see cref="Rate"/> é a velocidade (1,5 = uma vez e meia).
/// </summary>
public sealed record MediaState(
    MediaPlayback Playback,
    string Title,
    string Artist,
    string App,
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset PositionAt,
    byte[]? Cover,
    bool CanSeek = false,
    double Rate = 1)
{
    public static readonly MediaState None = new(MediaPlayback.None, "", "", "", TimeSpan.Zero, TimeSpan.Zero, DateTimeOffset.MinValue, null);

    /// <summary>A posição estimada em <paramref name="now"/>, sempre dentro da faixa.</summary>
    public TimeSpan PositionNow(DateTimeOffset now)
    {
        var position = Position;
        if (Playback == MediaPlayback.Playing && PositionAt != DateTimeOffset.MinValue)
        {
            position += (now - PositionAt) * Rate;
        }
        if (Duration > TimeSpan.Zero && position > Duration)
        {
            position = Duration;
        }
        return position < TimeSpan.Zero ? TimeSpan.Zero : position;
    }

    public bool SameTrack(MediaState other) => Title == other.Title && Artist == other.Artist && App == other.App;
}

/// <summary>Fonte da mídia do PC (no Windows, o controle de mídia do sistema).</summary>
public interface IMediaSource
{
    MediaState Current { get; }

    /// <summary>Pode chegar em qualquer thread.</summary>
    event Action<MediaState>? Changed;

    Task SendAsync(MediaCommand command, CancellationToken ct);
}
