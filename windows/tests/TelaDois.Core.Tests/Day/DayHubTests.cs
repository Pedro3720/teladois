using Microsoft.Extensions.Time.Testing;
using TelaDois.Core.Day;

namespace TelaDois.Core.Tests.Day;

public class DayHubTests
{
    private const string Code = "https://exemplo.test/api/painel#AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 22, 15, 0, 0, TimeSpan.Zero));
    private readonly FakeSource _source = new();
    private readonly MemoryStore _store = new();
    private readonly List<string> _log = [];

    private DayHub Hub() => new(_source, _store, _log.Add, _time);
    private static ZeniteReply Day(string date = "2026-12-22") =>
        new(ZeniteOutcome.Ok, new DayData(date, [new DayEvent("Compromisso secreto", DateTimeOffset.UnixEpoch, null, false)], [], 0));

    [Fact]
    public async Task Conectar_confere_o_codigo_antes_de_guardar()
    {
        var hub = Hub();
        Assert.Equal(ConnectResult.Invalid, await hub.ConnectAsync("lixo", default));
        _source.Next = new(ZeniteOutcome.Revoked);
        Assert.Equal(ConnectResult.Revoked, await hub.ConnectAsync(Code, default));
        _source.Next = new(ZeniteOutcome.Unavailable);
        Assert.Equal(ConnectResult.Unavailable, await hub.ConnectAsync(Code, default));
        Assert.Null(_store.Saved);
        _source.Next = Day();
        Assert.Equal(ConnectResult.Ok, await hub.ConnectAsync(Code, default));
        Assert.NotNull(_store.Saved);
        Assert.Equal(DayKind.Ready, hub.Snapshot().Kind);
    }

    [Fact]
    public async Task Fora_do_ar_mantem_os_dados_e_cancelada_apaga()
    {
        var hub = Hub();
        _source.Next = Day();
        await hub.ConnectAsync(Code, default);
        var fetched = hub.Snapshot().FetchedAt;
        _time.Advance(TimeSpan.FromMinutes(5));
        _source.Next = new(ZeniteOutcome.Unavailable);
        await hub.RefreshAsync(default);
        Assert.Equal((DayKind.Stale, fetched), (hub.Snapshot().Kind, hub.Snapshot().FetchedAt));
        Assert.NotNull(hub.Snapshot().Data);
        _source.Next = new(ZeniteOutcome.Revoked);
        await hub.RefreshAsync(default);
        Assert.Equal(DayKind.NotConnected, hub.Snapshot().Kind);
        Assert.Null(hub.Snapshot().Data);
        Assert.Null(_store.Saved);
    }

    [Fact]
    public async Task Os_dados_de_ontem_somem_a_meia_noite()
    {
        var hub = Hub();
        _source.Next = Day();
        await hub.ConnectAsync(Code, default);
        _time.Advance(TimeSpan.FromHours(24));
        Assert.Equal((DayKind.Loading, null), (hub.Snapshot().Kind, hub.Snapshot().Data));
    }

    [Fact]
    public async Task Repete_a_cada_cinco_minutos_e_um_celular_novo_adianta()
    {
        _store.Saved = ZeniteLink.Parse(Code);
        _source.Next = Day();
        using var cts = new CancellationTokenSource();
        var hub = Hub();
        var running = hub.RunAsync(cts.Token);
        await _source.WaitForCallsAsync(1);
        hub.RequestRefresh(); // acabou de consultar: não repete
        await Task.Delay(50);
        Assert.Equal(1, _source.Calls);
        _time.Advance(TimeSpan.FromMinutes(1));
        hub.RequestRefresh();
        await _source.WaitForCallsAsync(2);
        await _source.WaitForCallsAsync(3, () => _time.Advance(DayHub.Interval));
        await cts.CancelAsync();
        await running;
    }

    [Fact]
    public async Task Se_o_codigo_nao_puder_ser_apagado_desconectar_avisa_e_o_cancelado_some_assim_mesmo()
    {
        var hub = Hub();
        _source.Next = Day();
        await hub.ConnectAsync(Code, default);
        _store.Locked = true;
        await Assert.ThrowsAsync<IOException>(() => hub.DisconnectAsync(default));
        Assert.Equal(DayKind.Ready, hub.Snapshot().Kind);
        _source.Next = new(ZeniteOutcome.Revoked);
        await hub.RefreshAsync(default);
        Assert.Equal((DayKind.NotConnected, null), (hub.Snapshot().Kind, hub.Snapshot().Data));
    }

    [Fact]
    public async Task Resposta_com_o_dia_de_ontem_e_repetida_logo()
    {
        _store.Saved = ZeniteLink.Parse(Code);
        _source.Next = Day("2026-12-21");
        using var cts = new CancellationTokenSource();
        var running = Hub().RunAsync(cts.Token);
        await _source.WaitForCallsAsync(1);
        var start = _time.GetUtcNow();
        await _source.WaitForCallsAsync(2, () => _time.Advance(TimeSpan.FromSeconds(5)));
        Assert.InRange(_time.GetUtcNow() - start, DayHub.OtherDayRetry, TimeSpan.FromMinutes(2));
        await cts.CancelAsync();
        await running;
    }

    [Fact]
    public async Task O_registro_nao_tem_chave_nem_titulo()
    {
        var hub = Hub();
        _source.Next = Day();
        await hub.ConnectAsync(Code, default);
        _source.Next = new(ZeniteOutcome.Unavailable);
        await hub.RefreshAsync(default);
        Assert.NotEmpty(_log);
        Assert.DoesNotContain(_log, l => l.Contains("AAAA") || l.Contains("secreto") || l.Contains("exemplo.test"));
    }
}

internal sealed class FakeSource : IDaySource
{
    private int _calls;
    public ZeniteReply Next { get; set; } = new(ZeniteOutcome.Unavailable);
    public int Calls => Volatile.Read(ref _calls);

    public Task<ZeniteReply> GetAsync(ZeniteLink link, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        return Task.FromResult(Next);
    }

    /// <summary><paramref name="nudge"/> anda o relógio falso de novo a cada volta: ele pode andar antes de o atraso ser criado.</summary>
    public async Task WaitForCallsAsync(int count, Action? nudge = null)
    {
        for (var i = 0; i < 250 && Calls < count; i++)
        {
            nudge?.Invoke();
            await Task.Delay(20);
        }
        Assert.True(Calls >= count, $"{Calls} consultas, esperava {count}");
    }
}

internal sealed class MemoryStore : IZeniteStore
{
    public ZeniteLink? Saved { get; set; }
    public ZeniteLink? Load() => Saved;
    public void Save(ZeniteLink link) => Saved = link;
    public bool Locked { get; set; }

    public void Clear()
    {
        if (Locked)
        {
            throw new IOException("em uso");
        }
        Saved = null;
    }
}
