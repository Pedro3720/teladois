using TelaDois.Core.Media;

namespace TelaDois.Core.Tests.Media;

public class SpeedGuessTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private readonly SpeedGuess _guess = new();
    private double _at;
    private double _position = 100;
    private MediaPlayback _playback = MediaPlayback.Playing;
    private string _title = "Episódio";
    private double _minutes = 60;

    private double Read(double seconds = 0, double advance = 0)
    {
        _at += seconds;
        _position += advance;
        return _guess.Observe(new MediaState(_playback, _title, "", "Tocador", TimeSpan.FromSeconds(_position), TimeSpan.FromMinutes(_minutes), Start.AddSeconds(_at), null));
    }

    [Theory]
    [InlineData(6.756, 1.5)]
    [InlineData(5.411, 1.2)]
    [InlineData(3.602, 0.8)]
    [InlineData(5.63, 1.25)]
    [InlineData(4.504, 1)]
    public void Duas_medidas_iguais_dao_a_velocidade(double advance, double expected)
    {
        Read();
        Assert.Equal(1, Read(4.504, advance));
        Assert.Equal(expected, Read(4.504, advance));
        Assert.Equal(expected, Read()); // a mesma posição lida de novo
    }

    [Fact]
    public void Pulo_nao_vira_velocidade()
    {
        Read();
        Read(6, 21); // 15 s de pulo em 6 s parecem 3,5x
        Assert.Equal(1, Read(4.5, 4.5));
        Assert.Equal(1, Read(1, 16));
        Assert.Equal(1, Read(1, 16));
        Assert.Equal(1, Read(4.5, -10.5));
        Assert.Equal(1, Read(4.5, -10.5));
    }

    [Fact]
    public void Pausa_no_meio_nao_vira_velocidade_e_guarda_a_que_havia()
    {
        Read();
        Read(4, 6);
        Assert.Equal(1.5, Read(4, 6));
        _playback = MediaPlayback.Paused;
        Assert.Equal(1.5, Read(4, 2));
        _playback = MediaPlayback.Playing;
        Assert.Equal(1.5, Read(60, 0));
        Assert.Equal(1.5, Read(4, 4));
        Assert.Equal(1, Read(4, 4)); // voltou para 1x
    }

    [Fact]
    public void Outro_episodio_mantem_e_musica_volta_a_1x()
    {
        Read();
        Read(4, 6);
        Read(4, 6);
        _title = "Outro episódio";
        Assert.Equal(1.5, Read(1, 0));
        _title = "Música";
        Read(1, 0); // o título chega antes da duração
        _minutes = 3;
        Assert.Equal(1, Read(1, 0));
    }
}
