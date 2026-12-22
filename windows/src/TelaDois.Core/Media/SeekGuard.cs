namespace TelaDois.Core.Media;

/// <summary>
/// O Windows publica a posição nova e a troca de faixa com atraso. Isto segura a posição prevista de um pulo até a
/// leitura nova chegar e impede que o pulo caia na faixa errada. Quem usa garante uma chamada por vez.
/// </summary>
public sealed class SeekGuard
{
    private static readonly TimeSpan SeekWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SkipWait = TimeSpan.FromSeconds(2);

    private (MediaState Track, TimeSpan Target, DateTimeOffset At)? _seek;
    private (MediaState Track, DateTimeOffset At)? _skip;

    public void RecordSeek(MediaState track, TimeSpan target, DateTimeOffset now) => _seek = (track, target, now);

    public void RecordSkip(MediaState track, DateTimeOffset now)
    {
        _skip = (track, now);
        _seek = null;
    }

    /// <summary>Só pula na faixa que o celular mostra, e não logo depois de pedir a troca dela.</summary>
    public bool Allows(MediaState read, MediaState shown, DateTimeOffset now) =>
        read.CanSeek && read.SameTrack(shown)
        && !(_skip is { } skip && now - skip.At < SkipWait && read.SameTrack(skip.Track));

    public MediaState Apply(MediaState read, DateTimeOffset now)
    {
        if (_seek is not { } seek)
        {
            return read;
        }
        if (!read.SameTrack(seek.Track) || read.PositionAt > seek.At || now - seek.At > SeekWait)
        {
            _seek = null;
            return read;
        }
        return read with { Position = seek.Target, PositionAt = seek.At };
    }
}
