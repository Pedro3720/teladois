# Etapa 7d-3: vídeo do podcast - plano de implementação

> **Para quem executar:** SUB-SKILL: superpowers:executing-plans, em modo misto (aqui no chat, testes e commit por tarefa, uma revisão única no fim pelo agente `revisor-final`).

**Objetivo:** quando o PC toca um podcast que também está no YouTube, o celular mostra o vídeo, mudo e sincronizado, no lugar da capa.

**Arquitetura:** o PC acha o vídeo (`VideoHub` + YouTube Data API) e manda só o id e o ajuste. O celular toca pelo player oficial do YouTube e se acerta sozinho pela posição que o PC já manda. O PC não baixa nem decodifica vídeo.

**Tecnologia:** C# .NET 10, xUnit, JavaScript puro, YouTube IFrame Player API, Playwright; uma linha na Central.

## Restrições globais

- Especificação: `docs/superpowers/specs/2026-12-22-etapa-7d-modo-descanso-novo-design.md`, parte 7d-3.
- Repositório público: nada de chave, título ouvido de verdade ou dado pessoal em código, teste ou registro.
- Chave da API: criada pelo Pedro, limitada à YouTube Data API, cifrada com DPAPI, enviada só a `https://www.googleapis.com` no cabeçalho `X-Goog-Api-Key`, nunca no endereço nem ao celular.
- Vídeo só com 15 min ou mais. Aceite: palavras do título batem **e** diferença de duração de até 60 s. Na dúvida, capa.
- Correção acima de 0,4 s, no máximo uma a cada 5 s; pausa e pulo valem na hora.
- Nada por cima do player (regra do YouTube): ele encolhe para dar lugar às informações.
- Interface, testes e commits em português; código em inglês; avisos são erros; sem travessões. O app Android continua na versão 5.

## Medido nos dois celulares em 22/12/2026, antes deste plano

| | A54 | A12 |
| --- | --- | --- |
| Começa sozinho, mudo, sem toque | sim, em 2,3 s | sim, em 4,6 s |
| Atraso do vídeo depois de um pulo de 15 s | 0,76 a 0,98 s | 0,77 a 0,80 s |
| Pausar / voltar | 0,02 / 0,30 s | 0,08 / 0,34 s |
| Velocidade pedida 1,5x | 1,50x | 1,50x |
| Variação do relógio do player | até 4 ms | até 6 ms |

Consequências: o salto mira cerca de 0,8 s à frente e aprende o valor de cada aparelho; cada salto mostra o título e os ícones do YouTube por uns segundos, então corrigir pouco importa. `pointer-events: none` no player deixa o toque chegar à página, sem nada por cima. A busca tem 100 chamadas por dia de graça (documentação do Google, lida em 22/12/2026), por isso cada episódio é procurado uma vez e guardado.

---

### Tarefa 1: escolher o vídeo e falar com a API

**Arquivos:** criar `windows/src/TelaDois.Core/Video/Podcast/{VideoMatcher,YouTubeClient}.cs`; testes em `windows/tests/TelaDois.Core.Tests/Podcast/`.

**Produz:** `VideoCandidate(Id, ChannelId, Title, Duration)`; `VideoMatcher.Pick(title, duration, candidates) → VideoCandidate?`; `IVideoSearch.SearchAsync(key, title, ct) → SearchReply(SearchOutcome, IReadOnlyList<VideoCandidate>)`, com `SearchOutcome { Ok, BadKey, Quota, Unavailable }`.

- [ ] **Passo 1: testes que falham**

```csharp
public class VideoMatcherTests
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);
    private static VideoCandidate V(string id, string title, double extraSeconds = 0, string channel = "canal") =>
        new(id, channel, title, Hour + TimeSpan.FromSeconds(extraSeconds));
    private static string? Pick(string title, params VideoCandidate[] all) => VideoMatcher.Pick(title, Hour, all)?.Id;

    [Fact]
    public void Aceita_acento_pontuacao_e_nome_do_programa_a_mais() =>
        Assert.Equal("a", Pick("Ciência e Café: Ana Exemplo", V("a", "CIENCIA E CAFE - ANA EXEMPLO | Programa Fictício #12", -40)));

    [Fact]
    public void Recusa_duracao_diferente_outro_assunto_e_corte()
    {
        Assert.Null(Pick("Ciência e Café: Ana Exemplo", V("a", "Ciência e Café: Ana Exemplo", 61)));
        Assert.Null(Pick("Ciência e Café: Ana Exemplo", V("a", "Receita de bolo com Ana")));
        Assert.Null(VideoMatcher.Pick("Ciência e Café", TimeSpan.FromMinutes(14), [new("a", "c", "Ciência e Café", TimeSpan.FromMinutes(14))]));
    }

    [Fact]
    public void Numero_de_episodio_diferente_recusa()
    {
        Assert.Null(Pick("Programa Fictício #12 Ana Exemplo", V("a", "Programa Fictício #13 Ana Exemplo")));
        Assert.Equal("b", Pick("Programa Fictício #12 Ana Exemplo", V("a", "Programa Fictício #13 Ana Exemplo"), V("b", "Programa Fictício #12 Ana Exemplo", 5)));
    }

    [Fact]
    public void Entre_dois_escolhe_o_titulo_mais_parecido_e_na_duvida_nenhum()
    {
        Assert.Equal("b", Pick("Ciência e Café: Ana Exemplo", V("a", "Ciência, Ana Exemplo", 1), V("b", "Ciência e Café: Ana Exemplo", 9)));
        Assert.Null(Pick("Ciência e Café: Ana Exemplo", V("a", "Ciência e Café: Ana Exemplo", 1, "x"), V("b", "Ciência e Café: Ana Exemplo", 2, "y")));
    }
}
```

`YouTubeClientTests`, com `HttpMessageHandler` falso: a busca leva `type=video`, `videoEmbeddable=true`, `maxResults=10` e o título escapado, com a chave só no cabeçalho; a segunda chamada (`videos`, `part=snippet,contentDetails,status`) traz as durações (`PT1H26M6S`, `PT45M`, `P1DT2H`) e descarta `embeddable: false` e `privacyStatus` privado; busca vazia não faz a segunda chamada; 400 com `API_KEY_INVALID` e 403 com `accessNotConfigured` viram `BadKey`; 403 com `quotaExceeded` ou `rateLimitExceeded` e 429 viram `Quota`; 500, JSON inválido, sem rede e mais de 1 MB viram `Unavailable`.

- [ ] **Passo 2:** `dotnet test tests/TelaDois.Core.Tests -c Release --filter "FullyQualifiedName~.Podcast."`. Esperado: não compila.
- [ ] **Passo 3: código**

```csharp
// VideoMatcher.cs
public sealed record VideoCandidate(string Id, string ChannelId, string Title, TimeSpan Duration);

/// <summary>Decide se um vídeo do YouTube é o episódio que o PC está tocando. Na dúvida, nenhum.</summary>
public static partial class VideoMatcher
{
    public static readonly TimeSpan MinDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MaxDifference = TimeSpan.FromSeconds(60);
    private const double MinScore = 0.6;

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();

    public static VideoCandidate? Pick(string title, TimeSpan duration, IReadOnlyList<VideoCandidate> candidates)
    {
        if (duration < MinDuration)
        {
            return null;
        }
        var wanted = Words(title);
        var ranked = candidates
            .Select(c => (Video: c, Score: Score(wanted, Words(c.Title)), Difference: (c.Duration - duration).Duration()))
            .Where(c => c.Score >= MinScore && c.Difference <= MaxDifference)
            .OrderByDescending(c => c.Score).ThenBy(c => c.Difference)
            .ToList();
        if (ranked.Count == 0)
        {
            return null;
        }
        // Cópias iguais em canais diferentes: não dá para saber qual é a do programa.
        var twin = ranked.Skip(1).Any(c => c.Video.ChannelId != ranked[0].Video.ChannelId && c.Score == ranked[0].Score
            && (c.Difference - ranked[0].Difference).Duration() <= TimeSpan.FromSeconds(2));
        return twin ? null : ranked[0].Video;
    }

    /// <summary>Parte das palavras do episódio que está no vídeo; números de episódio diferentes zeram.</summary>
    private static double Score(HashSet<string> wanted, HashSet<string> found)
    {
        var numbers = wanted.Where(IsNumber).ToList();
        if (wanted.Count < 2 || (numbers.Count > 0 && found.Any(IsNumber) && !numbers.Any(found.Contains)))
        {
            return 0;
        }
        return (double)wanted.Count(found.Contains) / wanted.Count;
    }

    private static bool IsNumber(string word) => word.All(char.IsAsciiDigit);

    /// <summary>Sem acento, em minúsculas; palavras de uma ou duas letras não contam, números contam.</summary>
    private static HashSet<string> Words(string text)
    {
        var plain = string.Concat(text.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        return [.. Word().Matches(plain.ToLowerInvariant()).Select(m => m.Value).Where(w => w.Length > 2 || IsNumber(w))];
    }
}
```

`YouTubeClient`: `HttpClient` sem redirecionamento, sem cookies, 15 s, `MaxResponseContentBufferSize` de 1 MB e endereço fixo `https://www.googleapis.com/youtube/v3/`. Duas chamadas:

```csharp
$"search?part=snippet&type=video&videoEmbeddable=true&maxResults=10&fields=items(id/videoId)&q={Uri.EscapeDataString(title.Length > 200 ? title[..200] : title)}"
$"videos?part=snippet,contentDetails,status&fields=items(id,snippet(title,channelId),contentDetails/duration,status(embeddable,privacyStatus))&id={Uri.EscapeDataString(string.Join(',', ids))}"
```

A duração vem de `XmlConvert.ToTimeSpan`. O erro é lido em `error.errors[].reason` e `error.details[].reason`: `keyInvalid`, `API_KEY_INVALID`, `accessNotConfigured`, `SERVICE_DISABLED`, `API_KEY_SERVICE_BLOCKED` → `BadKey`; `quotaExceeded`, `rateLimitExceeded`, `RATE_LIMIT_EXCEEDED` ou 429 → `Quota`; o resto → `Unavailable`. Só lança por cancelamento de quem chama.

- [ ] **Passo 4:** repetir o teste. Esperado: tudo passa.
- [ ] **Passo 5:** commit `feat: acha no YouTube o episódio que está tocando`.

### Tarefa 2: `VideoHub`, memória e protocolo

**Arquivos:** criar `windows/src/TelaDois.Core/Video/Podcast/{VideoHub,VideoMemory}.cs`; modificar `Panel/{PanelProtocol,PanelServer}.cs`; testes.

**Consome:** `MediaHub`, `IVideoSearch`, `VideoMatcher`. **Produz:** `VideoHub(media, search, settings, memory, log, time)` com `Snapshot() → PodcastVideo?`, `Changed`, `Problem → SearchOutcome?`, `SetOffset(videoId, ms)`, `Restart()`, `RunAsync(ct)`; `IVideoSettings { bool Enabled; string? Key; }`; `PodcastVideo(Title, VideoId, OffsetMs)`.

Mensagens: PC → celular `{"type":"video","title","id","offsetMs"}`, ou `{"type":"video","id":null}`. Celular → PC `{"type":"videoOffset","id","ms"}` (múltiplo de 500, de -600000 a 600000) e `{"type":"videoDiff","ms"}` (só para o registro, no máximo uma linha a cada 10 s).

- [ ] **Passo 1: testes que falham**, com fonte de mídia, busca e relógio falsos:
  - episódio de 1 h: uma busca, `Changed`, vídeo certo; `Changed` da mídia por pausa, posição ou capa não busca de novo;
  - música de 4 min, opção desligada ou sem chave: nenhuma busca;
  - trocar de episódio durante a busca: a resposta velha é descartada e o vídeo antigo some na hora;
  - o mesmo episódio depois de reabrir vem da memória, sem busca; "não achei" vale 24 h;
  - `Unavailable` tenta de novo em 5 min só se o episódio ainda toca; `Quota` para até a próxima meia-noite do Pacífico (fuso `America/Los_Angeles`); `BadKey` para até `Restart()`;
  - ajuste salvo por vídeo e sugerido ao próximo vídeo novo do mesmo canal; ajuste para um vídeo que não é o atual é ignorado;
  - registro sem título, id nem chave;
  - arquivo de memória estragado vira memória vazia; mais de 500 episódios apaga os mais antigos;
  - protocolo: os três formatos, com valores fora do limite, texto no lugar de número e id que não tem 11 caracteres recusados;
  - `PanelServer`: ao conectar chegam `hello`, `media`, `day` e `video`; sem hub, nada muda.
- [ ] **Passo 2:** rodar e ver falhar.
- [ ] **Passo 3: código**

```csharp
// VideoMemory.cs: %LOCALAPPDATA%\TelaDois\videos.json. O episódio é um SHA-256 de título, artista e duração:
// o arquivo não mostra o que a pessoa ouve.
public sealed class VideoMemory(string? path, Action<string> log)
{
    public const int MaxEpisodes = 500;
    public sealed record Entry(string? VideoId, string? ChannelId, DateTimeOffset At);
    private sealed class Data
    {
        public Dictionary<string, Entry> Episodes { get; set; } = [];
        public Dictionary<string, int> VideoOffsets { get; set; } = [];
        public Dictionary<string, int> ChannelOffsets { get; set; } = [];
    }

    public static string KeyFor(MediaState media) => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes($"{media.Title}\n{media.Artist}\n{(long)media.Duration.TotalSeconds}")));

    public Entry? Find(string key);                               // null = nunca procurado
    public void Remember(string key, VideoCandidate? video, DateTimeOffset now);
    public int OffsetFor(string videoId, string? channelId);      // do vídeo; senão, do canal; senão, 0
    public void SetOffset(string videoId, string? channelId, int ms);
}
```

Carrega uma vez; grava em arquivo temporário e troca com `File.Move(..., overwrite: true)`; falha de disco vai ao registro e a memória segue na RAM; tudo sob uma trava.

```csharp
// VideoHub.cs (núcleo)
/// <summary>Um laço só: acorda quando o episódio muda e procura no máximo um por vez.</summary>
public async Task RunAsync(CancellationToken ct)
{
    _media.Changed += OnMedia;
    try
    {
        OnMedia();
        while (true)
        {
            await _wake.WaitAsync(ct);
            await LookUpAsync(ct);
        }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
    }
    finally
    {
        _media.Changed -= OnMedia;
    }
}

private void OnMedia()
{
    var state = _media.Snapshot().State;
    var key = _settings.Enabled && !string.IsNullOrEmpty(_settings.Key) && state.Duration >= VideoMatcher.MinDuration ? VideoMemory.KeyFor(state) : null;
    var cleared = false;
    lock (_gate)
    {
        if (key == _episodeKey)
        {
            return;
        }
        (_episodeKey, _episode) = (key, state);
        cleared = _current is not null;
        (_current, _channel) = (null, null);
    }
    if (cleared)
    {
        Changed?.Invoke();
    }
    if (key is not null)
    {
        Wake();
    }
}
```

`LookUpAsync`: copia chave e episódio sob a trava; consulta a memória (um "não achei" vale 24 h); senão, com `_blockedUntil` no passado, chama a busca. `Ok` → `VideoMatcher.Pick` e `Remember`. `Unavailable` → agenda `Wake()` em 5 min por `_time.CreateTimer`, guardando só o último. `Quota` e `BadKey` → `_blockedUntil`. Publica só se `_episodeKey` ainda for o mesmo, sempre fora da trava. `_wake` é `SemaphoreSlim(0)`, solto só quando está em 0. Qualquer outra exceção vai ao registro pelo tipo e o laço continua.

`PanelServer` ganha `VideoHub? video = null` como último parâmetro, assinado e solto como o `DayHub`, com envio `SendAsync(() => PanelProtocol.Video(_video.Snapshot()))`. A leitura tenta `ParseCommand`, depois `ParseVideoOffset` e `ParseVideoDiff`.

- [ ] **Passo 4:** testes dos três e suíte inteira. Esperado: tudo passa, 0 avisos.
- [ ] **Passo 5:** commit `feat: o painel recebe o vídeo do episódio`.

### Tarefa 3: regra da sincronia

**Arquivos:** criar `web/app/js/sync.js`; teste `web/tests/unit/sync.test.js`.

**Produz:** `createSync({ lead, onLead }) → { step(input) → null | { seekTo } | { play: true } | { pause: true }, reset() }`, com `input = { now, target, current, wantPlaying, state, rate }` (segundos; `now` em ms; `state` do YouTube: 1 tocando, 2 pausado, 3 carregando).

- [ ] **Passo 1: teste que falha.** Um player simulado (salto leva `delay` s, relógio próprio, passo de 250 ms) prova:
  - `delay` 0,8 e 2,0: depois de no máximo três saltos, erro de até 0,4 s, e daí nenhum salto em 10 min;
  - dez pulos de 15 s seguidos, um por segundo: termina com erro de até 0,4 s em 10 s;
  - pausa de 30 min e volta: erro de até 0,4 s;
  - velocidade 1,5x: idem;
  - oscilação de ±0,3 s na posição do PC: nenhum salto;
  - diferença constante de 0,6 s: saltos separados por 5 s ou mais;
  - salto que não pega (anúncio): depois de três seguidos, espera 30 s;
  - pausado e fora do lugar: um salto, sem tocar.
- [ ] **Passo 2:** `npm run test:unit`. Esperado: falha.
- [ ] **Passo 3: código**

```js
// Mantém o vídeo do celular junto do áudio do PC. Só decide; quem mexe no player é o video.js.
const TOLERANCE = 0.4;
const JUMP = 3;            // acima disso foi um pulo da pessoa: vale na hora
const MIN_GAP = 5_000;
const SETTLE = 800;        // depois de voltar a tocar, o relógio do player leva um instante para firmar
const GIVE_UP = 3;
const BACK_OFF = 30_000;

export function createSync({ lead = 0.8, onLead = () => {} } = {}) {
  let lastSeek = -Infinity;
  let playingSince = null;
  let measuring = false;   // houve um salto e o resultado dele ainda não foi medido
  let misses = 0;

  function step({ now, target, current, wantPlaying, state, rate }) {
    if (!wantPlaying) {
      playingSince = null;
      if (state === 1) return { pause: true };
      if (state === 2 && Math.abs(target - current) > TOLERANCE && now - lastSeek > 1_000) {
        lastSeek = now;
        measuring = false;
        return { seekTo: target };
      }
      return null;
    }
    if (state === 3 && now - lastSeek < 10_000) { playingSince = null; return null; }
    if (state !== 1) { playingSince = null; return { play: true }; }
    playingSince ??= now;
    if (now - playingSince < SETTLE) return null;
    const behind = target - current;
    if (measuring) {
      measuring = false;
      if (Math.abs(behind) < JUMP) {
        lead = Math.min(3, Math.max(0, lead + (behind / rate) * 0.7));
        onLead(lead);
        misses = Math.abs(behind) <= TOLERANCE ? 0 : misses + 1;
      } else misses += 1;
    }
    if (Math.abs(behind) <= TOLERANCE) { misses = 0; return null; }
    const gap = misses >= GIVE_UP ? BACK_OFF : Math.abs(behind) > JUMP ? 1_000 : MIN_GAP;
    if (now - lastSeek < gap) return null;
    lastSeek = now;
    playingSince = null;
    measuring = true;
    return { seekTo: target + lead * rate };
  }

  return { step, reset() { lastSeek = -Infinity; playingSince = null; measuring = false; misses = 0; } };
}
```

- [ ] **Passo 4:** `npm run test:unit`. Esperado: tudo passa.
- [ ] **Passo 5:** commit `feat: regra de sincronia do vídeo`.

### Tarefa 4: o vídeo na página Música

**Arquivos:** criar `web/app/js/video.js`; modificar `web/app/{index.html,styles.css,sw.js}`, `web/app/js/{main,music,pages,dim}.js`, `web/tests/e2e/fake-pc.js`; criar `web/tests/e2e/{video.spec.js,fake-youtube.js}`.

**Consome:** `createSync`. **Produz:** `startVideo($, { send, position, isShown, onActive }) → { onMessage, onOnline, onPage }`; `startMusic(...)` devolve também `position()` (`{ title, seconds, playing, rate } | null`); `startPages($, { onChange })`; `startDim($, …) → { hold(on) }`.

- [ ] **Passo 1: testes que falham.** `fake-youtube.js` responde a `https://www.youtube.com/iframe_api` por `page.route` com um `YT.Player` falso, movido por `Date.now()`, com atraso de salto de 0,8 s, e guarda as chamadas em `window.__yt`. Casos, em 832x384 e 753x339:
  - com vídeo: player visível, sem corte (proporção 16:9), mudo, três botões à direita que não o cobrem; sem vídeo: capa como hoje;
  - o player só é criado quando a página Música aparece; ao sair dela, pausa; ao voltar, acerta a posição;
  - pausa, pulo de 15 s e velocidade do PC chegam ao player;
  - tocar no vídeo encolhe e mostra título, tempo, faixa anterior e próxima e o ajuste; volta sozinho 8 s depois do último toque;
  - "+0,5 s" manda `videoOffset` 500, o player acompanha e o texto diz "Vídeo +0,5 s";
  - troca de episódio: capa na hora, sem mostrar o vídeo anterior;
  - erro 101, 150 ou 153, vídeo removido (100), script que não carrega, autoplay barrado: capa;
  - PC passa do fim do vídeo: capa; voltou para dentro: vídeo;
  - tela não apaga com o vídeo tocando; pausado, apaga no tempo normal; ao voltar a tocar, acende;
  - PC cai: player destruído, só o relógio.
- [ ] **Passo 2:** rodar e ver falhar.
- [ ] **Passo 3: código**

```js
// video.js
import { createSync } from './sync.js';

const API = 'https://www.youtube.com/iframe_api';
const LEAD_KEY = 'teladois.video.lead';
const DETAIL_MS = 8_000;
const RETRY_MS = 60_000;

let apiReady = null;
const loadApi = () => (apiReady ??= new Promise((resolve, reject) => {
  window.onYouTubeIframeAPIReady = () => resolve(window.YT);
  const script = Object.assign(document.createElement('script'), { src: API });
  script.onerror = () => { script.remove(); apiReady = null; reject(new Error('sem internet')); };
  document.head.append(script);
}));

// Vídeo do podcast no lugar da capa. Mudo: o som é o do PC.
export function startVideo($, { send, position, isShown, onActive }) {
  let video = null;        // { id, title, offsetMs }
  let player = null;
  let playerId = '';
  let ready = false;
  let creating = false;
  let failedId = '';
  let failedAt = 0;
  let detailTimer = null;
  let reportedAt = 0;
  const savedLead = Number(localStorage.getItem(LEAD_KEY));
  const sync = createSync({ lead: savedLead > 0 && savedLead <= 3 ? savedLead : 0.8, onLead: (v) => localStorage.setItem(LEAD_KEY, v.toFixed(2)) });

  const destroy = () => {
    player?.destroy();
    player = null;
    playerId = '';
    ready = false;
    $('video').replaceChildren();
    sync.reset();
  };
  const fail = () => { failedId = playerId; failedAt = Date.now(); destroy(); show(false); };

  function show(on) {
    if (document.body.classList.toggle('has-video', on)) return;
    detail(false);
    onActive(false);
  }

  function detail(on) {
    clearTimeout(detailTimer);
    document.body.classList.toggle('is-video-detail', on);
    if (on) detailTimer = setTimeout(() => detail(false), DETAIL_MS);
  }

  async function create(id) {
    creating = true;
    playerId = id;
    try {
      const YT = await loadApi();
      if (video?.id !== id) return;
      const slot = document.createElement('div');
      $('video').replaceChildren(slot);
      player = new YT.Player(slot, {
        videoId: id,
        playerVars: { autoplay: 1, mute: 1, controls: 0, playsinline: 1, rel: 0, disablekb: 1, fs: 0, iv_load_policy: 3, start: Math.max(0, Math.floor(wanted() ?? 0)), origin: location.origin },
        events: {
          onReady: () => { ready = true; player.mute(); },
          onError: () => fail(),
          onAutoplayBlocked: () => fail(),
        },
      });
    } catch { fail(); } finally { creating = false; }
  }

  // Onde o vídeo deveria estar, em segundos; null quando o PC não está nesse episódio.
  function wanted() {
    const now = position();
    return video && now && now.title === video.title ? now.seconds + video.offsetMs / 1000 : null;
  }

  function tick() {
    const target = wanted();
    if (target === null) { if (player) destroy(); show(false); return; }
    if (!isShown()) { if (ready && player.getPlayerState() === 1) player.pauseVideo(); onActive(false); return; }
    if (playerId !== video.id && player) destroy();
    if (!player) {
      const waiting = failedId === video.id && Date.now() - failedAt < RETRY_MS;
      if (!creating && !waiting) create(video.id);
      return;
    }
    if (!ready) return;
    const { playing, rate } = position();
    const length = player.getDuration();
    const inside = target >= 0 && (!length || target < length - 1);
    show(inside);
    onActive(inside && playing);
    if (player.getPlaybackRate() !== rate) player.setPlaybackRate(rate);
    if (!player.isMuted()) player.mute();
    const current = player.getCurrentTime();
    const action = sync.step({ now: Date.now(), target: inside ? target : Math.max(0, Math.min(target, length - 1)), current, wantPlaying: playing && inside, state: player.getPlayerState(), rate });
    if (action?.play) player.playVideo();
    if (action?.pause) player.pauseVideo();
    if (action?.seekTo !== undefined) player.seekTo(action.seekTo, true);
    if (!action && playing && inside && player.getPlayerState() === 1 && Date.now() - reportedAt > 10_000) {
      reportedAt = Date.now();
      send({ type: 'videoDiff', ms: Math.round((current - target) * 1000) });
    }
  }

  function renderOffset() {
    const s = (video?.offsetMs ?? 0) / 1000;
    $('video-offset').textContent = s === 0 ? 'Vídeo no tempo' : `Vídeo ${s > 0 ? '+' : '-'}${Math.abs(s).toFixed(1).replace('.', ',')} s`;
  }

  $('video').addEventListener('click', () => detail(!document.body.classList.contains('is-video-detail')));
  document.addEventListener('pointerup', () => { if (document.body.classList.contains('is-video-detail')) detail(true); });
  document.addEventListener('click', (e) => {
    const step = Number(e.target.closest('[data-offset]')?.dataset.offset);
    if (!step || !video) return;
    video.offsetMs = Math.max(-600_000, Math.min(600_000, video.offsetMs + step));
    renderOffset();
    send({ type: 'videoOffset', id: video.id, ms: video.offsetMs });
    tick();
  });
  setInterval(tick, 250);

  return {
    onMessage(msg) {
      if (msg.type !== 'video') return;
      video = msg.id ? { id: msg.id, title: msg.title, offsetMs: msg.offsetMs ?? 0 } : null;
      renderOffset();
      tick();
    },
    onOnline(online) { if (!online) { video = null; tick(); } },
    onPage: tick,
  };
}
```

`index.html`, dentro de `.page-music` e antes da capa: `<div class="video" data-testid="video" role="button" aria-label="Mostrar título, tempo e ajuste do vídeo"></div>`; no fim de `.music-info`: `<div class="video-sync"><button type="button" data-offset="-500" aria-label="Atrasar o vídeo meio segundo">-0,5 s</button><span data-testid="video-offset"></span><button type="button" data-offset="500" aria-label="Adiantar o vídeo meio segundo">+0,5 s</button></div>`.

`styles.css`:

```css
/* ---------- Vídeo do podcast: nada fica por cima do player ---------- */
/* Enquanto carrega, o player já tem tamanho mas não aparece: a capa continua na tela. */
.video { position: absolute; left: 0; top: 0; width: min(100dvh * 16 / 9, 100vw - 34dvh); height: 100dvh; visibility: hidden; display: grid; place-items: center; background: #000; }
.video iframe { width: 100%; height: auto; aspect-ratio: 16 / 9; border: 0; pointer-events: none; }
.video-sync { display: none; }
.has-video .cover { display: none; }
.has-video .video { position: static; width: auto; visibility: visible; }
.has-video .page-music { grid-template-columns: min(100dvh * 16 / 9, 100vw - 34dvh) minmax(0, 1fr); }
.has-video .music-info { padding-block: 8dvh; padding-left: 2vw; padding-right: max(env(safe-area-inset-right), 2vw); }
.has-video .controls { flex: 1; flex-direction: column; margin: 0; }
.has-video:not(.is-video-detail) :is(.track, .progress, [data-action="prev"], [data-action="next"]) { display: none; }
.is-video-detail .page-music { grid-template-columns: 50vw minmax(0, 1fr); }
.is-video-detail .controls { flex: none; flex-direction: row; }
.is-video-detail .ctrl { width: 13dvh; }
.is-video-detail .track-title { font-size: 7.5dvh; }
.is-video-detail .video-sync { display: flex; align-items: center; justify-content: space-between; font-size: 5dvh; color: var(--muted); }
.video-sync button { min-width: 64px; min-height: 48px; border-radius: 24px; background: #1c1c1e; color: var(--ink); font-size: 5dvh; }
```

`.has-video` só entra quando o player está pronto e o alvo cabe no vídeo. `dim.js`: `hold(true)` acende e suspende o tempo; `hold(false)` volta a contar; repetir o mesmo valor não faz nada. `sw.js`: `teladois-web-4` com `js/sync.js` e `js/video.js`; o que é do YouTube não passa pelo cache, porque é de outra origem.

- [ ] **Passo 4:** `npm run test:unit`, `npx playwright test --repeat-each 3` e fotos nos dois tamanhos. Esperado: tudo passa, sem corte.
- [ ] **Passo 5:** commit `feat: vídeo do podcast no lugar da capa`.

### Tarefa 5: chave e opção na janela do PC

**Arquivos:** modificar `windows/src/TelaDois.Tray/{DpapiZeniteStore,DayWindow,TrayContext,TraySettings}.cs`; criar `windows/src/TelaDois.Tray/{DpapiFile,VideoSettings}.cs`; na Central, `tvcast/panel/web/index.html`.

**Consome:** `IVideoSettings`, `VideoHub.Restart()`, `VideoHub.Problem`.

- [ ] **Passo 1:** `DpapiFile(name, purpose)` com `Read`, `Write` e `Delete`, tirado de `DpapiZeniteStore`, que passa a usá-lo com o mesmo arquivo e propósito (o código já conectado continua valendo). A chave do YouTube fica em `youtube.bin`.
- [ ] **Passo 2:** `TraySettings.PodcastVideo` (padrão desligado) e `VideoSettings : IVideoSettings`, que lê os dois uma vez e atualiza ao salvar.
- [ ] **Passo 3:** segunda parte da janela "Painel do celular": caixa "Mostrar o vídeo do podcast (YouTube)", texto "O título do episódio é enviado ao Google para achar o vídeo.", campo mascarado da chave, "Salvar chave" e "Apagar chave". Salvar confere a chave com uma busca de verdade antes de guardar. Situações: "Sem chave.", "Funcionando.", "O Google recusou a chave. Confira se a YouTube Data API está ativada.", "As buscas de hoje acabaram. Volta amanhã.", "O YouTube não respondeu agora.".
- [ ] **Passo 4:** `TrayContext` cria o `VideoHub` junto do `MediaHub`, passa ao `PanelServer`, roda com `_cts` e espera ao sair.
- [ ] **Passo 5:** na Central, o botão "Compromissos do Zênite" passa a "Painel do celular"; `uv run pytest -q tests/test_panel.py`.
- [ ] **Passo 6:** montar, suíte inteira, foto da janela com chave inventada e conferência de que o código do Zênite já salvo abre com a versão nova. Commit nos dois repositórios.

### Tarefa 6: revisão final e uso real

- [ ] **Passo 1:** revisão única pelo `revisor-final` nos dois repositórios; conferir cada achado no código e corrigir os confirmados, com testes.
- [ ] **Passo 2 (o Pedro):** criar a chave no Google Cloud, seguindo um passo a passo: projeto, ativar "YouTube Data API v3", criar chave de API, restringir a essa API. Colar só na janela do TelaDois.
- [ ] **Passo 3 (OK do Pedro):** atualizar o TelaDois e a Central.
- [ ] **Passo 4: aceite da sincronia, com o Pedro dando play no Spotify.** Três podcasts com durações diferentes, um com o vídeo mais curto; cinco pontos em cada. Duas medidas em cada ponto: som do Spotify contra som do YouTube (o conteúdo está alinhado) e `videoDiff` dos dois celulares (o player está no lugar). A soma precisa ficar em até 0,5 s. Mais dez pulos seguidos, pausa longa e 1,5x.
- [ ] **Passo 5: peso no PC.** Processador e memória do TelaDois e do Spotify por 1 min com o vídeo ligado e 1 min desligado.
- [ ] **Passo 6:** temperatura e bateria dos dois celulares depois de 30 min de vídeo; tráfego estimado por hora.
- [ ] **Passo 7:** atualizar a especificação com os números e a nota do projeto.
