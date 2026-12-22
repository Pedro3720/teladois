using System.Globalization;

namespace TelaDois.Core.Day;

public interface IZeniteStore
{
    ZeniteLink? Load();
    void Save(ZeniteLink link);

    /// <summary>Lança se o código continuar guardado.</summary>
    void Clear();
}

public enum ConnectResult { Ok, Invalid, Revoked, Unavailable }

/// <summary>Guarda o dia do Zênite para o painel e o renova a cada <see cref="Interval"/>, à meia-noite e quando um celular chega.</summary>
public sealed class DayHub
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    /// <summary>Espera quando o Zênite ainda responde com outro dia (relógio do PC adiantado, na virada).</summary>
    public static readonly TimeSpan OtherDayRetry = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MinGap = TimeSpan.FromSeconds(30);

    private readonly IDaySource _source;
    private readonly IZeniteStore _store;
    private readonly Action<string> _log;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _busy = new(1, 1); // uma consulta por vez; protege _link
    private readonly Lock _gate = new();
    private ZeniteLink? _link;
    private DaySnapshot _snapshot;
    private DateTimeOffset _lastTry = DateTimeOffset.MinValue;
    private TaskCompletionSource _wake = NewWake();

    public DayHub(IDaySource source, IZeniteStore store, Action<string> log, TimeProvider? time = null)
    {
        (_source, _store, _log, _time) = (source, store, log, time ?? TimeProvider.System);
        _link = store.Load();
        _snapshot = new DaySnapshot(_link is null ? DayKind.NotConnected : DayKind.Loading, null, null);
    }

    /// <summary>Chega na thread da consulta, fora da trava.</summary>
    public event Action? Changed;

    private static TaskCompletionSource NewWake() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private string Today => _time.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Os dados de um dia que já passou nunca saem daqui.</summary>
    public DaySnapshot Snapshot()
    {
        lock (_gate)
        {
            return _snapshot.Data is { } day && day.Date != Today
                ? new DaySnapshot(_snapshot.Kind == DayKind.Ready ? DayKind.Loading : _snapshot.Kind, null, null)
                : _snapshot;
        }
    }

    /// <summary>Um celular acabou de chegar: adianta a consulta, se a última não foi agora.</summary>
    public void RequestRefresh()
    {
        lock (_gate)
        {
            if (_snapshot.Kind != DayKind.NotConnected && _time.GetUtcNow() - _lastTry >= MinGap)
            {
                _wake.TrySetResult();
            }
        }
    }

    public async Task<ConnectResult> ConnectAsync(string? code, CancellationToken ct)
    {
        if (ZeniteLink.Parse(code) is not { } link)
        {
            return ConnectResult.Invalid;
        }
        await _busy.WaitAsync(ct);
        try
        {
            var reply = await _source.GetAsync(link, ct);
            if (reply.Outcome != ZeniteOutcome.Ok)
            {
                return reply.Outcome == ZeniteOutcome.Revoked ? ConnectResult.Revoked : ConnectResult.Unavailable;
            }
            _store.Save(link);
            _link = link;
            Publish(new DaySnapshot(DayKind.Ready, reply.Day, _time.GetUtcNow()), "Zênite: conectado");
            return ConnectResult.Ok;
        }
        finally
        {
            _busy.Release();
        }
    }

    /// <summary>Se o código não puder ser apagado, lança e a conexão continua: senão ela voltaria sozinha ao reabrir.</summary>
    public async Task DisconnectAsync(CancellationToken ct)
    {
        await _busy.WaitAsync(ct);
        try
        {
            _store.Clear();
            Forget("Zênite: desconectado");
        }
        finally
        {
            _busy.Release();
        }
    }

    public async Task RefreshAsync(CancellationToken ct)
    {
        await _busy.WaitAsync(ct);
        try
        {
            if (_link is not { } link)
            {
                return;
            }
            lock (_gate)
            {
                _lastTry = _time.GetUtcNow(); // antes de consultar: um celular que chega no meio não repete
            }
            var reply = await _source.GetAsync(link, ct);
            switch (reply.Outcome)
            {
                case ZeniteOutcome.Ok:
                    Publish(new DaySnapshot(DayKind.Ready, reply.Day, _time.GetUtcNow()), "Zênite: conectado");
                    break;
                case ZeniteOutcome.Revoked:
                    try
                    {
                        _store.Clear();
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        _log($"Zênite: não deu para apagar o código cancelado ({e.GetType().Name})");
                    }
                    Forget("Zênite: o código foi cancelado ou trocado");
                    break;
                default:
                    var last = Snapshot();
                    Publish(new DaySnapshot(DayKind.Stale, last.Data, last.FetchedAt), "Zênite: sem resposta");
                    break;
            }
        }
        finally
        {
            _busy.Release();
        }
    }

    private void Forget(string line)
    {
        _link = null;
        Publish(new DaySnapshot(DayKind.NotConnected, null, null), line);
    }

    /// <summary>Só a mudança de situação vai ao registro, nunca o conteúdo.</summary>
    private void Publish(DaySnapshot next, string line)
    {
        DayKind before;
        lock (_gate)
        {
            before = _snapshot.Kind;
            _snapshot = next;
        }
        if (before != next.Kind)
        {
            _log(line);
        }
        Changed?.Invoke();
    }

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TaskCompletionSource wake;
            lock (_gate)
            {
                wake = _wake = NewWake();
            }
            try
            {
                await RefreshAsync(ct);
                var now = _time.GetLocalNow();
                var midnight = now.Date.AddDays(1) - now.DateTime + TimeSpan.FromSeconds(2);
                var wait = Snapshot().Kind == DayKind.Loading ? OtherDayRetry : midnight < Interval ? midnight : Interval;
                await Task.WhenAny(wake.Task, Task.Delay(wait, _time, ct));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                _log($"Zênite: a consulta falhou ({e.GetType().Name})");
                await Task.WhenAny(Task.Delay(Interval, _time, ct));
            }
        }
    }
}
