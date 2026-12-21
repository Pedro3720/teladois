# Graph Report - TelaDois  (2026-12-21)

## Corpus Check
- 217 files · ~115,445 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 14 file(s) not represented in the graph (top: (none) 4, .h264 3, .iss 1)

## Summary
- 2705 nodes · 7953 edges · 115 communities (92 shown, 23 thin omitted)
- Extraction: 78% EXTRACTED · 22% INFERRED · 0% AMBIGUOUS · INFERRED: 1751 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `e23c9305`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- .RunAsync
- AdbBridge
- web/package.json
- Program.RunOnVirtualAsync
- main.js
- web-test.yml
- Open-Meteo Weather
- StillSamplesTests
- PanelServerTests
- Clock Formatting
- PanelServer
- UsbLink
- Prototype Package Config
- Task
- TelaDois.LatencyBench.Tests.csproj
- FakeReadStream
- Prototype Rest Mode JS
- Install & Tunnel Decisions
- Foundation
- DimState
- Clock Page & Battery Ring
- PC<->iPhone protocol (HELLO, CONFIG, VIDEO, KEYFRAME_REQ, PING/PONG, BYE)
- MediaHub
- LinkStatsMeter
- Prototype Static Server
- EncodeSettings
- ios-test workflow (swift test + XCUITest + screenshots)
- MediaCommand
- Swift Package Manifest
- FakeProcess
- LinkSessionState
- TimeSpan
- TelaDoisCore
- TelaDois
- FakeProcess
- Fact
- RestScreenUITests
- BenchResult
- MonitorMode
- LinkFrame
- LinkEndReason
- CancellationToken
- TelaDois.Core.Link
- TelaDois.Core.Video
- FakeUsbmuxd
- LinkMessageType
- WindowsMediaSource
- PanelProtocolTests
- steps
- TrayContext
- TraySettings
- H264NALUnit
- HelloInfo
- Win32DisplayApi
- FakeVirtualMonitor
- Etapa 5c — o 3º monitor some quando desligado + tela preta no iPhone — Especificação de Design
- List
- sw.js
- Sendable
- TelaDois.Core.Display
- IReadOnlyList
- system_net
- ValueTask
- BenchStatsTests
- BenchScreen
- Arrival
- .Parse
- VirtualDisplayTests
- MarkerCodeTests
- SceneWindows.cs
- AccessUnitReader
- steps
- InlineData
- PixelRect
- CLAUDE.md (TelaDois project guide)
- Sendable
- PanelServerTests.cs
- ios-build.yml
- TelaDois.LatencyBench
- prototype-test.yml
- AccessUnitReaderTests
- MonitorMode.cs
- VirtualDisplay
- Hotkey
- steps
- FfmpegLocator.Find
- FakeDisplayApi
- windows-test.yml
- steps
- BenchForm
- .Attach
- DriverPipe
- FeedStream
- DisplayOutput
- project.yml
- VideoConfig
- TimestampedStream
- base
- Theory
- Etapa 5d — menos atraso e menos engasgos na Segunda Tela — Especificação de Design
- main
- IScreenSwitch
- IVideoSwitch
- FfmpegCapture.RunOnceAsync
- Bancada da Etapa 5d — 1ª matriz completa (2026-10-21)
- verificar-apple.ps1
- NOTAS-DA-VERSAO.md

## God Nodes (most connected - your core abstractions)
1. `FakeVirtualMonitor` - 74 edges
2. `MonitorMode` - 65 edges
3. `VirtualDisplay` - 64 edges
4. `VideoFeedFactory` - 59 edges
5. `VideoFeedFactoryTests` - 49 edges
6. `FakeProcess` - 48 edges
7. `VideoConfig` - 46 edges
8. `EncodeSettings` - 45 edges
9. `VirtualDisplayTests` - 44 edges
10. `FakeProcessRunner` - 44 edges

## Surprising Connections (you probably didn't know these)
- `Rotate hint overlay (portrait message)` --semantically_similar_to--> `Landscape-only, full-screen, hidden status bar, iPhone-only settings`  [INFERRED] [semantically similar]
  prototype/index.html → ios/project.yml
- `2. Tabela completa` --references--> `AccessUnitReader`  [INFERRED]
  docs/medicoes/2026-10-21-bancada-5d.md → windows/src/TelaDois.Core/Video/AccessUnitReader.cs
- `Decisão (fecha a §6)` --references--> `AccessUnitReader`  [INFERRED]
  docs/medicoes/2026-10-21-bancada-5d.md → windows/src/TelaDois.Core/Video/AccessUnitReader.cs
- `4. Tratamento de erros` --references--> `FrameQueue`  [INFERRED]
  docs/superpowers/specs/2026-10-19-etapa-5a-video-pelo-cabo-design.md → windows/src/TelaDois.Core/Video/FrameQueue.cs
- `3.2 iPhone (Swift)` --references--> `H264Parser`  [INFERRED]
  docs/superpowers/specs/2026-10-19-etapa-5a-video-pelo-cabo-design.md → ios/Packages/TelaDoisCore/Sources/TelaDoisCore/H264Parser.swift

## Import Cycles
- None detected.

## Hyperedges (group relationships)
- **GitHub Actions CI workflows gating the TelaDois branches** — _github_workflows_ios_test, _github_workflows_ios_build, _github_workflows_windows_test, _github_workflows_prototype_test, _github_workflows_pages [INFERRED 0.85]
- **PC <-> iPhone USB link: usbmuxd transport, protocol and endpoints** — docs_superpowers_specs_2026_10_16_iphone_segunda_tela_descanso_design_usbmuxd_transport, docs_superpowers_specs_2026_10_16_iphone_segunda_tela_descanso_design_protocol, docs_superpowers_specs_2026_10_16_iphone_segunda_tela_descanso_design_usblink, docs_superpowers_specs_2026_10_16_iphone_segunda_tela_descanso_design_devicewatcher, docs_superpowers_specs_2026_10_16_iphone_segunda_tela_descanso_design_streamsender, claude_rule_protocol_parity [INFERRED 0.85]
- **Unsigned .ipa delivery: CI build, inspection, xtool/Sideloadly install** — _github_workflows_ios_build, _github_workflows_ios_build_ipa_artifact, claude_rule_ipa_inspection, claude_decision_unsigned_ipa, docs_instalacao_xtool_method, docs_instalacao_sideloadly_method [INFERRED 0.85]

## Communities (115 total, 23 thin omitted)

### Community 0 - ".RunAsync"
Cohesion: 0.13
Nodes (21): LinkFrameReader, IVideoFeed, Config, Kind, Meters, FakePhone, LinkSessionTests, GatedFeed (+13 more)

### Community 1 - "AdbBridge"
Cohesion: 0.06
Nodes (36): 1. Objetivo, 3. Protocolo do WebSocket `/ws`, 4. Erros e estados, 5. Instalação no celular (uma vez), 6. Testes, 7. Critérios de pronto, Etapa 7a: painel fixo no Android (Modo Descanso web servido pelo PC), AdbBridge (+28 more)

### Community 2 - "web/package.json"
Cohesion: 0.07
Nodes (16): START, ws, devDependencies, @playwright/test@1.64.1, ws@^8.18.0, @playwright/test, name, private (+8 more)

### Community 3 - "Program.RunOnVirtualAsync"
Cohesion: 0.16
Nodes (5): ScheduledTaskSwitch, Timeout, SystemProcessRunner, LocalDriverGate, VirtualDisplayLocalTests

### Community 4 - "main.js"
Cohesion: 0.13
Nodes (23): startBattery(), startClock(), startDim(), currentPosition(), formatClock(), formatTrackTime(), formatWeekday(), pad2() (+15 more)

### Community 5 - "web-test.yml"
Cohesion: 0.08
Nodes (25): concurrency, cancel-in-progress, group, run, jobs, test, name, on (+17 more)

### Community 6 - "Open-Meteo Weather"
Cohesion: 0.09
Nodes (8): OpenMeteo, MissingTemperature, Response, Current, CodingKeys, temperature, OpenMeteoTests, WeatherProvider

### Community 7 - "StillSamplesTests"
Cohesion: 0.11
Nodes (9): StillSamplesTests, BenchScenarios, All, PhaseBucket, StillSample, StillSamples, StillSchedule, StillThresholds (+1 more)

### Community 9 - "Clock Formatting"
Cohesion: 0.11
Nodes (6): Darwin, Foundation, ClockFormatter, ClockText, ClockFormatterTests, XCTestCase

### Community 11 - "UsbLink"
Cohesion: 0.11
Nodes (3): 3.2 iPhone (Swift), UsbLink, VideoRenderer

### Community 12 - "Prototype Package Config"
Cohesion: 0.22
Nodes (9): devDependencies, @playwright/test@1.64.1, @playwright/test, name, private, scripts, serve, test (+1 more)

### Community 13 - "Task"
Cohesion: 0.18
Nodes (3): VideoFeedFactory, OutputWait, VideoFeedFactoryTests

### Community 14 - "TelaDois.LatencyBench.Tests.csproj"
Cohesion: 0.08
Nodes (19): net10.0-windows10.0.19041.0, Microsoft.Extensions.TimeProvider.Testing (10.0.0), net10.0, Microsoft.NET.Sdk, Microsoft.NET.Sdk, net10.0, coverlet.collector (6.0.4), Microsoft.NET.Test.Sdk (17.14.1) (+11 more)

### Community 15 - "FakeReadStream"
Cohesion: 0.14
Nodes (6): FakeReadStream, CanRead, CanSeek, CanWrite, Length, Position

### Community 16 - "Prototype Rest Mode JS"
Cohesion: 0.23
Nodes (12): armDimTimer(), changeTrack(), fetchTemp(), keepScreenOn(), renderClock(), renderMusic(), showTemp(), start() (+4 more)

### Community 17 - "Install & Tunnel Decisions"
Cohesion: 0.25
Nodes (9): usbmuxd USB tunnel (127.0.0.1:7100), Install on iPhone via xtool in WSL (bash -lc, USBMUXD_SOCKET_ADDRESS), INSTALACAO.md (install TelaDois on iPhone without paid account), iTunes/iCloud web installers (not Microsoft Store) for Apple Mobile Device Support, iPhone Developer Mode and trusting the Apple ID, Sideloadly install method (alternative), WSL mirrored networking so Ubuntu reaches Windows usbmuxd 127.0.0.1:27015, xtool install method (primary) (+1 more)

### Community 18 - "Foundation"
Cohesion: 0.11
Nodes (12): Etapa 2: native Modo Descanso (done), Etapa 3: Spotify (deferred), Modo Descanso (StandBy-style rest mode), Open-Meteo weather API, Behavior tokens (60 s dim with 1.2 s fade, wake tap does not press buttons), BatteryService (UIDevice), DimController (60 s inactivity, black screen, brightness 0), RestScreen (Clock and Music pages) (+4 more)

### Community 19 - "DimState"
Cohesion: 0.07
Nodes (10): DimState, DimStateTests, AppSettings, BatteryMonitor, RestScreenView, .body, ScreenBrightness, .screen (+2 more)

### Community 20 - "Clock Page & Battery Ring"
Cohesion: 0.17
Nodes (5): BatteryRingView, .body, .percent, ClockPageView, .body

### Community 21 - "PC<->iPhone protocol (HELLO, CONFIG, VIDEO, KEYFRAME_REQ, PING/PONG, BYE)"
Cohesion: 0.09
Nodes (22): Step 1: update CLAUDE.md, Etapa 4: USB tunnel (done, tested on iPhone), Etapa 5: Segunda Tela (next: virtual monitor + FFmpeg + video), Segunda Tela (PC second monitor over USB), TelaDois app (iPhone second screen + standby), Virtual Display Driver (pipe MTTVirtualDisplayPipe), Design spec: iPhone second screen + Modo Descanso, AppState (rest <-> secondScreen state machine) (+14 more)

### Community 22 - "MediaHub"
Cohesion: 0.27
Nodes (7): MediaHub, MediaState, FakeMediaSource, Commands, Current, FailWith, MediaHubTests

### Community 23 - "LinkStatsMeter"
Cohesion: 0.19
Nodes (4): LinkStatsMeter, DurationTally, .average, LinkStatsMeterTests

### Community 24 - "Prototype Static Server"
Cohesion: 0.27
Nodes (4): ROOT, TYPES, ROOT, TYPES

### Community 25 - "EncodeSettings"
Cohesion: 0.07
Nodes (21): 3. Experimentos (Intel QSV, PC do trabalho), EncoderProfile, CropsToEven, EncoderProfiles, Candidates, EncodeSettings, Bitrate, Bufsize (+13 more)

### Community 26 - "ios-test workflow (swift test + XCUITest + screenshots)"
Cohesion: 0.11
Nodes (9): ios-build workflow (unsigned Release .ipa), App icon check step (Assets.car, CFBundleIconName=AppIcon), TelaDois-ipa artifact (TelaDois.ipa + BUILD_INFO.txt), ios-test workflow (swift test + XCUITest + screenshots), screenshots artifact (renamed simulator prints), UI-test launch arguments (-TDFixedDate, -TDDimSeconds, ...), App icon (icone-1024.png, Canva), install-xcodegen.sh script (+1 more)

### Community 27 - "MediaCommand"
Cohesion: 0.13
Nodes (14): 2.1 Celular: pasta `web/app/` (nova; testes e ferramentas ficam em `web/`), 2.2 PC: `TelaDois.Core` (net10.0, testável sem Windows), 2.3 PC: `TelaDois.Tray`, 2. Arquitetura, IMediaSource, Current, MediaCommand, Next (+6 more)

### Community 31 - "FakeProcess"
Cohesion: 0.19
Nodes (10): FfmpegCapture, Config, Dropped, Meters, BlockingStream, IsDisposed, ReadStarted, FakeProcessRunner (+2 more)

### Community 32 - "LinkSessionState"
Cohesion: 0.25
Nodes (4): LinkSessionState, Action, send, LinkSessionStateTests

### Community 33 - "TimeSpan"
Cohesion: 0.11
Nodes (10): FrameQueue, Dropped, DurationSummary, VideoMeters, Tally, VideoMetersSnapshot, VideoStatsLine, FrameQueueTests (+2 more)

### Community 34 - "TelaDoisCore"
Cohesion: 0.08
Nodes (10): AVFoundation, CoreLocation, SecondScreenView, VideoLayerView, Theme, Observation, SwiftUI, TelaDoisCore (+2 more)

### Community 35 - "TelaDois"
Cohesion: 0.09
Nodes (24): targets, package, target, schemes, TelaDois, buildPhase, excludes, path (+16 more)

### Community 36 - "FakeProcess"
Cohesion: 0.19
Nodes (8): 3.1 PC (C#, `windows/src/TelaDois.Core`), EncoderProbe, ProbeTimeout, ScheduledTaskSwitchTests, FakeProcess, Output, RecentErrors, EncoderProbeTests

### Community 37 - "Fact"
Cohesion: 0.10
Nodes (8): LinkFrame, MessageType, LinkFrameDecoder, LinkMessages, LinkStats, LinkProtocolTests, SteadyFeed, Config

### Community 38 - "RestScreenUITests"
Cohesion: 0.15
Nodes (3): close, FakePC, RestScreenUITests

### Community 39 - "BenchResult"
Cohesion: 0.22
Nodes (10): BenchResult, IdealMedianMs, IdealP95Ms, IdealStill, Still, Suspect, StillSplit, HasIdleReference (+2 more)

### Community 40 - "MonitorMode"
Cohesion: 0.18
Nodes (6): MonitorMode, IsConnected, State, WantsDark, WantsVideo, MonitorModeTests

### Community 41 - "LinkFrame"
Cohesion: 0.10
Nodes (8): 3.2 iPhone (Swift), bigEndianBytes(), LinkFrame, LinkFrameDecoder, LinkProtocol, LinkVideoFrame, readBigEndian(), LinkProtocolTests

### Community 42 - "LinkEndReason"
Cohesion: 0.40
Nodes (5): LinkEndReason, Bye, Cancelled, Closed, Timeout

### Community 44 - "TelaDois.Core.Link"
Cohesion: 0.14
Nodes (4): TelaDois.Core.Link, TelaDois.Core.Tests.Fakes, TelaDois.Core.Tests, TelaDois.Core.Usbmux

### Community 45 - "TelaDois.Core.Video"
Cohesion: 0.13
Nodes (3): TelaDois.Core, TelaDois.Core.Tests.Video, TelaDois.Core.Video

### Community 46 - "FakeUsbmuxd"
Cohesion: 0.05
Nodes (32): LinkSessionOptions, Default, FirstFrameTimeout, StatsInterval, TunnelStatusText, Plist, UsbmuxClient, DefaultEndpoint (+24 more)

### Community 47 - "LinkMessageType"
Cohesion: 0.18
Nodes (11): LinkMessageType, Bye, Config, Hello, KeyframeRequest, Ping, Pong, Screen (+3 more)

### Community 50 - "steps"
Cohesion: 0.18
Nodes (11): id, if, name, run, uses, with, working-directory, steps (+3 more)

### Community 52 - "TrayContext"
Cohesion: 0.13
Nodes (4): FileLog, Program, TrayContext, FileLogTests

### Community 53 - "TraySettings"
Cohesion: 0.33
Nodes (4): TraySettings, AdbPath, FilePath, Monitor

### Community 54 - "H264NALUnit"
Cohesion: 0.17
Nodes (6): 5. Testes, H264NALType, H264NALUnit, .isVCL, H264Parser, H264ParserTests

### Community 55 - "HelloInfo"
Cohesion: 0.25
Nodes (6): HelloInfo, LinkStatus, VideoKind, Extend, Mirror, TunnelStatusTextTests

### Community 56 - "Win32DisplayApi"
Cohesion: 0.17
Nodes (7): Win32DisplayApi, DevMode, DisplayDevice, MonitorEnumProc, MonitorInfoEx, Persist, Rect

### Community 57 - "FakeVirtualMonitor"
Cohesion: 0.05
Nodes (34): IVirtualMonitor, VirtualMonitorFeed, Config, Kind, Meters, FakeVirtualMonitor, Attached, AttachError (+26 more)

### Community 58 - "Etapa 5c — o 3º monitor some quando desligado + tela preta no iPhone — Especificação de Design"
Cohesion: 0.14
Nodes (13): 1. Objetivos, 2.1 Medições que sustentam a decisão (driver 25.7.23, PC Intel, 2026-10-20), 2.2 Instalador (`tools/vdd/instalar-vdd.ps1`, administrador, uma vez por PC), 2.3 TelaDois (sem administrador), 2.4 Riscos a validar no 1º passo do plano (driver real), 2. Parte A — o monitor só existe enquanto está em uso, 3.1 Protocolo (Swift e C#, bytes de referência nos dois testes), 3.2 PC (+5 more)

### Community 60 - "List"
Cohesion: 0.16
Nodes (7): BenchOptions, DurationGiven, MonitorSize, Seed, BenchRun, BenchRunner, Program

### Community 62 - "Sendable"
Cohesion: 0.24
Nodes (4): Dispatch, MainLagProbe, VideoStats, os

### Community 66 - "system_net"
Cohesion: 0.24
Nodes (3): TelaDois.Core.Tests.Android, TelaDois.Core.Android, Loopback

### Community 67 - "ValueTask"
Cohesion: 0.08
Nodes (5): FailingStream, GatedStream, AtGate, Open, RandomChunkStream

### Community 68 - "BenchStatsTests"
Cohesion: 0.20
Nodes (3): BenchStatsTests, BenchStats, CsvHeader

### Community 69 - "BenchScreen"
Cohesion: 0.16
Nodes (3): BenchScreen, DwmTimingInfo, WindowRect

### Community 70 - "Arrival"
Cohesion: 0.27
Nodes (4): LatencyMatcherTests, Arrival, DrawEvent, LatencyMatcher

### Community 71 - ".Parse"
Cohesion: 0.19
Nodes (4): BenchOptionsTests, TempRepo, Deep, Root

### Community 72 - "VirtualDisplayTests"
Cohesion: 0.17
Nodes (8): IDeviceSwitch, VirtualDisplayTests, FakeDeviceSwitch, Accepts, Available, HoldDisable, OnRun, Runs

### Community 74 - "SceneWindows.cs"
Cohesion: 0.17
Nodes (3): NoiseWindow, SceneWindow, ScrollWindow

### Community 75 - "AccessUnitReader"
Cohesion: 0.16
Nodes (4): AccessUnitReader, ReaderTimingTests, ChunkedStream, ReaderTiming

### Community 76 - "steps"
Cohesion: 0.11
Nodes (17): concurrency, cancel-in-progress, group, env, DEVELOPER_DIR, jobs, test, name (+9 more)

### Community 77 - "InlineData"
Cohesion: 0.15
Nodes (4): BenchVariantsTests, BenchVariant, BenchVariants, All

### Community 78 - "PixelRect"
Cohesion: 0.30
Nodes (4): BenchLayoutTests, BenchLayout, Marker, PixelRect

### Community 79 - "CLAUDE.md (TelaDois project guide)"
Cohesion: 0.09
Nodes (27): /encerrar skill (end-of-session routine), Step 5: commit and push (never force, no merge to main), Step 3: handoff between computers, Step 4: pre-commit secret/security check, Step 6: summary for the user, Step 2: verify Claude Code environment for real, pages workflow (publish prototype to GitHub Pages), prototype-test workflow (Playwright WebKit) (+19 more)

### Community 80 - "Sendable"
Cohesion: 0.11
Nodes (21): TouchResult, passThrough, wokeUp, LinkDecodeError, payloadTooLarge, .messageType, LinkHello, LinkMessageType (+13 more)

### Community 81 - "PanelServerTests.cs"
Cohesion: 0.11
Nodes (6): TelaDois.Core.Media, TelaDois.Tray, TelaDois.Core.Panel, TelaDois.Core.Tests.Media, TelaDois.Core.Tests.Panel, AppIcon

### Community 84 - "ios-build.yml"
Cohesion: 0.07
Nodes (27): runs-on, steps, timeout-minutes, concurrency, cancel-in-progress, group, env, DEVELOPER_DIR (+19 more)

### Community 86 - "prototype-test.yml"
Cohesion: 0.08
Nodes (25): concurrency, cancel-in-progress, group, run, jobs, test, name, on (+17 more)

### Community 88 - "MonitorMode.cs"
Cohesion: 0.22
Nodes (8): DarkToggleResult, NoVideo, TurnedDark, TurnedLit, ToggleResult, NoPhone, TurnedOff, TurnedOn

### Community 89 - "VirtualDisplay"
Cohesion: 0.23
Nodes (5): 2. Bancada de medição (ferramenta, não vai no TelaDois), VirtualDisplay, PollInterval, PowerOffWait, PowerOnWait

### Community 91 - "Hotkey"
Cohesion: 0.16
Nodes (4): KeyboardLayout, Hotkey, Registered, KeyboardLayoutLocalTests

### Community 92 - "steps"
Cohesion: 0.07
Nodes (27): concurrency, cancel-in-progress, group, environment, runs-on, steps, timeout-minutes, name (+19 more)

### Community 93 - "FfmpegLocator.Find"
Cohesion: 0.10
Nodes (16): 1. Objetivo, 2. Peças, 3.1 App do PC (C#), 3.2 Driver (`tools/vdd/`), 3.3 Apple (`tools/instalador/verificar-apple.ps1`, novo), 3.4 Instalador (`installer/TelaDois.iss`, Inno Setup 6), 3.5 Montagem (`installer/montar.ps1`, novo), 3.6 GitHub (+8 more)

### Community 95 - "FakeDisplayApi"
Cohesion: 0.12
Nodes (13): DisplayBounds, DisplayDeviceInfo, IDisplayApi, FakeDisplayApi, Applied, BoundsList, DeviceList, DpiAsked (+5 more)

### Community 97 - "windows-test.yml"
Cohesion: 0.09
Nodes (21): concurrency, cancel-in-progress, group, jobs, test, name, on, push (+13 more)

### Community 98 - "steps"
Cohesion: 0.06
Nodes (40): concurrency, cancel-in-progress, group, GH_TOKEN, TAG, VERSION, outputs, runs-on (+32 more)

### Community 99 - "BenchForm"
Cohesion: 0.12
Nodes (5): BenchForm, CreateParams, ShowWithoutActivation, MarkerWindow, Code

### Community 100 - ".Attach"
Cohesion: 0.15
Nodes (4): IDriverPipe, DisplayChangeException, Code, NoPipe

### Community 101 - "DriverPipe"
Cohesion: 0.39
Nodes (3): DriverPipe, Timeout, DriverPipeTests

### Community 102 - "FeedStream"
Cohesion: 0.16
Nodes (6): FeedStream, CanRead, CanSeek, CanWrite, Length, Position

### Community 103 - "DisplayOutput"
Cohesion: 0.06
Nodes (27): 1. Objetivo, 2. Ambiente de referência, 3.3 Protocolo (os dois lados; bytes de referência nos testes de Swift e C#), 3. Arquitetura, 4. Tratamento de erros, 6. Riscos, Etapa 5a — Vídeo pelo cabo (monitor existente → iPhone) — Especificação de Design, Fora do escopo da 5a (+19 more)

### Community 104 - "project.yml"
Cohesion: 0.15
Nodes (14): TelaDoisCore local package dependency, iOS, name, options, bundleIdPrefix, createIntermediateGroups, deploymentTarget, packages (+6 more)

### Community 106 - "VideoConfig"
Cohesion: 0.18
Nodes (7): VideoConfig, EndlessFeed, Config, Disposed, FixedFeed, Config, Disposed

### Community 107 - "TimestampedStream"
Cohesion: 0.14
Nodes (8): ReadStamp, TimestampedStream, CanRead, CanSeek, CanWrite, Length, Position, Reads

### Community 108 - "base"
Cohesion: 0.12
Nodes (16): ASSETCATALOG_COMPILER_APPICON_NAME, CURRENT_PROJECT_VERSION, GENERATE_INFOPLIST_FILE, INFOPLIST_KEY_CFBundleDisplayName, INFOPLIST_KEY_NSLocationWhenInUseUsageDescription, INFOPLIST_KEY_UILaunchScreen_Generation, INFOPLIST_KEY_UIRequiresFullScreen, INFOPLIST_KEY_UIStatusBarHidden (+8 more)

### Community 109 - "Theory"
Cohesion: 0.16
Nodes (3): VirtualMonitorSize, LocalDriverGateTests, VirtualMonitorSizeTests

### Community 110 - "Etapa 5d — menos atraso e menos engasgos na Segunda Tela — Especificação de Design"
Cohesion: 0.29
Nodes (6): 1. Decisões do usuário, 4. iPhone, 5. Metas e critério de pronto, 6. Fora desta etapa, 7. Monitor do iPhone em 100% com resolução menor (decisão do usuário, 2026-10-21), Etapa 5d — menos atraso e menos engasgos na Segunda Tela — Especificação de Design

### Community 111 - "main"
Cohesion: 0.26
Nodes (5): artwork(), fit(), main(), tile(), wizard()

### Community 114 - "FfmpegCapture.RunOnceAsync"
Cohesion: 0.10
Nodes (11): ProcessStopper, IProcessRunner, IRunningProcess, Output, RecentErrors, SystemProcess, Output, RecentErrors (+3 more)

### Community 115 - "Bancada da Etapa 5d — 1ª matriz completa (2026-10-21)"
Cohesion: 0.18
Nodes (10): 1. Condições, 2. Tabela completa, 3. Parado: tela ociosa × com atividade, 4. Comparação com a base, 5. Observações, 6. Decisão provisória (confirmar depois da rodada 2), 7. Rodada 2 (preparação; resultados na §8), 8. Rodada 2 — resultados (2026-10-21, 17:46, PC do trabalho parado) (+2 more)

### Community 123 - "verificar-apple.ps1"
Cohesion: 0.83
Nodes (3): Find-CabOffset(), Get-AppleDriverMsi(), Save-FromOffset()

## Knowledge Gaps
- **265 isolated node(s):** `PackageDescription`, `passThrough`, `wokeUp`, `.isVCL`, `hello` (+260 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 675 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **23 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `LinkSessionState` connect `LinkSessionState` to `Clock Formatting`, `UsbLink`, `Etapa 5c — o 3º monitor some quando desligado + tela preta no iPhone — Especificação de Design`, `Sendable`, `DisplayOutput`?**
  _High betweenness centrality (0.148) - this node is a cross-community bridge._
- **Are the 34 inferred relationships involving `FakeVirtualMonitor` (e.g. with `LinkSessionTests.TurningOnAgainWhileTheOldFeedDetachesKeepsTheSameVirtualMonitorOn()` and `VideoFeedFactoryTests.AttachFailureFallsBackToMirror()`) actually correct?**
  _`FakeVirtualMonitor` has 34 INFERRED edges - model-reasoned connections that need verification._
- **What connects `PackageDescription`, `passThrough`, `wokeUp` to the rest of the system?**
  _265 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `.RunAsync` be split into smaller, more focused modules?**
  _Cohesion score 0.13466461853558628 - nodes in this community are weakly interconnected._
- **Why does `5. Testes` connect `DisplayOutput` to `LinkSessionState`, `MonitorMode`, `AccessUnitReader`, `VirtualDisplay`, `FakeDisplayApi`?**
  _High betweenness centrality (0.128) - this node is a cross-community bridge._
- **Should `AdbBridge` be split into smaller, more focused modules?**
  _Cohesion score 0.05540499849442939 - nodes in this community are weakly interconnected._
- **Why does `windows/TelaDois.sln solution under test` connect `CLAUDE.md (TelaDois project guide)` to `TelaDois.Core.Video`?**
  _High betweenness centrality (0.097) - this node is a cross-community bridge._