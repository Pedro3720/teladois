using TelaDois.Core.Display;
using TelaDois.Core.Tests.Fakes;
using TelaDois.Core.Video;

namespace TelaDois.Core.Tests.Display;

public class SecondScreenLeaseTests
{
    private static Func<CancellationToken, Task<IVideoFeed?>> Opens(IVideoFeed? feed) => _ => Task.FromResult(feed);

    private static void NotBusy(string other) => Assert.Fail($"ocupado por {other}");

    [Fact]
    public async Task Outro_dono_e_recusado_na_hora_e_nem_abre()
    {
        var lease = new SecondScreenLease();
        await using var first = await lease.OpenAsync("iPhone", Opens(new FakeVideoFeed()), NotBusy, CancellationToken.None);
        string? busy = null;
        Assert.Null(await lease.OpenAsync("Android", _ => throw new InvalidOperationException("abriu"), other => busy = other, CancellationToken.None));
        Assert.Equal("iPhone", busy);
    }

    [Fact]
    public async Task So_libera_depois_que_o_descarte_termina()
    {
        var lease = new SecondScreenLease();
        var detached = new TaskCompletionSource();
        var first = await lease.OpenAsync("Android", Opens(new FakeVideoFeed { ReleaseWhen = detached.Task }), NotBusy, CancellationToken.None);
        var disposing = first!.DisposeAsync().AsTask();
        var opened = false;
        var second = lease.OpenAsync("Android", _ =>
        {
            opened = true;
            return Task.FromResult<IVideoFeed?>(new FakeVideoFeed());
        }, NotBusy, CancellationToken.None);
        await Task.Delay(100);
        Assert.False(opened);
        Assert.Equal("Android", lease.Holder);

        detached.SetResult();
        await disposing;
        await using var feed = await second.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(feed);
    }

    [Fact]
    public async Task Abertura_que_falha_ou_nao_abre_libera()
    {
        var lease = new SecondScreenLease();
        Assert.Null(await lease.OpenAsync("Android", Opens(null), NotBusy, CancellationToken.None));
        Assert.Null(lease.Holder);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            lease.OpenAsync("Android", _ => throw new InvalidOperationException(), NotBusy, CancellationToken.None));
        Assert.Null(lease.Holder);
    }

    [Fact]
    public async Task Descartar_duas_vezes_nao_solta_a_posse_do_proximo()
    {
        var lease = new SecondScreenLease();
        var first = await lease.OpenAsync("Android", Opens(new FakeVideoFeed()), NotBusy, CancellationToken.None);
        await first!.DisposeAsync();
        await using var second = await lease.OpenAsync("iPhone", Opens(new FakeVideoFeed()), NotBusy, CancellationToken.None);
        await first.DisposeAsync();
        Assert.Equal("iPhone", lease.Holder);
    }

    [Fact]
    public async Task Descarte_travado_recusa_depois_do_prazo_em_vez_de_esperar_para_sempre()
    {
        var lease = new SecondScreenLease { Wait = TimeSpan.FromMilliseconds(50) };
        _ = await lease.OpenAsync("Android", Opens(new FakeVideoFeed()), NotBusy, CancellationToken.None);
        string? busy = null;
        Assert.Null(await lease.OpenAsync("Android", Opens(new FakeVideoFeed()), other => busy = other, CancellationToken.None));
        Assert.Equal("Android", busy);
    }
}
