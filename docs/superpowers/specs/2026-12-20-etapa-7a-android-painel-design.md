# Etapa 7a: painel fixo no Android (Modo Descanso web servido pelo PC)

Data: 20/12/2026 · Branch: `etapa-7a-android-painel` (sai de `etapa-6a-instalador`)

## 1. Objetivo

Levar o Modo Descanso do TelaDois para os celulares Android do Pedro (primeiro aparelho: Samsung Galaxy A54, Android 17, Chrome 159, tela 1080x2340) como um **painel fixo** na mesa: relógio, data, clima, bateria, tela preta por inatividade e uma página de música com o que estiver tocando no Windows, com capa e botões.

Decisões do Pedro (20/12/2026):
- Android como **app web no Chrome** (sem APK, sem loja).
- Painel e música **servidos pelo app do PC pelo cabo** (`adb reverse`), guardados no celular para funcionar com o PC desligado (opção A).
- Versão 1 = o que o Modo Descanso já tem **mais a música do PC**. Agenda do Zênite e status do PC ficam para depois.

Fora desta etapa: Segunda Tela no Android (Etapa 7b), agenda e tarefas do Zênite, status do PC e botão de ligar o PC, empacotar o `adb` no instalador.

## 2. Arquitetura

```
Celular (Chrome, app instalado)            PC (TelaDois.exe na bandeja)
┌──────────────────────────────┐   cabo   ┌──────────────────────────────────────┐
│ http://localhost:7101/        │◀──adb───▶│ PanelServer (HttpListener, só        │
│  index.html, módulos JS,      │ reverse  │  localhost:7101): arquivos de web/,   │
│  service worker (cache)       │          │  /media/capa e WebSocket /ws          │
│ WebSocket /ws ◀── media ──────┼──────────┼── MediaHub ◀── IMediaSource          │
│              ─── cmd ────────▶│          │                  (Windows: GSMTC)    │
└──────────────────────────────┘          │ AdbBridge: track-devices + reverse   │
                                           └──────────────────────────────────────┘
```

### 2.1 Celular: pasta `web/app/` (nova; testes e ferramentas ficam em `web/`)

Deriva do `prototype/` aprovado (mesmos tokens de `docs/design/tokens.md`). O `prototype/` não muda: continua publicado no GitHub Pages e testado no WebKit.

| Arquivo | Responsabilidade |
|---|---|
| `web/app/index.html` | Estrutura das páginas Relógio e Música, camada preta, aviso de girar |
| `web/app/styles.css` | Visual do protótipo, sem os itens de demonstração (sem caixa de instruções) |
| `web/app/manifest.webmanifest` | Nome TelaDois, `display: fullscreen`, `orientation: landscape`, fundo preto, ícones 192 e 512 |
| `web/app/sw.js` | Service worker: guarda os arquivos do painel (cache com versão) e responde do cache quando o PC não está acessível; `/ws` e `/media/*` nunca passam pelo cache |
| `web/app/fonts/` | Sofia Sans Extra Condensed 800 em woff2 (licença OFL, arquivo `OFL.txt` junto), para funcionar offline |
| `web/app/js/main.js` | Liga os módulos |
| `web/app/js/clock.js` | Relógio e data (pt-BR) |
| `web/app/js/weather.js` | Temperatura pela Open-Meteo a cada 30 min; sem localização ou sem rede, a temperatura fica escondida |
| `web/app/js/battery.js` | `navigator.getBattery()`: nível e se está carregando; sem a API, o anel fica escondido |
| `web/app/js/dim.js` | Tela preta após 60 s sem toque (fade 1,2 s); o toque com a tela preta só acorda e não aciona botões; Wake Lock da tela, renovado ao voltar a ficar visível |
| `web/app/js/music.js` | Cliente do WebSocket: estado da música, interpolação da posição entre mensagens, botões, reconexão |
| `web/app/js/format.js` | Funções puras (hora, tempo da música, reconexão) testáveis em Node |

Parâmetros de URL para testes (como no protótipo): `?dim=<s>`, `?temp=<°C>`, `?ws=<url>` (endereço do WebSocket; padrão `ws://localhost:7101/ws`).

### 2.2 PC: `TelaDois.Core` (net10.0, testável sem Windows)

| Tipo | Responsabilidade |
|---|---|
| `Android/AdbServerClient` | Fala com o servidor do ADB em `127.0.0.1:5037` pelo protocolo de texto (`host:track-devices`): devolve a lista de aparelhos e seus estados a cada mudança |
| `Android/AdbBridge` | Para cada aparelho em estado `device`, roda `adb -s <serial> reverse tcp:7101 tcp:7101` (via `IProcessRunner`, já usado no projeto); guarda o estado por aparelho (`autorizado e ligado`, `não autorizado`, `sem adb`) para a bandeja; se o servidor do ADB não responder, roda `adb start-server` e tenta de novo após 2 s, 5 s e depois a cada 10 s |
| `Android/AdbLocator` | Acha o `adb.exe`: configuração `adbPath` em `settings.json`, depois o `PATH`, depois `%LOCALAPPDATA%\Android\Sdk\platform-tools` |
| `Panel/PanelServer` | `HttpListener` em `http://localhost:7101/` (sem administrador). Serve os arquivos de `web/app/` (tipos MIME fixos, sem listar pastas, sem `..`), `/media/capa` (bytes da capa atual) e o WebSocket `/ws`. Cabeçalho `Cache-Control: no-cache` nos arquivos para o service worker sempre conferir a versão nova |
| `Panel/PanelProtocol` | Serializa e lê as mensagens JSON (seção 3) |
| `Media/IMediaSource` | Interface: estado atual da mídia, evento de mudança, `SendAsync(MediaCommand)` |
| `Media/MediaHub` | Recebe o estado do `IMediaSource`, guarda o último, transmite a todos os WebSockets conectados e encaminha os comandos |

### 2.3 PC: `TelaDois.Tray`

- `Media/WindowsMediaSource`: implementa `IMediaSource` com `GlobalSystemMediaTransportControlsSessionManager` (sessão atual, título, artista, capa, tocando ou pausado, posição e duração; comandos tocar ou pausar, próxima, anterior). O Tray passa para `net10.0-windows10.0.19041.0` (o instalador já exige Windows 10 2004).
- Liga `AdbBridge`, `PanelServer` e `MediaHub` na inicialização, junto do túnel do iPhone (que não muda).
- Menu da bandeja ganha a linha **"Android: <estado>"** (por exemplo "Galaxy A54 conectado", "aceite a depuração USB no celular", "adb não encontrado").
- A pasta `web/app/` vai junto no `dotnet publish` (copiada para `web\` ao lado do `TelaDois.exe`).

## 3. Protocolo do WebSocket `/ws`

Texto JSON, uma mensagem por quadro.

PC para celular:
```json
{"type":"hello","version":1}
{"type":"media","state":"playing","title":"Maré Alta","artist":"Trio Litoral","app":"Spotify","positionMs":97000,"durationMs":214000,"coverId":"a1b2c3","sentAt":1734739200000}
{"type":"media","state":"none"}
```
- `state`: `playing`, `paused` ou `none` (nada tocando ou sem sessão). Em `none` os demais campos não vêm.
- `coverId`: muda quando a capa muda; o celular busca `/media/capa?id=<coverId>`. Sem capa, `coverId` vem vazio e o celular usa o gradiente padrão.
- `positionMs`, `durationMs`: podem vir 0 quando o app não informa; o celular esconde a barra de progresso nesse caso.
- O PC manda `media` a cada mudança e, enquanto toca, a cada 5 s para corrigir a posição.

Celular para PC:
```json
{"type":"cmd","action":"toggle"}
```
- `action`: `toggle`, `next` ou `prev`. Ação desconhecida ou JSON inválido: o PC ignora e registra no log.

## 4. Erros e estados

| Situação | Comportamento |
|---|---|
| PC desligado, TelaDois fechado ou cabo fora | O painel abre do cache do service worker com o relógio, a data, o clima e a bateria; a página de música, os pontos de página e o mini player somem |
| WebSocket caiu | Reconecta após 1 s, 2 s, 5 s e depois a cada 5 s; ao voltar, o PC manda o estado atual |
| Celular não autorizado ou sem `adb` | O painel em cache funciona; a bandeja mostra o motivo |
| Porta 7101 ocupada no PC | Registra no log e mostra na bandeja "painel do Android indisponível: porta 7101 em uso" |
| Nada tocando | Sem mini player; a página de música mostra "Nada tocando no PC" |
| Capa grande | O PC entrega a capa como veio do Windows; acima de 2 MB não entrega (`coverId` vazio) |

Segurança: o servidor escuta só no loopback do PC e o celular só alcança pelo `adb reverse`; nada fica exposto no Wi-Fi. Os comandos aceitos são só os três de mídia.

## 5. Instalação no celular (uma vez)

1. Plugar no PC com o TelaDois aberto; aceitar a depuração USB.
2. No Chrome: `http://localhost:7101` → menu → **Instalar app**.
3. Abrir o TelaDois pelo ícone (abre em tela cheia, na horizontal).
4. Recomendado no Samsung: Configurações > Bateria > **Proteção da bateria** (limita a 80% e protege a bateria ligada no cabo o dia todo).

## 6. Testes

- **Node (`node --test`)**: funções puras de `web/app/js/format.js` (hora, `m:ss`, sequência de reconexão, interpolação da posição).
- **Playwright (Chromium, emulação de Android em paisagem)**, em `web/tests/`: relógio, temperatura fixa, bateria simulada, escurecer e acordar sem acionar botões, música com um servidor WebSocket falso (aparece, botões mandam `cmd`, some ao cair a conexão, volta ao reconectar), funcionamento offline pelo service worker.
- **xUnit**: `AdbServerClient` contra um servidor ADB falso (listas, mudanças, conexão recusada), `AdbBridge` com `IProcessRunner` falso (reverse por aparelho, não autorizado, reinício do servidor), `PanelServer` de verdade numa porta livre (arquivos, `..` recusado, `/media/capa`, WebSocket com `hello` e estado atual, comando encaminhado ao `IMediaSource` falso), `PanelProtocol` (JSON de ida e volta, entradas inválidas).
- **Workflows**: `windows-test.yml` passa a rodar os testes novos; um job novo `web-test` roda Node e Playwright.
- **Aparelho real (A54)**: com o `TelaDois.exe` publicado, conferir por ADB (prints da tela) relógio, bateria, música tocando no Spotify do PC, botões, PC fechado com o painel ainda aberto.

## 7. Critérios de pronto

- No A54 instalado como app: relógio, data, temperatura, bateria e tela preta funcionando; música do Windows com capa e botões; com o TelaDois fechado o painel abre e o relógio funciona.
- Testes Node, Playwright e xUnit verdes localmente e no CI.
- Túnel e Segunda Tela do iPhone continuam funcionando (testes existentes verdes).
