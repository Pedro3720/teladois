# Etapa 7d-2: Meu dia com o Zênite - plano de implementação

> **Para quem executar:** SUB-SKILL: superpowers:executing-plans, em modo misto (aqui no chat, testes e commit por tarefa, uma revisão única no fim pelo agente `revisor-final`).

**Objetivo:** o celular mostra os compromissos de hoje e as tarefas pendentes do Zênite, e o relógio mostra o próximo compromisso.

**Arquitetura:** o PC guarda o código cifrado, consulta o Zênite a cada 5 minutos (`DayHub`) e repassa o dia pelo WebSocket do painel. O celular só desenha e nunca recebe a chave. O lado do Zênite tem plano próprio no repositório dele (`2026-12-22-painel-do-celular.md`).

**Tecnologia:** C# .NET 10, xUnit, JavaScript puro, Playwright; Python na Central.

## Restrições globais

- Especificação: `docs/superpowers/specs/2026-12-22-etapa-7d-modo-descanso-novo-design.md`, parte 7d-2. Visual: a versão aprovada em 22/12/2026.
- Repositório público: nada de chave, endereço real, tarefa ou compromisso de verdade em código, teste ou registro.
- Código: `https://<endereço>/api/painel#<chave>`. Só `https`; redirecionamento não é seguido; resposta de até 64 KB; limite de 15 s.
- Chave cifrada com DPAPI, na conta do Windows. Títulos e chave nunca vão para o registro.
- 401 apaga código e dados. Qualquer outra falha mantém os últimos dados e a hora deles.
- Interface, testes e commits em português; código em inglês; avisos são erros; sem travessões.
- O app Android não muda: continua na versão 5.

---

### Tarefa 1: código, cliente e `DayHub`

**Arquivos:** criar `windows/src/TelaDois.Core/Day/{DayData,ZeniteLink,ZeniteClient,DayHub}.cs`; testes em `windows/tests/TelaDois.Core.Tests/Day/`.

**Produz:** `ZeniteLink.Parse(string?)`, `.ToCode()`; `IDaySource.GetAsync(link, ct)`; `IZeniteStore { Load, Save, Clear }`; `DayHub(source, store, log, time)` com `Snapshot()`, `Changed`, `RequestRefresh()`, `ConnectAsync(code, ct)`, `DisconnectAsync(ct)`, `RunAsync(ct)`.

- [ ] **Passo 1: testes que falham**

```csharp
// ZeniteLinkTests.cs
public class ZeniteLinkTests
{
    private const string Key = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"; // 43

    [Fact]
    public void Le_o_codigo_e_separa_a_chave_do_endereco()
    {
        var link = ZeniteLink.Parse($"  https://exemplo.test/api/painel#{Key}\n");
        Assert.Equal("https://exemplo.test/api/painel", link!.Address.AbsoluteUri);
        Assert.Equal(Key, link.Key);
        Assert.Equal(link, ZeniteLink.Parse(link.ToCode()));
        Assert.DoesNotContain(Key, link.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("qualquer coisa")]
    [InlineData("http://exemplo.test/api/painel#" + Key)]
    [InlineData("https://exemplo.test/outra#" + Key)]
    [InlineData("https://exemplo.test/api/painel?x=1#" + Key)]
    [InlineData("https://usuario@exemplo.test/api/painel#" + Key)]
    [InlineData("https://exemplo.test/api/painel#curta")]
    [InlineData("https://exemplo.test/api/painel")]
    public void Recusa_o_resto(string? text) => Assert.Null(ZeniteLink.Parse(text));
}
```

`ZeniteClientTests.cs`, com um `HttpMessageHandler` falso que guarda o pedido e devolve a resposta escolhida: 200 com o JSON do contrato vira `Ok` com 1 evento e 1 tarefa, e o pedido leva `Authorization: Bearer <chave>` e um endereço sem `#`; 401 vira `Revoked`; 302, 429, 503, JSON inválido, `events` ausente, corpo de 65 KB e `HttpRequestException` viram `Unavailable`; cancelamento de quem chama lança `OperationCanceledException`.

```csharp
// DayHubTests.cs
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
        _time.Advance(DayHub.Interval);
        await _source.WaitForCallsAsync(3);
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
```

`FakeSource` (fila `Next`, `Calls`, `WaitForCallsAsync` com limite de 5 s) e `MemoryStore` ficam no mesmo arquivo. O `FakeTimeProvider` usa UTC como fuso local. Como o relógio falso pode andar antes de o `Task.Delay` ser criado, `WaitForCallsAsync` recebe uma ação opcional que avança o relógio de novo a cada 20 ms; o último passo do teste de repetição usa isso.

- [ ] **Passo 2:** `dotnet test tests/TelaDois.Core.Tests -c Release --filter "FullyQualifiedName~.Day."`. Esperado: não compila.
- [ ] **Passo 3: código**

```csharp
// DayData.cs
namespace TelaDois.Core.Day;

/// <summary>Um compromisso de hoje, como o Zênite manda.</summary>
public sealed record DayEvent(string Title, DateTimeOffset Start, DateTimeOffset? End, bool AllDay);

public sealed record DayTask(string Title, string Priority, string? DueOn);

/// <summary>O dia do Zênite: até quatro tarefas e o total de pendentes.</summary>
public sealed record DayData(string Date, IReadOnlyList<DayEvent> Events, IReadOnlyList<DayTask> Tasks, int TaskCount);

public enum DayKind { NotConnected, Loading, Ready, Stale }

public sealed record DaySnapshot(DayKind Kind, DayData? Data, DateTimeOffset? FetchedAt);
```

```csharp
// ZeniteLink.cs
/// <summary>O código criado no Perfil do Zênite: <c>https://endereço/api/painel#chave</c>.</summary>
public sealed partial record ZeniteLink(Uri Address, string Key)
{
    [GeneratedRegex("^[A-Za-z0-9_-]{43}$")]
    private static partial Regex KeyPattern();

    public static ZeniteLink? Parse(string? text)
    {
        if (!Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length > 0 || uri.AbsolutePath != "/api/painel" || uri.Query.Length > 0)
        {
            return null;
        }
        var key = uri.Fragment.TrimStart('#');
        return KeyPattern().IsMatch(key) ? new ZeniteLink(new Uri(uri.GetLeftPart(UriPartial.Path)), key) : null;
    }

    public string ToCode() => $"{Address.AbsoluteUri}#{Key}";

    /// <summary>Sem a chave: um record imprimiria tudo.</summary>
    public override string ToString() => "código do Zênite";
}
```

```csharp
// ZeniteClient.cs
public enum ZeniteOutcome { Ok, Revoked, Unavailable }

public sealed record ZeniteReply(ZeniteOutcome Outcome, DayData? Day = null);

public interface IDaySource
{
    /// <summary>Só lança por cancelamento de quem chama.</summary>
    Task<ZeniteReply> GetAsync(ZeniteLink link, CancellationToken ct);
}

public sealed class ZeniteClient : IDaySource, IDisposable
{
    public const int MaxBytes = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };
    private readonly HttpClient _http;

    /// <summary>Sem seguir redirecionamento: a chave só vai para o endereço do código.</summary>
    public ZeniteClient(HttpMessageHandler? handler = null) =>
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = MaxBytes,
        };

    public async Task<ZeniteReply> GetAsync(ZeniteLink link, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, link.Address);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", link.Key);
            using var response = await _http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return new ZeniteReply(ZeniteOutcome.Revoked);
            }
            if (response.StatusCode == HttpStatusCode.OK
                && JsonSerializer.Deserialize<DayData>(await response.Content.ReadAsByteArrayAsync(ct), Json) is { } day)
            {
                return new ZeniteReply(ZeniteOutcome.Ok, day);
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            // Sem internet, resposta grande demais, fora do formato ou limite de tempo: o DayHub mantém o que tem.
        }
        return new ZeniteReply(ZeniteOutcome.Unavailable);
    }

    public void Dispose() => _http.Dispose();
}
```

```csharp
// DayHub.cs
public interface IZeniteStore
{
    ZeniteLink? Load();
    void Save(ZeniteLink link);
    void Clear();
}

public enum ConnectResult { Ok, Invalid, Revoked, Unavailable }

/// <summary>Guarda o dia do Zênite para o painel e o renova a cada <see cref="Interval"/>, à meia-noite e quando um celular chega.</summary>
public sealed class DayHub
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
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

    public async Task DisconnectAsync(CancellationToken ct)
    {
        await _busy.WaitAsync(ct);
        try
        {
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
        _store.Clear();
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
                await Task.WhenAny(wake.Task, Task.Delay(midnight < Interval ? midnight : Interval, _time, ct));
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
```

- [ ] **Passo 4:** repetir o teste. Esperado: tudo passa.
- [ ] **Passo 5:** commit `feat: o PC consulta o dia do Zênite`.

### Tarefa 2: protocolo e servidor do painel

**Arquivos:** modificar `windows/src/TelaDois.Core/Panel/{PanelProtocol,PanelServer}.cs` e os testes deles.

**Consome:** `DayHub`. **Produz:** mensagem `{"type":"day","state":"none|loading|ok|stale","date","fetchedAt","events":[{"title","start","end","allDay"}],"tasks":[{"title"}],"taskCount"}`; os campos de dados só existem quando há dados. Horas em milissegundos desde 1970.

- [ ] **Passo 1: testes que falham.** `PanelProtocolTests`: cada `DayKind` vira o `state` certo; com dados, `start` em milissegundos, `end` nulo quando não há fim, tarefa só com título. `PanelServerTests`: com um `DayHub` falso, ao conectar chegam `hello`, `media` e `day`; quando o hub muda, chega outro `day`; sem hub nada muda; nenhuma mensagem contém a chave.
- [ ] **Passo 2:** rodar e ver falhar.
- [ ] **Passo 3: código**

```csharp
// PanelProtocol
public static string Day(DaySnapshot snapshot)
{
    var message = new JsonObject
    {
        ["type"] = "day",
        ["state"] = snapshot.Kind switch
        {
            DayKind.Ready => "ok",
            DayKind.Stale => "stale",
            DayKind.Loading => "loading",
            _ => "none",
        },
    };
    if (snapshot.Data is { } day)
    {
        message["date"] = day.Date;
        message["fetchedAt"] = snapshot.FetchedAt?.ToUnixTimeMilliseconds();
        message["events"] = new JsonArray([.. day.Events.Select(e => (JsonNode)new JsonObject
        {
            ["title"] = e.Title,
            ["start"] = e.Start.ToUnixTimeMilliseconds(),
            ["end"] = e.End?.ToUnixTimeMilliseconds(),
            ["allDay"] = e.AllDay,
        })]);
        message["tasks"] = new JsonArray([.. day.Tasks.Select(t => (JsonNode)new JsonObject { ["title"] = t.Title })]);
        message["taskCount"] = day.TaskCount;
    }
    return message.ToJsonString();
}
```

`PanelServer`: último parâmetro opcional `DayHub? day = null`. Em `ServeSocketAsync`, `void OnDayChanged()` faz o mesmo que `OnChanged`, com `PanelProtocol.Day(_day!.Snapshot())`. Assinar antes do primeiro envio e soltar no `finally`; depois do estado da mídia, `if (_day is not null) { await SendAsync(PanelProtocol.Day(_day.Snapshot())); _day.RequestRefresh(); }`.

- [ ] **Passo 4:** rodar os testes do painel. Esperado: tudo passa.
- [ ] **Passo 5:** commit `feat: o painel recebe o dia do Zênite`.

### Tarefa 3: página Meu dia e linha no relógio

**Arquivos:** criar `web/app/js/{link,pages,day}.js`; modificar `web/app/{index.html,styles.css,sw.js}`, `web/app/js/{main,music,format}.js`, `web/tests/e2e/fake-pc.js`; testes `web/tests/unit/day.test.js`, `web/tests/e2e/dia.spec.js` e ajustes nos existentes.

**Produz:** `startLink({ url, onOnline, onMessage }) → { send }`; `startPages($) → { refresh }`; `startDay($) → { onMessage, onOnline }`; em `format.js`, `planDay(day, now)`, `formatUntil(ms)`, `formatHour(ms)`.

- [ ] **Passo 1: testes que falham**

```js
// tests/unit/day.test.js
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { formatUntil, planDay } from '../../app/js/format.js';

const at = (h, m = 0) => new Date(2026, 11, 22, h, m).getTime();
const ev = (title, start, end = null, allDay = false) => ({ title, start, end, allDay });
const day = (events) => ({ date: '2026-12-22', events, tasks: [], taskCount: 0 });

test('formatUntil', () => {
  assert.equal(formatUntil(69 * 60_000), 'Em 1 h 9 min');
  assert.equal(formatUntil(120 * 60_000), 'Em 2 h');
  assert.equal(formatUntil(30_000), 'Em 1 min');
});

test('planDay escolhe o próximo, o seguinte, o que está acontecendo e o fim do dia', () => {
  const d = day([ev('Feriado', at(0), null, true), ev('Manhã', at(9), at(10)), ev('Dentista', at(18), at(19)), ev('Treino', at(20, 30))]);
  const p = planDay(d, at(16, 51));
  assert.deepEqual([p.meta, p.title, p.hour, p.after], ['Em 1 h 9 min', 'Dentista', '18:00', 'Depois: 20:30 Treino']);
  assert.equal(p.clockLine, '18:00 Dentista');
  assert.deepEqual(planDay(day([ev('Reunião', at(9), at(11))]), at(10)), { meta: 'Agora', title: 'Reunião', hour: 'até 11:00', after: '', clockLine: '' });
  assert.equal(planDay(day([ev('Feriado', at(0), null, true)]), at(10)).meta, 'Dia inteiro');
  assert.equal(planDay(d, at(23)).title, 'Feriado');
  assert.equal(planDay(day([ev('Manhã', at(9), at(10))]), at(12)).title, 'Nada mais para hoje');
  assert.equal(planDay(day([]), at(12)).title, 'Nada marcado para hoje');
});

test('planDay ignora o dia que já passou', () => {
  assert.equal(planDay(day([ev('Dentista', at(18))]), new Date(2026, 11, 23, 0, 1).getTime()), null);
});
```

`dia.spec.js` (relógio falso em 22/12/2026 16:51, dados inventados, em 832x384 e 753x339): abre no relógio, com Meu dia à esquerda e Música à direita; página com dados; "Próximo: 18:00 Dentista" no relógio e nada sem compromisso; vazio; `none`; `loading` sem mensagem; `stale` com dados mostra "Sem conexão com o Zênite, dados de 16:40"; `stale` sem dados; quatro tarefas e "mais 3"; título de 200 letras sem espaço não estoura; virada do dia apaga; queda e volta do PC na página de música volta para a música; `<b>` no título aparece como texto. Nos testes atuais, os pontos passam a usar `data-dot="clock|day|music"` e `showMusic` rola até `[data-testid=page-music]`.

- [ ] **Passo 2:** `npm run test:unit` e `npx playwright test`. Esperado: falham os novos.
- [ ] **Passo 3: código**

`format.js`:

```js
export const formatHour = (ms) => { const { hh, mm } = formatClock(new Date(ms)); return `${hh}:${mm}`; };

export function formatUntil(ms) {
  const total = Math.max(1, Math.ceil(ms / 60_000));
  const h = Math.floor(total / 60);
  const m = total % 60;
  return `Em ${[h && `${h} h`, m && `${m} min`].filter(Boolean).join(' ')}`;
}

const localDate = (ms) => { const d = new Date(ms); return `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())}`; };

// O que a página Meu dia e o relógio mostram agora; null quando os dados são de outro dia.
export function planDay(day, now) {
  if (day.date !== localDate(now)) return null;
  const timed = day.events.filter((e) => !e.allDay);
  const [next, after] = timed.filter((e) => e.start > now);
  if (next) {
    return {
      meta: formatUntil(next.start - now), title: next.title, hour: formatHour(next.start),
      after: after ? `Depois: ${formatHour(after.start)} ${after.title}` : '',
      clockLine: `${formatHour(next.start)} ${next.title}`,
    };
  }
  const none = { after: '', clockLine: '' };
  const ongoing = timed.find((e) => e.start <= now && e.end > now);
  if (ongoing) return { meta: 'Agora', title: ongoing.title, hour: `até ${formatHour(ongoing.end)}`, ...none };
  const allDay = day.events.find((e) => e.allDay);
  if (allDay) return { meta: 'Dia inteiro', title: allDay.title, hour: '', ...none };
  return { meta: '', title: day.events.length ? 'Nada mais para hoje' : 'Nada marcado para hoje', hour: '', ...none };
}
```

`link.js`: o `connect` que hoje está em `music.js`, sem mudar o comportamento:

```js
import { reconnectDelay } from './format.js';

// WebSocket do TelaDois.exe, com reconexão. As páginas só recebem as mensagens.
export function startLink({ url, onOnline, onMessage }) {
  let socket = null;
  let attempt = 0;
  const connect = () => {
    socket = new WebSocket(url);
    socket.addEventListener('open', () => { attempt = 0; onOnline(true); });
    socket.addEventListener('message', (event) => {
      let msg;
      try { msg = JSON.parse(event.data); } catch { return; }
      if (msg) onMessage(msg);
    });
    socket.addEventListener('close', () => { onOnline(false); setTimeout(connect, reconnectDelay(attempt++)); });
  };
  connect();
  return { send: (msg) => { if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify(msg)); } };
}
```

`music.js`: `startMusic($, { send, coverUrl })` devolve `{ onMessage, onOnline }`; saem o socket e a classe `is-offline` (vai para `main.js`).

`pages.js`:

```js
// Páginas lado a lado; o painel abre no relógio. `current` é a escolha da pessoa e sobrevive à queda do PC;
// `shown` é a que está na tela (só o relógio, sem o PC). O encaixe do navegador às vezes deixa a página fora do
// lugar (visto no Galaxy A12): ao terminar a rolagem ou mudar o tamanho, ela é alinhada de novo.
export function startPages($) {
  const pages = $('pages');
  const clock = $('page-clock');
  let current = clock;
  let shown = clock;
  let width = pages.clientWidth;
  const visible = () => [...pages.children].filter((p) => p.offsetWidth > 0);
  const paint = () => document.querySelectorAll('.dot').forEach((d) => d.classList.toggle('is-active', shown.dataset.testid === `page-${d.dataset.dot}`));
  const align = () => {
    const left = visible().indexOf(shown) * pages.clientWidth;
    if (Math.abs(pages.scrollLeft - left) > 1) pages.scrollTo({ left, behavior: 'instant' });
  };
  const refresh = () => {
    shown = visible().includes(current) ? current : clock;
    align();
    paint();
  };
  pages.addEventListener('scroll', () => {
    if (pages.clientWidth !== width) return; // rolagem causada pela mudança de tamanho: a página é a mesma
    const page = visible()[Math.round(pages.scrollLeft / Math.max(1, width))];
    if (!page || page === shown) return;
    current = shown = page;
    paint();
  }, { passive: true });
  pages.addEventListener('scrollend', align);
  new ResizeObserver(() => { refresh(); width = pages.clientWidth; }).observe(pages);
  refresh();
  return { refresh };
}
```

`day.js`:

```js
import { formatHour, planDay } from './format.js';

// Meu dia: compromissos e tarefas do Zênite, só leitura. O PC manda; aqui só se desenha.
export function startDay($) {
  let msg = { state: 'loading' };
  const text = (id, value) => { $(id).textContent = value; $(id).hidden = !value; };

  function render() {
    const plan = msg.events ? planDay(msg, Date.now()) : null;
    const notice = msg.state === 'none' ? 'Conecte o Zênite no PC'
      : msg.state === 'stale' ? `Sem conexão com o Zênite${plan ? `, dados de ${formatHour(msg.fetchedAt)}` : ''}` : '';
    text('day-notice', notice);
    $('page-day').classList.toggle('is-empty', !plan);
    text('day-meta', plan?.meta ?? '');
    text('day-title', plan?.title ?? '');
    text('day-hour', plan?.hour ?? '');
    text('day-after', plan?.after ?? '');
    const tasks = plan ? msg.tasks : [];
    $('day-tasks').replaceChildren(...tasks.map((t) => Object.assign(document.createElement('li'), { textContent: t.title })));
    const more = plan ? msg.taskCount - tasks.length : 0;
    text('day-more', more > 0 ? `mais ${more}` : '');
    text('day-no-tasks', plan && !tasks.length ? 'Nenhuma tarefa pendente' : '');
    $('next-event').hidden = !plan?.clockLine;
    $('next-event-text').textContent = plan?.clockLine ?? '';
  }

  render();
  setInterval(render, 1000);
  return {
    onMessage: (next) => { if (next.type === 'day') { msg = next; render(); } },
    onOnline: (online) => { if (!online) { msg = { state: 'loading' }; render(); } },
  };
}
```

`main.js`: 

```js
const pages = startPages($);
const day = startDay($);
let link = null;
const music = startMusic($, { send: (msg) => link?.send(msg) });
link = startLink({
  url: params.get('ws') || `ws://${location.host}/ws`,
  onOnline: (online) => {
    document.body.classList.toggle('is-offline', !online);
    music.onOnline(online);
    day.onOnline(online);
    pages.refresh();
  },
  onMessage: (msg) => { music.onMessage(msg); day.onMessage(msg); },
});
```

`index.html`: antes do relógio,

```html
<section class="page page-day" aria-label="Meu dia" data-testid="page-day">
  <div class="day-next">
    <p class="day-meta" data-testid="day-meta" hidden></p>
    <h2 class="day-title" data-testid="day-title" hidden></h2>
    <p class="day-hour" data-testid="day-hour" hidden></p>
    <p class="day-after" data-testid="day-after" hidden></p>
  </div>
  <div class="day-list">
    <h3 class="day-heading">Pendentes</h3>
    <ul data-testid="day-tasks"></ul>
    <p class="day-meta" data-testid="day-more" hidden></p>
    <p class="day-meta" data-testid="day-no-tasks" hidden></p>
  </div>
  <p class="day-notice" data-testid="day-notice" role="status" hidden></p>
</section>
```

no fim da página do relógio, `<p class="next-event" data-testid="next-event" hidden>Próximo: <span data-testid="next-event-text"></span></p>`; e três pontos com `data-dot="day"`, `"clock"` e `"music"`.

`styles.css` (`.page-clock` passa a `grid-template-rows: auto 1fr auto`; `.is-offline .page-day` também some):

```css
.next-event { margin: 0; min-width: 0; font-size: 5.8dvh; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.next-event span { color: var(--ink); }

/* ---------- Meu dia ---------- */
.page-day {
  display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); gap: 0 6vw;
  padding: 10dvh max(env(safe-area-inset-right), 6.5vw) 12dvh max(env(safe-area-inset-left), 6.5vw);
}
.page-day p, .page-day h2, .page-day h3, .page-day ul { margin: 0; padding: 0; }
.day-next { display: flex; flex-direction: column; min-width: 0; }
.day-meta, .day-heading, .day-after { font-size: 5.5dvh; font-weight: 400; line-height: 1.3; color: var(--muted); }
.day-title {
  margin-top: 2dvh; font-size: 14dvh; font-weight: 600; line-height: 1.1; letter-spacing: -.03em; overflow-wrap: anywhere;
  display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 2; overflow: hidden;
}
.day-hour { margin-top: 2.5dvh; font-size: 8.9dvh; font-weight: 600; color: var(--accent); font-variant-numeric: tabular-nums; }
.day-after { margin-top: auto; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.day-list { min-width: 0; }
.day-list ul { list-style: none; }
.day-list li {
  position: relative; padding: 2.6dvh 0 2.6dvh 8dvh; font-size: 5.8dvh; font-weight: 600; line-height: 1.3;
  white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
}
.day-list li::before { content: ""; position: absolute; left: 0; top: 50%; width: 5dvh; height: 5dvh; translate: 0 -50%; border: 2px solid #6b6c73; border-radius: 50%; }
.day-notice { position: absolute; right: 6.5vw; bottom: 4dvh; font-size: 4.6dvh; color: var(--muted); }
.is-empty .day-next, .is-empty .day-list { visibility: hidden; }
.is-empty .day-notice { inset: 0; display: grid; place-content: center; font-size: 7dvh; font-weight: 600; }
```

`[hidden]` e `.dots` continuam como estão. `sw.js`: `teladois-web-3` e os três arquivos novos na lista. `fake-pc.js`: campo `day`, mandado depois do estado a cada conexão, e `sendDay(msg)`.

- [ ] **Passo 4:** `npm run test:unit` e `npx playwright test --repeat-each 3`. Esperado: tudo passa. Fotos nos dois tamanhos, comparadas com o desenho aprovado.
- [ ] **Passo 5:** commit `feat: página Meu dia e próximo compromisso no relógio`.

### Tarefa 4: guardar o código e a janela no PC

**Arquivos:** criar `windows/src/TelaDois.Tray/{DpapiZeniteStore,DayWindow}.cs`; modificar `TrayContext.cs`, `Commands/CommandProtocol.cs` e os testes do canal.

**Consome:** `IZeniteStore`, `DayHub`, `ConnectResult`. **Produz:** comando `{"cmd":"abrirPainelDoCelular"}` → `{"ok":true}`; `ICommandTarget.OpenDayWindow()`.

- [ ] **Passo 1: teste que falha:** o comando novo chama `OpenDayWindow` uma vez e responde `ok`.
- [ ] **Passo 2:** rodar e ver falhar.
- [ ] **Passo 3: código**

```csharp
// DpapiZeniteStore.cs
/// <summary>O código do Zênite em %LOCALAPPDATA%\TelaDois\zenite.bin, cifrado para esta conta do Windows.</summary>
internal sealed class DpapiZeniteStore(Action<string> log) : IZeniteStore
{
    private static readonly byte[] Purpose = "TelaDois.Zenite"u8.ToArray();
    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TelaDois", "zenite.bin");

    public ZeniteLink? Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? ZeniteLink.Parse(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Purpose, DataProtectionScope.CurrentUser)))
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            log($"Zênite: não deu para ler o código guardado ({e.GetType().Name})");
            return null;
        }
    }

    public void Save(ZeniteLink link)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllBytes(FilePath, ProtectedData.Protect(Encoding.UTF8.GetBytes(link.ToCode()), Purpose, DataProtectionScope.CurrentUser));
    }

    public void Clear()
    {
        try
        {
            File.Delete(FilePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"Zênite: não deu para apagar o código guardado ({e.GetType().Name})");
        }
    }
}
```

`DayWindow : Form` ("Painel do celular", tamanho fixo, no centro, fonte Segoe UI 10): texto "No Zênite, abra Perfil, Painel do celular, gere o código e cole aqui."; campo com `UseSystemPasswordChar = true`; situação em uma linha; botões "Conectar" (padrão) e "Desconectar" (só conectado). Conectar desliga os botões, chama `ConnectAsync` com cancelamento ao fechar e limpa o campo quando dá certo. Situações: "Conectado. Dados de HH:mm.", "Conectado, mas o Zênite não respondeu agora.", "Não conectado."; erros: "Esse código não é do Zênite. Copie de novo no Perfil.", "Código cancelado ou trocado. Gere outro no Perfil.", "O Zênite não respondeu. Confira a internet e tente de novo.", e "Não deu para guardar o código neste PC." se `Save` falhar.

`TrayContext`: um `DayHub` criado no construtor, passado ao `PanelServer`, com `RunAsync(_cts.Token)` numa tarefa esperada ao sair; item de menu "Painel do celular..." e `OpenDayWindow()`, que abre uma janela só e a traz para a frente; `ICommandTarget.OpenDayWindow()` passa por `OnUi`, usando `PostToUi` para abrir, para o canal responder na hora.

- [ ] **Passo 4:** montar e rodar a suíte inteira. Esperado: 0 avisos, tudo passa.
- [ ] **Passo 5:** commit `feat: janela para conectar o Zênite, com o código cifrado`.

### Tarefa 5: botão na Central

**Arquivos (repositório da Central, branch `feat/segunda-tela-android`):** `tvcast/teladois/service.py`, `tvcast/controller.py`, `tvcast/panel/__init__.py`, `tvcast/panel/web/{index.html,app.js}`; testes `tests/{test_teladois,test_controller,test_panel}.py`.

- [ ] **Passo 1: testes que falham**, ao lado dos de `open_log`: `open_day_window` manda `abrirPainelDoCelular`; o controller e a `PanelApi` repassam `open_teladois_day`.
- [ ] **Passo 2:** rodar e ver falhar.
- [ ] **Passo 3: código:** em `service.py`, `def open_day_window(self) -> None: self._act("abrirPainelDoCelular")`; em `controller.py` e na `PanelApi`, `open_teladois_day` igual a `open_teladois_log`; em `index.html`, `<button id="td-day">Compromissos do Zênite</button>` como primeiro botão da linha; em `app.js`, `$("td-day").addEventListener("click", () => call("open_teladois_day"));`.
- [ ] **Passo 4:** `uv run pytest -q`. Esperado: tudo passa.
- [ ] **Passo 5:** commit `feat: botão dos compromissos do Zênite no cartão do TelaDois`.

### Tarefa 6: revisão final e uso real

- [ ] **Passo 1:** revisão única pelo `revisor-final`, cobrindo os três repositórios; conferir cada achado no código e corrigir os confirmados, com testes.
- [ ] **Passo 2 (OK do Pedro):** migração e publicação do Zênite, pelo plano dele.
- [ ] **Passo 3 (OK do Pedro):** atualizar o TelaDois e a Central no PC. Os celulares não precisam de app novo.
- [ ] **Passo 4:** o Pedro gera o código e cola na janela. Conferir nos dois celulares: Meu dia, linha do relógio, registro sem título nem chave, `zenite.bin` ilegível.
- [ ] **Passo 5:** com o Pedro, criar um compromisso e ver chegar em até 5 minutos; desligar a internet e ver o aviso com a hora; cancelar o código e ver os dados sumirem.
- [ ] **Passo 6:** atualizar a especificação e a nota do projeto.
