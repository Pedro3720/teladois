# Etapa 7d-1 (visual novo e pulo de 15 s): plano de implementação

> **Para quem executa:** use a skill `superpowers:executing-plans` e execute aqui no chat, tarefa por tarefa (modo misto do Pedro: sem subagentes, cada tarefa com seus testes e um commit). A revisão é uma só, no fim, pelo agente `revisor-final`. Os passos usam caixas (`- [ ]`).

**Objetivo:** o painel do celular mostra o relógio calmo inteiro, sem corte, e a música com capa na altura toda e botões de 15 s que funcionam no Spotify do Windows.

**Arquitetura:** o PC ganha dois comandos de mídia e o campo `canSeek`; a conta do pulo fica numa função pura do Core. O painel web troca marcação e estilos e perde a fonte embutida. O app Android ganha uma linha (`textZoom = 100`) e vira a versão 5.

**Tecnologias:** C#/.NET 10, xUnit; HTML, CSS e módulos ES, `node --test`, Playwright; Kotlin.

**Especificação:** `docs/superpowers/specs/2026-12-22-etapa-7d-modo-descanso-novo-design.md`, seções 2 e 3 (7d-1).

## Regras gerais

- Branch `etapa-7d-descanso`, criada de `etapa-7b-android-tela`.
- Português na interface, na documentação e nos commits; código em inglês. Nunca usar travessões.
- O repositório é público: nada de serial, caminho pessoal, tarefa ou compromisso de verdade.
- Avisos do C# são erros. Commit só com os testes da tarefa verdes, terminando com `Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>`, e `git push` logo depois.
- Fora desta parte: Meu dia, linha "Próximo" no relógio (7d-2) e vídeo (7d-3). Por isso as páginas aqui são Relógio e Música.

---

### Tarefa 1: o PC pula 15 segundos

**Arquivos:** criar `windows/src/TelaDois.Core/Media/MediaSeek.cs` e `windows/tests/TelaDois.Core.Tests/Media/MediaSeekTests.cs`; alterar `Media/MediaState.cs`, `Panel/PanelProtocol.cs`, `windows/src/TelaDois.Tray/WindowsMediaSource.cs` e `Panel/PanelProtocolTests.cs`.

**Produz:** `MediaCommand.Back15`, `MediaCommand.Forward15`; `MediaState.CanSeek`; `MediaSeek.Target(MediaState state, TimeSpan delta, DateTimeOffset now) -> TimeSpan`; no JSON, `canSeek` e as ações `back15` e `forward15`.

- [ ] **Passo 1: testes que falham.** `MediaSeekTests.cs`:

```csharp
using TelaDois.Core.Media;

namespace TelaDois.Core.Tests.Media;

public class MediaSeekTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(15);

    private static MediaState At(int seconds, MediaPlayback playback = MediaPlayback.Playing) =>
        new(playback, "Episódio", "", "Spotify", TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(600), T0, null, CanSeek: true);

    [Fact]
    public void Tocando_conta_o_tempo_que_passou_desde_a_leitura() =>
        Assert.Equal(TimeSpan.FromSeconds(119), MediaSeek.Target(At(100), Step, T0.AddSeconds(4)));

    [Fact]
    public void Pausado_parte_da_posicao_parada() =>
        Assert.Equal(TimeSpan.FromSeconds(85), MediaSeek.Target(At(100, MediaPlayback.Paused), -Step, T0.AddMinutes(5)));

    [Fact]
    public void Nao_passa_do_comeco() => Assert.Equal(TimeSpan.Zero, MediaSeek.Target(At(6), -Step, T0));

    [Fact]
    public void Para_um_segundo_antes_do_fim_para_nao_trocar_de_faixa() =>
        Assert.Equal(TimeSpan.FromSeconds(599), MediaSeek.Target(At(590), Step, T0));

    [Fact]
    public void No_ultimo_segundo_avancar_nao_volta() =>
        Assert.Equal(TimeSpan.FromSeconds(599.5), MediaSeek.Target(At(599), Step, T0.AddSeconds(0.5)));
}
```

Em `PanelProtocolTests.cs`, some à teoria das ações as linhas `[InlineData("""{"type":"cmd","action":"back15"}""", MediaCommand.Back15)]` e `[InlineData("""{"type":"cmd","action":"forward15"}""", MediaCommand.Forward15)]`, renomeie-a para `ParseCommand_aceita_as_acoes_conhecidas` e acrescente:

```csharp
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Media_diz_se_o_tocador_aceita_mudar_a_posicao(bool canSeek)
    {
        var state = Playing(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(214)) with { CanSeek = canSeek };
        using var doc = JsonDocument.Parse(PanelProtocol.Media(state, "", T0));
        Assert.Equal(canSeek, doc.RootElement.GetProperty("canSeek").GetBoolean());
    }
```

- [ ] **Passo 2: ver falhar.** `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter "FullyQualifiedName~MediaSeek|FullyQualifiedName~PanelProtocol"`. Esperado: não compila (`MediaSeek`, `CanSeek`, `Back15` não existem).

- [ ] **Passo 3: implementar.** Em `MediaState.cs`, some `Back15,` e `Forward15,` ao enum e `bool CanSeek = false` como último parâmetro do registro. `MediaSeek.cs`:

```csharp
namespace TelaDois.Core.Media;

/// <summary>A conta do pulo de 15 s: parte da posição de agora e fica dentro da faixa.</summary>
public static class MediaSeek
{
    public static readonly TimeSpan Step = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan EndMargin = TimeSpan.FromSeconds(1);

    public static TimeSpan Target(MediaState state, TimeSpan delta, DateTimeOffset now)
    {
        var position = state.Position;
        if (state.Playback == MediaPlayback.Playing && state.PositionAt != DateTimeOffset.MinValue)
        {
            position += now - state.PositionAt;
        }
        var target = position + delta;
        var last = state.Duration - EndMargin;
        if (delta > TimeSpan.Zero && target > last)
        {
            // Chegar ao fim trocaria de faixa; quem já está no último segundo fica onde está.
            target = position > last ? position : last;
        }
        return target < TimeSpan.Zero ? TimeSpan.Zero : target;
    }
}
```

Em `PanelProtocol.cs`: `["canSeek"] = state.CanSeek,` depois de `durationMs`; `"back15" => MediaCommand.Back15,` e `"forward15" => MediaCommand.Forward15,` no `switch`; atualizar o comentário das ações.

Em `WindowsMediaSource.cs`, guarde `var info = session.GetPlaybackInfo();` no começo da leitura (o `switch` passa a usar `info.PlaybackStatus`), passe `CanSeek: info.Controls.IsPlaybackPositionEnabled && timeline.EndTime > timeline.StartTime` ao `MediaState` e troque o `switch` do envio:

```csharp
            MediaCommand.Back15 => await SeekAsync(session, -MediaSeek.Step),
            MediaCommand.Forward15 => await SeekAsync(session, MediaSeek.Step),
```

```csharp
    private async Task<bool> SeekAsync(GlobalSystemMediaTransportControlsSession session, TimeSpan delta)
    {
        var state = _current;
        if (!state.CanSeek)
        {
            return false;
        }
        var now = DateTimeOffset.UtcNow;
        var target = MediaSeek.Target(state, delta, now);
        if (!await session.TryChangePlaybackPositionAsync((session.GetTimelineProperties().StartTime + target).Ticks))
        {
            return false;
        }
        // O Windows avisa a posição nova com atraso: sem isto, dois toques rápidos pulariam 15 s em vez de 30.
        _current = state with { Position = target, PositionAt = now };
        Changed?.Invoke(_current);
        return true;
    }
```

- [ ] **Passo 4:** testes da tarefa verdes, `dotnet build windows/TelaDois.sln -c Release` sem avisos, commit `feat: o painel pode pular 15 segundos para frente e para trás` e push.

### Tarefa 2: o painel novo

**Arquivos:** `web/app/index.html`, `styles.css`, `sw.js`, `js/{main,clock,format,battery,music}.js`; `web/tests/unit/format.test.js`, `web/tests/e2e/{painel,musica,offline}.spec.js`, `fake-pc.js`; apagar `web/app/fonts/`.

**Usa:** `canSeek`, `back15` e `forward15` da Tarefa 1.

- [ ] **Passo 1: testes que falham.**

`format.test.js`: troque a importação e o teste de `formatWeekday` por:

```js
test('formatDate por extenso, sem "-feira"', () => {
  assert.equal(formatDate(new Date(2026, 11, 22)), 'Terça, 22 de dezembro');
  assert.equal(formatDate(new Date(2026, 9, 18)), 'Domingo, 18 de outubro');
});
```

`fake-pc.js`: `canSeek: true,` depois de `durationMs: 214_000,`.

`painel.spec.js`: no primeiro teste, `weekday` e `day` viram `await expect(page.getByTestId('date')).toHaveText('Quarta, 14 de outubro');`. Na bateria, `57` e `60` viram `57%` e `60%`, e a medida do raio compara com `battery-ring`. Tire a linha do `mini-player` do teste sem PC. Troque o teste de sobreposição por:

```js
for (const [name, viewport] of [['A54', { width: 832, height: 384 }], ['A12', { width: 753, height: 339 }]]) {
  test(`relógio inteiro na tela do ${name}`, async ({ page }) => {
    await page.setViewportSize(viewport);
    await fakeBattery(page, 1, true);
    await open(page);
    const box = (id) => page.getByTestId(id).boundingBox();
    const [clock, date, battery] = [await box('clock'), await box('date'), await box('battery')];
    for (const b of [clock, date, battery]) {
      expect(b.x).toBeGreaterThanOrEqual(0);
      expect(b.y).toBeGreaterThanOrEqual(0);
      expect(b.x + b.width).toBeLessThanOrEqual(viewport.width);
      expect(b.y + b.height).toBeLessThanOrEqual(viewport.height);
    }
    expect(date.y + date.height).toBeLessThanOrEqual(clock.y);
    expect(date.x + date.width).toBeLessThan(battery.x);
    expect(clock.width).toBeGreaterThan(viewport.width * 0.5);
    expect(await page.getByTestId('clock').evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(true);
  });
}
```

`musica.spec.js`: tire as conferências do mini player; onde `mini-title` servia para esperar o estado, use `track-title`; o teste do mini player perde o clique e usa `showMusic`. Some:

```js
test('os cinco botões mandam a ação certa', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await showMusic(page);
  for (const id of ['btn-prev', 'btn-back15', 'btn-toggle', 'btn-forward15', 'btn-next']) await page.getByTestId(id).click();
  await expect.poll(() => pc.received.map((m) => m.action)).toEqual(['prev', 'back15', 'toggle', 'forward15', 'next']);
});

test('sem poder mudar a posição os botões de 15 s somem', async ({ page }) => {
  pc.state = playing({ canSeek: false });
  await open(page);
  await showMusic(page);
  await expect(page.getByTestId('btn-next')).toBeVisible();
  await expect(page.getByTestId('btn-back15')).toBeHidden();
  await expect(page.getByTestId('btn-forward15')).toBeHidden();
});

test('título longo de podcast não empurra os botões para fora', async ({ page }) => {
  pc.state = playing({ title: 'Um episódio de exemplo com um título muito comprido que não cabe em duas linhas de jeito nenhum', artist: '' });
  await open(page);
  await showMusic(page);
  const vp = page.viewportSize();
  const cover = await page.getByTestId('cover').boundingBox();
  expect(Math.round(cover.height)).toBe(vp.height);
  for (const id of ['track-title', 'btn-prev', 'btn-back15', 'btn-toggle', 'btn-forward15', 'btn-next', 'progress']) {
    const b = await page.getByTestId(id).boundingBox();
    expect(b.x).toBeGreaterThanOrEqual(cover.x + cover.width);
    expect(b.x + b.width).toBeLessThanOrEqual(vp.width);
    expect(b.y).toBeGreaterThanOrEqual(0);
    expect(b.y + b.height).toBeLessThanOrEqual(vp.height);
  }
  const back = await page.getByTestId('btn-back15').boundingBox();
  expect(Math.min(back.width, back.height)).toBeGreaterThanOrEqual(48);
});

test('toque com a tela preta só acorda, sem mandar comando', async ({ page }) => {
  pc.state = playing();
  await open(page, '&dim=1');
  await showMusic(page);
  await expect.poll(() => page.evaluate(() => document.body.classList.contains('is-dimmed'))).toBe(true);
  const box = await page.getByTestId('btn-next').boundingBox();
  await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2);
  expect(await page.evaluate(() => document.body.classList.contains('is-dimmed'))).toBe(false);
  expect(pc.received).toEqual([]);
});
```

O último substitui "toque com a tela preta não aciona o mini player", e o dos cinco botões substitui "botões mandam comandos ao PC". Em `offline.spec.js`, tire a conferência da fonte.

- [ ] **Passo 2: ver falhar.** Em `web/`: `npm run test:unit` e `npm run test:e2e`. Esperado: falhas por `formatDate`, `date`, `btn-back15` e capa menor que a tela.

- [ ] **Passo 3: scripts.** `format.js`, no lugar de `weekdayFmt` e `formatWeekday`:

```js
const weekdayFmt = new Intl.DateTimeFormat('pt-BR', { weekday: 'long' });
const dayFmt = new Intl.DateTimeFormat('pt-BR', { day: 'numeric', month: 'long' });

export function formatDate(date) {
  const weekday = weekdayFmt.format(date).replace('-feira', '');
  return `${weekday[0].toUpperCase()}${weekday.slice(1)}, ${dayFmt.format(date)}`;
}
```

`clock.js`: importa `formatDate`; as linhas de `weekday` e `day` viram `$('date').textContent = formatDate(now);`. `battery.js`: `textContent` vira `` `${pct}%` ``. `main.js`: apaga o ouvinte de `go-music` e ajusta o comentário. `music.js`: `ACTIONS = ['toggle', 'next', 'prev', 'back15', 'forward15']`; apaga as linhas do mini player, `root`, `--cover-a`, `--cover-b` e `coverColors`; em `onMessage`, some `canSeek: msg.canSeek === true`; em `render`, `for (const id of ['btn-back15', 'btn-forward15']) $(id).hidden = !(has && media.canSeek);`.

`sw.js`: `VERSION = 'teladois-web-2'` e sem o arquivo da fonte. Apague `web/app/fonts/` e o `preload` do `index.html`.

- [ ] **Passo 4: marcação.** No `index.html`, a página do relógio:

```html
      <section class="page page-clock" aria-label="Relógio" data-testid="page-clock">
        <header class="top">
          <p class="date"><span data-testid="date"></span><span class="temp" data-testid="temp" hidden></span></p>
          <div class="battery" data-testid="battery" role="img" aria-label="Bateria" hidden>
            <svg class="battery-ring" data-testid="battery-ring" viewBox="0 0 44 44" aria-hidden="true">
              <circle class="battery-track" cx="22" cy="22" r="19"/>
              <circle class="battery-level" cx="22" cy="22" r="19" pathLength="100" data-testid="battery-level"/>
              <path class="battery-bolt" data-testid="battery-bolt" d="M24.5 10 14 24.5h7L19.5 34 30 19.5h-7z"/>
            </svg>
            <span data-testid="battery-pct"></span>
          </div>
        </header>
        <div class="clock" data-testid="clock" aria-live="off"><span data-testid="clock-hh">00</span>:<span data-testid="clock-mm">00</span></div>
      </section>
```

Na página de música sai `music-bg`; `.music-info` passa a ter o bloco de título (`<div class="track">` com título, artista e "Nada tocando no PC"), `.controls` e `.progress`. Os botões de 15 s entram dos dois lados do botão central:

```html
            <button type="button" class="ctrl" data-action="back15" data-testid="btn-back15" aria-label="Voltar 15 segundos" hidden>
              <svg class="icon-15" viewBox="0 0 24 24" aria-hidden="true"><g transform="matrix(-1 0 0 1 24 0)"><path class="arc" d="M12 4.2a8.6 8.6 0 1 0 8.6 8.6"/><path d="M11.6.9v6.6L16.4 4.2z"/></g><text x="12" y="15.9">15</text></svg>
            </button>
```

```html
            <button type="button" class="ctrl" data-action="forward15" data-testid="btn-forward15" aria-label="Avançar 15 segundos" hidden>
              <svg class="icon-15" viewBox="0 0 24 24" aria-hidden="true"><path class="arc" d="M12 4.2a8.6 8.6 0 1 0 8.6 8.6"/><path d="M11.6.9v6.6L16.4 4.2z"/><text x="12" y="15.9">15</text></svg>
            </button>
```

- [ ] **Passo 5: estilos.** Em `styles.css`, saem `@font-face`, `--clock`, `--font-clock`, `--cover-a`, `--cover-b`, o mini player, `.music-bg` e as regras antigas do relógio e da bateria. `:root` ganha `--accent: #7fa9f2;` (foco do teclado) e `--font-ui: system-ui, sans-serif;`. No lugar:

```css
/* ---------- Relógio ---------- */
.page-clock {
  display: grid;
  grid-template-rows: auto 1fr;
  padding: max(env(safe-area-inset-top), 9dvh) max(env(safe-area-inset-right), 6.5vw) 9dvh max(env(safe-area-inset-left), 6.5vw);
}
.top { display: flex; align-items: center; justify-content: space-between; gap: 4vw; font-size: 6.4dvh; font-weight: 600; line-height: 1.2; }
.date { margin: 0; white-space: nowrap; }
.temp { margin-left: 1em; color: var(--muted); }
.battery { display: flex; align-items: center; gap: .4em; font-variant-numeric: tabular-nums; }
.battery-ring { width: 9dvh; height: 9dvh; }
.battery-track, .battery-level { fill: none; stroke-width: 4; }
.battery-track { stroke: var(--track); }
.battery-level {
  stroke: var(--battery); stroke-linecap: round; stroke-dasharray: 0 100;
  transform: rotate(-90deg); transform-origin: center; transition: stroke-dasharray .6s ease;
}
.battery-bolt { fill: var(--battery); display: none; }
.battery.is-charging .battery-bolt { display: block; }
.clock {
  align-self: center; justify-self: start;
  /* Limitado pela largura e pela altura: nunca corta. */
  font-size: min(29vw, 63dvh); font-weight: 600; line-height: 1; letter-spacing: -.045em;
  font-variant-numeric: tabular-nums; white-space: nowrap;
}

/* ---------- Música ---------- */
.page-music { display: grid; grid-template-columns: 100dvh minmax(0, 1fr); padding: 0; }
.cover { height: 100dvh; display: grid; place-items: center; background: #1c1c1e center / cover no-repeat; }
.cover-mark { font-size: 30dvh; color: var(--muted); }
.music-info {
  display: flex; flex-direction: column; justify-content: space-between; min-width: 0;
  padding: 11dvh max(env(safe-area-inset-right), 5vw) 11dvh 4.5vw;
}
.track-title, .track-artist, .music-empty { margin: 0; }
.track-title {
  font-size: 10.5dvh; font-weight: 650; line-height: 1.12; letter-spacing: -.02em;
  display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 2; overflow: hidden;
}
.track-artist { margin-top: 1.5dvh; font-size: 6.2dvh; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.music-empty { font-size: 7dvh; font-weight: 600; color: var(--muted); }
.controls { display: flex; align-items: center; justify-content: space-between; margin: 0 -2vw; }
.ctrl { display: grid; place-items: center; width: 15dvh; height: 15dvh; min-width: 48px; min-height: 48px; border-radius: 50%; }
.ctrl svg { width: 9dvh; height: auto; fill: var(--ink); }
.ctrl .icon-15 { width: 13dvh; }
.icon-15 .arc { fill: none; stroke: var(--ink); stroke-width: 1.8; stroke-linecap: round; }
.icon-15 text { font-size: 7.6px; font-weight: 700; text-anchor: middle; }
.ctrl:active { background: rgba(255, 255, 255, .12); }
.progress-track { height: 1.2dvh; border-radius: 1dvh; background: rgba(255, 255, 255, .19); overflow: hidden; }
.progress-fill { height: 100%; width: 0; background: var(--ink); border-radius: inherit; }
.progress-times { display: flex; justify-content: space-between; margin-top: 2.5dvh; font-size: 5dvh; color: var(--muted); font-variant-numeric: tabular-nums; }
[hidden] { display: none !important; }
```

Continuam as regras de páginas, pontos, tela preta, sem PC, retrato, ícones de tocar e pausar e movimento reduzido (sem a parte das barrinhas).

- [ ] **Passo 6:** testes unitários e de tela verdes; olhar capturas em 832x384 e 753x339: relógio, música com capa, título longo e "Nada tocando no PC". Comparar com a prévia aprovada. Atualizar `docs/design/tokens.md`. Commit `feat: relógio calmo e música com capa inteira no painel do celular` e push.

### Tarefa 3: a letra grande do Android não corta mais

**Arquivos:** `android/src/app/teladois/MainActivity.kt`, `android/versao.txt`.

- [ ] **Passo 1:** antes da mudança, com o app v4 e a letra em 150%, capturar a tela do A54 e do A12 para comprovar o corte e a causa.
- [ ] **Passo 2:** em `createPanel()`, depois de `allowContentAccess`:

```kotlin
        // A letra grande do Android aumentaria só os textos do painel e cortaria o relógio: ele já é feito para ler de longe.
        settings.textZoom = 100
```

`android/versao.txt` vira `5`.
- [ ] **Passo 3:** commit `fix: a letra grande do Android não corta mais o relógio`, push e esperar o `android-build` verde.

### Tarefa 4: usar de verdade

- [ ] **Passo 1:** suíte inteira do PC e do painel verde.
- [ ] **Passo 2, com autorização do Pedro:** baixar o artefato `TelaDois-apk`, assinar com `tools/android/assinar.sh`, publicar o TelaDois no PC e instalar a versão 5 nos dois celulares.
- [ ] **Passo 3:** capturar as telas dos dois com a letra em 150%. Aceite: hora, data e bateria inteiras.
- [ ] **Passo 4, com o Pedro:** com um podcast tocando no Spotify, avançar e voltar 15 s pelo celular, dois toques seguidos (30 s), pausar, trocar de faixa.
- [ ] **Passo 5:** atualizar `CLAUDE.md`, commit e push.

### Tarefa 5: revisão final (obrigatória)

- [ ] **Passo 1:** agente `revisor-final` com o repositório, o commit base da branch e este plano.
- [ ] **Passo 2:** conferir cada achado no código, corrigir os confirmados com teste, suíte verde, commit e push. Se mudar o app, subir a versão e repetir a Tarefa 4.
- [ ] **Passo 3:** nota `Projetos/TelaDois.md` do cofre. Juntar à main só com o OK do Pedro.
