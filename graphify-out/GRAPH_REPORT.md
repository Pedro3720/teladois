# Graph Report - TelaDois  (2026-12-21)

## Corpus Check
- 224 files · ~118,000 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 14 file(s) not represented in the graph (top: (none) 4, .h264 3, .iss 1)

## Summary
- 2820 nodes · 8316 edges · 135 communities (102 shown, 33 thin omitted)
- Extraction: 78% EXTRACTED · 22% INFERRED · 0% AMBIGUOUS · INFERRED: 1795 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `a2fa7d69`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- .RunAsync
- AdbBridge
- web/package.json
- VirtualDisplay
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
- CommandProtocolTests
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
- ScheduledTaskSwitchTests.Create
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
- LinkFrameDecoder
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
- Dictionary
- system_net
- ValueTask
- BenchStatsTests
- BenchScreen
- Arrival
- .Parse
- VirtualDisplayTests
- MarkerCodeTests
- FakeCommandTarget
- AccessUnitReader
- ios-test.yml
- BenchVariant
- PixelRect
- CLAUDE.md (TelaDois project guide)
- LinkMessageType
- PanelServerTests.cs
- LinkProtocolTests
- UsbmuxClient.ListenAsync
- ios-build.yml
- TelaDois.LatencyBench
- prototype-test.yml
- AccessUnitReaderTests
- MonitorMode.cs
- CommandProtocol.Handle
- CommandServerTests
- Hotkey
- steps
- FfmpegLocator.Find
- system_text
- FakeDisplayApi
- windows-test.yml
- steps
- BenchForm
- .Attach
- DriverPipe
- FeedStream
- DisplayOutput
- project.yml
- UsbmuxClient
- IVideoFeed
- TimestampedStream
- base
- Theory
- FfmpegArguments
- DimState
- LinkSession.RunAsync
- UsbTunnelService
- FfmpegCapture.RunOnceAsync
- AccessUnitReader
- TelaDois.Core
- IMediaSource
- CommandServer
- VideoLayerView
- Etapa 5b — Monitor estendido (monitor virtual) + atalho — Especificação de Design
- TelaDois.LatencyBench/Program.cs
- 5. Testes
- verificar-apple.ps1
- NOTAS-DA-VERSAO.md
- IReadOnlyList
- FileLog
- WeatherProvider
- TelaDois
- BatteryMonitor
- XCTestCase
- AppIcon.ForTray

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
- `6. Riscos` --references--> `DisplayCatalog`  [INFERRED]
  docs/superpowers/specs/2026-10-19-etapa-5a-video-pelo-cabo-design.md → windows/src/TelaDois.Core/Video/DisplayCatalog.cs
- `6. Riscos` --references--> `DisplayCatalog`  [INFERRED]
  docs/superpowers/specs/2026-10-19-etapa-5b-monitor-virtual-design.md → windows/src/TelaDois.Core/Video/DisplayCatalog.cs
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

## Communities (135 total, 33 thin omitted)

### Community 0 - ".RunAsync"
Cohesion: 0.25
Nodes (8): LinkFrameReader, LinkSessionTests, GatedFeed, Config, Disposed, FirstFrameMisses, Kind, Release

### Community 1 - "AdbBridge"
Cohesion: 0.06
Nodes (30): 6. Testes, AdbBridge, Status, AdbLocator, IAdbRunner, SystemAdbRunner, AdbDevice, AdbDeviceState (+22 more)

### Community 2 - "web/package.json"
Cohesion: 0.07
Nodes (16): START, ws, devDependencies, @playwright/test@1.64.1, ws@^8.18.0, @playwright/test, name, private (+8 more)

### Community 3 - "VirtualDisplay"
Cohesion: 0.14
Nodes (6): VirtualDisplay, PollInterval, PowerOffWait, PowerOnWait, LocalDriverGate, VirtualDisplayLocalTests

### Community 4 - "main.js"
Cohesion: 0.13
Nodes (23): startBattery(), startClock(), startDim(), currentPosition(), formatClock(), formatTrackTime(), formatWeekday(), pad2() (+15 more)

### Community 5 - "web-test.yml"
Cohesion: 0.08
Nodes (25): concurrency, cancel-in-progress, group, run, jobs, test, name, on (+17 more)

### Community 6 - "Open-Meteo Weather"
Cohesion: 0.14
Nodes (7): OpenMeteo, MissingTemperature, Response, Current, CodingKeys, temperature, OpenMeteoTests

### Community 7 - "StillSamplesTests"
Cohesion: 0.12
Nodes (7): StillSamplesTests, PhaseBucket, StillSample, StillSamples, StillSchedule, StillThresholds, Reference

### Community 9 - "Clock Formatting"
Cohesion: 0.21
Nodes (3): ClockFormatter, ClockText, ClockFormatterTests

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

### Community 16 - "Prototype Rest Mode JS"
Cohesion: 0.23
Nodes (12): armDimTimer(), changeTrack(), fetchTemp(), keepScreenOn(), renderClock(), renderMusic(), showTemp(), start() (+4 more)

### Community 17 - "Install & Tunnel Decisions"
Cohesion: 0.21
Nodes (10): TelaDois-ipa artifact (TelaDois.ipa + BUILD_INFO.txt), usbmuxd USB tunnel (127.0.0.1:7100), Install on iPhone via xtool in WSL (bash -lc, USBMUXD_SOCKET_ADDRESS), INSTALACAO.md (install TelaDois on iPhone without paid account), iTunes/iCloud web installers (not Microsoft Store) for Apple Mobile Device Support, iPhone Developer Mode and trusting the Apple ID, Sideloadly install method (alternative), WSL mirrored networking so Ubuntu reaches Windows usbmuxd 127.0.0.1:27015 (+2 more)

### Community 18 - "Foundation"
Cohesion: 0.09
Nodes (24): App icon check step (Assets.car, CFBundleIconName=AppIcon), Etapa 2: native Modo Descanso (done), Etapa 3: Spotify (deferred), Modo Descanso (StandBy-style rest mode), Open-Meteo weather API, Design tokens (Etapa 1), Behavior tokens (60 s dim with 1.2 s fade, wake tap does not press buttons), Color tokens (black, clock #7FA9F2, ink, muted, battery, track, bars) (+16 more)

### Community 19 - "DimState"
Cohesion: 0.11
Nodes (7): AppSettings, RestScreenView, .body, ScreenBrightness, .screen, TelaDoisApp, .body

### Community 20 - "Clock Page & Battery Ring"
Cohesion: 0.11
Nodes (7): BatteryRingView, .body, .percent, ClockPageView, .body, Theme, SwiftUI

### Community 21 - "PC<->iPhone protocol (HELLO, CONFIG, VIDEO, KEYFRAME_REQ, PING/PONG, BYE)"
Cohesion: 0.13
Nodes (15): Etapa 4: USB tunnel (done, tested on iPhone), Etapa 5: Segunda Tela (next: virtual monitor + FFmpeg + video), Segunda Tela (PC second monitor over USB), Virtual Display Driver (pipe MTTVirtualDisplayPipe), AppState (rest <-> secondScreen state machine), PC <-> iPhone architecture over USB (usbmuxd), CaptureEncoder (FFmpeg ddagrab + hardware H.264, libx264 fallback), DeviceWatcher (PC usbmuxd client, attach/detach) (+7 more)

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
Cohesion: 0.08
Nodes (17): EncoderProfile, CropsToEven, EncodeSettings, Bitrate, Bufsize, CodecOptionOverrides, Default, ExtraCodecOptions (+9 more)

### Community 26 - "ios-test workflow (swift test + XCUITest + screenshots)"
Cohesion: 0.13
Nodes (7): Step 5: commit and push (never force, no merge to main), ios-build workflow (unsigned Release .ipa), ios-test workflow (swift test + XCUITest + screenshots), screenshots artifact (renamed simulator prints), UI-test launch arguments (-TDFixedDate, -TDDimSeconds, ...), install-xcodegen.sh script, pick-simulator.sh script

### Community 27 - "MediaCommand"
Cohesion: 0.19
Nodes (8): MediaCommand, Next, Previous, Toggle, MediaPlayback, None, Paused, Playing

### Community 31 - "FakeProcess"
Cohesion: 0.17
Nodes (14): 3.1 PC (C#, `windows/src/TelaDois.Core`), EncoderProbe, ProbeTimeout, FfmpegCapture, Config, Dropped, Meters, FakeProcess (+6 more)

### Community 32 - "LinkSessionState"
Cohesion: 0.25
Nodes (4): LinkSessionState, Action, send, LinkSessionStateTests

### Community 33 - "TimeSpan"
Cohesion: 0.11
Nodes (10): FrameQueue, Dropped, DurationSummary, VideoMeters, Tally, VideoMetersSnapshot, VideoStatsLine, FrameQueueTests (+2 more)

### Community 34 - "TelaDoisCore"
Cohesion: 0.14
Nodes (7): AVFoundation, CoreLocation, Network, Observation, TelaDoisCore, UIKit, XCTest

### Community 35 - "TelaDois"
Cohesion: 0.12
Nodes (18): package, target, buildPhase, excludes, path, targets, TelaDois, TelaDoisUITests (+10 more)

### Community 36 - "ScheduledTaskSwitchTests.Create"
Cohesion: 0.28
Nodes (3): ScheduledTaskSwitchTests, FileRecorder, Files

### Community 37 - "Fact"
Cohesion: 0.08
Nodes (10): LinkFrame, MessageType, LinkFrameDecoder, LinkMessages, LinkStats, VideoConfig, LinkProtocolTests, FixedFeed (+2 more)

### Community 39 - "BenchResult"
Cohesion: 0.21
Nodes (10): BenchResult, IdealMedianMs, IdealP95Ms, IdealStill, Still, Suspect, StillSplit, HasIdleReference (+2 more)

### Community 40 - "MonitorMode"
Cohesion: 0.17
Nodes (6): MonitorMode, IsConnected, State, WantsDark, WantsVideo, MonitorModeTests

### Community 41 - "LinkFrame"
Cohesion: 0.13
Nodes (10): 3.2 iPhone (Swift), bigEndianBytes(), LinkDecodeError, payloadTooLarge, LinkFrame, LinkHello, LinkProtocol, LinkVideoConfig (+2 more)

### Community 42 - "LinkEndReason"
Cohesion: 0.40
Nodes (5): LinkEndReason, Bye, Cancelled, Closed, Timeout

### Community 43 - "CancellationToken"
Cohesion: 0.12
Nodes (4): IDeviceSwitch, ScheduledTaskSwitch, Timeout, AccessUnit

### Community 46 - "FakeUsbmuxd"
Cohesion: 0.21
Nodes (6): FakeUsbmuxd, Endpoint, EventsAfterListen, Phone, Requests, UsbTunnelServiceTests

### Community 47 - "LinkMessageType"
Cohesion: 0.18
Nodes (11): LinkMessageType, Bye, Config, Hello, KeyframeRequest, Ping, Pong, Screen (+3 more)

### Community 50 - "LinkFrameDecoder"
Cohesion: 0.13
Nodes (5): Darwin, Foundation, LinkFrameDecoder, close, FakePC

### Community 53 - "TraySettings"
Cohesion: 0.40
Nodes (4): TraySettings, AdbPath, FilePath, Monitor

### Community 54 - "H264NALUnit"
Cohesion: 0.19
Nodes (5): H264NALType, H264NALUnit, .isVCL, H264Parser, H264ParserTests

### Community 55 - "HelloInfo"
Cohesion: 0.25
Nodes (9): HelloInfo, TunnelStatusText, TunnelState, Connected, ServiceMissing, WaitingForApp, WaitingForIPhone, TunnelStatus (+1 more)

### Community 56 - "Win32DisplayApi"
Cohesion: 0.15
Nodes (7): Win32DisplayApi, DevMode, DisplayDevice, MonitorEnumProc, MonitorInfoEx, Persist, Rect

### Community 57 - "FakeVirtualMonitor"
Cohesion: 0.06
Nodes (33): IVirtualMonitor, VirtualMonitorFeed, Config, Kind, Meters, FakeVirtualMonitor, Attached, AttachError (+25 more)

### Community 58 - "Etapa 5c — o 3º monitor some quando desligado + tela preta no iPhone — Especificação de Design"
Cohesion: 0.14
Nodes (13): 1. Objetivos, 2.1 Medições que sustentam a decisão (driver 25.7.23, PC Intel, 2026-10-20), 2.2 Instalador (`tools/vdd/instalar-vdd.ps1`, administrador, uma vez por PC), 2.3 TelaDois (sem administrador), 2.4 Riscos a validar no 1º passo do plano (driver real), 2. Parte A — o monitor só existe enquanto está em uso, 3.1 Protocolo (Swift e C#, bytes de referência nos dois testes), 3.2 PC (+5 more)

### Community 60 - "List"
Cohesion: 0.21
Nodes (6): BenchOptions, DurationGiven, MonitorSize, Seed, BenchRun, Program

### Community 62 - "Sendable"
Cohesion: 0.21
Nodes (4): Dispatch, MainLagProbe, VideoStats, os

### Community 63 - "TelaDois.Core.Display"
Cohesion: 0.18
Nodes (4): TelaDois.Core.Tests.Display, TelaDois.Core.Tests.Fakes, TelaDois.Core.Display, KeyboardLayoutLocalTests

### Community 65 - "Dictionary"
Cohesion: 0.18
Nodes (3): Plist, UsbmuxPacket, PlistTests

### Community 66 - "system_net"
Cohesion: 0.19
Nodes (4): TelaDois.Core.Tests.Android, TelaDois.Core.Android, TelaDois.Core.Usbmux, Loopback

### Community 67 - "ValueTask"
Cohesion: 0.07
Nodes (13): BlockingStream, IsDisposed, ReadStarted, FailingStream, FakeReadStream, CanRead, CanSeek, CanWrite (+5 more)

### Community 68 - "BenchStatsTests"
Cohesion: 0.20
Nodes (3): BenchStatsTests, BenchStats, CsvHeader

### Community 69 - "BenchScreen"
Cohesion: 0.19
Nodes (3): BenchScreen, DwmTimingInfo, WindowRect

### Community 70 - "Arrival"
Cohesion: 0.25
Nodes (4): LatencyMatcherTests, Arrival, DrawEvent, LatencyMatcher

### Community 71 - ".Parse"
Cohesion: 0.19
Nodes (4): BenchOptionsTests, TempRepo, Deep, Root

### Community 72 - "VirtualDisplayTests"
Cohesion: 0.20
Nodes (7): VirtualDisplayTests, FakeDeviceSwitch, Accepts, Available, HoldDisable, OnRun, Runs

### Community 74 - "FakeCommandTarget"
Cohesion: 0.16
Nodes (6): MonitorChoice, FakeCommandTarget, Calls, Current, Failure, Screens

### Community 75 - "AccessUnitReader"
Cohesion: 0.22
Nodes (3): ReaderTimingTests, ChunkedStream, ReaderTiming

### Community 76 - "ios-test.yml"
Cohesion: 0.05
Nodes (33): concurrency, cancel-in-progress, group, env, DEVELOPER_DIR, jobs, test, name (+25 more)

### Community 77 - "BenchVariant"
Cohesion: 0.38
Nodes (3): BenchVariant, BenchVariants, All

### Community 78 - "PixelRect"
Cohesion: 0.30
Nodes (4): BenchLayoutTests, BenchLayout, Marker, PixelRect

### Community 79 - "CLAUDE.md (TelaDois project guide)"
Cohesion: 0.12
Nodes (22): /encerrar skill (end-of-session routine), Step 3: handoff between computers, Step 4: pre-commit secret/security check, Step 6: summary for the user, Step 1: update CLAUDE.md, Step 2: verify Claude Code environment for real, pages workflow (publish prototype to GitHub Pages), prototype-test workflow (Playwright WebKit) (+14 more)

### Community 80 - "LinkMessageType"
Cohesion: 0.17
Nodes (12): .messageType, LinkMessageType, bye, config, hello, keyframeRequest, ping, pong (+4 more)

### Community 81 - "PanelServerTests.cs"
Cohesion: 0.18
Nodes (5): TelaDois.Core.Media, TelaDois.Core.Panel, TelaDois.Core.Tests.Media, TelaDois.Core.Tests.Panel, AndroidStateText

### Community 82 - "LinkProtocolTests"
Cohesion: 0.18
Nodes (3): LinkStats, .fields, LinkProtocolTests

### Community 83 - "UsbmuxClient.ListenAsync"
Cohesion: 0.26
Nodes (5): DeviceAttached, DeviceDetached, ListenStarted, UsbmuxEvent, UsbmuxMessages

### Community 84 - "ios-build.yml"
Cohesion: 0.07
Nodes (27): runs-on, steps, timeout-minutes, concurrency, cancel-in-progress, group, env, DEVELOPER_DIR (+19 more)

### Community 85 - "TelaDois.LatencyBench"
Cohesion: 0.19
Nodes (4): TelaDois.LatencyBench, TelaDois.LatencyBench.Tests, BenchScenarios, All

### Community 86 - "prototype-test.yml"
Cohesion: 0.08
Nodes (25): concurrency, cancel-in-progress, group, run, jobs, test, name, on (+17 more)

### Community 87 - "AccessUnitReaderTests"
Cohesion: 0.19
Nodes (3): AccessUnitReaderTests, RandomChunkStream, TrickleStream

### Community 88 - "MonitorMode.cs"
Cohesion: 0.22
Nodes (8): DarkToggleResult, NoVideo, TurnedDark, TurnedLit, ToggleResult, NoPhone, TurnedOff, TurnedOn

### Community 89 - "CommandProtocol.Handle"
Cohesion: 0.32
Nodes (4): CommandProtocol, InvalidReply, CommandReply, ICommandTarget

### Community 91 - "Hotkey"
Cohesion: 0.21
Nodes (3): KeyboardLayout, Hotkey, Registered

### Community 92 - "steps"
Cohesion: 0.07
Nodes (27): concurrency, cancel-in-progress, group, environment, runs-on, steps, timeout-minutes, name (+19 more)

### Community 93 - "FfmpegLocator.Find"
Cohesion: 0.10
Nodes (16): 1. Objetivo, 2. Peças, 3.1 App do PC (C#), 3.2 Driver (`tools/vdd/`), 3.3 Apple (`tools/instalador/verificar-apple.ps1`, novo), 3.4 Instalador (`installer/TelaDois.iss`, Inno Setup 6), 3.5 Montagem (`installer/montar.ps1`, novo), 3.6 GitHub (+8 more)

### Community 95 - "FakeDisplayApi"
Cohesion: 0.10
Nodes (16): 3.1 PC (C#, `windows/src/TelaDois.Core` e `TelaDois.Tray`), 5. Testes, DisplayBounds, DisplayDeviceInfo, IDisplayApi, LinkSession, FakeDisplayApi, Applied (+8 more)

### Community 97 - "windows-test.yml"
Cohesion: 0.09
Nodes (21): concurrency, cancel-in-progress, group, jobs, test, name, on, push (+13 more)

### Community 98 - "steps"
Cohesion: 0.06
Nodes (40): concurrency, cancel-in-progress, group, GH_TOKEN, TAG, VERSION, outputs, runs-on (+32 more)

### Community 99 - "BenchForm"
Cohesion: 0.07
Nodes (8): BenchForm, CreateParams, ShowWithoutActivation, MarkerWindow, Code, NoiseWindow, SceneWindow, ScrollWindow

### Community 100 - ".Attach"
Cohesion: 0.20
Nodes (3): DisplayChangeException, Code, NoPipe

### Community 101 - "DriverPipe"
Cohesion: 0.30
Nodes (4): DriverPipe, Timeout, IDriverPipe, DriverPipeTests

### Community 102 - "FeedStream"
Cohesion: 0.12
Nodes (6): FeedStream, CanRead, CanSeek, CanWrite, Length, Position

### Community 103 - "DisplayOutput"
Cohesion: 0.13
Nodes (6): DisplayCatalog, OutputDesc, DisplayOutput, Left, Top, DisplayCatalogTests

### Community 104 - "project.yml"
Cohesion: 0.15
Nodes (14): TelaDoisCore local package dependency, iOS, name, options, bundleIdPrefix, createIntermediateGroups, deploymentTarget, packages (+6 more)

### Community 105 - "UsbmuxClient"
Cohesion: 0.22
Nodes (5): UsbmuxClient, DefaultEndpoint, UsbmuxException, Code, UsbmuxTests

### Community 106 - "IVideoFeed"
Cohesion: 0.07
Nodes (21): IVideoFeed, Config, Kind, Meters, VideoKind, Extend, Mirror, EndlessFeed (+13 more)

### Community 107 - "TimestampedStream"
Cohesion: 0.14
Nodes (8): ReadStamp, TimestampedStream, CanRead, CanSeek, CanWrite, Length, Position, Reads

### Community 108 - "base"
Cohesion: 0.12
Nodes (16): ASSETCATALOG_COMPILER_APPICON_NAME, CURRENT_PROJECT_VERSION, GENERATE_INFOPLIST_FILE, INFOPLIST_KEY_CFBundleDisplayName, INFOPLIST_KEY_NSLocationWhenInUseUsageDescription, INFOPLIST_KEY_UILaunchScreen_Generation, INFOPLIST_KEY_UIRequiresFullScreen, INFOPLIST_KEY_UIStatusBarHidden (+8 more)

### Community 109 - "Theory"
Cohesion: 0.11
Nodes (4): VirtualMonitorSize, LocalDriverGateTests, VirtualMonitorSizeTests, BenchVariantsTests

### Community 110 - "FfmpegArguments"
Cohesion: 0.15
Nodes (11): 1. Decisões do usuário, 2. Bancada de medição (ferramenta, não vai no TelaDois), 3. Experimentos (Intel QSV, PC do trabalho), 4. iPhone, 5. Metas e critério de pronto, 6. Fora desta etapa, 7. Monitor do iPhone em 100% com resolução menor (decisão do usuário, 2026-10-21), Etapa 5d — menos atraso e menos engasgos na Segunda Tela — Especificação de Design (+3 more)

### Community 111 - "DimState"
Cohesion: 0.28
Nodes (5): DimState, TouchResult, passThrough, wokeUp, DimStateTests

### Community 112 - "LinkSession.RunAsync"
Cohesion: 0.14
Nodes (6): IScreenSwitch, WantsDark, IVideoSwitch, WantsVideo, LinkStatus, FakePhone

### Community 113 - "UsbTunnelService"
Cohesion: 0.21
Nodes (6): LinkSessionOptions, Default, FirstFrameTimeout, StatsInterval, UsbTunnelService, Retry

### Community 114 - "FfmpegCapture.RunOnceAsync"
Cohesion: 0.11
Nodes (10): ProcessStopper, IProcessRunner, IRunningProcess, Output, RecentErrors, SystemProcessRunner, SystemProcess, Output (+2 more)

### Community 115 - "AccessUnitReader"
Cohesion: 0.13
Nodes (12): 1. Condições, 2. Tabela completa, 3. Parado: tela ociosa × com atividade, 4. Comparação com a base, 5. Observações, 6. Decisão provisória (confirmar depois da rodada 2), 7. Rodada 2 (preparação; resultados na §8), 8. Rodada 2 — resultados (2026-10-21, 17:46, PC do trabalho parado) (+4 more)

### Community 116 - "TelaDois.Core"
Cohesion: 0.17
Nodes (4): TelaDois.Core, TrayOptions, Program, TrayOptionsTests

### Community 117 - "IMediaSource"
Cohesion: 0.17
Nodes (12): 1. Objetivo, 2.1 Celular: pasta `web/app/` (nova; testes e ferramentas ficam em `web/`), 2.2 PC: `TelaDois.Core` (net10.0, testável sem Windows), 2.3 PC: `TelaDois.Tray`, 2. Arquitetura, 3. Protocolo do WebSocket `/ws`, 4. Erros e estados, 5. Instalação no celular (uma vez) (+4 more)

### Community 120 - "Etapa 5b — Monitor estendido (monitor virtual) + atalho — Especificação de Design"
Cohesion: 0.18
Nodes (10): 1. Objetivo, 2. O driver (lido no código-fonte da release 25.7.23), 3.3 Protocolo (os dois lados; bytes de referência nos testes de Swift e C#), 3. Arquitetura, 4. Tratamento de erros (Parte 3, aprovada), 6. Riscos, Comportamento (Parte 1, aprovada), Etapa 5b — Monitor estendido (monitor virtual) + atalho — Especificação de Design (+2 more)

### Community 122 - "5. Testes"
Cohesion: 0.20
Nodes (9): 1. Objetivo, 2. Ambiente de referência, 3.3 Protocolo (os dois lados; bytes de referência nos testes de Swift e C#), 3. Arquitetura, 4. Tratamento de erros, 5. Testes, 6. Riscos, Etapa 5a — Vídeo pelo cabo (monitor existente → iPhone) — Especificação de Design (+1 more)

### Community 123 - "verificar-apple.ps1"
Cohesion: 0.83
Nodes (3): Find-CabOffset(), Get-AppleDriverMsi(), Save-FromOffset()

### Community 131 - "TelaDois"
Cohesion: 0.33
Nodes (6): targets, schemes, TelaDois, build, test, targets

## Knowledge Gaps
- **270 isolated node(s):** `PackageDescription`, `passThrough`, `wokeUp`, `.isVCL`, `hello` (+265 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 682 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **33 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `LinkSessionState` connect `LinkSessionState` to `UsbLink`, `LinkFrameDecoder`, `Etapa 5c — o 3º monitor some quando desligado + tela preta no iPhone — Especificação de Design`, `Sendable`, `FakeDisplayApi`?**
  _High betweenness centrality (0.146) - this node is a cross-community bridge._
- **Are the 34 inferred relationships involving `FakeVirtualMonitor` (e.g. with `LinkSessionTests.TurningOnAgainWhileTheOldFeedDetachesKeepsTheSameVirtualMonitorOn()` and `VideoFeedFactoryTests.AttachFailureFallsBackToMirror()`) actually correct?**
  _`FakeVirtualMonitor` has 34 INFERRED edges - model-reasoned connections that need verification._
- **What connects `PackageDescription`, `passThrough`, `wokeUp` to the rest of the system?**
  _270 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `AdbBridge` be split into smaller, more focused modules?**
  _Cohesion score 0.06004543979227524 - nodes in this community are weakly interconnected._
- **Why does `5. Testes` connect `FakeDisplayApi` to `VirtualDisplay`, `LinkSessionState`, `MonitorMode`, `AccessUnitReader`, `Etapa 5b — Monitor estendido (monitor virtual) + atalho — Especificação de Design`?**
  _High betweenness centrality (0.131) - this node is a cross-community bridge._
- **Should `web/package.json` be split into smaller, more focused modules?**
  _Cohesion score 0.06818181818181818 - nodes in this community are weakly interconnected._
- **Why does `windows/TelaDois.sln solution under test` connect `CLAUDE.md (TelaDois project guide)` to `system_net`?**
  _High betweenness centrality (0.086) - this node is a cross-community bridge._