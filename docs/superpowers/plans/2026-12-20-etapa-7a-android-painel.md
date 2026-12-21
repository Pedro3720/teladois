# Etapa 7a: painel fixo no Android, plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** o Modo Descanso do TelaDois roda no Chrome do Android como app instalado, servido pelo TelaDois.exe pelo cabo (`adb reverse`), com música do Windows e funcionando offline.

**Architecture:** pasta `web/` com o app web (em `web/app/`) e seus testes (Node e Playwright). No PC, `TelaDois.Core` ganha `Media/` (estado da mídia e hub), `Panel/` (protocolo JSON e `HttpListener` com WebSocket em `localhost:7101`) e `Android/` (localizar o adb, acompanhar aparelhos pelo servidor do ADB, rodar `reverse`). `TelaDois.Tray` implementa a mídia com o GSMTC do Windows e liga tudo.

**Tech Stack:** HTML, CSS e JS puro (módulos ES), service worker, Playwright 1.64.1 (Chromium), `ws` 8; C# .NET 10, `HttpListener`, `System.Net.WebSockets`, xUnit 2.9.3, `Microsoft.Extensions.TimeProvider.Testing`; WinRT `Windows.Media.Control` (TFM `net10.0-windows10.0.19041.0`).

Especificação: `docs/superpowers/specs/2026-12-20-etapa-7a-android-painel-design.md`.

## Global Constraints

- Porta do painel: **7101**; o servidor escuta só em `http://localhost:7101/`.
- O app web fica em `web/app/` (a especificação diz `web/`; `web/app/` separa o que vai para o celular do que é teste).
- Mensagens: `{"type":"hello","version":1}`, `{"type":"media","state":"playing|paused|none",...}`, `{"type":"cmd","action":"toggle|next|prev"}`, exatamente como na seção 3 da especificação.
- Capa acima de 2 MB não é entregue (`coverId` vazio).
- PC manda `media` a cada mudança e a cada 5 s enquanto toca.
- Reconexão do celular: 1 s, 2 s, 5 s e depois a cada 5 s.
- Tela preta após 60 s sem toque (fade 1,2 s); toque com a tela preta não aciona botões.
- `prototype/` não muda.
- Textos para o usuário em português do Brasil, **sem travessões** (— ou –) em nenhum texto novo, inclusive código e comentários.
- Avisos do compilador são erros (`Directory.Build.props`). Nada de editar arquivos com `Get-Content`/`Set-Content`.
- Commits terminam com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Neste repositório, `graphify` = `uv tool run --from graphifyy python -m graphify`; consultar antes de explorar código e rodar `graphify update .` no fim de cada tarefa que mudar código.

## Mapa de arquivos

| Arquivo | Papel |
|---|---|
| `web/package.json`, `web/serve.mjs`, `web/playwright.config.js` | Ferramentas e servidor estático de teste |
| `web/app/index.html`, `web/app/styles.css`, `web/app/manifest.webmanifest`, `web/app/sw.js` | App web |
| `web/app/js/{format,clock,weather,battery,dim,music,main}.js` | Módulos do app |
| `web/app/fonts/sofia-sans-extra-condensed-800.woff2`, `web/app/fonts/OFL.txt`, `web/app/icons/icon-{192,512}.png` | Recursos offline |
| `web/tests/unit/format.test.js` | Testes Node |
| `web/tests/e2e/{painel,musica,offline}.spec.js`, `web/tests/e2e/fake-pc.js` | Testes Playwright |
| `windows/src/TelaDois.Core/Media/{MediaState,MediaHub}.cs` | Estado da mídia e hub |
| `windows/src/TelaDois.Core/Panel/{PanelProtocol,PanelServer}.cs` | Protocolo e servidor |
| `windows/src/TelaDois.Core/Android/{AdbLocator,AdbServerClient,AdbRunner,AdbBridge,AndroidStatus}.cs` | Ponte com o ADB |
| `windows/src/TelaDois.Tray/WindowsMediaSource.cs` | GSMTC |
| `windows/src/TelaDois.Tray/{TrayContext,TraySettings}.cs`, `TelaDois.Tray.csproj` | Integração |
| `windows/tests/TelaDois.Core.Tests/{Media,Panel,Android}/*.cs`, `Fakes/{FakeMediaSource,FakeAdbServer,FakeAdbRunner}.cs` | Testes xUnit |
| `.github/workflows/web-test.yml` | CI do app web |

---

### Task 1: base do app web e funções puras

**Files:**
- Create: `web/package.json`, `web/.gitignore`, `web/serve.mjs`, `web/app/js/format.js`, `web/tests/unit/format.test.js`

**Interfaces:**
- Produces (`web/app/js/format.js`): `pad2(n) -> string`, `formatClock(date) -> {hh, mm}`, `formatWeekday(date) -> "QUA."`, `formatTrackTime(ms) -> "m:ss"`, `RECONNECT_DELAYS_MS = [1000, 2000, 5000]`, `reconnectDelay(attempt) -> ms`, `currentPosition(media, receivedAt, now) -> ms`.

- [ ] **Step 1: criar `web/package.json`**

```json
{
  "name": "teladois-web",
  "private": true,
  "type": "module",
  "scripts": {
    "serve": "node serve.mjs 5180",
    "test:unit": "node --test tests/unit/",
    "test:e2e": "playwright test"
  },
  "devDependencies": {
    "@playwright/test": "1.64.1",
    "ws": "^8.18.0"
  }
}
```

`web/.gitignore`:
```
node_modules/
test-results/
playwright-report/
```

- [ ] **Step 2: escrever o teste que falha (`web/tests/unit/format.test.js`)**

```js
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { pad2, formatClock, formatWeekday, formatTrackTime, reconnectDelay, currentPosition } from '../../app/js/format.js';

test('pad2 completa com zero', () => {
  assert.equal(pad2(3), '03');
  assert.equal(pad2(12), '12');
});

test('formatClock devolve hora e minuto com dois dígitos', () => {
  assert.deepEqual(formatClock(new Date(2026, 9, 14, 9, 5)), { hh: '09', mm: '05' });
});

test('formatWeekday em maiúsculas com ponto', () => {
  assert.equal(formatWeekday(new Date(2026, 9, 14)), 'QUA.');
  assert.equal(formatWeekday(new Date(2026, 9, 18)), 'DOM.');
});

test('formatTrackTime em m:ss e nunca negativo', () => {
  assert.equal(formatTrackTime(0), '0:00');
  assert.equal(formatTrackTime(97_400), '1:37');
  assert.equal(formatTrackTime(-500), '0:00');
});

test('reconnectDelay segue 1 s, 2 s, 5 s e fica em 5 s', () => {
  assert.deepEqual([0, 1, 2, 3, 10].map(reconnectDelay), [1000, 2000, 5000, 5000, 5000]);
});

test('currentPosition anda só tocando e para na duração', () => {
  const playing = { state: 'playing', positionMs: 10_000, durationMs: 12_000 };
  assert.equal(currentPosition(playing, 1000, 2500), 11_500);
  assert.equal(currentPosition(playing, 1000, 9000), 12_000);
  const paused = { ...playing, state: 'paused' };
  assert.equal(currentPosition(paused, 1000, 9000), 10_000);
  const noDuration = { state: 'playing', positionMs: 1000, durationMs: 0 };
  assert.equal(currentPosition(noDuration, 0, 500), 1500);
});
```

- [ ] **Step 3: rodar e ver falhar**

Run: `cd web && node --test tests/unit/`
Expected: FAIL com `Cannot find module ... format.js`.

- [ ] **Step 4: implementar `web/app/js/format.js`**

```js
// Funções puras do painel (testadas em Node, sem DOM).
export const pad2 = (n) => String(n).padStart(2, '0');

export function formatClock(date) {
  return { hh: pad2(date.getHours()), mm: pad2(date.getMinutes()) };
}

const weekdayFmt = new Intl.DateTimeFormat('pt-BR', { weekday: 'short' });

export function formatWeekday(date) {
  return weekdayFmt.format(date).toUpperCase().replace(/\.?$/, '.');
}

export function formatTrackTime(ms) {
  const s = Math.max(0, Math.floor(ms / 1000));
  return `${Math.floor(s / 60)}:${pad2(s % 60)}`;
}

export const RECONNECT_DELAYS_MS = [1000, 2000, 5000];

export function reconnectDelay(attempt) {
  return RECONNECT_DELAYS_MS[Math.min(attempt, RECONNECT_DELAYS_MS.length - 1)];
}

// Posição da música agora, a partir da última mensagem do PC.
export function currentPosition(media, receivedAt, now) {
  const limit = media.durationMs > 0 ? media.durationMs : Infinity;
  if (media.state !== 'playing') return Math.min(media.positionMs, limit);
  return Math.min(media.positionMs + (now - receivedAt), limit);
}
```

- [ ] **Step 5: criar `web/serve.mjs`** (servidor estático de teste, serve `web/app/`)

```js
// Servidor estático para ver o painel e rodar os testes: node serve.mjs [porta]
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { extname, join, normalize, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('./app/', import.meta.url));
const PORT = Number(process.argv[2]) || 5180;
const TYPES = {
  '.html': 'text/html; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.webmanifest': 'application/manifest+json',
  '.png': 'image/png',
  '.woff2': 'font/woff2',
  '.txt': 'text/plain; charset=utf-8',
};

createServer(async (req, res) => {
  const path = decodeURIComponent(new URL(req.url, 'http://localhost').pathname);
  const file = normalize(join(ROOT, path === '/' ? 'index.html' : path));
  if (!file.startsWith(ROOT.endsWith(sep) ? ROOT : ROOT + sep)) { res.writeHead(403).end(); return; }
  try {
    const body = await readFile(file);
    res.writeHead(200, { 'Content-Type': TYPES[extname(file)] ?? 'application/octet-stream', 'Cache-Control': 'no-cache' });
    res.end(body);
  } catch {
    res.writeHead(404).end('não encontrado');
  }
}).listen(PORT, '127.0.0.1', () => console.log(`painel em http://127.0.0.1:${PORT}`));
```

- [ ] **Step 6: instalar e rodar**

Run: `cd web && npm install && node --test tests/unit/`
Expected: 6 testes `ok`, gera `web/package-lock.json`.

- [ ] **Step 7: commit**

```bash
git add web/package.json web/package-lock.json web/.gitignore web/serve.mjs web/app/js/format.js web/tests/unit/format.test.js
git commit -m "feat(web): base do painel Android e funções puras com testes"
```

---

### Task 2: painel (relógio, clima, bateria, tela preta) com Playwright

**Files:**
- Create: `web/app/index.html`, `web/app/styles.css`, `web/app/manifest.webmanifest`, `web/app/js/{clock,weather,battery,dim,main}.js`, `web/app/fonts/sofia-sans-extra-condensed-800.woff2`, `web/app/fonts/OFL.txt`, `web/app/icons/icon-192.png`, `web/app/icons/icon-512.png`, `web/playwright.config.js`, `web/tests/e2e/painel.spec.js`

**Interfaces:**
- Consumes: `formatClock`, `formatWeekday` (Task 1).
- Produces: `startClock($)`, `startWeather($, { fixedTemp })`, `startBattery($)`, `startDim($, { seconds })`; `main.js` lê `?dim`, `?temp`, `?ws`, `?sw=0` e importa `startMusic` de `./music.js` (Task 3 cria; nesta tarefa um `music.js` mínimo exporta `startMusic() {}`). `data-testid` usados pelas tarefas seguintes: `pages`, `clock-hh`, `clock-mm`, `weekday`, `day`, `temp`, `battery`, `battery-level`, `battery-pct`, `battery-bolt`, `mini-player`, `mini-title`, `mini-artist`, `page-music`, `cover`, `track-title`, `track-artist`, `music-empty`, `btn-prev`, `btn-toggle`, `btn-next`, `progress`, `progress-fill`, `elapsed`, `remaining`, `dim`.

- [ ] **Step 1: fonte e ícones**

Fonte (OFL) pela API do Google Fonts, subconjunto latino:
```bash
cd web/app && mkdir -p fonts icons
css=$(curl -s -A "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/159.0 Safari/537.36" "https://fonts.googleapis.com/css2?family=Sofia+Sans+Extra+Condensed:wght@800&display=swap")
url=$(echo "$css" | awk '/\/\* latin \*\//{f=1} f && /src: url/{match($0,/https:[^)]+\.woff2/); print substr($0,RSTART,RLENGTH); exit}')
curl -s -o fonts/sofia-sans-extra-condensed-800.woff2 "$url"
curl -s -o fonts/OFL.txt https://raw.githubusercontent.com/lettersoup/Sofia-Sans/master/OFL.txt
```
Conferir: `file fonts/sofia-sans-extra-condensed-800.woff2` (Web Open Font Format 2) e `head -3 fonts/OFL.txt` (Copyright ... Sofia Sans). Se o `OFL.txt` vier 404, copiar o texto da licença OFL 1.1 de `installer/terceiros/` não serve: baixar de `https://openfontlicense.org/documents/OFL.txt` e acrescentar no topo `Copyright 2019 The Sofia Sans Project Authors (https://github.com/lettersoup/Sofia-Sans)`.

Ícones a partir de `docs/design/icone-1024.png`:
```bash
cd ../.. && uv run --no-project --with pillow python -c "
from PIL import Image
im = Image.open('docs/design/icone-1024.png').convert('RGB')
for s in (192, 512):
    im.resize((s, s), Image.LANCZOS).save(f'web/app/icons/icon-{s}.png', optimize=True)
"
```

- [ ] **Step 2: `web/app/manifest.webmanifest`**

```json
{
  "name": "TelaDois",
  "short_name": "TelaDois",
  "lang": "pt-BR",
  "start_url": "./",
  "scope": "./",
  "display": "fullscreen",
  "orientation": "landscape",
  "background_color": "#000000",
  "theme_color": "#000000",
  "icons": [
    { "src": "icons/icon-192.png", "sizes": "192x192", "type": "image/png" },
    { "src": "icons/icon-512.png", "sizes": "512x512", "type": "image/png" },
    { "src": "icons/icon-512.png", "sizes": "512x512", "type": "image/png", "purpose": "maskable" }
  ]
}
```

- [ ] **Step 3: `web/app/index.html`**

```html
<!doctype html>
<html lang="pt-BR">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=1, user-scalable=no, viewport-fit=cover">
  <meta name="theme-color" content="#000000">
  <title>TelaDois</title>
  <link rel="manifest" href="manifest.webmanifest">
  <link rel="icon" type="image/png" sizes="192x192" href="icons/icon-192.png">
  <link rel="preload" href="fonts/sofia-sans-extra-condensed-800.woff2" as="font" type="font/woff2" crossorigin>
  <link rel="stylesheet" href="styles.css">
</head>
<body class="is-offline">
  <main class="rest" data-testid="rest">
    <div class="pages" data-testid="pages">

      <section class="page page-clock" aria-label="Relógio" data-testid="page-clock">
        <div class="clock" data-testid="clock" aria-live="off">
          <span class="clock-hh" data-testid="clock-hh">00</span><span class="clock-colon">:</span><span class="clock-mm" data-testid="clock-mm">00</span>
        </div>

        <aside class="side">
          <div class="side-top">
            <div class="date-block">
              <p class="date"><span class="weekday" data-testid="weekday">QUA.</span>, <span data-testid="day">14</span></p>
              <p class="temp" data-testid="temp" hidden>--°C</p>
            </div>
            <div class="battery" data-testid="battery" role="img" aria-label="Bateria" hidden>
              <svg viewBox="0 0 44 44" aria-hidden="true">
                <circle class="battery-track" cx="22" cy="22" r="19"/>
                <circle class="battery-level" cx="22" cy="22" r="19" pathLength="100" data-testid="battery-level"/>
              </svg>
              <svg class="battery-bolt" data-testid="battery-bolt" viewBox="0 0 16 24" aria-hidden="true"><path d="M9 0 0 14h6l-1 10 9-14H8z"/></svg>
              <span class="battery-pct" data-testid="battery-pct">--</span>
            </div>
          </div>

          <button class="mini-player" type="button" data-testid="mini-player" data-action="go-music" hidden>
            <span class="mini-bars" aria-hidden="true"><i></i><i></i><i></i><i></i></span>
            <span class="mini-text">
              <span class="mini-title" data-testid="mini-title"></span>
              <span class="mini-artist" data-testid="mini-artist"></span>
            </span>
          </button>
        </aside>
      </section>

      <section class="page page-music" aria-label="Música" data-testid="page-music">
        <div class="music-bg" aria-hidden="true"></div>
        <div class="cover" data-testid="cover" aria-hidden="true"><span class="cover-mark">♪</span></div>
        <div class="music-info">
          <h2 class="track-title" data-testid="track-title"></h2>
          <p class="track-artist" data-testid="track-artist"></p>
          <p class="music-empty" data-testid="music-empty">Nada tocando no PC</p>
          <div class="controls">
            <button type="button" class="ctrl" data-action="prev" data-testid="btn-prev" aria-label="Música anterior">
              <svg viewBox="0 0 48 32" aria-hidden="true"><path d="M24 4 4 16l20 12zM46 4 26 16l20 12z"/></svg>
            </button>
            <button type="button" class="ctrl ctrl-main" data-action="toggle" data-testid="btn-toggle" aria-label="Pausar">
              <svg class="icon-pause" viewBox="0 0 32 40" aria-hidden="true"><rect x="2" y="2" width="10" height="36" rx="3"/><rect x="20" y="2" width="10" height="36" rx="3"/></svg>
              <svg class="icon-play" viewBox="0 0 32 40" aria-hidden="true"><path d="M4 3.5v33a2 2 0 0 0 3 1.7l25-16.5a2 2 0 0 0 0-3.4L7 1.8a2 2 0 0 0-3 1.7z"/></svg>
            </button>
            <button type="button" class="ctrl" data-action="next" data-testid="btn-next" aria-label="Próxima música">
              <svg viewBox="0 0 48 32" aria-hidden="true"><path d="M2 4l20 12L2 28zM24 4l20 12-20 12z"/></svg>
            </button>
          </div>
          <div class="progress" data-testid="progress" hidden>
            <div class="progress-track"><div class="progress-fill" data-testid="progress-fill"></div></div>
            <div class="progress-times"><span data-testid="elapsed">0:00</span><span data-testid="remaining">-0:00</span></div>
          </div>
        </div>
      </section>

    </div>

    <nav class="dots" aria-hidden="true">
      <span class="dot is-active" data-dot="0"></span><span class="dot" data-dot="1"></span>
    </nav>
  </main>

  <div class="dim" data-testid="dim" aria-hidden="true"></div>

  <div class="rotate" aria-hidden="true">
    <svg viewBox="0 0 64 64" aria-hidden="true"><rect x="20" y="6" width="24" height="44" rx="5"/><path d="M14 54c10 6 26 6 36 0m0 0-6-1m6 1-1-6"/></svg>
    <p>Vire o celular na horizontal</p>
  </div>

  <script type="module" src="js/main.js"></script>
</body>
</html>
```

- [ ] **Step 4: `web/app/styles.css`**

Copiar `prototype/styles.css` para `web/app/styles.css` (`cp prototype/styles.css web/app/styles.css`) e aplicar, com a ferramenta de edição:
1. Trocar o comentário da primeira linha por `/* TelaDois: painel fixo no Android (Modo Descanso web). Tokens em docs/design/tokens.md. */` (mantendo o restante do comentário de tokens).
2. Inserir antes de `:root {`:
```css
@font-face {
  font-family: "Sofia Sans Extra Condensed";
  font-weight: 800;
  font-style: normal;
  font-display: block;
  src: url("fonts/sofia-sans-extra-condensed-800.woff2") format("woff2");
}
```
3. Apagar o bloco inteiro de `/* ---------- Instruções iniciais ---------- */` até o fim da regra `.intro-start { ... }` (inclusive).
4. Acrescentar antes de `/* ---------- Retrato: pedir para girar ---------- */`:
```css
/* ---------- Android: estados vindos do PC ---------- */
.battery[hidden], .progress[hidden], .music-empty[hidden] { display: none; }
.battery-bolt {
  position: absolute; left: 50%; top: -1.6dvh;
  width: 4dvh; height: auto;
  transform: translateX(-50%);
  fill: var(--battery);
  display: none;
}
.battery.is-charging .battery-bolt { display: block; }
.cover.has-image { background-size: cover; background-position: center; }
.cover.has-image .cover-mark { display: none; }
.music-empty { margin: 0; font-size: 7dvh; font-weight: 600; color: rgba(245,245,247,.55); }
body:not(.has-media) .controls { visibility: hidden; }
/* Sem o PC: só o relógio. */
.is-offline .page-music, .is-offline .dots { display: none; }
```

- [ ] **Step 5: módulos `clock.js`, `weather.js`, `battery.js`, `dim.js`, `main.js` e `music.js` mínimo**

`web/app/js/clock.js`:
```js
import { formatClock, formatWeekday } from './format.js';

export function startClock($) {
  const render = () => {
    const now = new Date();
    const { hh, mm } = formatClock(now);
    $('clock-hh').textContent = hh;
    $('clock-mm').textContent = mm;
    $('weekday').textContent = formatWeekday(now);
    $('day').textContent = String(now.getDate());
  };
  render();
  setTimeout(() => { render(); setInterval(render, 1000); }, 1000 - (Date.now() % 1000));
}
```

`web/app/js/weather.js`:
```js
// Temperatura atual pela Open-Meteo (grátis, sem chave). Sem localização ou sem rede, fica escondida.
const REFRESH_MS = 30 * 60 * 1000;

export function startWeather($, { fixedTemp }) {
  const show = (celsius) => {
    const el = $('temp');
    el.textContent = `${Math.round(celsius)}°C`;
    el.hidden = false;
  };
  if (fixedTemp !== null && !Number.isNaN(fixedTemp)) { show(fixedTemp); return; }
  if (!('geolocation' in navigator)) return;
  const update = () => navigator.geolocation.getCurrentPosition(
    async ({ coords }) => {
      try {
        const url = `https://api.open-meteo.com/v1/forecast?latitude=${coords.latitude.toFixed(3)}&longitude=${coords.longitude.toFixed(3)}&current=temperature_2m`;
        const res = await fetch(url);
        if (!res.ok) return;
        show((await res.json()).current.temperature_2m);
      } catch { /* sem rede: continua como estava */ }
    },
    () => { /* localização negada: temperatura escondida */ },
    { maximumAge: REFRESH_MS, timeout: 15000 },
  );
  update();
  setInterval(update, REFRESH_MS);
}
```

`web/app/js/battery.js`:
```js
// Bateria real do celular (Battery Status API do Chrome). Sem a API, o anel fica escondido.
export async function startBattery($) {
  if (!navigator.getBattery) return;
  let battery;
  try { battery = await navigator.getBattery(); } catch { return; }
  const render = () => {
    const pct = Math.round(battery.level * 100);
    const el = $('battery');
    $('battery-level').style.strokeDasharray = `${pct} 100`;
    $('battery-pct').textContent = String(pct);
    el.classList.toggle('is-charging', battery.charging);
    el.setAttribute('aria-label', `Bateria ${pct}%${battery.charging ? ', carregando' : ''}`);
    el.hidden = false;
  };
  render();
  battery.addEventListener('levelchange', render);
  battery.addEventListener('chargingchange', render);
}
```

`web/app/js/dim.js`:
```js
// Tela preta depois de um tempo sem toque; o toque com a tela preta só acorda.
export function startDim($, { seconds }) {
  const body = document.body;
  let timer = null;
  const isDimmed = () => body.classList.contains('is-dimmed');
  const arm = () => {
    clearTimeout(timer);
    timer = setTimeout(() => body.classList.add('is-dimmed'), seconds * 1000);
  };
  const wake = () => {
    body.classList.add('is-waking');
    body.classList.remove('is-dimmed');
    requestAnimationFrame(() => body.classList.remove('is-waking'));
    arm();
  };
  const keepScreenOn = async () => {
    try { await navigator.wakeLock?.request('screen'); } catch { /* sem Wake Lock: a tela segue a configuração do sistema */ }
  };

  document.addEventListener('pointerdown', () => { if (!isDimmed()) arm(); }, true);
  $('dim').addEventListener('click', (e) => { e.stopPropagation(); wake(); });
  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'visible') { keepScreenOn(); wake(); }
  });
  keepScreenOn();
  arm();
}
```

`web/app/js/music.js` (mínimo nesta tarefa; a Task 3 substitui):
```js
export function startMusic() {}
```

`web/app/js/main.js`:
```js
import { startClock } from './clock.js';
import { startWeather } from './weather.js';
import { startBattery } from './battery.js';
import { startDim } from './dim.js';
import { startMusic } from './music.js';

// Parâmetros para testes: ?dim=<s> ?temp=<°C> ?ws=<url> ?sw=0 (sem service worker)
const params = new URLSearchParams(location.search);
const $ = (id) => document.querySelector(`[data-testid="${id}"]`);

startClock($);
startWeather($, { fixedTemp: params.has('temp') ? Number(params.get('temp')) : null });
startBattery($);
startDim($, { seconds: Math.max(1, Number(params.get('dim')) || 60) });
startMusic($, { url: params.get('ws') || `ws://${location.host}/ws` });

// Páginas: pontos acompanham a rolagem; o mini player leva à música.
const pages = $('pages');
pages.addEventListener('scroll', () => {
  const i = Math.round(pages.scrollLeft / Math.max(1, pages.clientWidth));
  document.querySelectorAll('.dot').forEach((d) => d.classList.toggle('is-active', Number(d.dataset.dot) === i));
}, { passive: true });
document.addEventListener('click', (e) => {
  if (e.target.closest('[data-action="go-music"]')) pages.scrollTo({ left: pages.clientWidth, behavior: 'smooth' });
});

if ('serviceWorker' in navigator && params.get('sw') !== '0') {
  navigator.serviceWorker.register('sw.js').catch(() => { /* sem cache offline nesta abertura */ });
}
```

- [ ] **Step 6: `web/playwright.config.js`**

```js
import { defineConfig, devices } from '@playwright/test';

const PORT = 5181;

export default defineConfig({
  testDir: './tests/e2e',
  fullyParallel: true,
  reporter: [['list']],
  use: {
    baseURL: `http://127.0.0.1:${PORT}`,
    locale: 'pt-BR',
    timezoneId: 'America/Sao_Paulo',
  },
  // Galaxy A54 em paisagem: 1080x2340 com densidade 450 = 832x384 em CSS.
  projects: [{
    name: 'Galaxy A54 (paisagem)',
    use: {
      browserName: 'chromium',
      viewport: { width: 832, height: 384 },
      deviceScaleFactor: 2.8125,
      isMobile: true,
      hasTouch: true,
      userAgent: devices['Galaxy S9+'].userAgent,
    },
  }],
  webServer: {
    command: `node serve.mjs ${PORT}`,
    url: `http://127.0.0.1:${PORT}`,
    reuseExistingServer: true,
  },
});
```

- [ ] **Step 7: testes que falham (`web/tests/e2e/painel.spec.js`)**

```js
import { test, expect } from '@playwright/test';

// Quarta-feira, 14/10/2026, 10:51 em São Paulo.
const START = new Date('2026-10-14T10:51:30-03:00');

async function fakeBattery(page, level, charging) {
  await page.addInitScript(([lvl, chg]) => {
    const battery = new EventTarget();
    battery.level = lvl;
    battery.charging = chg;
    window.__battery = battery;
    navigator.getBattery = async () => battery;
  }, [level, charging]);
}

async function open(page, query = 'temp=23&sw=0&ws=ws://127.0.0.1:9/ws') {
  await page.clock.install({ time: new Date(START.getTime() - 60_000) });
  await page.clock.pauseAt(START);
  await page.goto(`/?${query}`);
  await page.evaluate(() => document.fonts.ready);
}

test('relógio mostra hora, dia da semana e temperatura', async ({ page }) => {
  await open(page);
  await expect(page.getByTestId('clock-hh')).toHaveText('10');
  await expect(page.getByTestId('clock-mm')).toHaveText('51');
  await expect(page.getByTestId('weekday')).toHaveText('QUA.');
  await expect(page.getByTestId('day')).toHaveText('14');
  await expect(page.getByTestId('temp')).toHaveText('23°C');
  await page.clock.runFor(31_000);
  await expect(page.getByTestId('clock-mm')).toHaveText('52');
});

test('relógio e coluna da direita cabem na tela sem se sobrepor', async ({ page }) => {
  await fakeBattery(page, 0.8, false);
  await open(page);
  const vp = page.viewportSize();
  const clock = await page.getByTestId('clock').boundingBox();
  const date = await page.getByTestId('weekday').boundingBox();
  const battery = await page.getByTestId('battery').boundingBox();
  for (const b of [clock, date, battery]) {
    expect(b.x).toBeGreaterThanOrEqual(0);
    expect(b.y).toBeGreaterThanOrEqual(0);
    expect(b.x + b.width).toBeLessThanOrEqual(vp.width);
    expect(b.y + b.height).toBeLessThanOrEqual(vp.height);
  }
  expect(clock.x + clock.width).toBeLessThan(date.x);
  expect(clock.height).toBeGreaterThan(vp.height * 0.6);
});

test('bateria mostra o nível real e o raio quando carrega', async ({ page }) => {
  await fakeBattery(page, 0.57, false);
  await open(page);
  await expect(page.getByTestId('battery-pct')).toHaveText('57');
  await expect(page.getByTestId('battery-bolt')).toBeHidden();
  await page.evaluate(() => { window.__battery.charging = true; window.__battery.dispatchEvent(new Event('chargingchange')); });
  await expect(page.getByTestId('battery-bolt')).toBeVisible();
  await page.evaluate(() => { window.__battery.level = 0.6; window.__battery.dispatchEvent(new Event('levelchange')); });
  await expect(page.getByTestId('battery-pct')).toHaveText('60');
});

test('sem a API de bateria o anel fica escondido', async ({ page }) => {
  await page.addInitScript(() => { delete Navigator.prototype.getBattery; });
  await open(page);
  await expect(page.getByTestId('battery')).toBeHidden();
});

test('escurece depois do tempo e um toque acorda', async ({ page }) => {
  await open(page, 'temp=23&sw=0&dim=5&ws=ws://127.0.0.1:9/ws');
  const dimmed = () => page.evaluate(() => document.body.classList.contains('is-dimmed'));
  await page.clock.runFor(4_000);
  expect(await dimmed()).toBe(false);
  await page.clock.runFor(1_500);
  expect(await dimmed()).toBe(true);
  await page.getByTestId('dim').click();
  expect(await dimmed()).toBe(false);
});

test('sem o PC só o relógio aparece', async ({ page }) => {
  await open(page);
  await expect(page.locator('body')).toHaveClass(/is-offline/);
  await expect(page.getByTestId('page-music')).toBeHidden();
  await expect(page.getByTestId('mini-player')).toBeHidden();
});
```

- [ ] **Step 8: rodar e ver falhar primeiro, depois passar**

Run (antes de criar os módulos da Step 5, para ver o vermelho): `cd web && npx playwright install chromium && npx playwright test tests/e2e/painel.spec.js`
Expected antes: FAIL (página sem os módulos). Depois de todos os arquivos desta tarefa: 6 passed.

- [ ] **Step 9: commit**

```bash
git add web/app web/playwright.config.js web/tests/e2e/painel.spec.js
git commit -m "feat(web): painel com relógio, clima, bateria real e tela preta, com testes Playwright"
```

---

### Task 3: música no painel (cliente do WebSocket)

**Files:**
- Modify: `web/app/js/music.js` (substituir inteiro)
- Create: `web/tests/e2e/fake-pc.js`, `web/tests/e2e/musica.spec.js`

**Interfaces:**
- Consumes: `currentPosition`, `formatTrackTime`, `reconnectDelay` (Task 1); `data-testid` da Task 2.
- Produces: `startMusic($, { url, coverUrl? })`; classes no `body`: `is-offline`, `has-media`, `is-paused`. Capa buscada em `media/capa?id=<coverId>` (relativo à página).

- [ ] **Step 1: PC falso (`web/tests/e2e/fake-pc.js`)**

```js
import { WebSocketServer } from 'ws';

// PC de mentira: manda hello e o último estado a cada conexão, guarda os comandos recebidos.
export async function startFakePc() {
  const wss = new WebSocketServer({ host: '127.0.0.1', port: 0 });
  await new Promise((resolve) => wss.once('listening', resolve));
  const sockets = new Set();
  const fake = {
    url: `ws://127.0.0.1:${wss.address().port}/ws`,
    received: [],
    state: null,
    connections: () => sockets.size,
    send(msg) {
      fake.state = msg;
      for (const s of sockets) s.send(JSON.stringify(msg));
    },
    dropAll() { for (const s of sockets) s.terminate(); },
    close: () => new Promise((resolve) => { for (const s of sockets) s.terminate(); wss.close(() => resolve()); }),
  };
  wss.on('connection', (ws) => {
    sockets.add(ws);
    ws.on('message', (data) => fake.received.push(JSON.parse(String(data))));
    ws.on('close', () => sockets.delete(ws));
    ws.send(JSON.stringify({ type: 'hello', version: 1 }));
    if (fake.state) ws.send(JSON.stringify(fake.state));
  });
  return fake;
}

export const playing = (extra = {}) => ({
  type: 'media', state: 'playing', title: 'Maré Alta', artist: 'Trio Litoral', app: 'Spotify',
  positionMs: 97_000, durationMs: 214_000, coverId: '', sentAt: Date.now(), ...extra,
});
```

- [ ] **Step 2: testes que falham (`web/tests/e2e/musica.spec.js`)**

```js
import { test, expect } from '@playwright/test';
import { startFakePc, playing } from './fake-pc.js';

let pc;
test.beforeEach(async () => { pc = await startFakePc(); });
test.afterEach(async () => { await pc.close(); });

const open = (page, extra = '') => page.goto(`/?temp=20&sw=0&ws=${encodeURIComponent(pc.url)}${extra}`);
const showMusic = (page) => page.getByTestId('pages').evaluate((el) => { el.style.scrollBehavior = 'auto'; el.scrollLeft = el.clientWidth; });

test('conecta ao PC e mostra "Nada tocando no PC"', async ({ page }) => {
  await open(page);
  await expect(page.locator('body')).not.toHaveClass(/is-offline/);
  await showMusic(page);
  await expect(page.getByTestId('music-empty')).toBeVisible();
  await expect(page.getByTestId('mini-player')).toBeHidden();
});

test('música tocando aparece no mini player e na página de música', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await expect(page.getByTestId('mini-title')).toHaveText('Maré Alta');
  await expect(page.getByTestId('mini-artist')).toHaveText('Trio Litoral');
  await page.getByTestId('mini-player').click();
  await expect.poll(() => page.getByTestId('pages').evaluate((el) => el.scrollLeft)).toBeGreaterThan(100);
  await expect(page.getByTestId('track-title')).toHaveText('Maré Alta');
  await expect(page.getByTestId('elapsed')).toHaveText(/1:3[7-9]/);
  await expect(page.getByTestId('remaining')).toHaveText(/-1:5\d|-2:0\d/);
  await expect(page.getByTestId('music-empty')).toBeHidden();
});

test('pausado esconde o mini player e mostra o botão de tocar', async ({ page }) => {
  pc.state = playing({ state: 'paused' });
  await open(page);
  await showMusic(page);
  await expect(page.getByTestId('track-title')).toHaveText('Maré Alta');
  await expect(page.getByTestId('mini-player')).toBeHidden();
  await expect(page.getByTestId('btn-toggle')).toHaveAttribute('aria-label', 'Tocar');
});

test('sem duração a barra de progresso some', async ({ page }) => {
  pc.state = playing({ positionMs: 0, durationMs: 0 });
  await open(page);
  await showMusic(page);
  await expect(page.getByTestId('track-title')).toHaveText('Maré Alta');
  await expect(page.getByTestId('progress')).toBeHidden();
});

test('botões mandam comandos ao PC', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await showMusic(page);
  await page.getByTestId('btn-next').click();
  await page.getByTestId('btn-toggle').click();
  await page.getByTestId('btn-prev').click();
  await expect.poll(() => pc.received.map((m) => m.action)).toEqual(['next', 'toggle', 'prev']);
  expect(pc.received.every((m) => m.type === 'cmd')).toBe(true);
});

test('mudança no PC atualiza o painel', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await expect(page.getByTestId('mini-title')).toHaveText('Maré Alta');
  pc.send(playing({ title: 'Café Coado', artist: 'Lúcia Dantas' }));
  await expect(page.getByTestId('mini-title')).toHaveText('Café Coado');
  pc.send({ type: 'media', state: 'none' });
  await expect(page.getByTestId('mini-player')).toBeHidden();
});

test('queda da conexão esconde a música e reconecta sozinho', async ({ page }) => {
  pc.state = playing();
  await open(page);
  await expect(page.getByTestId('mini-title')).toHaveText('Maré Alta');
  pc.dropAll();
  await expect(page.locator('body')).toHaveClass(/is-offline/);
  await expect(page.getByTestId('mini-player')).toBeHidden();
  await expect(page.locator('body')).not.toHaveClass(/is-offline/, { timeout: 4000 });
  await expect(page.getByTestId('mini-title')).toHaveText('Maré Alta');
});

test('toque com a tela preta não aciona o mini player', async ({ page }) => {
  pc.state = playing();
  await open(page, '&dim=1');
  await expect(page.getByTestId('mini-title')).toHaveText('Maré Alta');
  await expect.poll(() => page.evaluate(() => document.body.classList.contains('is-dimmed'))).toBe(true);
  const box = await page.getByTestId('mini-player').boundingBox();
  await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2);
  expect(await page.evaluate(() => document.body.classList.contains('is-dimmed'))).toBe(false);
  expect(await page.getByTestId('pages').evaluate((el) => el.scrollLeft)).toBe(0);
});
```

- [ ] **Step 3: rodar e ver falhar**

Run: `cd web && npx playwright test tests/e2e/musica.spec.js`
Expected: FAIL (o `music.js` mínimo não conecta).

- [ ] **Step 4: implementar `web/app/js/music.js`**

```js
import { currentPosition, formatTrackTime, reconnectDelay } from './format.js';

const ACTIONS = ['toggle', 'next', 'prev'];

// Música do PC pelo WebSocket do TelaDois.exe: estado, capa, botões e reconexão.
export function startMusic($, { url, coverUrl = (id) => `media/capa?id=${encodeURIComponent(id)}` }) {
  const body = document.body;
  const root = document.documentElement;
  let socket = null;
  let attempt = 0;
  let media = { state: 'none' };
  let receivedAt = 0;
  let coverId = '';

  const hasMedia = () => media.state === 'playing' || media.state === 'paused';

  function renderProgress() {
    const show = hasMedia() && media.durationMs > 0;
    $('progress').hidden = !show;
    if (!show) return;
    const pos = currentPosition(media, receivedAt, Date.now());
    $('progress-fill').style.width = `${(pos / media.durationMs) * 100}%`;
    $('elapsed').textContent = formatTrackTime(pos);
    $('remaining').textContent = `-${formatTrackTime(media.durationMs - pos)}`;
  }

  function render() {
    const playing = media.state === 'playing';
    const has = hasMedia();
    body.classList.toggle('has-media', has);
    body.classList.toggle('is-paused', media.state === 'paused');
    $('mini-player').hidden = !playing;
    $('music-empty').hidden = has;
    $('track-title').textContent = has ? media.title : '';
    $('track-artist').textContent = has ? media.artist : '';
    $('mini-title').textContent = has ? media.title : '';
    $('mini-artist').textContent = has ? media.artist : '';
    $('btn-toggle').setAttribute('aria-label', playing ? 'Pausar' : 'Tocar');
    renderProgress();
  }

  function applyCover(id) {
    if (id === coverId) return;
    coverId = id;
    const cover = $('cover');
    if (!id) {
      cover.style.backgroundImage = '';
      cover.classList.remove('has-image');
      root.style.removeProperty('--cover-a');
      root.style.removeProperty('--cover-b');
      return;
    }
    const img = new Image();
    img.onload = () => {
      if (coverId !== id) return;
      cover.style.backgroundImage = `url("${img.src}")`;
      cover.classList.add('has-image');
      const [a, b] = coverColors(img);
      root.style.setProperty('--cover-a', a);
      root.style.setProperty('--cover-b', b);
    };
    img.src = coverUrl(id);
  }

  function setOnline(online) {
    body.classList.toggle('is-offline', !online);
    if (!online) {
      media = { state: 'none' };
      applyCover('');
      render();
    }
  }

  function onMessage(event) {
    let msg;
    try { msg = JSON.parse(event.data); } catch { return; }
    if (msg?.type !== 'media') return;
    media = msg.state === 'playing' || msg.state === 'paused'
      ? { state: msg.state, title: msg.title ?? '', artist: msg.artist ?? '', positionMs: msg.positionMs ?? 0, durationMs: msg.durationMs ?? 0 }
      : { state: 'none' };
    receivedAt = Date.now();
    applyCover(hasMedia() ? (msg.coverId ?? '') : '');
    render();
  }

  function connect() {
    socket = new WebSocket(url);
    socket.addEventListener('open', () => { attempt = 0; setOnline(true); });
    socket.addEventListener('message', onMessage);
    socket.addEventListener('close', () => {
      setOnline(false);
      setTimeout(connect, reconnectDelay(attempt++));
    });
  }

  document.addEventListener('click', (e) => {
    const button = e.target.closest('[data-action]');
    if (!button || !ACTIONS.includes(button.dataset.action)) return;
    if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify({ type: 'cmd', action: button.dataset.action }));
  });

  setInterval(renderProgress, 1000);
  render();
  connect();
}

// Cor média da capa (2x2 pixels) para o fundo da página de música.
function coverColors(img) {
  const canvas = document.createElement('canvas');
  canvas.width = 2;
  canvas.height = 2;
  const ctx = canvas.getContext('2d');
  ctx.drawImage(img, 0, 0, 2, 2);
  const d = ctx.getImageData(0, 0, 2, 2).data;
  const avg = (i) => Math.round((d[i] + d[i + 4] + d[i + 8] + d[i + 12]) / 4);
  const [r, g, b] = [avg(0), avg(1), avg(2)];
  return [`rgb(${r} ${g} ${b})`, `rgb(${Math.round(r * 0.35)} ${Math.round(g * 0.35)} ${Math.round(b * 0.35)})`];
}
```

- [ ] **Step 5: rodar todos os testes web**

Run: `cd web && node --test tests/unit/ && npx playwright test`
Expected: unit 6 ok; Playwright 14 passed (6 do painel, 8 da música).

- [ ] **Step 6: commit**

```bash
git add web/app/js/music.js web/tests/e2e/fake-pc.js web/tests/e2e/musica.spec.js
git commit -m "feat(web): página de música com estado do PC, capa, botões e reconexão"
```

---

### Task 4: funcionar offline (service worker) e CI do app web

**Files:**
- Create: `web/app/sw.js`, `web/tests/e2e/offline.spec.js`, `.github/workflows/web-test.yml`

**Interfaces:**
- Consumes: registro em `main.js` (Task 2), lista de arquivos de `web/app/`.
- Produces: cache `teladois-web-1`; `/ws` e `/media/*` nunca passam pelo cache.

- [ ] **Step 1: teste que falha (`web/tests/e2e/offline.spec.js`)**

```js
import { test, expect } from '@playwright/test';

test('com o PC desligado o painel abre do cache', async ({ page, context }) => {
  await page.goto('/?temp=21&ws=ws://127.0.0.1:9/ws');
  await page.evaluate(async () => { await navigator.serviceWorker.ready; });
  await page.reload();
  await expect.poll(() => page.evaluate(() => Boolean(navigator.serviceWorker.controller))).toBe(true);
  await context.setOffline(true);
  await page.reload();
  await expect(page.getByTestId('clock-hh')).toHaveText(/^\d\d$/);
  await expect(page.getByTestId('temp')).toHaveText('21°C');
  const fontOk = await page.evaluate(async () => { await document.fonts.ready; return document.fonts.check('800 40px "Sofia Sans Extra Condensed"'); });
  expect(fontOk).toBe(true);
});
```

- [ ] **Step 2: rodar e ver falhar**

Run: `cd web && npx playwright test tests/e2e/offline.spec.js`
Expected: FAIL (`sw.js` não existe: `navigator.serviceWorker.ready` nunca resolve e o teste estoura o tempo).

- [ ] **Step 3: implementar `web/app/sw.js`**

```js
// Guarda o painel no celular: com o PC desligado ou o cabo fora, abre do cache.
const VERSION = 'teladois-web-1';
const FILES = [
  './', 'index.html', 'styles.css', 'manifest.webmanifest',
  'js/main.js', 'js/format.js', 'js/clock.js', 'js/weather.js', 'js/battery.js', 'js/dim.js', 'js/music.js',
  'fonts/sofia-sans-extra-condensed-800.woff2', 'icons/icon-192.png', 'icons/icon-512.png',
];

self.addEventListener('install', (event) => {
  event.waitUntil(caches.open(VERSION).then((cache) => cache.addAll(FILES)).then(() => self.skipWaiting()));
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches.keys()
      .then((keys) => Promise.all(keys.filter((k) => k !== VERSION).map((k) => caches.delete(k))))
      .then(() => self.clients.claim()),
  );
});

self.addEventListener('fetch', (event) => {
  const url = new URL(event.request.url);
  const passThrough = event.request.method !== 'GET'
    || url.origin !== self.location.origin
    || url.pathname === '/ws'
    || url.pathname.startsWith('/media/');
  if (passThrough) return;
  // Rede primeiro (o PC entrega a versão nova); sem o PC, o cache.
  event.respondWith(
    fetch(event.request)
      .then((response) => {
        if (response.ok) {
          const copy = response.clone();
          caches.open(VERSION).then((cache) => cache.put(event.request, copy));
        }
        return response;
      })
      .catch(() => caches.match(event.request, { ignoreSearch: true })),
  );
});
```

- [ ] **Step 4: rodar todos os testes web**

Run: `cd web && node --test tests/unit/ && npx playwright test`
Expected: unit 6 ok; Playwright 15 passed.

- [ ] **Step 5: workflow `.github/workflows/web-test.yml`**

```yaml
name: web-test
on:
  push:
    paths: ["web/**", ".github/workflows/web-test.yml"]
  pull_request:
    paths: ["web/**", ".github/workflows/web-test.yml"]
  workflow_dispatch:

permissions:
  contents: read

concurrency:
  group: ${{ github.workflow }}-${{ github.ref }}
  cancel-in-progress: true

jobs:
  test:
    runs-on: ubuntu-24.04
    timeout-minutes: 15
    defaults:
      run:
        working-directory: web
    steps:
      - uses: actions/checkout@v6
      - uses: actions/setup-node@v6
        with:
          node-version: 24
      - name: Instalar dependências
        run: npm ci
      - name: Testes Node
        run: node --test tests/unit/
      - name: Instalar Chromium
        run: npx playwright install --with-deps chromium
      - name: Testes Playwright (Galaxy A54 em paisagem)
        run: npx playwright test
```

- [ ] **Step 6: commit**

```bash
git add web/app/sw.js web/tests/e2e/offline.spec.js .github/workflows/web-test.yml
git commit -m "feat(web): painel funciona offline pelo service worker; CI web-test"
```

---

### Task 5: estado da mídia, protocolo JSON e hub (PC)

**Files:**
- Create: `windows/src/TelaDois.Core/Media/MediaState.cs`, `windows/src/TelaDois.Core/Media/MediaHub.cs`, `windows/src/TelaDois.Core/Panel/PanelProtocol.cs`
- Create: `windows/tests/TelaDois.Core.Tests/Fakes/FakeMediaSource.cs`, `windows/tests/TelaDois.Core.Tests/Media/MediaHubTests.cs`, `windows/tests/TelaDois.Core.Tests/Panel/PanelProtocolTests.cs`

**Interfaces:**
- Produces:
  - `enum MediaPlayback { None, Playing, Paused }`, `enum MediaCommand { Toggle, Next, Previous }`
  - `sealed record MediaState(MediaPlayback Playback, string Title, string Artist, string App, TimeSpan Position, TimeSpan Duration, DateTimeOffset PositionAt, byte[]? Cover)` com `static MediaState None`
  - `interface IMediaSource { MediaState Current { get; } event Action<MediaState>? Changed; Task SendAsync(MediaCommand command, CancellationToken ct); }`
  - `sealed class MediaHub(IMediaSource source, Action<string> log)`: `const int MaxCoverBytes = 2 * 1024 * 1024`, `event Action? Changed`, `(MediaState State, string CoverId) Snapshot()`, `byte[]? CoverFor(string id)`, `Task SendAsync(MediaCommand command, CancellationToken ct)`
  - `static class PanelProtocol`: `const int Version = 1`, `string Hello()`, `string Media(MediaState state, string coverId, DateTimeOffset now)`, `MediaCommand? ParseCommand(string json)`

- [ ] **Step 1: `FakeMediaSource`**

```csharp
using TelaDois.Core.Media;

namespace TelaDois.Core.Tests.Fakes;

internal sealed class FakeMediaSource : IMediaSource
{
    public MediaState Current { get; private set; } = MediaState.None;
    public event Action<MediaState>? Changed;
    public List<MediaCommand> Commands { get; } = [];
    public Exception? FailWith { get; set; }

    public void Raise(MediaState state)
    {
        Current = state;
        Changed?.Invoke(state);
    }

    public Task SendAsync(MediaCommand command, CancellationToken ct)
    {
        if (FailWith is not null)
        {
            return Task.FromException(FailWith);
        }
        lock (Commands)
        {
            Commands.Add(command);
        }
        return Task.CompletedTask;
    }
}
```

- [ ] **Step 2: testes que falham**

`windows/tests/TelaDois.Core.Tests/Panel/PanelProtocolTests.cs`:
```csharp
using System.Text.Json;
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
    public void Media_pausado_nao_avanca()
    {
        var paused = Playing(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(214)) with { Playback = MediaPlayback.Paused };
        using var doc = JsonDocument.Parse(PanelProtocol.Media(paused, "", T0.AddMinutes(1)));
        Assert.Equal("paused", doc.RootElement.GetProperty("state").GetString());
        Assert.Equal(30_000, doc.RootElement.GetProperty("positionMs").GetInt64());
    }

    [Theory]
    [InlineData("""{"type":"cmd","action":"toggle"}""", MediaCommand.Toggle)]
    [InlineData("""{"type":"cmd","action":"next"}""", MediaCommand.Next)]
    [InlineData("""{"type":"cmd","action":"prev"}""", MediaCommand.Previous)]
    public void ParseCommand_aceita_as_tres_acoes(string json, MediaCommand expected) =>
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
}
```

`windows/tests/TelaDois.Core.Tests/Media/MediaHubTests.cs`:
```csharp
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
```

- [ ] **Step 3: rodar e ver falhar**

Run: `dotnet test windows/TelaDois.sln --filter "FullyQualifiedName~PanelProtocolTests|FullyQualifiedName~MediaHubTests"`
Expected: erro de compilação (tipos não existem).

- [ ] **Step 4: implementar**

`windows/src/TelaDois.Core/Media/MediaState.cs`:
```csharp
namespace TelaDois.Core.Media;

public enum MediaPlayback
{
    None,
    Playing,
    Paused,
}

public enum MediaCommand
{
    Toggle,
    Next,
    Previous,
}

/// <summary>
/// O que está tocando no PC. <see cref="Position"/> vale no instante <see cref="PositionAt"/>; tocando, a posição
/// atual é <c>Position + (agora - PositionAt)</c>. <see cref="Cover"/> são os bytes da imagem como vieram do Windows.
/// </summary>
public sealed record MediaState(
    MediaPlayback Playback,
    string Title,
    string Artist,
    string App,
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset PositionAt,
    byte[]? Cover)
{
    public static readonly MediaState None = new(MediaPlayback.None, "", "", "", TimeSpan.Zero, TimeSpan.Zero, DateTimeOffset.MinValue, null);
}

/// <summary>Fonte da mídia do PC (no Windows, o controle de mídia do sistema).</summary>
public interface IMediaSource
{
    MediaState Current { get; }

    /// <summary>Pode chegar em qualquer thread.</summary>
    event Action<MediaState>? Changed;

    Task SendAsync(MediaCommand command, CancellationToken ct);
}
```

`windows/src/TelaDois.Core/Media/MediaHub.cs`:
```csharp
using System.Security.Cryptography;

namespace TelaDois.Core.Media;

/// <summary>
/// Guarda o último estado da mídia e a capa (com um id curto que muda quando a capa muda) para o painel do Android, e
/// encaminha os comandos. Capas acima de <see cref="MaxCoverBytes"/> não são entregues.
/// </summary>
public sealed class MediaHub
{
    public const int MaxCoverBytes = 2 * 1024 * 1024;

    private readonly IMediaSource _source;
    private readonly Action<string> _log;
    private readonly Lock _gate = new();
    private MediaState _state = MediaState.None;
    private string _coverId = "";
    private byte[]? _cover;

    public MediaHub(IMediaSource source, Action<string> log)
    {
        _source = source;
        _log = log;
        Apply(source.Current);
        source.Changed += Apply;
    }

    /// <summary>Chega na thread da fonte, fora da trava.</summary>
    public event Action? Changed;

    public (MediaState State, string CoverId) Snapshot()
    {
        lock (_gate)
        {
            return (_state, _coverId);
        }
    }

    public byte[]? CoverFor(string id)
    {
        lock (_gate)
        {
            return id.Length > 0 && id == _coverId ? _cover : null;
        }
    }

    /// <summary>Nunca lança por falha da fonte (só por cancelamento): o motivo vai ao registro.</summary>
    public async Task SendAsync(MediaCommand command, CancellationToken ct)
    {
        try
        {
            await _source.SendAsync(command, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _log($"mídia: comando {command} falhou: {e.Message}");
        }
    }

    private void Apply(MediaState state)
    {
        lock (_gate)
        {
            _state = state;
            if (state.Cover is { Length: > 0 and <= MaxCoverBytes } cover)
            {
                if (!ReferenceEquals(cover, _cover))
                {
                    _cover = cover;
                    _coverId = Convert.ToHexStringLower(SHA256.HashData(cover))[..12];
                }
            }
            else
            {
                _cover = null;
                _coverId = "";
            }
        }
        Changed?.Invoke();
    }
}
```

`windows/src/TelaDois.Core/Panel/PanelProtocol.cs`:
```csharp
using System.Text.Json;
using System.Text.Json.Nodes;
using TelaDois.Core.Media;

namespace TelaDois.Core.Panel;

/// <summary>Mensagens JSON do WebSocket do painel (especificação da Etapa 7a, seção 3).</summary>
public static class PanelProtocol
{
    public const int Version = 1;

    public static string Hello() => new JsonObject { ["type"] = "hello", ["version"] = Version }.ToJsonString();

    public static string Media(MediaState state, string coverId, DateTimeOffset now)
    {
        if (state.Playback == MediaPlayback.None)
        {
            return new JsonObject { ["type"] = "media", ["state"] = "none" }.ToJsonString();
        }
        var position = state.Position;
        if (state.Playback == MediaPlayback.Playing && state.PositionAt != DateTimeOffset.MinValue)
        {
            position += now - state.PositionAt;
        }
        if (state.Duration > TimeSpan.Zero && position > state.Duration)
        {
            position = state.Duration;
        }
        if (position < TimeSpan.Zero)
        {
            position = TimeSpan.Zero;
        }
        return new JsonObject
        {
            ["type"] = "media",
            ["state"] = state.Playback == MediaPlayback.Playing ? "playing" : "paused",
            ["title"] = state.Title,
            ["artist"] = state.Artist,
            ["app"] = state.App,
            ["positionMs"] = (long)position.TotalMilliseconds,
            ["durationMs"] = (long)state.Duration.TotalMilliseconds,
            ["coverId"] = coverId,
            ["sentAt"] = now.ToUnixTimeMilliseconds(),
        }.ToJsonString();
    }

    /// <summary>Só aceita <c>{"type":"cmd","action":"toggle|next|prev"}</c>; o resto vira <c>null</c>.</summary>
    public static MediaCommand? ParseCommand(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != "cmd"
                || !root.TryGetProperty("action", out var action) || action.ValueKind != JsonValueKind.String)
            {
                return null;
            }
            return action.GetString() switch
            {
                "toggle" => MediaCommand.Toggle,
                "next" => MediaCommand.Next,
                "prev" => MediaCommand.Previous,
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
```

- [ ] **Step 5: rodar**

Run: `dotnet test windows/TelaDois.sln --filter "FullyQualifiedName~PanelProtocolTests|FullyQualifiedName~MediaHubTests"`
Expected: todos passam (5 + 11 casos do protocolo).

- [ ] **Step 6: commit**

```bash
git add windows/src/TelaDois.Core/Media windows/src/TelaDois.Core/Panel/PanelProtocol.cs windows/tests/TelaDois.Core.Tests/Fakes/FakeMediaSource.cs windows/tests/TelaDois.Core.Tests/Media windows/tests/TelaDois.Core.Tests/Panel/PanelProtocolTests.cs
git commit -m "feat(windows): estado da mídia, hub com capa e protocolo JSON do painel"
```

---

### Task 6: servidor do painel (`PanelServer`)

**Files:**
- Create: `windows/src/TelaDois.Core/Panel/PanelServer.cs`, `windows/tests/TelaDois.Core.Tests/Panel/PanelServerTests.cs`
- Modify: `windows/tests/TelaDois.Core.Tests/TelaDois.Core.Tests.csproj` (pacote `Microsoft.Extensions.TimeProvider.Testing`)

**Interfaces:**
- Consumes: `MediaHub`, `PanelProtocol`, `MediaPlayback` (Task 5).
- Produces: `sealed class PanelServer(int port, string webRoot, MediaHub media, Action<string> log, TimeProvider? time = null) : IAsyncDisposable` com `const int DefaultPort = 7101`, `void Start()` (lança `HttpListenerException` com a porta ocupada), `ValueTask DisposeAsync()`.

- [ ] **Step 1: pacote de teste**

No `TelaDois.Core.Tests.csproj`, dentro do `ItemGroup` dos pacotes:
```xml
    <PackageReference Include="Microsoft.Extensions.TimeProvider.Testing" Version="10.0.0" />
```
Run: `dotnet restore windows/TelaDois.sln` (Expected: restaura sem erro; se a versão 10.0.0 não existir, usar a mais nova 9.x listada por `dotnet package search Microsoft.Extensions.TimeProvider.Testing --exact-match`).

- [ ] **Step 2: testes que falham (`PanelServerTests.cs`)**

```csharp
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using TelaDois.Core.Media;
using TelaDois.Core.Panel;
using TelaDois.Core.Tests.Fakes;

namespace TelaDois.Core.Tests.Panel;

public sealed class PanelServerTests : IAsyncLifetime
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "teladois-panel-" + Guid.NewGuid().ToString("N"));
    private readonly FakeMediaSource _source = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly List<string> _log = [];
    private readonly HttpClient _http = new();
    private int _port;
    private PanelServer _server = null!;
    private MediaHub _hub = null!;

    public Task InitializeAsync()
    {
        var web = Path.Combine(_dir, "web");
        Directory.CreateDirectory(Path.Combine(web, "js"));
        File.WriteAllText(Path.Combine(web, "index.html"), "<!doctype html><title>TelaDois</title>");
        File.WriteAllText(Path.Combine(web, "js", "main.js"), "export {};");
        File.WriteAllText(Path.Combine(web, "programa.exe"), "MZ");
        File.WriteAllText(Path.Combine(_dir, "segredo.txt"), "não pode sair");
        _port = FreePort();
        _hub = new MediaHub(_source, _ => { });
        _server = new PanelServer(_port, web, _hub, line => { lock (_log) { _log.Add(line); } }, _time);
        _server.Start();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _server.DisposeAsync();
        _http.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private string Url(string path) => $"http://localhost:{_port}{path}";

    private async Task<ClientWebSocket> ConnectAsync()
    {
        var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri($"ws://localhost:{_port}/ws"), CancellationToken.None);
        return socket;
    }

    private static async Task<JsonElement> ReceiveAsync(ClientWebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer, timeout.Token);
            message.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);
        return JsonDocument.Parse(message.ToArray()).RootElement.Clone();
    }

    private static Task SendAsync(ClientWebSocket socket, string text) =>
        socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None);

    private MediaState Playing(byte[]? cover = null) =>
        new(MediaPlayback.Playing, "Maré Alta", "Trio Litoral", "Spotify", TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(3), _time.GetUtcNow(), cover);

    [Fact]
    public async Task Serve_a_pagina_inicial_sem_cache()
    {
        var response = await _http.GetAsync(Url("/"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
        Assert.Contains("TelaDois", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Serve_modulos_js_com_o_tipo_certo()
    {
        var response = await _http.GetAsync(Url("/js/main.js"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/nao-existe.html")]
    [InlineData("/programa.exe")]
    [InlineData("/..%5csegredo.txt")]
    [InlineData("/js/..%5c..%5csegredo.txt")]
    public async Task Recusa_o_que_nao_e_do_painel(string path)
    {
        var response = await _http.GetAsync(Url(path));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Entrega_a_capa_atual_pelo_id()
    {
        _source.Raise(Playing(Png));
        var id = _hub.Snapshot().CoverId;
        var response = await _http.GetAsync(Url($"/media/capa?id={id}"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Png, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync(Url("/media/capa?id=outro"))).StatusCode);
    }

    [Fact]
    public async Task WebSocket_manda_hello_e_o_estado_atual()
    {
        _source.Raise(Playing());
        using var socket = await ConnectAsync();
        Assert.Equal("hello", (await ReceiveAsync(socket)).GetProperty("type").GetString());
        var media = await ReceiveAsync(socket);
        Assert.Equal("media", media.GetProperty("type").GetString());
        Assert.Equal("playing", media.GetProperty("state").GetString());
        Assert.Equal("Maré Alta", media.GetProperty("title").GetString());
    }

    [Fact]
    public async Task WebSocket_avisa_mudancas()
    {
        using var socket = await ConnectAsync();
        await ReceiveAsync(socket);
        Assert.Equal("none", (await ReceiveAsync(socket)).GetProperty("state").GetString());
        _source.Raise(Playing());
        Assert.Equal("playing", (await ReceiveAsync(socket)).GetProperty("state").GetString());
    }

    [Fact]
    public async Task WebSocket_reenvia_a_cada_5_segundos_enquanto_toca()
    {
        _source.Raise(Playing());
        using var socket = await ConnectAsync();
        await ReceiveAsync(socket);
        var first = (await ReceiveAsync(socket)).GetProperty("positionMs").GetInt64();
        _time.Advance(TimeSpan.FromSeconds(5));
        var second = (await ReceiveAsync(socket)).GetProperty("positionMs").GetInt64();
        Assert.Equal(first + 5000, second);
    }

    [Fact]
    public async Task WebSocket_encaminha_comandos_e_ignora_mensagens_invalidas()
    {
        using var socket = await ConnectAsync();
        await ReceiveAsync(socket);
        await ReceiveAsync(socket);
        await SendAsync(socket, """{"type":"cmd","action":"shutdown"}""");
        await SendAsync(socket, "lixo");
        await SendAsync(socket, """{"type":"cmd","action":"next"}""");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (_source.Commands.Count == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }
        Assert.Equal([MediaCommand.Next], _source.Commands);
        lock (_log)
        {
            Assert.Equal(2, _log.Count(l => l.Contains("mensagem ignorada")));
        }
    }

    [Fact]
    public async Task Porta_ocupada_lanca_ao_iniciar()
    {
        await using var second = new PanelServer(_port, _dir, _hub, _ => { }, _time);
        Assert.Throws<HttpListenerException>(second.Start);
    }
}
```

- [ ] **Step 3: rodar e ver falhar**

Run: `dotnet test windows/TelaDois.sln --filter "FullyQualifiedName~PanelServerTests"`
Expected: erro de compilação (`PanelServer` não existe).

- [ ] **Step 4: implementar `windows/src/TelaDois.Core/Panel/PanelServer.cs`**

```csharp
using System.Net;
using System.Net.WebSockets;
using System.Text;
using TelaDois.Core.Media;

namespace TelaDois.Core.Panel;

/// <summary>
/// Servidor do painel do Android em <c>http://localhost:{port}/</c> (só loopback; o celular chega pelo
/// <c>adb reverse</c>): arquivos de <c>webRoot</c>, a capa em <c>/media/capa?id=</c> e o WebSocket <c>/ws</c>.
/// </summary>
public sealed class PanelServer : IAsyncDisposable
{
    public const int DefaultPort = 7101;

    private const int MaxMessageBytes = 64 * 1024;
    private static readonly TimeSpan RefreshWhilePlaying = TimeSpan.FromSeconds(5);

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".webmanifest"] = "application/manifest+json",
        [".json"] = "application/json",
        [".png"] = "image/png",
        [".svg"] = "image/svg+xml",
        [".woff2"] = "font/woff2",
        [".txt"] = "text/plain; charset=utf-8",
    };

    private readonly HttpListener _listener = new();
    private readonly string _root;
    private readonly MediaHub _media;
    private readonly Action<string> _log;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<Task> _connections = [];
    private Task? _accepting;

    public PanelServer(int port, string webRoot, MediaHub media, Action<string> log, TimeProvider? time = null)
    {
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(webRoot));
        _media = media;
        _log = log;
        _time = time ?? TimeProvider.System;
        _listener.Prefixes.Add($"http://localhost:{port}/");
    }

    /// <summary>Lança <see cref="HttpListenerException"/> se a porta estiver em uso.</summary>
    public void Start()
    {
        _listener.Start();
        _accepting = AcceptLoopAsync();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }
            var task = HandleAsync(context);
            lock (_connections)
            {
                _connections.RemoveAll(t => t.IsCompleted);
                _connections.Add(task);
            }
        }
    }

    /// <summary>Nunca lança: uma conexão com problema só vai ao registro.</summary>
    private async Task HandleAsync(HttpListenerContext context)
    {
        try
        {
            var path = context.Request.Url?.AbsolutePath ?? "/";
            if (path == "/ws")
            {
                if (context.Request.IsWebSocketRequest)
                {
                    await ServeSocketAsync(context);
                }
                else
                {
                    Reply(context, 400);
                }
                return;
            }
            if (context.Request.HttpMethod is not ("GET" or "HEAD"))
            {
                Reply(context, 405);
                return;
            }
            if (path == "/media/capa")
            {
                await ServeCoverAsync(context);
                return;
            }
            await ServeFileAsync(context, path);
        }
        catch (Exception e)
        {
            _log($"painel: conexão encerrada com erro: {e.Message}");
            try
            {
                context.Response.Abort();
            }
            catch (Exception)
            {
                // A resposta já foi fechada ou virou WebSocket: nada a desfazer.
            }
        }
    }

    private async Task ServeFileAsync(HttpListenerContext context, string path)
    {
        var relative = Uri.UnescapeDataString(path).TrimStart('/');
        if (relative.Length == 0)
        {
            relative = "index.html";
        }
        var full = Path.GetFullPath(Path.Combine(_root, relative));
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || !Types.TryGetValue(Path.GetExtension(full), out var type)
            || !File.Exists(full))
        {
            Reply(context, 404);
            return;
        }
        var bytes = await File.ReadAllBytesAsync(full, _cts.Token);
        var response = context.Response;
        response.StatusCode = 200;
        response.ContentType = type;
        response.Headers["Cache-Control"] = "no-cache";
        response.ContentLength64 = bytes.Length;
        if (context.Request.HttpMethod == "GET")
        {
            await response.OutputStream.WriteAsync(bytes, _cts.Token);
        }
        response.Close();
    }

    private async Task ServeCoverAsync(HttpListenerContext context)
    {
        var bytes = _media.CoverFor(context.Request.QueryString["id"] ?? "");
        if (bytes is null)
        {
            Reply(context, 404);
            return;
        }
        var response = context.Response;
        response.StatusCode = 200;
        response.ContentType = SniffImage(bytes);
        response.Headers["Cache-Control"] = "max-age=86400";
        response.ContentLength64 = bytes.Length;
        if (context.Request.HttpMethod == "GET")
        {
            await response.OutputStream.WriteAsync(bytes, _cts.Token);
        }
        response.Close();
    }

    internal static string SniffImage(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47];
        ReadOnlySpan<byte> jpeg = [0xFF, 0xD8, 0xFF];
        return bytes.StartsWith(png) ? "image/png" : bytes.StartsWith(jpeg) ? "image/jpeg" : "application/octet-stream";
    }

    private async Task ServeSocketAsync(HttpListenerContext context)
    {
        var accepted = await context.AcceptWebSocketAsync(subProtocol: null);
        using var socket = accepted.WebSocket;
        using var sendGate = new SemaphoreSlim(1, 1);
        var ct = _cts.Token;

        async Task SendAsync(string text)
        {
            await sendGate.WaitAsync(ct);
            try
            {
                if (socket.State == WebSocketState.Open)
                {
                    await socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, ct);
                }
            }
            finally
            {
                sendGate.Release();
            }
        }

        string Current()
        {
            var (state, coverId) = _media.Snapshot();
            return PanelProtocol.Media(state, coverId, _time.GetUtcNow());
        }

        void OnChanged() =>
            _ = SendAsync(Current()).ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);

        var refresh = new PeriodicTimer(RefreshWhilePlaying, _time);
        var refreshing = Task.Run(async () =>
        {
            try
            {
                while (await refresh.WaitForNextTickAsync(ct))
                {
                    if (_media.Snapshot().State.Playback == MediaPlayback.Playing)
                    {
                        await SendAsync(Current());
                    }
                }
            }
            catch (Exception e) when (e is OperationCanceledException or WebSocketException or ObjectDisposedException)
            {
            }
        });

        _media.Changed += OnChanged;
        _log("painel: celular conectado");
        try
        {
            await SendAsync(PanelProtocol.Hello());
            await SendAsync(Current());
            var buffer = new byte[4096];
            while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var text = await ReceiveTextAsync(socket, buffer, ct);
                if (text is null)
                {
                    break;
                }
                if (PanelProtocol.ParseCommand(text) is { } command)
                {
                    await _media.SendAsync(command, ct);
                }
                else
                {
                    _log($"painel: mensagem ignorada: {(text.Length > 80 ? text[..80] : text)}");
                }
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException)
        {
        }
        finally
        {
            _media.Changed -= OnChanged;
            refresh.Dispose();
            await refreshing;
            _log("painel: celular desconectado");
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "", limit.Token);
                }
                catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
                {
                }
            }
        }
    }

    /// <summary>Junta os quadros de uma mensagem; <c>null</c> quando o celular fecha ou passa do limite.</summary>
    private static async Task<string?> ReceiveTextAsync(WebSocket socket, byte[] buffer, CancellationToken ct)
    {
        using var message = new MemoryStream();
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }
            message.Write(buffer, 0, result.Count);
            if (message.Length > MaxMessageBytes)
            {
                return null;
            }
            if (result.EndOfMessage)
            {
                return result.MessageType == WebSocketMessageType.Text ? Encoding.UTF8.GetString(message.ToArray()) : "";
            }
        }
    }

    private static void Reply(HttpListenerContext context, int status)
    {
        context.Response.StatusCode = status;
        context.Response.ContentLength64 = 0;
        context.Response.Close();
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        try
        {
            _listener.Stop();
        }
        catch (ObjectDisposedException)
        {
        }
        _listener.Close();
        if (_accepting is not null)
        {
            await _accepting;
        }
        Task[] pending;
        lock (_connections)
        {
            pending = [.. _connections];
        }
        try
        {
            await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (TimeoutException)
        {
            _log("painel: conexões não terminaram em 2 s ao fechar");
        }
        _cts.Dispose();
    }
}
```

- [ ] **Step 5: rodar**

Run: `dotnet test windows/TelaDois.sln --filter "FullyQualifiedName~PanelServerTests"`
Expected: 12 passam (4 casos do Theory). Depois `dotnet test windows/TelaDois.sln` inteiro verde.

- [ ] **Step 6: commit**

```bash
git add windows/src/TelaDois.Core/Panel/PanelServer.cs windows/tests/TelaDois.Core.Tests/Panel/PanelServerTests.cs windows/tests/TelaDois.Core.Tests/TelaDois.Core.Tests.csproj
git commit -m "feat(windows): servidor do painel em localhost:7101 com arquivos, capa e WebSocket"
```

---

### Task 7: ponte com o ADB (`AdbLocator`, `AdbServerClient`, `AdbRunner`, `AdbBridge`)

**Files:**
- Create: `windows/src/TelaDois.Core/Android/AdbLocator.cs`, `AdbServerClient.cs`, `AdbRunner.cs`, `AndroidStatus.cs`, `AdbBridge.cs`
- Create: `windows/tests/TelaDois.Core.Tests/Fakes/FakeAdbServer.cs`, `Fakes/FakeAdbRunner.cs`, `Android/AdbLocatorTests.cs`, `Android/AdbServerClientTests.cs`, `Android/AdbBridgeTests.cs`

**Interfaces:**
- Produces:
  - `static class AdbLocator { string? Find(string? configured, string? pathVariable, string? localAppData, Func<string, bool> exists); string? Find(string? configured); }`
  - `enum AdbDeviceState { Device, Unauthorized, Offline, Other }`, `sealed record AdbDevice(string Serial, AdbDeviceState State, string? Model)`
  - `sealed class AdbServerClient(IPEndPoint endpoint)` com `static IPEndPoint DefaultEndpoint` (127.0.0.1:5037), `Task TrackDevicesAsync(Func<IReadOnlyList<AdbDevice>, Task> onChange, CancellationToken ct)` (lança `SocketException` sem servidor, `IOException` quando ele fecha), `internal static IReadOnlyList<AdbDevice> Parse(string payload)`, `internal static byte[] Request(string command)`
  - `interface IAdbRunner { Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct); }` e `sealed class SystemAdbRunner(string adbPath) : IAdbRunner`
  - `enum AndroidLinkKind { AdbMissing, Waiting, NoDevice, Unauthorized, ReverseFailed, Connected }`, `sealed record AndroidStatus(AndroidLinkKind Kind, string? Model = null)` com `string Text`
  - `sealed class AdbBridge(IAdbRunner? runner, AdbServerClient server, int port, Action<string> log, Func<TimeSpan, CancellationToken, Task>? delay = null)` com `AndroidStatus Status`, `event Action<AndroidStatus>? StatusChanged`, `Task RunAsync(CancellationToken ct)`

Por que um runner próprio: o `SystemProcessRunner` lê o stderr de forma assíncrona, e o `WaitForExitAsync` espera esse fluxo fechar. O `adb start-server` deixa o servidor do ADB rodando com o stderr herdado, então a espera nunca terminaria; e o descarte do `SystemProcessRunner` mata a árvore inteira, o que derrubaria o servidor do ADB. O `SystemAdbRunner` não redireciona nada e, se estourar o tempo, só para de esperar.

- [ ] **Step 1: fakes**

`windows/tests/TelaDois.Core.Tests/Fakes/FakeAdbRunner.cs`:
```csharp
using TelaDois.Core.Android;

namespace TelaDois.Core.Tests.Fakes;

internal sealed class FakeAdbRunner(Func<IReadOnlyList<string>, int>? exitCode = null) : IAdbRunner
{
    public List<string> Calls { get; } = [];

    public Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        lock (Calls)
        {
            Calls.Add(string.Join(' ', arguments));
        }
        return Task.FromResult(exitCode?.Invoke(arguments) ?? 0);
    }
}
```

`windows/tests/TelaDois.Core.Tests/Fakes/FakeAdbServer.cs`:
```csharp
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

namespace TelaDois.Core.Tests.Fakes;

/// <summary>Servidor do ADB de mentira: responde OKAY ao track-devices-l e manda as listas postas em <see cref="Push"/>.</summary>
internal sealed class FakeAdbServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Channel<string?> _payloads = Channel.CreateUnbounded<string?>();
    private readonly Task _serving;

    public FakeAdbServer()
    {
        _listener.Start();
        _serving = ServeAsync();
    }

    public IPEndPoint Endpoint => (IPEndPoint)_listener.LocalEndpoint;
    public TaskCompletionSource<string> Request { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Uma lista de aparelhos no formato do adb (linhas). <c>null</c> fecha a conexão.</summary>
    public void Push(string? payload) => _payloads.Writer.TryWrite(payload);

    private async Task ServeAsync()
    {
        using var client = await _listener.AcceptTcpClientAsync();
        var stream = client.GetStream();
        var header = new byte[4];
        await stream.ReadExactlyAsync(header);
        var body = new byte[Convert.ToInt32(Encoding.ASCII.GetString(header), 16)];
        await stream.ReadExactlyAsync(body);
        Request.TrySetResult(Encoding.ASCII.GetString(body));
        await stream.WriteAsync("OKAY"u8.ToArray());
        await foreach (var payload in _payloads.Reader.ReadAllAsync())
        {
            if (payload is null)
            {
                return;
            }
            var bytes = Encoding.UTF8.GetBytes(payload);
            await stream.WriteAsync(Encoding.ASCII.GetBytes(bytes.Length.ToString("X4")));
            await stream.WriteAsync(bytes);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _payloads.Writer.TryComplete();
        _listener.Stop();
        try
        {
            await _serving.WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception)
        {
            // Conexão já fechada pelo teste ou nunca aceita: o servidor de mentira só precisa parar.
        }
    }
}
```

- [ ] **Step 2: testes que falham**

`windows/tests/TelaDois.Core.Tests/Android/AdbLocatorTests.cs`:
```csharp
using TelaDois.Core.Android;

namespace TelaDois.Core.Tests.Android;

public class AdbLocatorTests
{
    [Fact]
    public void Prefere_o_caminho_configurado()
    {
        var found = AdbLocator.Find(@"D:\tools\adb.exe", @"C:\a", @"C:\Users\p\AppData\Local", p => p is @"D:\tools\adb.exe" or @"C:\a\adb.exe");
        Assert.Equal(@"D:\tools\adb.exe", found);
    }

    [Fact]
    public void Depois_procura_no_path()
    {
        var found = AdbLocator.Find(null, @"C:\x;""C:\platform tools"";C:\y", null, p => p == @"C:\platform tools\adb.exe");
        Assert.Equal(@"C:\platform tools\adb.exe", found);
    }

    [Fact]
    public void Por_fim_procura_no_sdk_do_android()
    {
        var found = AdbLocator.Find(@"D:\sumiu\adb.exe", "", @"C:\Users\p\AppData\Local", p => p == @"C:\Users\p\AppData\Local\Android\Sdk\platform-tools\adb.exe");
        Assert.Equal(@"C:\Users\p\AppData\Local\Android\Sdk\platform-tools\adb.exe", found);
    }

    [Fact]
    public void Sem_adb_devolve_null() => Assert.Null(AdbLocator.Find(null, @"C:\x", @"C:\l", _ => false));
}
```

`windows/tests/TelaDois.Core.Tests/Android/AdbServerClientTests.cs`:
```csharp
using System.Net;
using System.Net.Sockets;
using TelaDois.Core.Android;
using TelaDois.Core.Tests.Fakes;

namespace TelaDois.Core.Tests.Android;

public class AdbServerClientTests
{
    [Fact]
    public void Request_tem_tamanho_em_hexadecimal()
    {
        Assert.Equal("0014host:track-devices-l"u8.ToArray(), AdbServerClient.Request("host:track-devices-l"));
    }

    [Fact]
    public void Parse_le_serial_estado_e_modelo()
    {
        var devices = AdbServerClient.Parse(
            "RXCX20804BA            device product:a54xnsxx model:SM_A546E device:a54x transport_id:3\n" +
            "ZY22ABC                unauthorized usb:1-2 transport_id:4\n" +
            "emulator-5554          offline\n" +
            "abc                    recovery\n");
        Assert.Equal(
            [
                new AdbDevice("RXCX20804BA", AdbDeviceState.Device, "SM A546E"),
                new AdbDevice("ZY22ABC", AdbDeviceState.Unauthorized, null),
                new AdbDevice("emulator-5554", AdbDeviceState.Offline, null),
                new AdbDevice("abc", AdbDeviceState.Other, null),
            ],
            devices);
    }

    [Fact]
    public void Parse_lista_vazia() => Assert.Empty(AdbServerClient.Parse(""));

    [Fact]
    public async Task Track_entrega_cada_lista_ate_o_servidor_fechar()
    {
        await using var server = new FakeAdbServer();
        var client = new AdbServerClient(server.Endpoint);
        var lists = new List<IReadOnlyList<AdbDevice>>();
        server.Push("");
        server.Push("RXCX20804BA\tdevice product:a model:SM_A546E device:b\n");
        server.Push(null);
        await Assert.ThrowsAnyAsync<IOException>(() => client.TrackDevicesAsync(l => { lists.Add(l); return Task.CompletedTask; }, CancellationToken.None));
        Assert.Equal("host:track-devices-l", await server.Request.Task);
        Assert.Equal(2, lists.Count);
        Assert.Empty(lists[0]);
        Assert.Equal("RXCX20804BA", Assert.Single(lists[1]).Serial);
    }

    [Fact]
    public async Task Sem_servidor_lanca_SocketException()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var endpoint = (IPEndPoint)listener.LocalEndpoint;
        listener.Stop();
        var client = new AdbServerClient(endpoint);
        await Assert.ThrowsAnyAsync<SocketException>(() => client.TrackDevicesAsync(_ => Task.CompletedTask, CancellationToken.None));
    }
}
```

`windows/tests/TelaDois.Core.Tests/Android/AdbBridgeTests.cs`:
```csharp
using System.Net;
using System.Net.Sockets;
using TelaDois.Core.Android;
using TelaDois.Core.Tests.Fakes;

namespace TelaDois.Core.Tests.Android;

public class AdbBridgeTests
{
    private const string A54 = "RXCX20804BA\tdevice product:a54 model:SM_A546E device:a54x\n";

    private static async Task<AndroidStatus> WaitForAsync(AdbBridge bridge, Func<AndroidStatus, bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition(bridge.Status))
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"estado ficou em {bridge.Status}");
            }
            await Task.Delay(10);
        }
        return bridge.Status;
    }

    [Fact]
    public async Task Sem_adb_avisa_e_termina()
    {
        var bridge = new AdbBridge(null, new AdbServerClient(AdbServerClient.DefaultEndpoint), 7101, _ => { });
        await bridge.RunAsync(CancellationToken.None);
        Assert.Equal(AndroidLinkKind.AdbMissing, bridge.Status.Kind);
        Assert.Equal("Android: adb não encontrado", bridge.Status.Text);
    }

    [Fact]
    public async Task Celular_autorizado_ganha_reverse_uma_vez()
    {
        await using var server = new FakeAdbServer();
        var runner = new FakeAdbRunner();
        var bridge = new AdbBridge(runner, new AdbServerClient(server.Endpoint), 7101, _ => { });
        using var cts = new CancellationTokenSource();
        var running = bridge.RunAsync(cts.Token);
        server.Push(A54);
        var status = await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.Connected);
        Assert.Equal("Android: SM A546E conectado", status.Text);
        server.Push(A54);
        await Task.Delay(100);
        Assert.Equal(["-s RXCX20804BA reverse tcp:7101 tcp:7101"], runner.Calls);
        await cts.CancelAsync();
        await running;
    }

    [Fact]
    public async Task Celular_que_volta_ganha_reverse_de_novo()
    {
        await using var server = new FakeAdbServer();
        var runner = new FakeAdbRunner();
        var bridge = new AdbBridge(runner, new AdbServerClient(server.Endpoint), 7101, _ => { });
        using var cts = new CancellationTokenSource();
        var running = bridge.RunAsync(cts.Token);
        server.Push(A54);
        await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.Connected);
        server.Push("");
        await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.NoDevice);
        server.Push(A54);
        await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.Connected);
        Assert.Equal(2, runner.Calls.Count);
        await cts.CancelAsync();
        await running;
    }

    [Fact]
    public async Task Nao_autorizado_pede_para_aceitar_a_depuracao()
    {
        await using var server = new FakeAdbServer();
        var runner = new FakeAdbRunner();
        var bridge = new AdbBridge(runner, new AdbServerClient(server.Endpoint), 7101, _ => { });
        using var cts = new CancellationTokenSource();
        var running = bridge.RunAsync(cts.Token);
        server.Push("RXCX20804BA\tunauthorized usb:1-1\n");
        var status = await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.Unauthorized);
        Assert.Equal("Android: aceite a depuração USB no celular", status.Text);
        Assert.Empty(runner.Calls);
        await cts.CancelAsync();
        await running;
    }

    [Fact]
    public async Task Reverse_que_falha_vira_estado_e_tenta_na_proxima_lista()
    {
        await using var server = new FakeAdbServer();
        var fail = true;
        var runner = new FakeAdbRunner(_ => fail ? 1 : 0);
        var bridge = new AdbBridge(runner, new AdbServerClient(server.Endpoint), 7101, _ => { });
        using var cts = new CancellationTokenSource();
        var running = bridge.RunAsync(cts.Token);
        server.Push(A54);
        await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.ReverseFailed);
        fail = false;
        server.Push(A54);
        await WaitForAsync(bridge, s => s.Kind == AndroidLinkKind.Connected);
        await cts.CancelAsync();
        await running;
    }

    [Fact]
    public async Task Sem_servidor_roda_start_server_e_espera_antes_de_tentar()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var endpoint = (IPEndPoint)listener.LocalEndpoint;
        listener.Stop();
        var runner = new FakeAdbRunner();
        var waits = new List<TimeSpan>();
        using var cts = new CancellationTokenSource();
        var bridge = new AdbBridge(runner, new AdbServerClient(endpoint), 7101, _ => { }, (wait, ct) =>
        {
            waits.Add(wait);
            if (waits.Count == 4)
            {
                cts.Cancel();
            }
            return Task.CompletedTask;
        });
        await bridge.RunAsync(cts.Token);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10)], waits);
        Assert.All(runner.Calls, c => Assert.Equal("start-server", c));
        Assert.Equal(AndroidLinkKind.Waiting, bridge.Status.Kind);
    }
}
```

- [ ] **Step 3: rodar e ver falhar**

Run: `dotnet test windows/TelaDois.sln --filter "FullyQualifiedName~TelaDois.Core.Tests.Android"`
Expected: erro de compilação.

- [ ] **Step 4: implementar**

`windows/src/TelaDois.Core/Android/AdbLocator.cs`:
```csharp
namespace TelaDois.Core.Android;

/// <summary>Acha o adb.exe: caminho configurado, depois o PATH, depois o SDK do Android do usuário.</summary>
public static class AdbLocator
{
    public static string? Find(string? configured) =>
        Find(configured, Environment.GetEnvironmentVariable("PATH"),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), File.Exists);

    public static string? Find(string? configured, string? pathVariable, string? localAppData, Func<string, bool> exists)
    {
        if (!string.IsNullOrWhiteSpace(configured) && exists(configured))
        {
            return configured;
        }
        foreach (var folder in (pathVariable ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = Path.Combine(folder.Trim('"'), "adb.exe");
            if (exists(candidate))
            {
                return candidate;
            }
        }
        if (!string.IsNullOrEmpty(localAppData))
        {
            var sdk = Path.Combine(localAppData, "Android", "Sdk", "platform-tools", "adb.exe");
            if (exists(sdk))
            {
                return sdk;
            }
        }
        return null;
    }
}
```

`windows/src/TelaDois.Core/Android/AdbServerClient.cs`:
```csharp
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TelaDois.Core.Android;

public enum AdbDeviceState
{
    Device,
    Unauthorized,
    Offline,
    Other,
}

public sealed record AdbDevice(string Serial, AdbDeviceState State, string? Model);

/// <summary>Fala com o servidor do ADB (protocolo de texto em 127.0.0.1:5037) para acompanhar os aparelhos.</summary>
public sealed class AdbServerClient(IPEndPoint endpoint)
{
    public static readonly IPEndPoint DefaultEndpoint = new(IPAddress.Loopback, 5037);

    /// <summary>
    /// Chama <paramref name="onChange"/> com a lista inteira a cada mudança, até cancelar. Lança
    /// <see cref="SocketException"/> sem servidor e <see cref="IOException"/> quando o servidor fecha a conexão.
    /// </summary>
    public async Task TrackDevicesAsync(Func<IReadOnlyList<AdbDevice>, Task> onChange, CancellationToken ct)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(endpoint, ct);
        var stream = client.GetStream();
        await stream.WriteAsync(Request("host:track-devices-l"), ct);
        var status = await ReadAsync(stream, 4, ct);
        if (status != "OKAY")
        {
            throw new IOException($"servidor do ADB respondeu {status}");
        }
        while (true)
        {
            var header = await ReadAsync(stream, 4, ct);
            if (!int.TryParse(header, System.Globalization.NumberStyles.HexNumber, null, out var length))
            {
                throw new IOException($"tamanho inválido do servidor do ADB: {header}");
            }
            var payload = length == 0 ? "" : await ReadAsync(stream, length, ct);
            await onChange(Parse(payload));
        }
    }

    internal static byte[] Request(string command) => Encoding.ASCII.GetBytes($"{command.Length:X4}{command}");

    internal static IReadOnlyList<AdbDevice> Parse(string payload)
    {
        var devices = new List<AdbDevice>();
        foreach (var line in payload.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tokens = line.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2)
            {
                continue;
            }
            var state = tokens[1] switch
            {
                "device" => AdbDeviceState.Device,
                "unauthorized" => AdbDeviceState.Unauthorized,
                "offline" => AdbDeviceState.Offline,
                _ => AdbDeviceState.Other,
            };
            var model = tokens.FirstOrDefault(t => t.StartsWith("model:", StringComparison.Ordinal))?["model:".Length..].Replace('_', ' ');
            devices.Add(new AdbDevice(tokens[0], state, model));
        }
        return devices;
    }

    private static async Task<string> ReadAsync(Stream stream, int count, CancellationToken ct)
    {
        var buffer = new byte[count];
        await stream.ReadExactlyAsync(buffer, ct);
        return Encoding.UTF8.GetString(buffer);
    }
}
```

`windows/src/TelaDois.Core/Android/AdbRunner.cs`:
```csharp
using System.ComponentModel;
using System.Diagnostics;

namespace TelaDois.Core.Android;

public interface IAdbRunner
{
    /// <summary>Código de saída do adb, ou -1 se não abriu ou passou de 15 s.</summary>
    Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct);
}

/// <summary>
/// Roda o adb sem redirecionar nada: o <c>adb start-server</c> deixa o servidor rodando com as saídas herdadas, então
/// esperar por elas travaria. Estourando o tempo, só para de esperar (matar a árvore derrubaria o servidor do ADB).
/// </summary>
public sealed class SystemAdbRunner(string adbPath) : IAdbRunner
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    public async Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var info = new ProcessStartInfo(adbPath) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }
        try
        {
            using var process = Process.Start(info);
            if (process is null)
            {
                return -1;
            }
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(Limit);
            await process.WaitForExitAsync(limit.Token);
            return process.ExitCode;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return -1;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return -1;
        }
    }
}
```

`windows/src/TelaDois.Core/Android/AndroidStatus.cs`:
```csharp
namespace TelaDois.Core.Android;

public enum AndroidLinkKind
{
    AdbMissing,
    Waiting,
    NoDevice,
    Unauthorized,
    ReverseFailed,
    Connected,
}

/// <summary>Estado do painel do Android para o menu da bandeja.</summary>
public sealed record AndroidStatus(AndroidLinkKind Kind, string? Model = null)
{
    public string Text => Kind switch
    {
        AndroidLinkKind.AdbMissing => "Android: adb não encontrado",
        AndroidLinkKind.Waiting => "Android: iniciando o adb",
        AndroidLinkKind.NoDevice => "Android: nenhum celular no cabo",
        AndroidLinkKind.Unauthorized => "Android: aceite a depuração USB no celular",
        AndroidLinkKind.ReverseFailed => "Android: não deu para ligar o painel (veja o registro)",
        AndroidLinkKind.Connected => $"Android: {Model ?? "celular"} conectado",
        _ => "Android",
    };
}
```

`windows/src/TelaDois.Core/Android/AdbBridge.cs`:
```csharp
using System.Net.Sockets;

namespace TelaDois.Core.Android;

/// <summary>
/// Acompanha os celulares pelo servidor do ADB e faz <c>adb reverse tcp:{port} tcp:{port}</c> em cada aparelho
/// autorizado, para o Chrome do celular chegar ao painel do PC em <c>localhost:{port}</c>.
/// </summary>
public sealed class AdbBridge
{
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];

    private readonly IAdbRunner? _runner;
    private readonly AdbServerClient _server;
    private readonly int _port;
    private readonly Action<string> _log;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly HashSet<string> _reversed = [];
    private int _failures;

    public AdbBridge(IAdbRunner? runner, AdbServerClient server, int port, Action<string> log, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _runner = runner;
        _server = server;
        _port = port;
        _log = log;
        _delay = delay ?? Task.Delay;
    }

    public AndroidStatus Status { get; private set; } = new(AndroidLinkKind.Waiting);

    /// <summary>Chega na thread da ponte.</summary>
    public event Action<AndroidStatus>? StatusChanged;

    /// <summary>Roda até cancelar. Nunca lança por falha do adb.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        if (_runner is null)
        {
            Set(new AndroidStatus(AndroidLinkKind.AdbMissing));
            _log("adb não encontrado: o painel do Android abre só pelo cache do celular");
            return;
        }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _server.TrackDevicesAsync(devices => OnDevicesAsync(devices, ct), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) when (e is SocketException or IOException)
            {
                _log($"adb: servidor indisponível ({e.Message}); iniciando");
                _reversed.Clear();
                Set(new AndroidStatus(AndroidLinkKind.Waiting));
                await _runner.RunAsync(["start-server"], ct);
                var wait = RetryDelays[Math.Min(_failures++, RetryDelays.Length - 1)];
                try
                {
                    await _delay(wait, ct);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private async Task OnDevicesAsync(IReadOnlyList<AdbDevice> devices, CancellationToken ct)
    {
        _failures = 0;
        _reversed.IntersectWith(devices.Where(d => d.State == AdbDeviceState.Device).Select(d => d.Serial));
        var status = new AndroidStatus(AndroidLinkKind.NoDevice);
        void Consider(AndroidStatus candidate)
        {
            if (Rank(candidate.Kind) > Rank(status.Kind))
            {
                status = candidate;
            }
        }
        foreach (var device in devices)
        {
            if (device.State == AdbDeviceState.Unauthorized)
            {
                Consider(new AndroidStatus(AndroidLinkKind.Unauthorized, device.Model));
                continue;
            }
            if (device.State != AdbDeviceState.Device)
            {
                continue;
            }
            if (!_reversed.Contains(device.Serial))
            {
                var code = await _runner!.RunAsync(["-s", device.Serial, "reverse", $"tcp:{_port}", $"tcp:{_port}"], ct);
                if (code != 0)
                {
                    _log($"adb: reverse falhou no {device.Model ?? device.Serial} (código {code})");
                    Consider(new AndroidStatus(AndroidLinkKind.ReverseFailed, device.Model));
                    continue;
                }
                _reversed.Add(device.Serial);
                _log($"adb: painel ligado no {device.Model ?? device.Serial} (reverse tcp:{_port})");
            }
            Consider(new AndroidStatus(AndroidLinkKind.Connected, device.Model));
        }
        Set(status);
    }

    private static int Rank(AndroidLinkKind kind) => kind switch
    {
        AndroidLinkKind.Connected => 3,
        AndroidLinkKind.ReverseFailed => 2,
        AndroidLinkKind.Unauthorized => 1,
        _ => 0,
    };

    private void Set(AndroidStatus status)
    {
        if (status == Status)
        {
            return;
        }
        Status = status;
        StatusChanged?.Invoke(status);
    }
}
```

- [ ] **Step 5: rodar**

Run: `dotnet test windows/TelaDois.sln --filter "FullyQualifiedName~TelaDois.Core.Tests.Android"`
Expected: 15 passam. Depois `dotnet test windows/TelaDois.sln` inteiro verde.

- [ ] **Step 6: commit**

```bash
git add windows/src/TelaDois.Core/Android windows/tests/TelaDois.Core.Tests/Android windows/tests/TelaDois.Core.Tests/Fakes/FakeAdbServer.cs windows/tests/TelaDois.Core.Tests/Fakes/FakeAdbRunner.cs
git commit -m "feat(windows): ponte com o ADB (aparelhos, reverse da porta 7101, estados da bandeja)"
```

---

### Task 8: integração na bandeja (mídia do Windows, servidor, ponte, publicação)

**Files:**
- Create: `windows/src/TelaDois.Tray/WindowsMediaSource.cs`
- Modify: `windows/src/TelaDois.Tray/TelaDois.Tray.csproj`, `windows/src/TelaDois.Tray/TraySettings.cs`, `windows/src/TelaDois.Tray/TrayContext.cs`

**Interfaces:**
- Consumes: `IMediaSource`, `MediaState`, `MediaHub` (Task 5), `PanelServer` (Task 6), `AdbLocator`, `SystemAdbRunner`, `AdbServerClient`, `AdbBridge`, `AndroidStatus` (Task 7).
- Produces: `sealed class WindowsMediaSource : IMediaSource, IDisposable` com `static Task<WindowsMediaSource> CreateAsync(Action<string> log)`; `TraySettings.AdbPath`.

- [ ] **Step 1: `TelaDois.Tray.csproj`**

Trocar `<TargetFramework>net10.0-windows</TargetFramework>` por:
```xml
    <TargetFramework>net10.0-windows10.0.19041.0</TargetFramework>
    <SupportedOSPlatformVersion>10.0.19041.0</SupportedOSPlatformVersion>
```
e acrescentar antes de `</Project>`:
```xml
  <ItemGroup>
    <!-- Painel do Android: o app web vai junto, em web\ ao lado do TelaDois.exe. -->
    <Content Include="..\..\..\web\app\**\*" LinkBase="web" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
  </ItemGroup>
```
Run: `dotnet build windows/TelaDois.sln -c Release` e `ls windows/src/TelaDois.Tray/bin/Release/net10.0-windows10.0.19041.0/web` (Expected: build ok; `index.html`, `js/`, `sw.js`, `fonts/`, `icons/` presentes).

- [ ] **Step 2: `TraySettings.AdbPath`**

Em `TraySettings.cs`, abaixo de `public string? Monitor { get; set; }`:
```csharp
    /// <summary>Caminho do adb.exe; vazio = procurar no PATH e no SDK do Android.</summary>
    public string? AdbPath { get; set; }
```

- [ ] **Step 3: `windows/src/TelaDois.Tray/WindowsMediaSource.cs`**

```csharp
using TelaDois.Core.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace TelaDois.Tray;

/// <summary>Mídia do Windows (o mesmo controle de mídia da barra de volume): Spotify, navegador, players.</summary>
internal sealed class WindowsMediaSource : IMediaSource, IDisposable
{
    private readonly GlobalSystemMediaTransportControlsSessionManager _manager;
    private readonly Action<string> _log;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private GlobalSystemMediaTransportControlsSession? _session;
    private volatile MediaState _current = MediaState.None;

    private WindowsMediaSource(GlobalSystemMediaTransportControlsSessionManager manager, Action<string> log)
    {
        _manager = manager;
        _log = log;
    }

    public MediaState Current => _current;
    public event Action<MediaState>? Changed;

    public static async Task<WindowsMediaSource> CreateAsync(Action<string> log)
    {
        var source = new WindowsMediaSource(await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), log);
        source._manager.CurrentSessionChanged += (_, _) => source.Attach();
        source.Attach();
        return source;
    }

    private void Attach()
    {
        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnSessionChanged;
            _session.PlaybackInfoChanged -= OnSessionChanged;
            _session.TimelinePropertiesChanged -= OnSessionChanged;
        }
        _session = _manager.GetCurrentSession();
        if (_session is not null)
        {
            _session.MediaPropertiesChanged += OnSessionChanged;
            _session.PlaybackInfoChanged += OnSessionChanged;
            _session.TimelinePropertiesChanged += OnSessionChanged;
        }
        _ = RefreshAsync();
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args) => _ = RefreshAsync();

    /// <summary>Nunca lança: uma sessão que some no meio da leitura só vira "nada tocando".</summary>
    private async Task RefreshAsync()
    {
        await _refreshGate.WaitAsync();
        try
        {
            var session = _session;
            MediaState state;
            if (session is null)
            {
                state = MediaState.None;
            }
            else
            {
                var playback = session.GetPlaybackInfo().PlaybackStatus switch
                {
                    GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => MediaPlayback.Playing,
                    GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => MediaPlayback.Paused,
                    _ => MediaPlayback.None,
                };
                if (playback == MediaPlayback.None)
                {
                    state = MediaState.None;
                }
                else
                {
                    var props = await session.TryGetMediaPropertiesAsync();
                    var timeline = session.GetTimelineProperties();
                    var cover = ReferenceEquals(props.Thumbnail, null) ? null : await ReadCoverAsync(props.Thumbnail);
                    var keepCover = _current.Title == props.Title && _current.Artist == props.Artist && cover is null ? _current.Cover : cover;
                    state = new MediaState(
                        playback,
                        props.Title ?? "",
                        props.Artist ?? "",
                        AppName(session.SourceAppUserModelId),
                        timeline.Position - timeline.StartTime,
                        timeline.EndTime - timeline.StartTime,
                        timeline.LastUpdatedTime,
                        keepCover);
                }
            }
            _current = state;
            Changed?.Invoke(state);
        }
        catch (Exception e)
        {
            _log($"mídia: não deu para ler a sessão: {e.Message}");
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private static async Task<byte[]?> ReadCoverAsync(IRandomAccessStreamReference reference)
    {
        using var stream = await reference.OpenReadAsync();
        if (stream.Size == 0 || stream.Size > MediaHub.MaxCoverBytes)
        {
            return null;
        }
        using var reader = new DataReader(stream);
        await reader.LoadAsync((uint)stream.Size);
        var bytes = new byte[stream.Size];
        reader.ReadBytes(bytes);
        return bytes;
    }

    private static string AppName(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return "";
        }
        var name = id.Split('!')[0];
        name = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
        return name.Contains('_') ? name.Split('_')[0].Split('.').Last() : name;
    }

    public async Task SendAsync(MediaCommand command, CancellationToken ct)
    {
        var session = _session ?? throw new InvalidOperationException("nenhuma mídia aberta no PC");
        var ok = command switch
        {
            MediaCommand.Toggle => await session.TryTogglePlayPauseAsync(),
            MediaCommand.Next => await session.TrySkipNextAsync(),
            MediaCommand.Previous => await session.TrySkipPreviousAsync(),
            _ => false,
        };
        if (!ok)
        {
            _log($"mídia: o app recusou o comando {command}");
        }
    }

    public void Dispose()
    {
        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnSessionChanged;
            _session.PlaybackInfoChanged -= OnSessionChanged;
            _session.TimelinePropertiesChanged -= OnSessionChanged;
        }
        _refreshGate.Dispose();
    }
}
```

- [ ] **Step 4: `TrayContext.cs`**

1. `using`s no topo:
```csharp
using System.Net;
using TelaDois.Core.Android;
using TelaDois.Core.Media;
using TelaDois.Core.Panel;
```
2. Campos (junto aos outros `private readonly`):
```csharp
    private readonly ToolStripMenuItem _androidItem;
    private readonly Task _android;
    private PanelServer? _panel;
    private WindowsMediaSource? _media;
```
3. No construtor, logo depois de `var menu = new ContextMenuStrip();`:
```csharp
        _androidItem = new ToolStripMenuItem("Android: iniciando") { Enabled = false };
        menu.Items.Add(_androidItem);
        menu.Items.Add(new ToolStripSeparator());
```
4. No fim do construtor (depois do `_running = Task.Run(...)`):
```csharp
        _android = Task.Run(() => RunAndroidAsync(_cts.Token));
```
5. Novo método na classe:
```csharp
    /// <summary>
    /// Painel do Android: mídia do Windows, servidor em localhost:7101 e ponte com o ADB. Roda numa tarefa de fundo;
    /// nunca lança (o motivo de cada falha vai ao registro e ao menu).
    /// </summary>
    private async Task RunAndroidAsync(CancellationToken ct)
    {
        try
        {
            _media = await WindowsMediaSource.CreateAsync(_log.Write);
            var hub = new MediaHub(_media, _log.Write);
            _panel = new PanelServer(PanelServer.DefaultPort, Path.Combine(AppContext.BaseDirectory, "web"), hub, _log.Write);
            try
            {
                _panel.Start();
                _log.Write($"painel do Android em http://localhost:{PanelServer.DefaultPort}/");
            }
            catch (HttpListenerException e)
            {
                _log.Write($"painel do Android indisponível: porta {PanelServer.DefaultPort} em uso ({e.Message})");
                PostToUi(() => _androidItem.Text = $"Android: porta {PanelServer.DefaultPort} em uso");
                return;
            }
            var adb = AdbLocator.Find(_settings.AdbPath);
            _log.Write(adb is null ? "adb: não encontrado" : $"adb: {adb}");
            var bridge = new AdbBridge(adb is null ? null : new SystemAdbRunner(adb), new AdbServerClient(AdbServerClient.DefaultEndpoint), PanelServer.DefaultPort, _log.Write);
            bridge.StatusChanged += status => PostToUi(() => _androidItem.Text = status.Text);
            PostToUi(() => _androidItem.Text = bridge.Status.Text);
            await bridge.RunAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            _log.Write($"painel do Android parou: {e.Message}");
            PostToUi(() => _androidItem.Text = "Android: parado (veja o registro)");
        }
    }
```
6. Em `ExitThreadCore`, logo depois do bloco `try { if (!_running.Wait(ExitWait)) ... } catch (AggregateException) { }`:
```csharp
        try
        {
            _android.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
        }
        try
        {
            _panel?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException e)
        {
            _log.Write($"ao sair: painel do Android não fechou: {e.GetBaseException().Message}");
        }
        _media?.Dispose();
```

- [ ] **Step 5: build e testes**

Run: `dotnet build windows/TelaDois.sln -c Release` (Expected: 0 avisos, 0 erros) e `dotnet test windows/TelaDois.sln -c Release` (Expected: todos verdes).

- [ ] **Step 6: teste manual curto no PC (sem celular)**

Publicar e abrir pelo Explorer (nunca `Start-Process` direto pelo Claude):
```powershell
dotnet publish windows/src/TelaDois.Tray/TelaDois.Tray.csproj -c Release -o builds/windows
Start-Process explorer.exe -ArgumentList '"D:\Projetos\TelaDois\builds\windows\TelaDois.exe"'
```
Conferir: `curl -s http://localhost:7101/ | head -5` mostra o HTML do painel; abrir `http://localhost:7101/?temp=20` no navegador do PC e, com uma música tocando no Spotify, ver o mini player com o título certo; `%LOCALAPPDATA%\TelaDois\tela-dois.log` mostra `painel do Android em http://localhost:7101/` e `adb: <caminho>`. Fechar pelo "Sair" da bandeja.

- [ ] **Step 7: commit**

```bash
git add windows/src/TelaDois.Tray
git commit -m "feat(tray): painel do Android na bandeja (mídia do Windows, servidor 7101, ponte com o ADB)"
```

---

### Task 9: aparelho real, documentação e grafo

**Files:**
- Modify: `CLAUDE.md`, `README.md`, `docs/INSTALACAO.md`, `docs/superpowers/specs/2026-12-20-etapa-7a-android-painel-design.md` (caminho `web/app/`)

- [ ] **Step 1: teste no Galaxy A54**

Com o `TelaDois.exe` publicado aberto e o A54 plugado e autorizado:
```bash
adb -s RXCX20804BA reverse --list            # deve listar tcp:7101 tcp:7101
adb -s RXCX20804BA shell am start -a android.intent.action.VIEW -d http://localhost:7101/ com.android.chrome
```
Instalar como app (Chrome, menu, "Instalar app"; o Pedro toca, ou via `adb shell input` com print antes de cada toque) e abrir pelo ícone. Conferir com prints (`adb exec-out screencap -p > builds/a54-<nome>.png`, girando o celular na horizontal):
- relógio, data, temperatura (aceitar a localização no celular) e bateria com o raio carregando;
- Spotify tocando no PC: mini player, página de música com capa, botões que mudam a música no PC;
- tela preta depois de 60 s e um toque acorda;
- "Sair" do TelaDois no PC: a música some, o relógio continua; reabrir o TelaDois: a música volta sozinha;
- cabo fora e abrir o app pelo ícone: abre do cache.

- [ ] **Step 2: documentação**

`CLAUDE.md`: na tabela de stack, linha `Painel Android (Etapa 7a) | HTML/CSS/JS em web/app/, servido pelo TelaDois.exe em localhost:7101 via adb reverse; testes Node + Playwright (Chromium) em web/`; na estrutura de pastas, `web/` e `TelaDois.Core/{Media,Panel,Android}`; em "Como rodar", `cd web && npm ci && npx playwright install chromium`, `node serve.mjs 5180`, `node --test tests/unit/`, `npx playwright test`; nas decisões, a linha "Painel Android como app web servido pelo PC pelo cabo (decisão do Pedro em 20/12/2026): sem APK; HttpListener só no loopback; service worker para funcionar com o PC desligado; adb rodado sem redirecionar saídas (start-server herda o stderr)". Sem travessões no texto novo.

`README.md` e `docs/INSTALACAO.md`: seção "No Android" com os passos da seção 5 da especificação.

Na especificação, trocar as menções de `web/index.html` etc. por `web/app/...` (tabela 2.1) e a linha "um ponto discreto 'PC desconectado'..." por "a página de música, os pontos e o mini player somem".

- [ ] **Step 3: grafo e testes finais**

Run: `uv tool run --from graphifyy python -m graphify update .`, `dotnet test windows/TelaDois.sln -c Release`, `cd web && node --test tests/unit/ && npx playwright test`.
Expected: tudo verde.

- [ ] **Step 4: commit e push**

```bash
git add -A CLAUDE.md README.md docs graphify-out
git commit -m "docs: painel Android (Etapa 7a) no guia, README e instalação; grafo atualizado"
git push -u origin etapa-7a-android-painel
```
Conferir `windows-test` e `web-test` verdes no GitHub (`gh run list --branch etapa-7a-android-painel`, confirmar com `gh run view <id> --json status,conclusion`).
