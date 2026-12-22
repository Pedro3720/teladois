using TelaDois.Core.Media;

namespace TelaDois.Core.Tests.Media;

public class SeekGuardTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private static MediaState At(int seconds, DateTimeOffset at, string title = "Episódio", MediaPlayback playback = MediaPlayback.Playing) =>
        new(playback, title, "", "Spotify", TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(600), at, null, CanSeek: true);

    [Fact]
    public void Leitura_velha_depois_do_pulo_mantem_a_posicao_prevista_e_dois_toques_somam()
    {
        var guard = new SeekGuard();
        var read = At(100, T0);
        var first = MediaSeek.Target(read, MediaSeek.Step, T0);
        guard.RecordSeek(read, first, T0);
        var stale = guard.Apply(read, T0.AddSeconds(1));
        Assert.Equal(TimeSpan.FromSeconds(115), stale.Position);
        Assert.Equal(TimeSpan.FromSeconds(131), MediaSeek.Target(stale, MediaSeek.Step, T0.AddSeconds(1)));
    }

    [Fact]
    public void Pausa_durante_o_pulo_aparece_com_a_posicao_prevista()
    {
        var guard = new SeekGuard();
        guard.RecordSeek(At(100, T0), TimeSpan.FromSeconds(115), T0);
        var paused = guard.Apply(At(100, T0, playback: MediaPlayback.Paused), T0.AddSeconds(1));
        Assert.Equal(MediaPlayback.Paused, paused.Playback);
        Assert.Equal(TimeSpan.FromSeconds(115), paused.Position);
    }

    [Fact]
    public void Leitura_nova_vale_e_encerra_a_espera()
    {
        var guard = new SeekGuard();
        guard.RecordSeek(At(100, T0), TimeSpan.FromSeconds(115), T0);
        Assert.Equal(TimeSpan.FromSeconds(116), guard.Apply(At(116, T0.AddSeconds(1)), T0.AddSeconds(1)).Position);
        Assert.Equal(TimeSpan.FromSeconds(100), guard.Apply(At(100, T0), T0.AddSeconds(2)).Position);
    }

    [Fact]
    public void Outra_faixa_ou_espera_vencida_usam_a_leitura()
    {
        var guard = new SeekGuard();
        guard.RecordSeek(At(100, T0), TimeSpan.FromSeconds(115), T0);
        Assert.Equal(TimeSpan.FromSeconds(3), guard.Apply(At(3, T0, "Outro"), T0.AddSeconds(1)).Position);
        guard.RecordSeek(At(100, T0), TimeSpan.FromSeconds(115), T0);
        Assert.Equal(TimeSpan.FromSeconds(100), guard.Apply(At(100, T0), T0.AddSeconds(6)).Position);
    }

    [Fact]
    public void Nao_pula_se_a_faixa_mudou_ou_se_acabou_de_trocar()
    {
        var guard = new SeekGuard();
        var shown = At(100, T0);
        Assert.True(guard.Allows(shown, shown, T0));
        Assert.False(guard.Allows(At(0, T0, "Outro"), shown, T0));
        Assert.False(guard.Allows(shown with { CanSeek = false }, shown, T0));
        guard.RecordSkip(shown, T0);
        Assert.False(guard.Allows(shown, shown, T0.AddSeconds(1)));
        var next = At(0, T0, "Outro");
        Assert.True(guard.Allows(next, next, T0.AddSeconds(1)));
        Assert.True(guard.Allows(shown, shown, T0.AddSeconds(3)));
    }
}
