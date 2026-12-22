namespace TelaDois.Core.Media;

/// <summary>A conta do pulo de 15 s: parte da posição de agora e fica dentro da faixa.</summary>
public static class MediaSeek
{
    public static readonly TimeSpan Step = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan EndMargin = TimeSpan.FromSeconds(1);

    public static TimeSpan Target(MediaState state, TimeSpan delta, DateTimeOffset now)
    {
        var position = state.Position;
        if (state.Playback == MediaPlayback.Playing && state.PositionAt != DateTimeOffset.MinValue)
        {
            position += now - state.PositionAt;
        }
        var target = position + delta;
        var last = state.Duration - EndMargin;
        if (delta > TimeSpan.Zero && target > last)
        {
            // Chegar ao fim trocaria de faixa; quem já está no último segundo fica onde está.
            target = position > last ? position : last;
        }
        return target < TimeSpan.Zero ? TimeSpan.Zero : target;
    }
}
