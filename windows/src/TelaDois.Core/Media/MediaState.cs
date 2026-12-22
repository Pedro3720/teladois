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
/// <see cref="CanSeek"/> diz se o tocador aceita mudar a posição.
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
    bool CanSeek = false)
{
    public static readonly MediaState None = new(MediaPlayback.None, "", "", "", TimeSpan.Zero, TimeSpan.Zero, DateTimeOffset.MinValue, null);
}

/// <summary>Fonte da mídia do PC (no Windows, o controle de mídia do sistema).</summary>
public interface IMediaSource
{
    MediaState Current { get; }

    /// <summary>Pode chegar em qualquer thread.</summary>
    event Action<MediaState>? Changed;

    Task SendAsync(MediaCommand command, CancellationToken ct);
}
