using TelaDois.Core.Media;
using TelaDois.Core.Video.Podcast;

namespace TelaDois.Core.Tests.Podcast;

public sealed class VideoMemoryTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "teladois-video-" + Guid.NewGuid().ToString("N"));
    private string File1 => Path.Combine(_dir, "videos.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Guarda_o_episodio_e_o_ajuste_sem_mostrar_o_titulo()
    {
        var media = MediaState.None with { Title = "Episódio secreto", Artist = "Programa", Duration = TimeSpan.FromHours(1) };
        var key = VideoMemory.KeyFor(media);
        var memory = new VideoMemory(File1, _ => { });
        Assert.Null(memory.Find(key));
        memory.Remember(key, new VideoCandidate("aaaaaaaaaaa", "canal", "Episódio secreto", TimeSpan.FromHours(1)), Now);
        memory.SetOffset("aaaaaaaaaaa", "canal", 1500);

        var again = new VideoMemory(File1, _ => { });
        Assert.Equal(("aaaaaaaaaaa", "canal"), (again.Find(key)!.VideoId, again.Find(key)!.ChannelId));
        Assert.Equal((1500, 1500, 0), (again.OffsetFor("aaaaaaaaaaa", "canal"), again.OffsetFor("novo", "canal"), again.OffsetFor("novo", "outro")));
        Assert.DoesNotContain("secreto", File.ReadAllText(File1));
        Assert.NotEqual(key, VideoMemory.KeyFor(media with { Duration = TimeSpan.FromHours(2) }));
    }

    [Theory]
    [InlineData("{quebrado")]
    [InlineData("null")]
    [InlineData("""{"Episodes":null}""")]
    [InlineData("""{"Episodes":{"a":null}}""")]
    public void Arquivo_estragado_vira_memoria_vazia(string content)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File1, content);
        var memory = new VideoMemory(File1, _ => { });
        Assert.Null(memory.Find("a"));
        memory.Remember("b", null, Now);
        Assert.NotNull(new VideoMemory(File1, _ => { }).Find("b"));
    }

    [Fact]
    public void Nao_achado_pela_regra_velha_e_esquecido()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File1, """{"Episodes":{"a":{"VideoId":null,"ChannelId":null,"At":"2026-12-22T12:00:00+00:00"},"b":{"VideoId":"aaaaaaaaaaa","ChannelId":"c","At":"2026-12-22T12:00:00+00:00"},"d":{"VideoId":"bbbbbbbbbbb","ChannelId":"c","At":"2026-12-22T12:00:00+00:00","OpeningMs":400000}},"VideoOffsets":{"bbbbbbbbbbb":380000},"ChannelOffsets":{}}""");
        var memory = new VideoMemory(File1, _ => { });
        Assert.Null(memory.Find("a"));
        Assert.Equal(0, memory.Find("b")!.OpeningMs);
        Assert.Null(memory.Find("d"));
        Assert.Equal(380_000, memory.OwnOffset("bbbbbbbbbbb"));
        memory.Remember("c", null, Now);
        Assert.NotNull(new VideoMemory(File1, _ => { }).Find("c"));
    }

    [Fact]
    public void Apaga_os_mais_antigos()
    {
        var memory = new VideoMemory(null, _ => { });
        for (var i = 0; i <= VideoMemory.MaxEpisodes; i++)
        {
            memory.Remember($"e{i}", null, Now.AddMinutes(i));
        }
        Assert.Null(memory.Find("e0"));
        Assert.NotNull(memory.Find("e1"));
    }
}
