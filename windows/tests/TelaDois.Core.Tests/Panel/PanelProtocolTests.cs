using System.Text.Json;
using TelaDois.Core.Day;
using TelaDois.Core.Media;
using TelaDois.Core.Panel;

namespace TelaDois.Core.Tests.Panel;

public class PanelProtocolTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static MediaState Playing(TimeSpan position, TimeSpan duration) =>
        new(MediaPlayback.Playing, "Maré Alta", "Trio Litoral", "Spotify", position, duration, T0, null);

    [Fact]
    public void Hello_tem_tipo_e_versao()
    {
        using var doc = JsonDocument.Parse(PanelProtocol.Hello());
        Assert.Equal("hello", doc.RootElement.GetProperty("type").GetString());
        Assert.Equal(1, doc.RootElement.GetProperty("version").GetInt32());
    }

    [Fact]
    public void Media_sem_nada_tocando_so_tem_estado()
    {
        using var doc = JsonDocument.Parse(PanelProtocol.Media(MediaState.None, "", T0));
        Assert.Equal("media", doc.RootElement.GetProperty("type").GetString());
        Assert.Equal("none", doc.RootElement.GetProperty("state").GetString());
        Assert.False(doc.RootElement.TryGetProperty("title", out _));
    }

    [Fact]
    public void Media_tocando_avanca_a_posicao_ate_agora()
    {
        var json = PanelProtocol.Media(Playing(TimeSpan.FromSeconds(97), TimeSpan.FromSeconds(214)), "abc123", T0.AddSeconds(5));
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("playing", root.GetProperty("state").GetString());
        Assert.Equal("Maré Alta", root.GetProperty("title").GetString());
        Assert.Equal("Trio Litoral", root.GetProperty("artist").GetString());
        Assert.Equal("Spotify", root.GetProperty("app").GetString());
        Assert.Equal(102_000, root.GetProperty("positionMs").GetInt64());
        Assert.Equal(214_000, root.GetProperty("durationMs").GetInt64());
        Assert.Equal("abc123", root.GetProperty("coverId").GetString());
        Assert.Equal(T0.AddSeconds(5).ToUnixTimeMilliseconds(), root.GetProperty("sentAt").GetInt64());
    }

    [Fact]
    public void Media_posicao_nao_passa_da_duracao()
    {
        var json = PanelProtocol.Media(Playing(TimeSpan.FromSeconds(210), TimeSpan.FromSeconds(214)), "", T0.AddMinutes(1));
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(214_000, doc.RootElement.GetProperty("positionMs").GetInt64());
    }

    [Fact]
    public void Media_em_velocidade_maior_avanca_mais_e_informa_a_velocidade()
    {
        var fast = Playing(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(214)) with { Rate = 1.5 };
        using var doc = JsonDocument.Parse(PanelProtocol.Media(fast, "", T0.AddSeconds(10)));
        Assert.Equal(25_000, doc.RootElement.GetProperty("positionMs").GetInt64());
        Assert.Equal(1.5, doc.RootElement.GetProperty("rate").GetDouble());
    }

    [Fact]
    public void Media_pausado_nao_avanca()
    {
        var paused = Playing(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(214)) with { Playback = MediaPlayback.Paused };
        using var doc = JsonDocument.Parse(PanelProtocol.Media(paused, "", T0.AddMinutes(1)));
        Assert.Equal("paused", doc.RootElement.GetProperty("state").GetString());
        Assert.Equal(30_000, doc.RootElement.GetProperty("positionMs").GetInt64());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Media_diz_se_o_tocador_aceita_mudar_a_posicao(bool canSeek)
    {
        var state = Playing(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(214)) with { CanSeek = canSeek };
        using var doc = JsonDocument.Parse(PanelProtocol.Media(state, "", T0));
        Assert.Equal(canSeek, doc.RootElement.GetProperty("canSeek").GetBoolean());
    }

    [Theory]
    [InlineData("""{"type":"cmd","action":"toggle"}""", MediaCommand.Toggle)]
    [InlineData("""{"type":"cmd","action":"next"}""", MediaCommand.Next)]
    [InlineData("""{"type":"cmd","action":"prev"}""", MediaCommand.Previous)]
    [InlineData("""{"type":"cmd","action":"back15"}""", MediaCommand.Back15)]
    [InlineData("""{"type":"cmd","action":"forward15"}""", MediaCommand.Forward15)]
    public void ParseCommand_aceita_as_acoes_conhecidas(string json, MediaCommand expected) =>
        Assert.Equal(expected, PanelProtocol.ParseCommand(json));

    [Theory]
    [InlineData("")]
    [InlineData("não é json")]
    [InlineData("[]")]
    [InlineData("""{"type":"cmd"}""")]
    [InlineData("""{"type":"cmd","action":"shutdown"}""")]
    [InlineData("""{"type":"cmd","action":1}""")]
    [InlineData("""{"type":1,"action":"next"}""")]
    [InlineData("""{"type":"media","action":"next"}""")]
    public void ParseCommand_recusa_o_resto(string json) => Assert.Null(PanelProtocol.ParseCommand(json));

    [Theory]
    [InlineData(DayKind.NotConnected, "none")]
    [InlineData(DayKind.Loading, "loading")]
    [InlineData(DayKind.Stale, "stale")]
    public void Day_sem_dados_so_leva_a_situacao(DayKind kind, string state) =>
        Assert.Equal($$"""{"type":"day","state":"{{state}}"}""", PanelProtocol.Day(new DaySnapshot(kind, null, null)));

    [Fact]
    public void Day_leva_horas_em_milissegundos_e_so_o_titulo_das_tarefas()
    {
        var data = new DayData("2026-12-22", [new DayEvent("Dentista", T0, T0.AddHours(1), false), new DayEvent("Feriado", T0, null, true)],
            [new DayTask("Tarefa", "high", "2026-12-20")], 5);
        using var doc = JsonDocument.Parse(PanelProtocol.Day(new DaySnapshot(DayKind.Ready, data, T0)));
        var root = doc.RootElement;
        Assert.Equal("ok", root.GetProperty("state").GetString());
        Assert.Equal(T0.ToUnixTimeMilliseconds(), root.GetProperty("fetchedAt").GetInt64());
        var events = root.GetProperty("events");
        Assert.Equal(3_600_000, events[0].GetProperty("end").GetInt64() - events[0].GetProperty("start").GetInt64());
        Assert.Equal(JsonValueKind.Null, events[1].GetProperty("end").ValueKind);
        Assert.Equal("""{"title":"Tarefa"}""", root.GetProperty("tasks")[0].GetRawText());
        Assert.Equal(5, root.GetProperty("taskCount").GetInt32());
    }
}
