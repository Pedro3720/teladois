namespace TelaDois.Core.Media;

/// <summary>
/// A velocidade de quem não a informa: o Spotify toca em 1,5x e deixa o campo vazio, mas publica a posição certa a
/// cada 4,5 s. Só muda depois de duas medidas iguais seguidas, para um pulo não parecer velocidade.
/// Quem usa garante uma chamada por vez.
/// </summary>
public sealed class SpeedGuess
{
    private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongTrack = TimeSpan.FromMinutes(15);
    private const double Min = 0.5;
    private const double Max = 3.5;
    private const double Tolerance = 0.01;

    private MediaState _last = MediaState.None;
    private double _rate = 1;
    private double? _candidate;

    /// <param name="read">A leitura crua do Windows, antes de qualquer correção de posição.</param>
    public double Observe(MediaState read)
    {
        if (!read.SameTrack(_last))
        {
            // O tocador guarda a velocidade de um episódio para o outro; música volta a 1x.
            if (read.Duration < LongTrack || _last.Duration < LongTrack || read.App != _last.App)
            {
                _rate = 1;
            }
            _candidate = null;
        }
        else if (read.Duration < LongTrack && _last.Duration >= LongTrack)
        {
            // O Windows às vezes manda o título novo ainda com a duração velha.
            _rate = 1;
            _candidate = null;
        }
        else if (read.Playback != MediaPlayback.Playing || _last.Playback != MediaPlayback.Playing)
        {
            _candidate = null;
        }
        else if (read.PositionAt != _last.PositionAt)
        {
            Measure(read.PositionAt - _last.PositionAt, read.Position - _last.Position);
        }
        _last = read with { Cover = null };
        return _rate;
    }

    private void Measure(TimeSpan elapsed, TimeSpan advanced)
    {
        if (elapsed < MinInterval)
        {
            _candidate = null;
            return;
        }
        var measured = advanced / elapsed;
        var rounded = Math.Round(Math.Round(measured * 20) / 20, 2); // de 0,05 em 0,05
        if (rounded is < Min or > Max || Math.Abs(measured - rounded) > Tolerance)
        {
            _candidate = null;
            return;
        }
        if (_candidate == rounded)
        {
            _rate = rounded;
        }
        _candidate = rounded;
    }
}
