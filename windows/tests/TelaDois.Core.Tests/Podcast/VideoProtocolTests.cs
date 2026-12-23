using TelaDois.Core.Panel;
using TelaDois.Core.Video.Podcast;

namespace TelaDois.Core.Tests.Podcast;

public class VideoProtocolTests
{
    [Fact]
    public void Video_com_e_sem_id()
    {
        Assert.Equal("""{"type":"video","title":"T","id":"a_-aaaaaaa1","offsetMs":-500,"rough":false}""", PanelProtocol.Video(new PodcastVideo("T", "a_-aaaaaaa1", -500)));
        Assert.Equal("""{"type":"video","id":null}""", PanelProtocol.Video(null));
        Assert.Equal("""{"type":"video","id":null}""", PanelProtocol.Video(new PodcastVideo("T", "curto", 0)));
    }

    [Theory]
    [InlineData("""{"type":"videoOffset","id":"aaaaaaaaaaa","ms":-1800000}""", true)]
    [InlineData("""{"type":"videoOffset","id":"aaaaaaaaaaa","ms":1800500}""", false)]
    [InlineData("""{"type":"videoOffset","id":"aaaaaaaaaaa","ms":250}""", false)]
    [InlineData("""{"type":"videoOffset","id":"aaaaaaaaaaa","ms":"500"}""", false)]
    [InlineData("""{"type":"videoOffset","id":"aaaaaaaaaaa","ms":0.5}""", false)]
    [InlineData("""{"type":"videoOffset","id":"../../../ab","ms":500}""", false)]
    [InlineData("""{"type":"videoOffset","id":7,"ms":500}""", false)]
    [InlineData("""{"type":"videoOffset","ms":500}""", false)]
    [InlineData("""{"type":"outro","id":"aaaaaaaaaaa","ms":500}""", false)]
    [InlineData("[]", false)]
    [InlineData("{", false)]
    public void Ajuste_so_no_formato_certo(string json, bool ok) => Assert.Equal(ok, PanelProtocol.ParseVideoOffset(json) is not null);

    [Fact]
    public void Diferenca_so_no_formato_certo()
    {
        Assert.Equal(-120, PanelProtocol.ParseVideoDiff("""{"type":"videoDiff","ms":-120}"""));
        Assert.Null(PanelProtocol.ParseVideoDiff("""{"type":"videoDiff","ms":99999999}"""));
        Assert.Null(PanelProtocol.ParseVideoDiff("""{"type":"videoDiff"}"""));
    }
}
