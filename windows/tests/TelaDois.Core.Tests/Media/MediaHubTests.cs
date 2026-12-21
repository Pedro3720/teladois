using TelaDois.Core.Media;
using TelaDois.Core.Tests.Fakes;

namespace TelaDois.Core.Tests.Media;

public class MediaHubTests
{
    private static MediaState WithCover(byte[]? cover) =>
        new(MediaPlayback.Playing, "A", "B", "Spotify", TimeSpan.Zero, TimeSpan.FromMinutes(3), DateTimeOffset.UnixEpoch, cover);

    [Fact]
    public void Comeca_com_o_estado_atual_da_fonte()
    {
        var source = new FakeMediaSource();
        source.Raise(WithCover(null));
        var hub = new MediaHub(source, _ => { });
        Assert.Equal(MediaPlayback.Playing, hub.Snapshot().State.Playback);
        Assert.Equal("", hub.Snapshot().CoverId);
    }

    [Fact]
    public void Capa_ganha_id_estavel_e_muda_quando_a_capa_muda()
    {
        var source = new FakeMediaSource();
        var hub = new MediaHub(source, _ => { });
        source.Raise(WithCover([1, 2, 3]));
        var first = hub.Snapshot().CoverId;
        Assert.Equal(12, first.Length);
        source.Raise(WithCover([1, 2, 3]));
        Assert.Equal(first, hub.Snapshot().CoverId);
        source.Raise(WithCover([4, 5, 6]));
        Assert.NotEqual(first, hub.Snapshot().CoverId);
        Assert.Equal([4, 5, 6], hub.CoverFor(hub.Snapshot().CoverId));
        Assert.Null(hub.CoverFor(first));
        Assert.Null(hub.CoverFor(""));
    }

    [Fact]
    public void Capa_grande_demais_nao_e_entregue()
    {
        var source = new FakeMediaSource();
        var hub = new MediaHub(source, _ => { });
        source.Raise(WithCover(new byte[MediaHub.MaxCoverBytes + 1]));
        Assert.Equal("", hub.Snapshot().CoverId);
    }

    [Fact]
    public void Avisa_quando_a_fonte_muda()
    {
        var source = new FakeMediaSource();
        var hub = new MediaHub(source, _ => { });
        var count = 0;
        hub.Changed += () => count++;
        source.Raise(WithCover(null));
        source.Raise(MediaState.None);
        Assert.Equal(2, count);
        Assert.Equal(MediaPlayback.None, hub.Snapshot().State.Playback);
    }

    [Fact]
    public async Task Encaminha_comandos_e_registra_falhas_sem_lancar()
    {
        var source = new FakeMediaSource();
        var lines = new List<string>();
        var hub = new MediaHub(source, lines.Add);
        await hub.SendAsync(MediaCommand.Next, CancellationToken.None);
        Assert.Equal([MediaCommand.Next], source.Commands);
        source.FailWith = new InvalidOperationException("sem sessão");
        await hub.SendAsync(MediaCommand.Toggle, CancellationToken.None);
        Assert.Contains(lines, l => l.Contains("sem sessão"));
    }
}
