using TelaDois.Core.Media;

namespace TelaDois.Core.Tests.Media;

public class MediaSeekTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(15);

    private static MediaState At(int seconds, MediaPlayback playback = MediaPlayback.Playing) =>
        new(playback, "Episódio", "", "Spotify", TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(600), T0, null, CanSeek: true);

    [Fact]
    public void Tocando_conta_o_tempo_que_passou_desde_a_leitura() =>
        Assert.Equal(TimeSpan.FromSeconds(119), MediaSeek.Target(At(100), Step, T0.AddSeconds(4)));

    [Fact]
    public void Pausado_parte_da_posicao_parada() =>
        Assert.Equal(TimeSpan.FromSeconds(85), MediaSeek.Target(At(100, MediaPlayback.Paused), -Step, T0.AddMinutes(5)));

    [Fact]
    public void Nao_passa_do_comeco() => Assert.Equal(TimeSpan.Zero, MediaSeek.Target(At(6), -Step, T0));

    [Fact]
    public void Para_um_segundo_antes_do_fim_para_nao_trocar_de_faixa() =>
        Assert.Equal(TimeSpan.FromSeconds(599), MediaSeek.Target(At(590), Step, T0));

    [Theory]
    [InlineData(15, 205)]
    [InlineData(-15, 175)]
    public void Em_velocidade_maior_conta_o_que_o_audio_andou(int delta, int expected) =>
        Assert.Equal(TimeSpan.FromSeconds(expected), MediaSeek.Target(At(100) with { Rate = 1.5 }, TimeSpan.FromSeconds(delta), T0.AddSeconds(60)));

    [Theory]
    [InlineData(15, 600)]
    [InlineData(-15, 585)]
    public void Leitura_velha_nao_leva_para_fora_da_faixa(int delta, int expected) =>
        Assert.Equal(TimeSpan.FromSeconds(expected), MediaSeek.Target(At(590), TimeSpan.FromSeconds(delta), T0.AddSeconds(60)));

    [Fact]
    public void No_ultimo_segundo_avancar_nao_volta() =>
        Assert.Equal(TimeSpan.FromSeconds(599.5), MediaSeek.Target(At(599), Step, T0.AddSeconds(0.5)));
}
