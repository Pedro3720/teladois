namespace TelaDois.Core.Panel;

/// <summary>Registra a distância entre o vídeo do celular e o som só quando ela muda ou a cada 5 min, para não encher o arquivo.</summary>
internal sealed class VideoDiffLog(Action<string> log, TimeProvider time)
{
    private static readonly TimeSpan MinGap = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(5);
    private DateTimeOffset _at = DateTimeOffset.MinValue;
    private int _last;

    public void Add(int ms)
    {
        var gap = time.GetUtcNow() - _at;
        if (gap < MinGap || (gap < MaxGap && Math.Abs(ms - _last) < 100))
        {
            return;
        }
        (_at, _last) = (time.GetUtcNow(), ms);
        log($"painel: vídeo a {ms} ms do som");
    }
}
