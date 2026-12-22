# Etapa 7b, parte 2: Android como segunda tela, um por vez. Plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Modo misto: execução no próprio chat, sem subagentes, com testes e commit por tarefa, e uma revisão única no fim pelo agente `revisor-final`.

**Goal:** Ligar a segunda tela em um dos dois Androids pelo cabo, a 60 quadros por segundo, trocar de um para o outro e instalar o app sem linha de comando.

**Architecture:** O app Android escuta em `localabstract:teladois` e fala o protocolo que o iPhone já usa. No PC, `AndroidScreens` guarda os celulares e a escolha e conduz uma sessão por vez; `AndroidScreenSession` abre o app, confere o código e usa a `LinkSession` e a `VideoFeedFactory` atuais. `SecondScreenLease` garante um dono só para o monitor virtual, inclusive contra o iPhone.

**Tech Stack:** C# / .NET 10, xUnit, Kotlin sem bibliotecas externas, MediaCodec, WebView, GitHub Actions, adb, Virtual Display Driver 25.7.23.

**Desenho:** `docs/superpowers/specs/2026-12-21-etapa-7b-android-segunda-tela-design.md`

## Ajustes feitos durante a execução

- O `ffplay` não respeita `-t` com `-autoexit` nesse uso; as medições usam `timeout`.
- Programas abertos pelo Claude enxergam uma cópia antiga de `%LOCALAPPDATA%`: o registro é lido pela aba do Terminal.
- A versão 3 do app mostra em ordem até duas imagens prontas juntas, só pula acima disso e conta as que apareceram de verdade. A versão 2 pulava uma sempre que duas ficavam prontas juntas. As 46 a 55 imagens por segundo vistas na versão 2 foram medidas sem o vídeo de teste, quando o envio do PC é irregular; com o vídeo ela também chegava a 60. Não dá para atribuir a diferença só à regra de pular.
- Com o app aberto durante a atualização, o Android 17 o reabre sozinho e derruba a sessão recém-aberta. O PC agora fecha o app antes de instalar.

## Divisão da etapa em planos

| Plano | Conteúdo |
| --- | --- |
| 7b-1 (feito) | Provas e medições |
| 7b-2 (este) | App com vídeo, conexão, troca, instalação, comandos e menu da bandeja no TelaDois |
| 7b-3 | Linhas por celular no cartão da Central |

O menu da bandeja permite testar tudo antes do cartão da Central existir.

## Global Constraints

- Branch `etapa-7b-android-tela`. Commit e push ao fim de cada tarefa, com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Avisos são erros no C#. Textos, testes novos e commits em português; código em inglês. Sem travessões em textos novos.
- O repositório é público: nenhum serial, caminho pessoal, chave ou senha em arquivos, registros ou relatórios. O registro do TelaDois usa o modelo do celular, nunca o serial nem o código de abertura.
- Só um celular por vez, 60 quadros por segundo. No Android nunca se duplica um monitor.
- O TelaDois nunca muda um monitor que não seja do driver (`Virtual Display Driver`).
- `minSdk 29`, `targetSdk 36`, socket `localabstract:teladois`, código de 16 bytes, conexão aceita só do uid 2000, permissão só `INTERNET`.
- Pedro aceita os pedidos de administrador e as confirmações nos celulares. Nunca clicar por ele nem mudar a segurança dos celulares.
- Pedir autorização antes de baixar o APK do GitHub Actions, instalar nos celulares e reinstalar o driver.

## O que já foi conferido ao escrever o plano

- Todo o C# deste plano foi compilado e testado num clone separado.
- O comando que lê a versão instalada respondeu nos dois celulares.
- O Kotlin **não** foi compilado: este PC não tem o compilador. A primeira conferência é a do GitHub Actions, na tarefa 6. Erros de compilação são corrigidos ali.

## Arquivos

| Arquivo | Papel |
| --- | --- |
| `windows/src/TelaDois.Core/Display/SecondScreenLease.cs` | Um dono por vez para o monitor virtual |
| `windows/src/TelaDois.Core/Video/VideoTarget.cs` | O que muda no vídeo entre iPhone e Android |
| `windows/src/TelaDois.Core/Android/PhoneStatus.cs` | Estados de cada celular |
| `windows/src/TelaDois.Core/Android/PhoneApp.cs` | Versão instalada e instalação do app |
| `windows/src/TelaDois.Core/Android/AndroidScreenSession.cs` | Uma sessão, do `am start` ao fim |
| `windows/src/TelaDois.Core/Android/AndroidScreens.cs` | Celulares no cabo, escolha e troca |
| `windows/src/TelaDois.Core/Commands/CommandProtocol.cs` | `celulares`, `segundaTela`, `instalarApp` |
| `windows/src/TelaDois.Tray/TrayContext.cs` | Junta tudo e mostra o menu |
| `android/src/app/teladois/LinkProtocol.kt` | Protocolo puro, testado sem Android |
| `android/src/app/teladois/PcLink.kt` | Conexão com o PC |
| `android/src/app/teladois/ScreenDecoder.kt` | H.264 na tela |
| `android/src/app/teladois/MainActivity.kt` | Painel e segunda tela |

---

### Task 1: Um dono por vez e vídeo para o Android

**Interfaces:**
- Produces: `VideoTarget.IPhone`, `VideoTarget.Android(Action driverMissing)`; `VideoFeedFactory.OpenAsync(HelloInfo, VideoTarget, CancellationToken)`; `VirtualMonitorSize.ForAndroid(int, int)`; `SecondScreenLease.OpenAsync(string owner, Func<CancellationToken, Task<IVideoFeed?>> open, Action<string> busy, CancellationToken)` e `Holder`; `FakeVideoFeed` nos testes.

A posse acaba só quando o descarte do vídeo termina, ou seja, com o monitor já fora do desktop. A linha dos medidores passa a dizer `celular`, porque serve aos dois.

- [ ] **Step 1: Escrever os testes**

`windows/tests/TelaDois.Core.Tests/Fakes/FakeVideoFeed.cs` (arquivo inteiro):

```csharp
using TelaDois.Core.Link;
using TelaDois.Core.Video;

namespace TelaDois.Core.Tests.Fakes;

/// <summary>Vídeo de mentira: entrega uma imagem e fica parado até <see cref="End"/> ou o descarte, que pode ser segurado.</summary>
internal sealed class FakeVideoFeed : IVideoFeed
{
    private readonly TaskCompletionSource _end = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _frames;

    public VideoConfig Config { get; } = new(1338, 618, 60);

    public VideoKind Kind => VideoKind.Extend;

    /// <summary>O descarte só termina quando esta tarefa completa (o monitor ainda saindo do desktop).</summary>
    public Task ReleaseWhen { get; init; } = Task.CompletedTask;

    public bool Disposed { get; private set; }

    public void End() => _end.TrySetResult();

    public async Task<AccessUnit> NextAsync(CancellationToken ct)
    {
        if (Interlocked.Increment(ref _frames) == 1)
        {
            return new AccessUnit([0, 0, 0, 1, 0x65], true);
        }
        await _end.Task.WaitAsync(ct);
        throw new OperationCanceledException();
    }

    public async ValueTask DisposeAsync()
    {
        _end.TrySetResult();
        await ReleaseWhen;
        Disposed = true;
    }
}
```

`windows/tests/TelaDois.Core.Tests/Display/SecondScreenLeaseTests.cs` (arquivo inteiro):

```csharp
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
    public async Task Descarte_travado_nao_prende_para_sempre()
    {
        var lease = new SecondScreenLease { Wait = TimeSpan.FromMilliseconds(50) };
        _ = await lease.OpenAsync("Android", Opens(new FakeVideoFeed()), NotBusy, CancellationToken.None);
        string? busy = null;
        Assert.Null(await lease.OpenAsync("Android", Opens(new FakeVideoFeed()), other => busy = other, CancellationToken.None));
        Assert.Equal("Android", busy);
    }
}
```

Alterações (aplicar com `git apply`):

```diff
diff --git a/windows/tests/TelaDois.Core.Tests/Display/VirtualMonitorSizeTests.cs b/windows/tests/TelaDois.Core.Tests/Display/VirtualMonitorSizeTests.cs
index 890f6f3..d7275bd 100644
--- a/windows/tests/TelaDois.Core.Tests/Display/VirtualMonitorSizeTests.cs
+++ b/windows/tests/TelaDois.Core.Tests/Display/VirtualMonitorSizeTests.cs
@@ -5,4 +5,11 @@ namespace TelaDois.Core.Tests.Display;
 public class VirtualMonitorSizeTests
 {
+    [Theory]
+    [InlineData(2340, 1080, 1338, 618)]
+    [InlineData(1600, 720, 1334, 600)]
+    [InlineData(0, 0, 2, 2)]
+    public void Android_usa_o_divisor_pela_largura(int width, int height, int expectedWidth, int expectedHeight) =>
+        Assert.Equal((expectedWidth, expectedHeight), VirtualMonitorSize.ForAndroid(width, height));
+
     /// <summary>A tabela do spec da 5d (§7): resolução do iPhone em paisagem ÷ 1,75, cada lado no par mais próximo.</summary>
     [Theory]
diff --git a/windows/tests/TelaDois.Core.Tests/LinkSessionTests.cs b/windows/tests/TelaDois.Core.Tests/LinkSessionTests.cs
index e63006b..5f374fb 100644
--- a/windows/tests/TelaDois.Core.Tests/LinkSessionTests.cs
+++ b/windows/tests/TelaDois.Core.Tests/LinkSessionTests.cs
@@ -877,5 +877,5 @@ public class LinkSessionTests
         await phone.WriteAsync(LinkMessages.Hello(2556, 1179).Encode(), cts.Token);
         var reader = new LinkFrameReader(phone);
-        bool HasPhoneLine() => log.Any(l => l.Contains(" | iPhone: recebidas 60 · "));
+        bool HasPhoneLine() => log.Any(l => l.Contains(" | celular: recebidas 60 · "));
         while (!HasPhoneLine())
         {
@@ -890,7 +890,7 @@ public class LinkSessionTests
         var lines = log.Where(l => l.StartsWith("vídeo/s: ", StringComparison.Ordinal)).ToList();
         Assert.Contains(lines, l => l.StartsWith("vídeo/s: lidas 0 · enviadas 2 · ", StringComparison.Ordinal));
-        var withPhone = lines.First(l => l.Contains(" | iPhone: recebidas 60 · "));
+        var withPhone = lines.First(l => l.Contains(" | celular: recebidas 60 · "));
         Assert.EndsWith(
-            " | iPhone: recebidas 60 · 3,1 Mbit/s · na tela 58 · descartadas 2 · falhas 1 · fila principal méd 2 / máx 40 ms · receber→decodificar méd 1 / máx 9 ms",
+            " | celular: recebidas 60 · 3,1 Mbit/s · na tela 58 · descartadas 2 · falhas 1 · fila principal méd 2 / máx 40 ms · receber→decodificar méd 1 / máx 9 ms",
             withPhone);
         await phone.WriteAsync(LinkMessages.Bye().Encode(), cts.Token);
diff --git a/windows/tests/TelaDois.Core.Tests/Video/VideoFeedFactoryTests.cs b/windows/tests/TelaDois.Core.Tests/Video/VideoFeedFactoryTests.cs
index 7145f58..d549f06 100644
--- a/windows/tests/TelaDois.Core.Tests/Video/VideoFeedFactoryTests.cs
+++ b/windows/tests/TelaDois.Core.Tests/Video/VideoFeedFactoryTests.cs
@@ -94,4 +94,33 @@ public class VideoFeedFactoryTests
     }
 
+    [Fact]
+    public async Task AndroidExtendsAtItsOwnSize()
+    {
+        var monitor = new FakeVirtualMonitor { AvailableModes = [] };
+        var log = new ConcurrentQueue<string>();
+        var factory = new VideoFeedFactory("ffmpeg", WorkingRunner(), () => monitor.Attached ? new[] { Main, Virtual } : new[] { Main }, () => null, log.Enqueue, monitor);
+
+        await using var feed = await factory.OpenAsync(new HelloInfo(1, 1600, 720), VideoTarget.Android(() => { }), CancellationToken.None);
+
+        Assert.Equal(VideoKind.Extend, feed!.Kind);
+        Assert.Equal((1334, 600), monitor.AttachRequested);
+        Assert.DoesNotContain(log, line => line.Contains("iPhone"));
+    }
+
+    [Fact]
+    public async Task AndroidNeverMirrorsAndGetsItsOwnDriverWarning()
+    {
+        var general = 0;
+        var own = 0;
+        var log = new ConcurrentQueue<string>();
+        var factory = new VideoFeedFactory("ffmpeg", WorkingRunner(), () => [Main, Side], () => null, log.Enqueue, FakeVirtualMonitor.Absent());
+        factory.DriverMissing += () => general++;
+
+        Assert.Null(await factory.OpenAsync(new HelloInfo(1, 2340, 1080), VideoTarget.Android(() => own++), CancellationToken.None));
+
+        Assert.Equal((0, 1), (general, own));
+        Assert.DoesNotContain(log, line => line.Contains("duplicando"));
+    }
+
     [Fact]
     public async Task DeviceThatDoesNotPowerOnWithTheTasksPresentMirrorsWithoutTheDriverWarning()
diff --git a/windows/tests/TelaDois.Core.Tests/Video/VideoStatsLineTests.cs b/windows/tests/TelaDois.Core.Tests/Video/VideoStatsLineTests.cs
index dda682e..e7f4eb7 100644
--- a/windows/tests/TelaDois.Core.Tests/Video/VideoStatsLineTests.cs
+++ b/windows/tests/TelaDois.Core.Tests/Video/VideoStatsLineTests.cs
@@ -19,10 +19,10 @@ public class VideoStatsLineTests
         Assert.Equal(
             "vídeo/s: lidas 60 · enviadas 60 · 3,1 Mbit/s · fila méd 4 / máx 38 ms · escrita méd 1 / máx 25 ms · descartadas 0 · RTT 12 ms"
-            + " | iPhone: recebidas 60 · 3,1 Mbit/s · na tela 60 · descartadas 0 · falhas 0 · fila principal méd 2 / máx 40 ms · receber→decodificar méd 1 / máx 9 ms",
+            + " | celular: recebidas 60 · 3,1 Mbit/s · na tela 60 · descartadas 0 · falhas 0 · fila principal méd 2 / máx 40 ms · receber→decodificar méd 1 / máx 9 ms",
             VideoStatsLine.Format(Pc, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(12), Phone));
 
     [Fact]
     public void SaysWhenThePhoneSentNothing() =>
-        Assert.EndsWith(" | iPhone: sem dados", VideoStatsLine.Format(Pc, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(12), null));
+        Assert.EndsWith(" | celular: sem dados", VideoStatsLine.Format(Pc, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(12), null));
 
     [Fact]
```

- [ ] **Step 2: Ver falhar**

Run: `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter "FullyQualifiedName~SecondScreenLease"`
Expected: não compila, porque `SecondScreenLease` e `VideoTarget` não existem.

- [ ] **Step 3: Implementar**

`windows/src/TelaDois.Core/Video/VideoTarget.cs` (arquivo inteiro):

```csharp
using TelaDois.Core.Display;

namespace TelaDois.Core.Video;

/// <summary>
/// Para quem o vídeo é aberto: o nome no registro, o tamanho do monitor extra e se vale duplicar um monitor quando não
/// dá para estender. <paramref name="DriverMissing"/> troca o aviso geral da fábrica pelo de quem abriu.
/// </summary>
public sealed record VideoTarget(string Name, Func<int, int, (int Width, int Height)> MonitorSize, bool CanMirror, Action? DriverMissing = null)
{
    public static VideoTarget IPhone { get; } = new("iPhone", VirtualMonitorSize.For, CanMirror: true);

    /// <summary>No Android nunca duplica: mostrar outro monitor sem avisar confundiria quem pediu uma tela extra.</summary>
    public static VideoTarget Android(Action driverMissing) => new("Android", VirtualMonitorSize.ForAndroid, CanMirror: false, driverMissing);

    internal string Fallback => CanMirror ? "duplicando um monitor" : "nada será transmitido";
}
```

`windows/src/TelaDois.Core/Display/SecondScreenLease.cs` (arquivo inteiro):

```csharp
using TelaDois.Core.Link;
using TelaDois.Core.Video;

namespace TelaDois.Core.Display;

/// <summary>
/// Um dono por vez para o monitor virtual. A posse dura até o fim do descarte do vídeo, ou seja, até o monitor sair do
/// desktop. Outro dono é recusado na hora; o mesmo dono espera o próprio vídeo anterior terminar.
/// </summary>
public sealed class SecondScreenLease
{
    private readonly Lock _gate = new();
    private string? _holder;
    private TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Quanto o mesmo dono espera o vídeo anterior soltar o monitor.</summary>
    public TimeSpan Wait { get; init; } = TimeSpan.FromSeconds(15);

    public string? Holder
    {
        get
        {
            lock (_gate)
            {
                return _holder;
            }
        }
    }

    /// <summary><c>null</c> se <paramref name="open"/> não abriu ou se o monitor está com outro (que vai para <paramref name="busy"/>).</summary>
    public async Task<IVideoFeed?> OpenAsync(string owner, Func<CancellationToken, Task<IVideoFeed?>> open, Action<string> busy, CancellationToken ct)
    {
        if (await AcquireAsync(owner, ct) is { } other)
        {
            busy(other);
            return null;
        }
        IVideoFeed? feed = null;
        try
        {
            feed = await open(ct);
            return feed is null ? null : new LeasedFeed(feed, Release);
        }
        finally
        {
            if (feed is null)
            {
                Release();
            }
        }
    }

    /// <summary><c>null</c> = conseguiu; senão, com quem o monitor está.</summary>
    private async Task<string?> AcquireAsync(string owner, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Wait);
        while (true)
        {
            Task released;
            lock (_gate)
            {
                if (_holder is null)
                {
                    _holder = owner;
                    return null;
                }
                if (_holder != owner)
                {
                    return _holder;
                }
                released = _released.Task;
            }
            try
            {
                await released.WaitAsync(limit.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return owner;
            }
        }
    }

    private void Release()
    {
        TaskCompletionSource released;
        lock (_gate)
        {
            _holder = null;
            released = _released;
            _released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        released.TrySetResult();
    }

    private sealed class LeasedFeed(IVideoFeed inner, Action release) : IVideoFeed
    {
        private int _disposed;

        public VideoConfig Config => inner.Config;

        public VideoKind Kind => inner.Kind;

        public VideoMeters? Meters => inner.Meters;

        public Task<AccessUnit> NextAsync(CancellationToken ct) => inner.NextAsync(ct);

        public void FirstFrameMissed() => inner.FirstFrameMissed();

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
            {
                return;
            }
            try
            {
                await inner.DisposeAsync();
            }
            finally
            {
                release();
            }
        }
    }
}
```

Alterações (aplicar com `git apply`):

```diff
diff --git a/windows/src/TelaDois.Core/Display/VirtualMonitorSize.cs b/windows/src/TelaDois.Core/Display/VirtualMonitorSize.cs
index d5ba72b..93509a8 100644
--- a/windows/src/TelaDois.Core/Display/VirtualMonitorSize.cs
+++ b/windows/src/TelaDois.Core/Display/VirtualMonitorSize.cs
@@ -15,4 +15,14 @@ public static class VirtualMonitorSize
     public static (int Width, int Height) For(int iphoneWidth, int iphoneHeight) => (Side(iphoneWidth), Side(iphoneHeight));
 
+    /// <summary>
+    /// Android: largura a partir de 2000 usa ÷ 1,75 (2340×1080 → 1338×618); abaixo disso, ÷ 1,2 (1600×720 → 1334×600).
+    /// Os dois celulares têm quase o mesmo tamanho físico, então o texto fica parecido em escala 100%.
+    /// </summary>
+    public static (int Width, int Height) ForAndroid(int width, int height) =>
+        width >= 2000 ? For(width, height) : (SmallSide(width), SmallSide(height));
+
+    // x ÷ 1,2 no par mais próximo = 2 × round(5x/12).
+    private static int SmallSide(int side) => side <= 0 ? 2 : (int)Math.Max(2, (10L * side + 12) / 24 * 2);
+
     // x ÷ 1,75 no par mais próximo = 2 × round(2x/7); em inteiros, round(2x/7) = (4x + 7) / 14 (2x/7 nunca termina em ,5).
     private static int Side(int iphone) => iphone <= 0 ? 2 : (int)Math.Max(2, (4L * iphone + 7) / 14 * 2);
diff --git a/windows/src/TelaDois.Core/Video/VideoFeedFactory.cs b/windows/src/TelaDois.Core/Video/VideoFeedFactory.cs
index 90c9a03..1a43d4f 100644
--- a/windows/src/TelaDois.Core/Video/VideoFeedFactory.cs
+++ b/windows/src/TelaDois.Core/Video/VideoFeedFactory.cs
@@ -54,9 +54,12 @@ public sealed class VideoFeedFactory(
     /// derruba o túnel. Só o cancelamento de <c>ct</c> sai como exceção.
     /// </summary>
-    public async Task<IVideoFeed?> OpenAsync(HelloInfo hello, CancellationToken ct)
+    public Task<IVideoFeed?> OpenAsync(HelloInfo hello, CancellationToken ct) => OpenAsync(hello, VideoTarget.IPhone, ct);
+
+    /// <inheritdoc cref="OpenAsync(HelloInfo, CancellationToken)"/>
+    public async Task<IVideoFeed?> OpenAsync(HelloInfo hello, VideoTarget target, CancellationToken ct)
     {
         try
         {
-            return await TryOpenAsync(hello, ct);
+            return await TryOpenAsync(hello, target, ct);
         }
         catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
@@ -67,5 +70,5 @@ public sealed class VideoFeedFactory(
     }
 
-    private async Task<IVideoFeed?> TryOpenAsync(HelloInfo hello, CancellationToken ct)
+    private async Task<IVideoFeed?> TryOpenAsync(HelloInfo hello, VideoTarget target, CancellationToken ct)
     {
         if (ffmpegPath is null || _probe is null)
@@ -85,5 +88,5 @@ public sealed class VideoFeedFactory(
                     DeviceSwitchMissing?.Invoke();
                 }
-                if (await TryExtendAsync(virtualMonitor, _probe, ffmpegPath, hello, ct) is { } extended)
+                if (await TryExtendAsync(virtualMonitor, _probe, ffmpegPath, hello, target, ct) is { } extended)
                 {
                     return extended;
@@ -94,17 +97,21 @@ public sealed class VideoFeedFactory(
                 // A tarefa que ativa já rodou: o dispositivo pode ativar depois da espera, então desativa para o
                 // Windows não listar o monitor sem uso.
-                log("o monitor virtual não ativou: duplicando um monitor");
+                log($"o monitor virtual não ativou: {target.Fallback}");
                 await PowerOffQuietlyAsync(virtualMonitor);
             }
             else if (await virtualMonitor.IsInstalledAsync(ct))
             {
-                log("o driver do monitor virtual responde, mas o monitor não aparece no Windows: duplicando um monitor");
+                log($"o driver do monitor virtual responde, mas o monitor não aparece no Windows: {target.Fallback}");
             }
             else
             {
-                log(@"monitor virtual não instalado: duplicando um monitor (para estender, rode o instalador do TelaDois de novo, ou tools\vdd\instalar-vdd.ps1 como administrador)");
-                DriverMissing?.Invoke();
+                log($@"monitor virtual não instalado: {target.Fallback} (para estender, rode o instalador do TelaDois de novo, ou tools\vdd\instalar-vdd.ps1 como administrador)");
+                (target.DriverMissing ?? DriverMissing)?.Invoke();
             }
         }
+        if (!target.CanMirror)
+        {
+            return null;
+        }
         // Duplicar nunca escolhe o monitor virtual (pode ter ficado ligado se o Detach falhou).
         var output = DisplayCatalog.Choose(displays(), preferredMonitor(), virtualMonitor?.Find());
@@ -115,5 +122,5 @@ public sealed class VideoFeedFactory(
         }
         var profile = await _probe.ChooseAsync(output.OutputIndex, ct);
-        log($"duplicando {output.DeviceName} ({output.Width}×{output.Height}) com {profile.Id} para o iPhone {hello.Width}×{hello.Height}");
+        log($"duplicando {output.DeviceName} ({output.Width}×{output.Height}) com {profile.Id} para o {target.Name} {hello.Width}×{hello.Height}");
         return Capture(_probe, ffmpegPath, profile, output);
     }
@@ -142,5 +149,5 @@ public sealed class VideoFeedFactory(
     /// falha, inclusive o cancelamento, tira o monitor do desktop e desativa o dispositivo antes de sair.
     /// </summary>
-    private async Task<IVideoFeed?> TryExtendAsync(IVirtualMonitor monitor, EncoderProbe probe, string ffmpeg, HelloInfo hello, CancellationToken ct)
+    private async Task<IVideoFeed?> TryExtendAsync(IVirtualMonitor monitor, EncoderProbe probe, string ffmpeg, HelloInfo hello, VideoTarget target, CancellationToken ct)
     {
         string device;
@@ -149,10 +156,10 @@ public sealed class VideoFeedFactory(
         try
         {
-            (width, height) = AttachSize(monitor, hello);
+            (width, height) = AttachSize(monitor, hello, target);
             (device, mode) = monitor.Attach(width, height);
         }
         catch (Exception e) when (e is DisplayChangeException or InvalidOperationException)
         {
-            log($"não deu para ligar o monitor virtual: {e.Message}; duplicando um monitor");
+            log($"não deu para ligar o monitor virtual: {e.Message}; {target.Fallback}");
             await PowerOffQuietlyAsync(monitor);
             return null;
@@ -176,6 +183,6 @@ public sealed class VideoFeedFactory(
                 // Distingue os dois casos para o diagnóstico no aparelho: mexer no adaptador (<gpu> do XML) só ajuda no 2º.
                 log(monitor.IsAttached(device)
-                    ? $"monitor virtual {device} no desktop, mas fora do adaptador 0 da DXGI em {OutputWait.TotalSeconds:0} s (o ddagrab não o enxerga): duplicando um monitor"
-                    : $"o Windows aceitou ligar o monitor virtual {device}, mas ele não entrou no desktop em {OutputWait.TotalSeconds:0} s (mesmo gravando no registro): duplicando um monitor");
+                    ? $"monitor virtual {device} no desktop, mas fora do adaptador 0 da DXGI em {OutputWait.TotalSeconds:0} s (o ddagrab não o enxerga): {target.Fallback}"
+                    : $"o Windows aceitou ligar o monitor virtual {device}, mas ele não entrou no desktop em {OutputWait.TotalSeconds:0} s (mesmo gravando no registro): {target.Fallback}");
                 VirtualMonitorFeed.DetachAndVerify(monitor, device, log);
                 await PowerOffQuietlyAsync(monitor);
@@ -183,7 +190,7 @@ public sealed class VideoFeedFactory(
             }
             log($"monitor virtual {device} na DXGI em {waited.ElapsedMilliseconds} ms (saída {output.OutputIndex})");
-            ReportScale(monitor, device);
+            ReportScale(monitor, device, target);
             var profile = await probe.ChooseAsync(output.OutputIndex, ct);
-            log($"estendendo para o iPhone: {device} ({output.Width}×{output.Height}) com {profile.Id}");
+            log($"estendendo para o {target.Name}: {device} ({output.Width}×{output.Height}) com {profile.Id}");
             return new VirtualMonitorFeed(Capture(probe, ffmpeg, profile, output), monitor, device, log);
         }
@@ -221,8 +228,8 @@ public sealed class VideoFeedFactory(
     /// dispara <see cref="DriverModesOutdated"/>. Lista vazia (o Windows não respondeu) não prova nada: pede o novo.
     /// </summary>
-    private (int Width, int Height) AttachSize(IVirtualMonitor monitor, HelloInfo hello)
+    private (int Width, int Height) AttachSize(IVirtualMonitor monitor, HelloInfo hello, VideoTarget target)
     {
-        var iphone = ((int)Math.Min(hello.Width, int.MaxValue), (int)Math.Min(hello.Height, int.MaxValue));
-        var (width, height) = VirtualMonitorSize.For(iphone.Item1, iphone.Item2);
+        var phone = ((int)Math.Min(hello.Width, int.MaxValue), (int)Math.Min(hello.Height, int.MaxValue));
+        var (width, height) = target.MonitorSize(phone.Item1, phone.Item2);
         var modes = monitor.Modes();
         if (modes.Count == 0 || modes.Any(m => m.Width == width && m.Height == height))
@@ -230,5 +237,5 @@ public sealed class VideoFeedFactory(
             return (width, height);
         }
-        log($"o driver do monitor virtual não tem {width}×{height} (instalação antiga): ligando em {iphone.Item1}×{iphone.Item2} como antes; " +
+        log($"o driver do monitor virtual não tem {width}×{height} (instalação antiga): ligando em {phone.Item1}×{phone.Item2} como antes; " +
             @"para a escala 100%, rode o instalador do TelaDois de novo (ou tools\vdd\instalar-vdd.ps1 como administrador)");
         try
@@ -240,9 +247,9 @@ public sealed class VideoFeedFactory(
             log($"o aviso do instalador antigo falhou: {e.Message}");
         }
-        return iphone;
+        return phone;
     }
 
     /// <summary>Registra a escala efetiva do monitor virtual recém-ligado (96 DPI = 100%) e avisa se não for 100%. Nunca lança.</summary>
-    private void ReportScale(IVirtualMonitor monitor, string device)
+    private void ReportScale(IVirtualMonitor monitor, string device, VideoTarget target)
     {
         int? dpi;
@@ -268,5 +275,5 @@ public sealed class VideoFeedFactory(
         }
         log($"escala do monitor virtual {device}: {percent}% ({value} DPI); deixe em 100% para programas antigos andarem por todas as telas " +
-            "(Configurações → Tela → monitor do iPhone → Escala)");
+            $"(Configurações → Tela → monitor do {target.Name} → Escala)");
         try
         {
diff --git a/windows/src/TelaDois.Core/Video/VideoStatsLine.cs b/windows/src/TelaDois.Core/Video/VideoStatsLine.cs
index b94d10d..f7abed0 100644
--- a/windows/src/TelaDois.Core/Video/VideoStatsLine.cs
+++ b/windows/src/TelaDois.Core/Video/VideoStatsLine.cs
@@ -4,5 +4,5 @@ using TelaDois.Core.Link;
 namespace TelaDois.Core.Video;
 
-/// <summary>A linha do registro que resume, a cada segundo de vídeo, o lado do PC e o último STATS do iPhone.</summary>
+/// <summary>A linha do registro que resume, a cada segundo de vídeo, o lado do PC e o último STATS do celular.</summary>
 public static class VideoStatsLine
 {
@@ -13,5 +13,5 @@ public static class VideoStatsLine
     /// <param name="interval">Duração medida do intervalo (para o Mbit/s do PC; zero = sem taxa).</param>
     /// <param name="roundTrip">Latência do último PONG, se houver.</param>
-    /// <param name="phone">Último STATS do iPhone recebido no intervalo, se houver (o iPhone manda 1 por segundo).</param>
+    /// <param name="phone">Último STATS do celular recebido no intervalo, se houver (ele manda 1 por segundo).</param>
     public static string Format(VideoMetersSnapshot pc, TimeSpan interval, TimeSpan? roundTrip, LinkStats? phone)
     {
@@ -23,5 +23,5 @@ public static class VideoStatsLine
             $"fila méd {Ms(pc.Queue.AvgMs)} / máx {Ms(pc.Queue.MaxMs)} ms · " +
             $"escrita méd {Ms(pc.Write.AvgMs)} / máx {Ms(pc.Write.MaxMs)} ms · " +
-            $"descartadas {pc.Dropped} · {rtt} | iPhone: ";
+            $"descartadas {pc.Dropped} · {rtt} | celular: ";
         if (phone is not { } p)
         {
```

- [ ] **Step 4: Ver passar**

Run: `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter "FullyQualifiedName~SecondScreenLease|FullyQualifiedName~VirtualMonitorSize|FullyQualifiedName~VideoFeedFactory|FullyQualifiedName~VideoStatsLine|FullyQualifiedName~LinkSession"`
Expected: todos passam.

- [ ] **Step 5: Commit**

```bash
git add windows
git commit -m "feat(windows): um dono por vez para o monitor virtual e tamanho do Android

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

### Task 2: Conversa com o celular e versão do app

**Interfaces:**
- Produces: `AdbServerClient.ShellAsync(string serial, string command, CancellationToken)`; `SystemAdbRunner(string adbPath, TimeSpan? limit = null)`; `AdbBridge.DevicesChanged`; `PhoneState`, `PhoneStatus(PhoneState, string?)`, `PhoneInfo(Id, Model, SecondScreen, State, Message)`; `IPhoneApp` e `PhoneApp(IAdbRunner installer, AdbServerClient adb, string folder)`; `FakeAdbPhone` nos testes.

O shell pelo servidor do adb não cria processo no PC, então o código de abertura não aparece na lista de processos.

- [ ] **Step 1: Escrever os testes**

`windows/tests/TelaDois.Core.Tests/Fakes/FakeAdbPhone.cs` (arquivo inteiro):

```csharp
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TelaDois.Core.Tests.Fakes;

/// <summary>
/// Servidor do adb com um celular: responde aos comandos <c>shell:</c> com <paramref name="shell"/> e entrega cada canal
/// <c>localabstract:</c> a <paramref name="app"/>, que recebe o último código do <c>am start</c> (null = canal recusado).
/// </summary>
internal sealed class FakeAdbPhone : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<string, string> _shell;
    private readonly Func<Stream, byte[], CancellationToken, Task>? _app;
    private readonly Task _accepting;
    private volatile byte[] _code = new byte[16];

    public FakeAdbPhone(Func<string, string>? shell = null, Func<Stream, byte[], CancellationToken, Task>? app = null)
    {
        _shell = shell ?? (_ => "Starting: Intent\n");
        _app = app;
        _listener.Start();
        _accepting = AcceptAsync();
    }

    public IPEndPoint Endpoint => (IPEndPoint)_listener.LocalEndpoint;

    private async Task AcceptAsync()
    {
        while (true)
        {
            var client = await _listener.AcceptTcpClientAsync(_stop.Token);
            _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                await ReadAsync(stream);
                await stream.WriteAsync("OKAY"u8.ToArray());
                var service = await ReadAsync(stream);
                if (service.StartsWith("shell:", StringComparison.Ordinal))
                {
                    var command = service["shell:".Length..];
                    if (command.Split("--es codigo ") is [_, var hex])
                    {
                        _code = Convert.FromHexString(hex);
                    }
                    await stream.WriteAsync("OKAY"u8.ToArray());
                    await stream.WriteAsync(Encoding.UTF8.GetBytes(_shell(command)));
                }
                else if (_app is null)
                {
                    await stream.WriteAsync("FAIL0006closed"u8.ToArray());
                }
                else
                {
                    await stream.WriteAsync("OKAY"u8.ToArray());
                    await _app(stream, _code, _stop.Token);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException)
            {
                // O PC fechou ou o teste acabou.
            }
        }
    }

    private static async Task<string> ReadAsync(Stream stream)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header);
        var body = new byte[Convert.ToInt32(Encoding.ASCII.GetString(header), 16)];
        await stream.ReadExactlyAsync(body);
        return Encoding.ASCII.GetString(body);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        try
        {
            await _accepting;
        }
        catch (Exception)
        {
            // Parar de aceitar sai como exceção.
        }
        _stop.Dispose();
    }
}
```

`windows/tests/TelaDois.Core.Tests/Android/PhoneAppTests.cs` (arquivo inteiro):

```csharp
using TelaDois.Core.Android;
using TelaDois.Core.Tests.Fakes;

namespace TelaDois.Core.Tests.Android;

public sealed class PhoneAppTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("teladois-apk").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private PhoneApp Create(FakeAdbPhone phone, FakeAdbRunner? runner = null) =>
        new(runner ?? new FakeAdbRunner(), new AdbServerClient(phone.Endpoint), _folder);

    [Theory]
    [InlineData("package:app.teladois versionCode:7\n", 7)]
    [InlineData("package:app.teladois.outro versionCode:9\r\npackage:app.teladois versionCode:3\r\n", 3)]
    [InlineData("package:app.teladois.outro versionCode:9\n", 0)]
    [InlineData("", 0)]
    public async Task Le_a_versao_instalada(string output, int expected)
    {
        await using var phone = new FakeAdbPhone(_ => output);
        Assert.Equal(expected, await Create(phone).InstalledVersionAsync("SERIAL0A54", CancellationToken.None));
    }

    [Fact]
    public async Task Resposta_estranha_e_falha_e_nao_app_ausente()
    {
        await using var phone = new FakeAdbPhone(_ => "cmd: Can't find service: package\n");
        await Assert.ThrowsAsync<IOException>(() => Create(phone).InstalledVersionAsync("SERIAL0A54", CancellationToken.None));
    }

    [Theory]
    [InlineData(null, 2)]
    [InlineData("5\n", 5)]
    [InlineData("1", 2)]
    [InlineData("abc", 2)]
    public async Task Versao_exigida_vem_do_arquivo_ao_lado_do_apk(string? content, int expected)
    {
        if (content is not null)
        {
            await File.WriteAllTextAsync(Path.Combine(_folder, "versao.txt"), content);
        }
        await using var phone = new FakeAdbPhone();
        Assert.Equal(expected, Create(phone).RequiredVersion);
    }

    [Fact]
    public async Task Instala_so_no_celular_pedido()
    {
        var apk = Path.Combine(_folder, "TelaDois.apk");
        await File.WriteAllTextAsync(apk, "apk");
        await using var phone = new FakeAdbPhone();
        var runner = new FakeAdbRunner();
        Assert.Null(await Create(phone, runner).InstallAsync("SERIAL0A54", CancellationToken.None));
        Assert.Equal([$"-s SERIAL0A54 install -r {apk}"], runner.Calls);
        Assert.StartsWith("Não deu para instalar", await Create(phone, new FakeAdbRunner(_ => 1)).InstallAsync("SERIAL0A54", CancellationToken.None));
    }

    [Fact]
    public async Task Sem_o_apk_explica_e_nao_chama_o_adb()
    {
        await using var phone = new FakeAdbPhone();
        var runner = new FakeAdbRunner();
        Assert.Equal("O app não veio com esta instalação do TelaDois", await Create(phone, runner).InstallAsync("SERIAL0A54", CancellationToken.None));
        Assert.Empty(runner.Calls);
    }
}
```

Alterações (aplicar com `git apply`):

```diff
diff --git a/windows/tests/TelaDois.Core.Tests/Android/AdbBridgeTests.cs b/windows/tests/TelaDois.Core.Tests/Android/AdbBridgeTests.cs
index 5e02c3f..535c5f1 100644
--- a/windows/tests/TelaDois.Core.Tests/Android/AdbBridgeTests.cs
+++ b/windows/tests/TelaDois.Core.Tests/Android/AdbBridgeTests.cs
@@ -51,4 +51,22 @@ public class AdbBridgeTests
     }
 
+    [Fact]
+    public async Task Avisa_a_lista_inteira_a_cada_mudanca_e_vazia_quando_o_servidor_cai()
+    {
+        await using var server = new FakeAdbServer();
+        var lists = new System.Collections.Concurrent.ConcurrentQueue<string>();
+        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
+        var bridge = new AdbBridge(new FakeAdbRunner(), new AdbServerClient(server.Endpoint), 7101, _ => { }, (_, _) =>
+        {
+            cts.Cancel();
+            return Task.CompletedTask;
+        });
+        bridge.DevicesChanged += list => lists.Enqueue(string.Join(',', list.Select(d => d.Serial)));
+        server.Push(A54 + "SERIAL0A12\tdevice model:SM_A125M\n");
+        server.Push(null);
+        await bridge.RunAsync(cts.Token);
+        Assert.Equal(["SERIAL0A54,SERIAL0A12", ""], lists);
+    }
+
     [Fact]
     public async Task Celular_que_volta_ganha_reverse_de_novo()
```

- [ ] **Step 2: Ver falhar**

Run: `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter "FullyQualifiedName~PhoneApp"`
Expected: não compila, porque `PhoneApp` não existe.

- [ ] **Step 3: Implementar**

`windows/src/TelaDois.Core/Android/PhoneStatus.cs` (arquivo inteiro):

```csharp
namespace TelaDois.Core.Android;

public enum PhoneState
{
    NoApp,
    OldApp,
    Installing,
    Off,
    Opening,
    On,
    Closed,
    Unauthorized,
    NoDriver,
    Error,
}

/// <summary>Estado da segunda tela num celular e, se houver, o motivo em uma frase curta.</summary>
public sealed record PhoneStatus(PhoneState State, string? Message = null);

/// <summary>Um celular no cabo como a Central e a bandeja mostram. <paramref name="Id"/> é o serial: nunca vai ao registro.</summary>
public sealed record PhoneInfo(string Id, string Model, bool SecondScreen, PhoneState State, string? Message);
```

`windows/src/TelaDois.Core/Android/PhoneApp.cs` (arquivo inteiro):

```csharp
using System.Globalization;
using System.Text.RegularExpressions;

namespace TelaDois.Core.Android;

/// <summary>O app TelaDois nos celulares: versão instalada e instalação pelo cabo.</summary>
public interface IPhoneApp
{
    /// <summary>A menor versão que serve como segunda tela.</summary>
    int RequiredVersion { get; }

    /// <summary>0 = não instalado. Lança <see cref="IOException"/> se o celular não respondeu.</summary>
    Task<int> InstalledVersionAsync(string serial, CancellationToken ct);

    /// <summary><c>null</c> = instalou; senão, o motivo para mostrar ao usuário.</summary>
    Task<string?> InstallAsync(string serial, CancellationToken ct);
}

/// <summary>
/// O APK e o <c>versao.txt</c> acompanham o TelaDois na pasta <c>android</c>. Sem eles (instalador montado sem o app), o
/// app já instalado continua servindo a partir da versão <see cref="FirstWithVideo"/>.
/// </summary>
public sealed partial class PhoneApp(IAdbRunner installer, AdbServerClient adb, string folder) : IPhoneApp
{
    /// <summary>A versão 1 foi só a prova do cabo.</summary>
    public const int FirstWithVideo = 2;

    private readonly string _apk = Path.Combine(folder, "TelaDois.apk");

    public int RequiredVersion { get; } = ReadVersion(Path.Combine(folder, "versao.txt"));

    public async Task<int> InstalledVersionAsync(string serial, CancellationToken ct)
    {
        var output = await adb.ShellAsync(serial, "pm list packages --user 0 --show-versioncode app.teladois", ct);
        if (Installed().Match(output) is { Success: true } match)
        {
            return int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
        }
        // Sem o app a saída vem vazia (ou só com outros pacotes); qualquer outro texto é erro do celular.
        return output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).All(l => l.StartsWith("package:", StringComparison.Ordinal))
            ? 0
            : throw new IOException("o celular não informou os apps instalados");
    }

    public async Task<string?> InstallAsync(string serial, CancellationToken ct)
    {
        if (!File.Exists(_apk))
        {
            return "O app não veio com esta instalação do TelaDois";
        }
        return await installer.RunAsync(["-s", serial, "install", "-r", _apk], ct) == 0
            ? null
            : "Não deu para instalar. Desbloqueie o celular, aceite a instalação e tente de novo";
    }

    private static int ReadVersion(string path)
    {
        try
        {
            return Math.Max(FirstWithVideo, int.Parse(File.ReadAllText(path).Trim(), CultureInfo.InvariantCulture));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or OverflowException)
        {
            return FirstWithVideo;
        }
    }

    [GeneratedRegex(@"^package:app\.teladois versionCode:(\d{1,9})\s*$", RegexOptions.Multiline)]
    private static partial Regex Installed();
}
```

Alterações (aplicar com `git apply`):

```diff
diff --git a/windows/src/TelaDois.Core/Android/AdbBridge.cs b/windows/src/TelaDois.Core/Android/AdbBridge.cs
index b546e73..b99e039 100644
--- a/windows/src/TelaDois.Core/Android/AdbBridge.cs
+++ b/windows/src/TelaDois.Core/Android/AdbBridge.cs
@@ -33,4 +33,7 @@ public sealed class AdbBridge
     public event Action<AndroidStatus>? StatusChanged;
 
+    /// <summary>A lista inteira a cada mudança, vazia quando o servidor do adb cai. Chega na thread da ponte: quem assina não pode demorar.</summary>
+    public event Action<IReadOnlyList<AdbDevice>>? DevicesChanged;
+
     /// <summary>Roda até cancelar. Nunca lança por falha do adb.</summary>
     public async Task RunAsync(CancellationToken ct)
@@ -56,4 +59,5 @@ public sealed class AdbBridge
                 _log($"adb: servidor indisponível ({e.Message}); iniciando");
                 _reversed.Clear();
+                DevicesChanged?.Invoke([]);
                 Set(new AndroidStatus(AndroidLinkKind.Waiting));
                 await _runner.RunAsync(["start-server"], ct);
@@ -74,4 +78,5 @@ public sealed class AdbBridge
     {
         _failures = 0;
+        DevicesChanged?.Invoke(devices);
         _reversed.IntersectWith(devices.Where(d => d.State == AdbDeviceState.Device).Select(d => d.Serial));
         var status = new AndroidStatus(AndroidLinkKind.NoDevice);
diff --git a/windows/src/TelaDois.Core/Android/AdbRunner.cs b/windows/src/TelaDois.Core/Android/AdbRunner.cs
index 67b200c..f566822 100644
--- a/windows/src/TelaDois.Core/Android/AdbRunner.cs
+++ b/windows/src/TelaDois.Core/Android/AdbRunner.cs
@@ -6,5 +6,5 @@ namespace TelaDois.Core.Android;
 public interface IAdbRunner
 {
-    /// <summary>Código de saída do adb, ou -1 se não abriu ou passou de 15 s.</summary>
+    /// <summary>Código de saída do adb, ou -1 se não abriu ou passou do limite.</summary>
     Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct);
 }
@@ -14,7 +14,7 @@ public interface IAdbRunner
 /// esperar por elas travaria. Estourando o tempo, só para de esperar (matar a árvore derrubaria o servidor do ADB).
 /// </summary>
-public sealed class SystemAdbRunner(string adbPath) : IAdbRunner
+public sealed class SystemAdbRunner(string adbPath, TimeSpan? limit = null) : IAdbRunner
 {
-    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);
+    private readonly TimeSpan _limit = limit ?? TimeSpan.FromSeconds(15);
 
     public async Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
@@ -32,7 +32,7 @@ public sealed class SystemAdbRunner(string adbPath) : IAdbRunner
                 return -1;
             }
-            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
-            limit.CancelAfter(Limit);
-            await process.WaitForExitAsync(limit.Token);
+            using var waiting = CancellationTokenSource.CreateLinkedTokenSource(ct);
+            waiting.CancelAfter(_limit);
+            await process.WaitForExitAsync(waiting.Token);
             return process.ExitCode;
         }
diff --git a/windows/src/TelaDois.Core/Android/AdbServerClient.cs b/windows/src/TelaDois.Core/Android/AdbServerClient.cs
index c85b815..6afa0e1 100644
--- a/windows/src/TelaDois.Core/Android/AdbServerClient.cs
+++ b/windows/src/TelaDois.Core/Android/AdbServerClient.cs
@@ -87,4 +87,12 @@ public sealed class AdbServerClient(IPEndPoint endpoint)
     }
 
+    /// <summary>Roda um comando no celular e devolve tudo que ele escreveu. Não há código de saída: confira o texto.</summary>
+    public async Task<string> ShellAsync(string serial, string command, CancellationToken ct)
+    {
+        await using var stream = await OpenServiceAsync(serial, $"shell:{command}", ct);
+        using var reader = new StreamReader(stream, Encoding.UTF8);
+        return await reader.ReadToEndAsync(ct);
+    }
+
     internal static byte[] Request(string command) => Encoding.ASCII.GetBytes($"{command.Length:X4}{command}");
 
```

- [ ] **Step 4: Ver passar**

Run: `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter "FullyQualifiedName~PhoneApp|FullyQualifiedName~Adb"`
Expected: todos passam.

- [ ] **Step 5: Commit**

```bash
git add windows
git commit -m "feat(windows): versão e instalação do app do Android pelo cabo

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

### Task 3: A sessão da segunda tela

**Interfaces:**
- Consumes: `SecondScreenLease`, `VideoTarget` (tarefa 1); `ShellAsync`, `PhoneStatus`, `FakeAdbPhone` (tarefa 2).
- Produces: `AndroidScreenSession(AdbServerClient, SecondScreenLease, Func<HelloInfo, VideoTarget, CancellationToken, Task<IVideoFeed?>>, LinkSessionOptions, Action<string>)` e `RunAsync(AdbDevice, Action<PhoneStatus>, CancellationToken)`.

Abertura: `am start` com o código, conexão, 16 bytes iguais aos sorteados, um byte `1` quando a tela está visível e só então o `HELLO`. Nada sai do PC antes disso.

- [ ] **Step 1: Escrever os testes**

`windows/tests/TelaDois.Core.Tests/Android/AndroidScreenSessionTests.cs` (arquivo inteiro):

```csharp
using System.Collections.Concurrent;
using TelaDois.Core.Android;
using TelaDois.Core.Display;
using TelaDois.Core.Link;
using TelaDois.Core.Tests.Fakes;
using TelaDois.Core.Video;

namespace TelaDois.Core.Tests.Android;

public class AndroidScreenSessionTests
{
    private static readonly AdbDevice A54 = new("SERIAL0A54", AdbDeviceState.Device, "SM A546E");
    private static readonly LinkSessionOptions Fast = new(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(800));

    private readonly ConcurrentQueue<string> _log = new();
    private readonly ConcurrentQueue<PhoneStatus> _reports = new();
    private readonly ConcurrentQueue<HelloInfo> _opened = new();
    private readonly SecondScreenLease _lease = new();
    private readonly CancellationTokenSource _cts = new(TimeSpan.FromSeconds(15));

    private AndroidScreenSession Create(FakeAdbPhone phone, Func<VideoTarget, IVideoFeed?>? video = null) =>
        new(new AdbServerClient(phone.Endpoint), _lease, (hello, target, _) =>
        {
            _opened.Enqueue(hello);
            return Task.FromResult(video is null ? new FakeVideoFeed() : video(target));
        }, Fast, _log.Enqueue)
        {
            OpenLimit = TimeSpan.FromMilliseconds(600),
            UnlockHint = TimeSpan.FromMilliseconds(100),
            Retry = TimeSpan.FromMilliseconds(20),
        };

    private Task<PhoneStatus> RunAsync(AndroidScreenSession session) => session.RunAsync(A54, _reports.Enqueue, _cts.Token);

    /// <summary>App completo: código, visível, HELLO e PONG; termina com BYE depois da 1ª imagem, se pedido.</summary>
    private static Func<Stream, byte[], CancellationToken, Task> App(bool byeAfterVideo = false, bool silent = false) => async (stream, code, ct) =>
    {
        await stream.WriteAsync(code, ct);
        await stream.WriteAsync(new byte[] { 1 }, ct);
        await stream.WriteAsync(LinkMessages.Hello(2340, 1080).Encode(), ct);
        var reader = new LinkFrameReader(stream);
        while (await reader.NextAsync(ct) is { } frame)
        {
            if (!silent && LinkMessages.TryReadTimestamp(frame, out var sent))
            {
                await stream.WriteAsync(LinkMessages.Pong(sent).Encode(), ct);
            }
            if (byeAfterVideo && frame.MessageType == LinkMessageType.Video)
            {
                await stream.WriteAsync(LinkMessages.Bye().Encode(), ct);
                return;
            }
        }
    };

    [Fact]
    public async Task Liga_e_fechar_o_app_vira_fechado()
    {
        await using var phone = new FakeAdbPhone(app: App(byeAfterVideo: true));
        Assert.Equal(new PhoneStatus(PhoneState.Closed), await RunAsync(Create(phone)));
        Assert.Equal([PhoneState.Opening, PhoneState.On], _reports.Select(r => r.State).Distinct());
        Assert.Equal(new HelloInfo(1, 2340, 1080), Assert.Single(_opened));
        Assert.Null(_lease.Holder);
    }

    [Fact]
    public async Task Nem_serial_nem_codigo_vao_ao_registro()
    {
        var hex = "";
        await using var phone = new FakeAdbPhone(command =>
        {
            hex = command.Split(' ')[^1];
            return "";
        }, App(byeAfterVideo: true));
        await RunAsync(Create(phone));
        Assert.Equal(32, hex.Length);
        Assert.NotEmpty(_log);
        Assert.DoesNotContain(_log, line => line.Contains(A54.Serial) || line.Contains(hex, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Codigo_errado_nao_recebe_nem_um_byte()
    {
        var received = new ConcurrentQueue<int>();
        await using var phone = new FakeAdbPhone(app: async (stream, _, ct) =>
        {
            await stream.WriteAsync(new byte[17], ct);
            await stream.WriteAsync(LinkMessages.Hello(2340, 1080).Encode(), ct);
            int read;
            try
            {
                read = await stream.ReadAsync(new byte[64], ct);
            }
            catch (IOException)
            {
                read = 0;
            }
            received.Enqueue(read);
        });
        Assert.Equal(PhoneState.Error, (await RunAsync(Create(phone))).State);
        Assert.Empty(_opened);
        Assert.NotEmpty(received);
        Assert.All(received, read => Assert.Equal(0, read));
        Assert.Single(_log, line => line.Contains("não confere"));
    }

    [Fact]
    public async Task Codigo_de_uma_abertura_anterior_e_tentado_de_novo()
    {
        var attempts = 0;
        var app = App(byeAfterVideo: true);
        await using var phone = new FakeAdbPhone(app: (stream, code, ct) =>
            app(stream, Interlocked.Increment(ref attempts) == 1 ? new byte[16] : code, ct));
        Assert.Equal(PhoneState.Closed, (await RunAsync(Create(phone))).State);
    }

    [Fact]
    public async Task Bloqueado_pede_para_desbloquear_e_nao_abre_o_monitor()
    {
        await using var phone = new FakeAdbPhone(app: async (stream, code, ct) =>
        {
            await stream.WriteAsync(code, ct);
            await Task.Delay(Timeout.Infinite, ct);
        });
        Assert.Equal(new PhoneStatus(PhoneState.Error, "Desbloqueie o celular e tente de novo"), await RunAsync(Create(phone)));
        Assert.Contains(new PhoneStatus(PhoneState.Opening, "Desbloqueie o celular"), _reports);
        Assert.Empty(_opened);
    }

    [Fact]
    public async Task App_que_nao_abre_ou_nao_responde()
    {
        await using (var missing = new FakeAdbPhone(_ => "Error type 3\nError: Activity class does not exist.\n"))
        {
            Assert.Equal("O app não abriu no celular", (await RunAsync(Create(missing))).Message);
        }
        await using var mute = new FakeAdbPhone();
        Assert.StartsWith("O app não respondeu", (await RunAsync(Create(mute))).Message);
    }

    [Fact]
    public async Task Sem_o_driver_e_monitor_em_uso_tem_estado_proprio()
    {
        await using var phone = new FakeAdbPhone(app: App());
        Assert.Equal(PhoneState.NoDriver, (await RunAsync(Create(phone, target =>
        {
            target.DriverMissing!();
            return null;
        }))).State);

        await using var iphone = await _lease.OpenAsync("iPhone", _ => Task.FromResult<IVideoFeed?>(new FakeVideoFeed()), _ => { }, _cts.Token);
        Assert.Equal("A segunda tela está em uso no iPhone", (await RunAsync(Create(phone))).Message);
        Assert.Equal("iPhone", _lease.Holder);
    }

    [Fact]
    public async Task Video_que_para_encerra_com_erro()
    {
        await using var phone = new FakeAdbPhone(app: App());
        var feed = new FakeVideoFeed();
        feed.End();
        Assert.Equal(PhoneState.Error, (await RunAsync(Create(phone, _ => feed))).State);
        Assert.True(feed.Disposed);
        Assert.Null(_lease.Holder);
    }

    [Fact]
    public async Task Celular_mudo_vira_erro()
    {
        await using var phone = new FakeAdbPhone(app: App(silent: true));
        Assert.Equal("O celular parou de responder", (await RunAsync(Create(phone))).Message);
    }

    [Fact]
    public async Task Cancelar_solta_o_monitor_antes_de_sair()
    {
        await using var phone = new FakeAdbPhone(app: App());
        var feed = new FakeVideoFeed();
        using var stop = new CancellationTokenSource();
        var running = Create(phone, _ => feed).RunAsync(A54, status =>
        {
            if (status.State == PhoneState.On)
            {
                stop.Cancel();
            }
        }, stop.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(feed.Disposed);
        Assert.Null(_lease.Holder);
    }
}
```

- [ ] **Step 2: Ver falhar**

Run: `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter "FullyQualifiedName~AndroidScreenSession"`
Expected: não compila, porque `AndroidScreenSession` não existe.

- [ ] **Step 3: Implementar**

`windows/src/TelaDois.Core/Android/AndroidScreenSession.cs` (arquivo inteiro):

```csharp
using System.Diagnostics;
using System.Net.Sockets;
using System.Security.Cryptography;
using TelaDois.Core.Display;
using TelaDois.Core.Link;
using TelaDois.Core.Video;

namespace TelaDois.Core.Android;

/// <summary>
/// Uma sessão de segunda tela num celular: abre o app com um código sorteado, conecta pelo adb, confere o código, espera a
/// tela ficar visível e conduz a <see cref="LinkSession"/>. Só termina depois de soltar o vídeo. O registro usa o modelo:
/// nem o serial nem o código aparecem nele.
/// </summary>
public sealed class AndroidScreenSession(
    AdbServerClient adb,
    SecondScreenLease lease,
    Func<HelloInfo, VideoTarget, CancellationToken, Task<IVideoFeed?>> openVideo,
    LinkSessionOptions options,
    Action<string> log)
{
    public const string Owner = "Android";
    public const string Service = "localabstract:teladois";
    private const int CodeLength = 16;
    private const byte Ready = 1;

    /// <summary>Quanto esperar o app responder e, depois, o usuário desbloquear o celular.</summary>
    public TimeSpan OpenLimit { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>Quanto esperar antes de pedir para desbloquear.</summary>
    public TimeSpan UnlockHint { get; init; } = TimeSpan.FromSeconds(2);

    public TimeSpan Retry { get; init; } = TimeSpan.FromMilliseconds(200);

    /// <summary>Devolve como terminou. Lança só o cancelamento de <paramref name="ct"/>.</summary>
    public async Task<PhoneStatus> RunAsync(AdbDevice device, Action<PhoneStatus> report, CancellationToken ct)
    {
        var name = device.Model ?? "celular";
        PhoneStatus end;
        try
        {
            end = await RunCoreAsync(device.Serial, name, report, ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is IOException or SocketException or InvalidDataException or OperationCanceledException)
        {
            log($"segunda tela no {name}: {e.Message}");
            end = new PhoneStatus(PhoneState.Error, "O celular não respondeu");
        }
        ct.ThrowIfCancellationRequested();
        log($"segunda tela no {name} terminou: {end.Message ?? end.State.ToString()}");
        return end;
    }

    private async Task<PhoneStatus> RunCoreAsync(string serial, string name, Action<PhoneStatus> report, CancellationToken ct)
    {
        report(new PhoneStatus(PhoneState.Opening));
        var code = RandomNumberGenerator.GetBytes(CodeLength);
        var started = await adb.ShellAsync(serial, $"am start -n app.teladois/.MainActivity --es codigo {Convert.ToHexString(code)}", ct);
        if (started.Contains("Error", StringComparison.Ordinal))
        {
            return new PhoneStatus(PhoneState.Error, "O app não abriu no celular");
        }
        await using var stream = await ConnectAsync(serial, code, ct);
        if (stream is null)
        {
            return new PhoneStatus(PhoneState.Error, "O app não respondeu. Abra o TelaDois no celular e tente de novo");
        }
        if (!await WaitVisibleAsync(stream, report, ct))
        {
            return new PhoneStatus(PhoneState.Error, "Desbloqueie o celular e tente de novo");
        }
        log($"segunda tela no {name}: app conectado");

        using var session = CancellationTokenSource.CreateLinkedTokenSource(ct);
        PhoneStatus? failure = null;
        var target = VideoTarget.Android(() => failure = new PhoneStatus(PhoneState.NoDriver));
        var video = new AlwaysOn(() =>
        {
            failure ??= new PhoneStatus(PhoneState.Error, "A imagem parou. Desligue e ligue de novo");
            session.Cancel();
        });
        var reason = await LinkSession.RunAsync(
            stream,
            status =>
            {
                if (status.Video is not null)
                {
                    report(new PhoneStatus(PhoneState.On));
                }
            },
            options,
            session.Token,
            (hello, token) => lease.OpenAsync(
                Owner,
                open => openVideo(hello, target, open),
                other => failure = new PhoneStatus(PhoneState.Error, $"A segunda tela está em uso no {other}"),
                token),
            video,
            log);
        return failure ?? (reason == LinkEndReason.Timeout
            ? new PhoneStatus(PhoneState.Error, "O celular parou de responder")
            : new PhoneStatus(PhoneState.Closed));
    }

    /// <summary>
    /// Tenta até o app escutar e mandar o código desta abertura. Um código diferente (de uma abertura anterior ou de outro
    /// programa no celular) fecha o canal sem enviar nada. <c>null</c> = o prazo acabou.
    /// </summary>
    private async Task<NetworkStream?> ConnectAsync(string serial, byte[] code, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(OpenLimit);
        var wrongCode = false;
        while (true)
        {
            NetworkStream? stream = null;
            var accepted = false;
            try
            {
                stream = await adb.OpenServiceAsync(serial, Service, limit.Token);
                var received = new byte[CodeLength];
                await stream.ReadExactlyAsync(received, limit.Token);
                accepted = CryptographicOperations.FixedTimeEquals(received, code);
                if (accepted)
                {
                    return stream;
                }
                if (!wrongCode)
                {
                    wrongCode = true;
                    log("segunda tela: o código do celular não confere; nada foi enviado");
                }
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                // O app ainda não escuta (o adb recusa) ou ainda não recebeu o código (fecha a conexão).
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return null;
            }
            finally
            {
                if (!accepted && stream is not null)
                {
                    await stream.DisposeAsync();
                }
            }
            try
            {
                await Task.Delay(Retry, limit.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return null;
            }
        }
    }

    /// <summary>O app manda um byte quando a tela dele está visível e o celular desbloqueado.</summary>
    private async Task<bool> WaitVisibleAsync(NetworkStream stream, Action<PhoneStatus> report, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(OpenLimit);
        var ready = new byte[1];
        var reading = stream.ReadExactlyAsync(ready, limit.Token).AsTask();
        if (await Task.WhenAny(reading, Task.Delay(UnlockHint, ct)) != reading)
        {
            report(new PhoneStatus(PhoneState.Opening, "Desbloqueie o celular"));
        }
        try
        {
            await reading;
            return ready[0] == Ready ? true : throw new InvalidDataException("resposta inesperada do app");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>No Android o vídeo fica ligado a sessão inteira; se ele parar, a sessão acaba.</summary>
    private sealed class AlwaysOn(Action ended) : IVideoSwitch
    {
        public bool WantsVideo => true;

        public Task WaitForChangeAsync(bool seen, CancellationToken ct) => Task.Delay(Timeout.Infinite, ct);

        public void VideoEnded() => ended();
    }
}
```

- [ ] **Step 4: Ver passar**

Run: `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter "FullyQualifiedName~AndroidScreenSession"`
Expected: todos passam.

- [ ] **Step 5: Commit**

```bash
git add windows
git commit -m "feat(windows): sessão da segunda tela no Android

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

### Task 4: Escolha e troca entre os celulares

**Interfaces:**
- Consumes: `IPhoneApp`, `PhoneStatus`, `PhoneInfo` (tarefa 2).
- Produces: `AndroidScreens(IPhoneApp app, Func<AdbDevice, Action<PhoneStatus>, CancellationToken, Task<PhoneStatus>> session, string? chosen, Action<string?> save, Action<string> log)` com `Phones()`, `UpdateDevices(...)`, `Select(string id, bool on)`, `Install(string id)` e `RunAsync(CancellationToken)`.

- [ ] **Step 1: Escrever os testes**

`windows/tests/TelaDois.Core.Tests/Android/AndroidScreensTests.cs` (arquivo inteiro):

```csharp
using System.Collections.Concurrent;
using TelaDois.Core.Android;

namespace TelaDois.Core.Tests.Android;

public sealed class AndroidScreensTests : IAsyncLifetime
{
    private static readonly AdbDevice A54 = new("SERIAL0A54", AdbDeviceState.Device, "SM A546E");
    private static readonly AdbDevice A12 = new("SERIAL0A12", AdbDeviceState.Device, "SM A125M");

    private sealed class FakePhoneApp : IPhoneApp
    {
        public ConcurrentDictionary<string, int> Versions { get; } = new() { ["SERIAL0A54"] = 2, ["SERIAL0A12"] = 2 };
        public string? InstallProblem { get; set; }
        public TaskCompletionSource InstallGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Failures;

        public int RequiredVersion => 2;

        public Task<int> InstalledVersionAsync(string serial, CancellationToken ct) =>
            Interlocked.Decrement(ref Failures) >= 0 ? Task.FromException<int>(new IOException("ocupado")) : Task.FromResult(Versions[serial]);

        public async Task<string?> InstallAsync(string serial, CancellationToken ct)
        {
            await InstallGate.Task;
            if (InstallProblem is null)
            {
                Versions[serial] = 2;
            }
            return InstallProblem;
        }
    }

    private readonly FakePhoneApp _app = new();
    private readonly ConcurrentQueue<string> _events = new();
    private readonly ConcurrentQueue<string?> _saved = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<PhoneStatus>> _ends = new();
    private Task _releases = Task.CompletedTask;
    private int _simultaneous;
    private AndroidScreens _screens = null!;
    private Task _running = Task.CompletedTask;

    public Task InitializeAsync()
    {
        Start(null);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _cts.CancelAsync();
        await _running.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private void Start(string? chosen)
    {
        _screens = new AndroidScreens(_app, SessionAsync, chosen, _saved.Enqueue, _ => { }) { CheckRetry = TimeSpan.FromMilliseconds(10) };
        _running = _screens.RunAsync(_cts.Token);
    }

    /// <summary>Sessão de mentira: fica ligada até o teste terminar com <see cref="End"/> ou ser cancelada; soltar o monitor pode demorar.</summary>
    private async Task<PhoneStatus> SessionAsync(AdbDevice device, Action<PhoneStatus> report, CancellationToken ct)
    {
        Assert.Equal(1, Interlocked.Increment(ref _simultaneous));
        _events.Enqueue($"+{device.Model}");
        var end = _ends[device.Serial] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        report(new PhoneStatus(PhoneState.On));
        try
        {
            return await end.Task.WaitAsync(ct);
        }
        finally
        {
            await _releases;
            _events.Enqueue($"-{device.Model}");
            Interlocked.Decrement(ref _simultaneous);
        }
    }

    private void End(AdbDevice device, PhoneState state) => _ends[device.Serial].SetResult(new PhoneStatus(state));

    private async Task WaitAsync(AdbDevice device, PhoneState state)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (_screens.Phones().FirstOrDefault(p => p.Id == device.Serial)?.State != state)
        {
            Assert.True(DateTime.UtcNow < deadline, $"esperava {state}: {string.Join("; ", _screens.Phones().Select(p => $"{p.Model} {p.State} {p.Message}"))}");
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Celular_novo_comeca_desligado()
    {
        _screens.UpdateDevices([A54, A12]);
        await WaitAsync(A54, PhoneState.Off);
        await Task.Delay(50);
        Assert.Empty(_events);
        Assert.All(_screens.Phones(), p => Assert.False(p.SecondScreen));
    }

    [Fact]
    public async Task Ligar_um_desliga_o_outro_por_completo_antes()
    {
        _screens.UpdateDevices([A54, A12]);
        Assert.True(_screens.Select(A54.Serial, true));
        await WaitAsync(A54, PhoneState.On);
        var release = new TaskCompletionSource();
        _releases = release.Task;
        Assert.True(_screens.Select(A12.Serial, true));
        await Task.Delay(50);
        Assert.Equal(["+SM A546E"], _events); // o segundo espera o monitor sair do primeiro
        Assert.Equal([PhoneState.Off, PhoneState.Opening], _screens.Phones().Select(p => p.State));

        release.SetResult();
        await WaitAsync(A12, PhoneState.On);
        Assert.Equal(["+SM A546E", "-SM A546E", "+SM A125M"], _events);
        Assert.Equal([A54.Serial, A12.Serial], _saved);
    }

    [Fact]
    public async Task Trocas_rapidas_terminam_no_ultimo_pedido()
    {
        _screens.UpdateDevices([A54, A12]);
        for (var i = 0; i < 20; i++)
        {
            _screens.Select(A54.Serial, true);
            _screens.Select(A12.Serial, true);
        }
        await WaitAsync(A12, PhoneState.On);
        await WaitAsync(A54, PhoneState.Off);
        Assert.Equal("+SM A125M", _events.Last());
    }

    [Fact]
    public async Task Desligar_e_ligar_o_mesmo_recomeca()
    {
        _screens.UpdateDevices([A54]);
        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.On);
        _screens.Select(A54.Serial, false);
        _screens.Select(A54.Serial, true);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (_events.Count < 3 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
        Assert.Equal(["+SM A546E", "-SM A546E", "+SM A546E"], _events);
    }

    [Fact]
    public async Task App_fechado_nao_reabre_sozinho_e_ligar_de_novo_abre()
    {
        _screens.UpdateDevices([A54]);
        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.On);
        End(A54, PhoneState.Closed);
        await WaitAsync(A54, PhoneState.Closed);
        _screens.UpdateDevices([A54]);
        await Task.Delay(50);
        Assert.Equal(["+SM A546E", "-SM A546E"], _events);
        Assert.True(_screens.Phones()[0].SecondScreen);

        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.On);
        Assert.Equal([A54.Serial], _saved);
    }

    [Fact]
    public async Task Cabo_que_volta_liga_sozinho_mesmo_depois_de_a_sessao_cair()
    {
        _screens.UpdateDevices([A54]);
        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.On);
        End(A54, PhoneState.Closed); // o canal cai antes de o adb avisar que o celular saiu
        await WaitAsync(A54, PhoneState.Closed);
        _screens.UpdateDevices([]);
        Assert.Empty(_screens.Phones());
        _screens.UpdateDevices([A54]);
        await WaitAsync(A54, PhoneState.On);
    }

    [Fact]
    public async Task Tirar_o_cabo_do_outro_nao_mexe_na_sessao()
    {
        _screens.UpdateDevices([A54, A12]);
        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.On);
        _screens.UpdateDevices([A54]);
        await Task.Delay(50);
        Assert.Equal(["+SM A546E"], _events);
    }

    [Fact]
    public async Task Escolha_salva_liga_ao_abrir()
    {
        await DisposeAsync();
        using var cts = new CancellationTokenSource();
        var screens = new AndroidScreens(_app, SessionAsync, A12.Serial, _saved.Enqueue, _ => { });
        var running = screens.RunAsync(cts.Token);
        screens.UpdateDevices([A54, A12]);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (_events.IsEmpty && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
        await cts.CancelAsync();
        await running.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["+SM A125M", "-SM A125M"], _events);
        Assert.Empty(_saved);
    }

    [Fact]
    public async Task Sem_app_antigo_e_sem_autorizacao_nao_abrem()
    {
        _app.Versions[A54.Serial] = 0;
        _app.Versions[A12.Serial] = 1;
        _screens.UpdateDevices([A54, A12, new("SERIAL0XXX", AdbDeviceState.Unauthorized, null), new("SERIAL0YYY", AdbDeviceState.Offline, null)]);
        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.NoApp);
        await WaitAsync(A12, PhoneState.OldApp);
        Assert.Equal(PhoneState.Unauthorized, _screens.Phones()[2].State);
        Assert.Equal(3, _screens.Phones().Count);
        Assert.False(_screens.Install("SERIAL0XXX"));
        await Task.Delay(50);
        Assert.Empty(_events);
    }

    [Fact]
    public async Task Instalar_mostra_o_andamento_e_abre_se_ja_estava_escolhido()
    {
        _app.Versions[A54.Serial] = 0;
        _screens.UpdateDevices([A54]);
        _screens.Select(A54.Serial, true);
        await WaitAsync(A54, PhoneState.NoApp);
        Assert.True(_screens.Install(A54.Serial));
        await WaitAsync(A54, PhoneState.Installing);
        _app.InstallGate.SetResult();
        await WaitAsync(A54, PhoneState.On);
    }

    [Fact]
    public async Task Instalacao_que_falha_diz_o_motivo_e_deixa_tentar_de_novo()
    {
        _app.Versions[A54.Serial] = 0;
        _app.InstallProblem = "recusado";
        _app.InstallGate.SetResult();
        _screens.UpdateDevices([A54]);
        await WaitAsync(A54, PhoneState.NoApp);
        _screens.Install(A54.Serial);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (_screens.Phones()[0].Message != "recusado" && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
        Assert.Equal((PhoneState.NoApp, "recusado"), (_screens.Phones()[0].State, _screens.Phones()[0].Message));
    }

    [Theory]
    [InlineData(2, PhoneState.Off)]
    [InlineData(3, PhoneState.Error)]
    public async Task Conferencia_tenta_tres_vezes(int failures, PhoneState expected)
    {
        _app.Failures = failures;
        _screens.UpdateDevices([A54]);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while ((_screens.Phones()[0].State != expected || _screens.Phones()[0].Message == "Conferindo o app") && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
        Assert.Equal(expected, _screens.Phones()[0].State);
    }

    [Fact]
    public void Celular_fora_do_cabo_e_recusado()
    {
        Assert.False(_screens.Select(A54.Serial, true));
        Assert.False(_screens.Install(A54.Serial));
        Assert.Empty(_saved);
    }
}
```

- [ ] **Step 2: Ver falhar**

Run: `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter "FullyQualifiedName~AndroidScreensTests"`
Expected: não compila, porque `AndroidScreens` não existe.

- [ ] **Step 3: Implementar**

`windows/src/TelaDois.Core/Android/AndroidScreens.cs` (arquivo inteiro):

```csharp
namespace TelaDois.Core.Android;

/// <summary>
/// Os celulares no cabo e a segunda tela em no máximo um deles. Um único laço conduz as sessões: a próxima só começa
/// depois que a anterior terminou, então o monitor virtual nunca é disputado. As chamadas públicas só mudam o que se quer
/// e voltam na hora; podem vir de qualquer thread.
/// </summary>
public sealed class AndroidScreens(
    IPhoneApp app,
    Func<AdbDevice, Action<PhoneStatus>, CancellationToken, Task<PhoneStatus>> session,
    string? chosen,
    Action<string?> save,
    Action<string> log)
{
    private const int CheckAttempts = 3;

    private readonly Lock _gate = new();
    private readonly List<Phone> _phones = [];
    private string? _chosen = chosen;
    private TaskCompletionSource _changed = NewSignal();
    private Phone? _activePhone;
    private CancellationTokenSource? _active;

    /// <summary>Limite de cada conversa com o celular fora das sessões.</summary>
    public TimeSpan CheckLimit { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan CheckRetry { get; init; } = TimeSpan.FromSeconds(1);

    private sealed class Phone(AdbDevice device)
    {
        public AdbDevice Device => device;
        public string Name => device.Model ?? "celular";

        /// <summary><c>null</c> = ainda não conferida; 0 = sem o app.</summary>
        public int? Version { get; set; }
        public bool Installing { get; set; }

        /// <summary>Motivo da última conferência ou instalação que falhou.</summary>
        public string? Problem { get; set; }

        /// <summary>Sessão em andamento.</summary>
        public PhoneStatus? Running { get; set; }

        /// <summary>Como a última sessão terminou sozinha: não recomeça até o usuário pedir.</summary>
        public PhoneStatus? Ended { get; set; }
    }

    public IReadOnlyList<PhoneInfo> Phones()
    {
        lock (_gate)
        {
            return [.. _phones.Select(p =>
            {
                var status = StatusOf(p);
                return new PhoneInfo(p.Device.Serial, p.Name, p.Device.Serial == _chosen, status.State, status.Message);
            })];
        }
    }

    /// <summary>A lista inteira do adb. Um celular que saiu e voltou começa do zero, então a escolha salva abre o app de novo.</summary>
    public void UpdateDevices(IReadOnlyList<AdbDevice> devices)
    {
        var added = new List<Phone>();
        Change(() =>
        {
            var listed = devices.Where(d => d.State is AdbDeviceState.Device or AdbDeviceState.Unauthorized).ToList();
            _phones.RemoveAll(p => !listed.Any(d => d.Serial == p.Device.Serial && d.State == p.Device.State));
            foreach (var device in listed.Where(d => _phones.All(p => p.Device.Serial != d.Serial)))
            {
                var phone = new Phone(device);
                _phones.Add(phone);
                if (device.State == AdbDeviceState.Device)
                {
                    added.Add(phone);
                }
            }
        });
        foreach (var phone in added)
        {
            _ = Task.Run(() => CheckAsync(phone));
        }
    }

    /// <summary>Liga ou desliga; ligar um desliga o outro. <c>false</c> = esse celular não está no cabo.</summary>
    public bool Select(string id, bool on)
    {
        var found = false;
        var changed = false;
        string? now = null;
        Change(() =>
        {
            if (_phones.FirstOrDefault(p => p.Device.Serial == id) is not { } phone)
            {
                return;
            }
            found = true;
            var before = _chosen;
            if (on)
            {
                _chosen = id;
                phone.Ended = null;
            }
            else if (_chosen == id)
            {
                _chosen = null;
                phone.Ended = null;
            }
            now = _chosen;
            changed = before != now;
        });
        if (changed)
        {
            save(now);
        }
        return found;
    }

    /// <summary>Instala ou atualiza em segundo plano. <c>false</c> = esse celular não está no cabo ou não foi autorizado.</summary>
    public bool Install(string id)
    {
        Phone? phone = null;
        var start = false;
        Change(() =>
        {
            phone = _phones.FirstOrDefault(p => p.Device.Serial == id && p.Device.State == AdbDeviceState.Device);
            if (phone is { Installing: false })
            {
                phone.Installing = true;
                phone.Problem = null;
                start = true;
            }
        });
        if (start)
        {
            _ = Task.Run(() => InstallAsync(phone!));
        }
        return phone is not null;
    }

    /// <summary>Conduz as sessões até cancelar; volta só depois que a última soltou o monitor.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            Phone? phone;
            Task changed;
            using var active = CancellationTokenSource.CreateLinkedTokenSource(ct);
            lock (_gate)
            {
                changed = _changed.Task;
                phone = Target();
                if (phone is not null)
                {
                    _activePhone = phone;
                    _active = active;
                    phone.Running = new PhoneStatus(PhoneState.Opening);
                }
            }
            if (phone is null)
            {
                try
                {
                    await changed.WaitAsync(ct);
                }
                catch (OperationCanceledException)
                {
                }
                continue;
            }
            PhoneStatus end;
            try
            {
                end = await session(phone.Device, status => Report(phone, status), active.Token);
            }
            catch (OperationCanceledException) when (active.IsCancellationRequested)
            {
                end = new PhoneStatus(PhoneState.Off);
            }
            catch (Exception e)
            {
                log($"segunda tela no {phone.Name} falhou: {e.Message}");
                end = new PhoneStatus(PhoneState.Error, "Falha na segunda tela. Veja o registro");
            }
            lock (_gate)
            {
                _active = null;
                _activePhone = null;
                phone.Running = null;
                // Cancelada = o usuário mudou de ideia, trocou de celular ou o cabo saiu: nada a mostrar.
                if (!active.IsCancellationRequested)
                {
                    phone.Ended = end;
                }
            }
        }
    }

    private void Report(Phone phone, PhoneStatus status)
    {
        lock (_gate)
        {
            if (_activePhone == phone)
            {
                phone.Running = status;
            }
        }
    }

    /// <summary>O celular que deveria ter uma sessão agora.</summary>
    private Phone? Target() => _phones.FirstOrDefault(p =>
        p.Device.Serial == _chosen && p.Device.State == AdbDeviceState.Device && !p.Installing && p.Ended is null && p.Version >= app.RequiredVersion);

    private PhoneStatus StatusOf(Phone phone)
    {
        if (phone.Device.State == AdbDeviceState.Unauthorized)
        {
            return new PhoneStatus(PhoneState.Unauthorized);
        }
        if (phone.Installing)
        {
            return new PhoneStatus(PhoneState.Installing);
        }
        if (phone.Version is not { } version)
        {
            return phone.Problem is null ? new PhoneStatus(PhoneState.Off, "Conferindo o app") : new PhoneStatus(PhoneState.Error, phone.Problem);
        }
        if (version < app.RequiredVersion)
        {
            return new PhoneStatus(version == 0 ? PhoneState.NoApp : PhoneState.OldApp, phone.Problem);
        }
        return phone.Device.Serial == _chosen
            ? phone.Ended ?? phone.Running ?? new PhoneStatus(PhoneState.Opening)
            : new PhoneStatus(PhoneState.Off);
    }

    /// <summary>Muda o estado, acorda o laço e cancela a sessão que deixou de ser a desejada.</summary>
    private void Change(Action change)
    {
        TaskCompletionSource signal;
        CancellationTokenSource? stop = null;
        lock (_gate)
        {
            change();
            if (_active is not null && Target() != _activePhone)
            {
                stop = _active;
            }
            signal = _changed;
            _changed = NewSignal();
        }
        try
        {
            stop?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // A sessão terminou sozinha entre a trava e aqui.
        }
        signal.TrySetResult();
    }

    private async Task CheckAsync(Phone phone)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var version = await VersionAsync(phone);
                Change(() => phone.Version ??= version);
                return;
            }
            catch (Exception e)
            {
                // O celular recém-conectado pode demorar a responder.
                if (attempt == CheckAttempts)
                {
                    log($"não deu para conferir o app no {phone.Name}: {e.Message}");
                    Change(() => phone.Problem = "O celular não respondeu. Tire e ponha o cabo");
                    return;
                }
            }
            await Task.Delay(CheckRetry);
        }
    }

    private async Task InstallAsync(Phone phone)
    {
        string? problem;
        int? version = null;
        try
        {
            log($"instalando o app no {phone.Name}");
            problem = await app.InstallAsync(phone.Device.Serial, CancellationToken.None);
            version = await VersionAsync(phone);
        }
        catch (Exception e)
        {
            log($"instalar o app no {phone.Name} falhou: {e.Message}");
            problem = "O celular não respondeu durante a instalação";
        }
        log(problem is null ? $"app instalado no {phone.Name}" : $"app não instalado no {phone.Name}");
        Change(() =>
        {
            phone.Installing = false;
            phone.Problem = problem;
            phone.Version = version ?? phone.Version;
            phone.Ended = null;
        });
    }

    private async Task<int> VersionAsync(Phone phone)
    {
        using var limit = new CancellationTokenSource(CheckLimit);
        return await app.InstalledVersionAsync(phone.Device.Serial, limit.Token);
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
```

- [ ] **Step 4: Ver passar**

Run: `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter "FullyQualifiedName~AndroidScreensTests"`
Expected: todos passam.

- [ ] **Step 5: Commit**

```bash
git add windows
git commit -m "feat(windows): escolha e troca da segunda tela entre os Androids

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

### Task 5: Comandos da Central e menu da bandeja

**Interfaces:**
- Consumes: tudo das tarefas 1 a 4.
- Produces: `estado.celulares`, `{"cmd":"segundaTela","id","ligado"}`, `{"cmd":"instalarApp","id"}` e o erro `celular não encontrado`, que o plano 7b-3 usa; menu "Segunda tela no Android".

- [ ] **Step 1: Escrever os testes**

Alterações (aplicar com `git apply`):

```diff
diff --git a/windows/tests/TelaDois.Core.Tests/Commands/CommandProtocolTests.cs b/windows/tests/TelaDois.Core.Tests/Commands/CommandProtocolTests.cs
index a344e94..af41ce8 100644
--- a/windows/tests/TelaDois.Core.Tests/Commands/CommandProtocolTests.cs
+++ b/windows/tests/TelaDois.Core.Tests/Commands/CommandProtocolTests.cs
@@ -73,4 +73,7 @@ public class CommandProtocolTests
     [InlineData("""{"cmd":"telaPreta","ligado":1}""")]
     [InlineData("""{"cmd":"escolherMonitor"}""")]
+    [InlineData("""{"cmd":"segundaTela","id":"SERIAL0A54"}""")]
+    [InlineData("""{"cmd":"segundaTela","ligado":true}""")]
+    [InlineData("""{"cmd":"instalarApp","id":5}""")]
     [InlineData("""{"cmd":"escolherMonitor","id":""}""")]
     public void Argumento_errado_e_pedido_invalido_sem_mexer_em_nada(string line)
@@ -96,4 +99,37 @@ public class CommandProtocolTests
     }
 
+    [Theory]
+    [InlineData(PhoneState.NoApp, "semApp")]
+    [InlineData(PhoneState.OldApp, "appAntigo")]
+    [InlineData(PhoneState.Installing, "instalando")]
+    [InlineData(PhoneState.Off, "desligado")]
+    [InlineData(PhoneState.Opening, "abrindo")]
+    [InlineData(PhoneState.On, "ligado")]
+    [InlineData(PhoneState.Closed, "fechado")]
+    [InlineData(PhoneState.Unauthorized, "semAutorizacao")]
+    [InlineData(PhoneState.NoDriver, "semDriver")]
+    [InlineData(PhoneState.Error, "erro")]
+    public void Estado_lista_os_celulares(PhoneState state, string name)
+    {
+        _target.Current = _target.Current with { Phones = [new PhoneInfo("SERIAL0A54", "SM A546E", true, state, "motivo")] };
+        var phone = Assert.Single(Ask("""{"cmd":"estado"}""").GetProperty("celulares").EnumerateArray().ToList());
+        Assert.Equal("SERIAL0A54", phone.GetProperty("id").GetString());
+        Assert.Equal("SM A546E", phone.GetProperty("modelo").GetString());
+        Assert.True(phone.GetProperty("segundaTela").GetBoolean());
+        Assert.Equal(name, phone.GetProperty("estado").GetString());
+        Assert.Equal("motivo", phone.GetProperty("mensagem").GetString());
+    }
+
+    [Fact]
+    public void Segunda_tela_e_instalacao_vao_para_o_celular_pedido()
+    {
+        _target.Current = _target.Current with { Phones = [new PhoneInfo("SERIAL0A54", "SM A546E", false, PhoneState.Off, null)] };
+        Assert.Equal(1, Ask("""{"cmd":"segundaTela","id":"SERIAL0A54","ligado":true}""").GetProperty("celulares").GetArrayLength());
+        Ask("""{"cmd":"instalarApp","id":"SERIAL0A54"}""");
+        Assert.Equal(["segundaTela SERIAL0A54 True", "estado", "instalarApp SERIAL0A54", "estado"], _target.Calls);
+        Assert.Equal(CommandProtocol.PhoneNotFound, Error(Ask("""{"cmd":"segundaTela","id":"OUTRO","ligado":true}""")));
+        Assert.Equal(CommandProtocol.PhoneNotFound, Error(Ask("""{"cmd":"instalarApp","id":"OUTRO"}""")));
+    }
+
     [Fact]
     public void Abrir_registro_responde_ok()
diff --git a/windows/tests/TelaDois.Core.Tests/Fakes/FakeCommandTarget.cs b/windows/tests/TelaDois.Core.Tests/Fakes/FakeCommandTarget.cs
index 59d6790..8eab12c 100644
--- a/windows/tests/TelaDois.Core.Tests/Fakes/FakeCommandTarget.cs
+++ b/windows/tests/TelaDois.Core.Tests/Fakes/FakeCommandTarget.cs
@@ -83,4 +83,16 @@ internal sealed class FakeCommandTarget : ICommandTarget
     }
 
+    public bool SetSecondScreen(string id, bool on)
+    {
+        Add($"segundaTela {id} {on}");
+        return Current.Phones.Any(p => p.Id == id);
+    }
+
+    public bool InstallApp(string id)
+    {
+        Add($"instalarApp {id}");
+        return Current.Phones.Any(p => p.Id == id);
+    }
+
     public void OpenLog() => Add("registro");
 
```

- [ ] **Step 2: Ver falhar**

Run: `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter "FullyQualifiedName~CommandProtocol"`
Expected: não compila, porque `CommandState.Phones` não existe.

- [ ] **Step 3: Implementar**

Alterações (aplicar com `git apply`):

```diff
diff --git a/windows/src/TelaDois.Core/Commands/CommandProtocol.cs b/windows/src/TelaDois.Core/Commands/CommandProtocol.cs
index 23e66c1..bdb7568 100644
--- a/windows/src/TelaDois.Core/Commands/CommandProtocol.cs
+++ b/windows/src/TelaDois.Core/Commands/CommandProtocol.cs
@@ -7,5 +7,9 @@ namespace TelaDois.Core.Commands;
 /// <summary>O que a Central do Celular vê do TelaDois no comando <c>estado</c>.</summary>
 public sealed record CommandState(
-    bool IPhoneConnected, string Android, string? AndroidModel, bool Monitor, bool Dark, string? StreamedMonitor);
+    bool IPhoneConnected, string Android, string? AndroidModel, bool Monitor, bool Dark, string? StreamedMonitor)
+{
+    /// <summary>Os Androids no cabo.</summary>
+    public IReadOnlyList<PhoneInfo> Phones { get; init; } = [];
+}
 
 /// <summary>Um monitor que pode ser transmitido: o nome do dispositivo (<c>\\.\DISPLAY1</c>) e o texto do menu.</summary>
@@ -28,4 +32,10 @@ public interface ICommandTarget
     bool ChooseMonitor(string id);
 
+    /// <summary>Segunda tela num Android; ligar um desliga o outro. false = esse celular não está no cabo.</summary>
+    bool SetSecondScreen(string id, bool on);
+
+    /// <summary>Instala ou atualiza o app em segundo plano. false = esse celular não está no cabo.</summary>
+    bool InstallApp(string id);
+
     void OpenLog();
 
@@ -46,4 +56,5 @@ public static class CommandProtocol
     public const string MonitorModeOff = "modo monitor desligado";
     public const string MonitorNotFound = "monitor não encontrado";
+    public const string PhoneNotFound = "celular não encontrado";
     public const string Failed = "falha no TelaDois";
 
@@ -74,5 +85,9 @@ public static class CommandProtocol
                 "telaPreta" => Switch(request, target.SetDark, MonitorModeOff, target),
                 "monitores" => Reply(MonitorsJson(target.Monitors())),
-                "escolherMonitor" => Choose(request, target),
+                "escolherMonitor" => WithId(request, target.ChooseMonitor, MonitorNotFound, target),
+                "segundaTela" => request["ligado"] is JsonValue flag && flag.TryGetValue(out bool on)
+                    ? WithId(request, id => target.SetSecondScreen(id, on), PhoneNotFound, target)
+                    : InvalidReply,
+                "instalarApp" => WithId(request, target.InstallApp, PhoneNotFound, target),
                 "abrirRegistro" => Ok(target.OpenLog),
                 "sair" => new CommandReply(OkJson(), Quit: true),
@@ -96,5 +111,5 @@ public static class CommandProtocol
     }
 
-    private static CommandReply Choose(JsonObject request, ICommandTarget target)
+    private static CommandReply WithId(JsonObject request, Func<string, bool> apply, string refused, ICommandTarget target)
     {
         if (request["id"] is not JsonValue value || !value.TryGetValue(out string? id) || string.IsNullOrEmpty(id))
@@ -102,5 +117,5 @@ public static class CommandProtocol
             return InvalidReply;
         }
-        return Reply(target.ChooseMonitor(id) ? StateJson(target.State()) : Error(MonitorNotFound));
+        return Reply(apply(id) ? StateJson(target.State()) : Error(refused));
     }
 
@@ -125,6 +140,30 @@ public static class CommandProtocol
         ["telaPreta"] = state.Dark,
         ["monitorTransmitido"] = state.StreamedMonitor,
+        ["celulares"] = new JsonArray([.. state.Phones.Select(PhoneJson)]),
     }.ToJsonString();
 
+    private static JsonNode PhoneJson(PhoneInfo phone) => new JsonObject
+    {
+        ["id"] = phone.Id,
+        ["modelo"] = phone.Model,
+        ["segundaTela"] = phone.SecondScreen,
+        ["estado"] = PhoneStateName(phone.State),
+        ["mensagem"] = phone.Message,
+    };
+
+    private static string PhoneStateName(PhoneState state) => state switch
+    {
+        PhoneState.NoApp => "semApp",
+        PhoneState.OldApp => "appAntigo",
+        PhoneState.Installing => "instalando",
+        PhoneState.Off => "desligado",
+        PhoneState.Opening => "abrindo",
+        PhoneState.On => "ligado",
+        PhoneState.Closed => "fechado",
+        PhoneState.Unauthorized => "semAutorizacao",
+        PhoneState.NoDriver => "semDriver",
+        _ => "erro",
+    };
+
     private static string MonitorsJson(IReadOnlyList<MonitorChoice> monitors)
     {
diff --git a/windows/src/TelaDois.Tray/TelaDois.Tray.csproj b/windows/src/TelaDois.Tray/TelaDois.Tray.csproj
index 7e62594..21cd2f8 100644
--- a/windows/src/TelaDois.Tray/TelaDois.Tray.csproj
+++ b/windows/src/TelaDois.Tray/TelaDois.Tray.csproj
@@ -26,4 +26,6 @@
     <!-- Painel do Android: o app web vai junto, em web\ ao lado do TelaDois.exe. -->
     <Content Include="..\..\..\web\app\**\*" LinkBase="web" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
+    <!-- App do Android já assinado (tools/android/assinar.sh). Sem ele o TelaDois monta igual e avisa que o app não veio. -->
+    <Content Include="..\..\..\android\pronto\TelaDois.apk;..\..\..\android\pronto\versao.txt" LinkBase="android" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" Condition="Exists('..\..\..\android\pronto\TelaDois.apk')" />
   </ItemGroup>
 
diff --git a/windows/src/TelaDois.Tray/TrayContext.cs b/windows/src/TelaDois.Tray/TrayContext.cs
index 6b5053c..b35952a 100644
--- a/windows/src/TelaDois.Tray/TrayContext.cs
+++ b/windows/src/TelaDois.Tray/TrayContext.cs
@@ -35,4 +35,12 @@ internal sealed class TrayContext : ApplicationContext, ICommandTarget
     private readonly ToolStripMenuItem _androidItem;
     private readonly Task _android;
+    private readonly SecondScreenLease _lease = new();
+    private readonly VideoFeedFactory _video;
+
+    /// <summary>null até o adb ser encontrado.</summary>
+    private volatile AndroidScreens? _screens;
+
+    /// <summary>Completa quando o monitor que sobrou de antes já foi desativado: só então alguém pode ligar um novo.</summary>
+    private readonly Task _cleaned;
     private PanelServer? _panel;
     private WindowsMediaSource? _media;
@@ -56,4 +64,8 @@ internal sealed class TrayContext : ApplicationContext, ICommandTarget
         _androidItem = new ToolStripMenuItem("Android: iniciando") { Enabled = false };
         menu.Items.Add(_androidItem);
+        var phones = new ToolStripMenuItem("Segunda tela no Android");
+        phones.DropDownItems.Add("(carregando)");
+        phones.DropDownOpening += (_, _) => FillPhones(phones);
+        menu.Items.Add(phones);
         menu.Items.Add(new ToolStripSeparator());
         _monitorItem = new ToolStripMenuItem("Modo monitor (Win+Shift+])") { Enabled = false };
@@ -83,4 +95,5 @@ internal sealed class TrayContext : ApplicationContext, ICommandTarget
         _log.Write(ffmpegPath is null ? "FFmpeg: não encontrado" : $"FFmpeg: {ffmpegPath}");
         var video = new VideoFeedFactory(ffmpegPath, new SystemProcessRunner(), DisplayCatalog.Enumerate, () => _settings.Monitor, _log.Write, _virtualDisplay);
+        _video = video;
         video.FfmpegMissing += () =>
         {
@@ -116,5 +129,5 @@ internal sealed class TrayContext : ApplicationContext, ICommandTarget
             {
                 PostToUi(() => _icon.ShowBalloonTip(15000, "TelaDois",
-                    "Rode o instalador do TelaDois de novo, com \"Instalar o monitor virtual\" marcado, para o monitor do iPhone usar a resolução nova em 100%.", ToolTipIcon.Info));
+                    "Rode o instalador do TelaDois de novo, com \"Instalar o monitor virtual\" marcado, para o monitor extra usar a resolução nova em 100%.", ToolTipIcon.Info));
             }
         };
@@ -125,6 +138,6 @@ internal sealed class TrayContext : ApplicationContext, ICommandTarget
             {
                 PostToUi(() => _icon.ShowBalloonTip(15000, "TelaDois",
-                    $"O monitor do iPhone está em {percent}%. Para o programa do trabalho funcionar em todas as telas, deixe o monitor do iPhone em 100%: " +
-                    "Configurações → Tela → monitor do iPhone → Escala 100%", ToolTipIcon.Warning));
+                    $"O monitor extra está em {percent}%. Para o programa do trabalho funcionar em todas as telas, deixe o monitor extra em 100%: " +
+                    "Configurações → Tela → monitor extra → Escala 100%", ToolTipIcon.Warning));
             }
         };
@@ -149,11 +162,14 @@ internal sealed class TrayContext : ApplicationContext, ICommandTarget
         }
 
-        var service = new UsbTunnelService(new UsbmuxClient(UsbmuxClient.DefaultEndpoint), LinkSessionOptions.Default, _log.Write, video.OpenAsync, _monitor);
+        var service = new UsbTunnelService(new UsbmuxClient(UsbmuxClient.DefaultEndpoint), LinkSessionOptions.Default, _log.Write,
+            (hello, ct) => _lease.OpenAsync("iPhone", open => video.OpenAsync(hello, open),
+                other => _log.Write($"a segunda tela está em uso no {other}: o iPhone fica no relógio"), ct), _monitor);
         service.StatusChanged += status => PostToUi(() => Show(status));
         // O desligamento de abrir termina antes do túnel começar: senão ele desativaria o dispositivo no meio de uma
         // sessão (iPhone já plugado e monitor que sobrou ativo: o PowerOnAsync da sessão acharia o monitor e seguiria).
+        _cleaned = Task.Run(PowerOffOnOpenAsync);
         _running = Task.Run(async () =>
         {
-            await PowerOffOnOpenAsync();
+            await _cleaned;
             await service.RunAsync(_cts.Token);
         });
@@ -196,5 +212,12 @@ internal sealed class TrayContext : ApplicationContext, ICommandTarget
             var adb = AdbLocator.Find(_settings.AdbPath);
             _log.Write(adb is null ? "adb: não encontrado" : $"adb: {adb}");
-            var bridge = new AdbBridge(adb is null ? null : new SystemAdbRunner(adb), new AdbServerClient(AdbServerClient.DefaultEndpoint), PanelServer.DefaultPort, _log.Write);
+            var client = new AdbServerClient(AdbServerClient.DefaultEndpoint);
+            var bridge = new AdbBridge(adb is null ? null : new SystemAdbRunner(adb), client, PanelServer.DefaultPort, _log.Write);
+            var screens = adb is null ? null : CreateScreens(adb, client);
+            if (screens is not null)
+            {
+                bridge.DevicesChanged += screens.UpdateDevices;
+                _screens = screens;
+            }
             bridge.StatusChanged += status =>
             {
@@ -204,5 +227,5 @@ internal sealed class TrayContext : ApplicationContext, ICommandTarget
             _androidStatus = bridge.Status;
             PostToUi(() => _androidItem.Text = bridge.Status.Text);
-            await bridge.RunAsync(ct);
+            await Task.WhenAll(bridge.RunAsync(ct), RunScreensAsync(screens, ct));
         }
         catch (OperationCanceledException) when (ct.IsCancellationRequested)
@@ -217,4 +240,78 @@ internal sealed class TrayContext : ApplicationContext, ICommandTarget
     }
 
+    private AndroidScreens CreateScreens(string adb, AdbServerClient client)
+    {
+        // Instalar pode esperar a confirmação no celular: limite maior que o dos outros comandos.
+        var app = new PhoneApp(new SystemAdbRunner(adb, TimeSpan.FromMinutes(3)), client, Path.Combine(AppContext.BaseDirectory, "android"));
+        var session = new AndroidScreenSession(client, _lease, _video.OpenAsync, LinkSessionOptions.Default, _log.Write);
+        return new AndroidScreens(app, session.RunAsync, _settings.SecondScreenPhone, SavePhone, _log.Write);
+    }
+
+    private async Task RunScreensAsync(AndroidScreens? screens, CancellationToken ct)
+    {
+        if (screens is null)
+        {
+            return;
+        }
+        await _cleaned;
+        await screens.RunAsync(ct);
+    }
+
+    private void SavePhone(string? id)
+    {
+        _settings.SecondScreenPhone = id;
+        SaveSettings("a escolha do celular");
+    }
+
+    private void SaveSettings(string what)
+    {
+        try
+        {
+            _settings.Save();
+        }
+        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
+        {
+            _log.Write($"não deu para salvar {what}: {e.Message}");
+        }
+    }
+
+    /// <summary>Um item por celular no cabo: clicar liga, desliga ou instala o app.</summary>
+    private void FillPhones(ToolStripMenuItem menu)
+    {
+        menu.DropDownItems.Clear();
+        var screens = _screens;
+        foreach (var phone in screens?.Phones() ?? [])
+        {
+            var needsApp = phone.State is PhoneState.NoApp or PhoneState.OldApp;
+            var item = new ToolStripMenuItem($"{phone.Model}: {PhoneText(phone)}")
+            {
+                Checked = phone.SecondScreen && !needsApp,
+                Enabled = phone.State is not (PhoneState.Unauthorized or PhoneState.Installing),
+            };
+            item.Click += (_, _) => _ = needsApp
+                ? screens!.Install(phone.Id)
+                : screens!.Select(phone.Id, !phone.SecondScreen || phone.State == PhoneState.Closed);
+            menu.DropDownItems.Add(item);
+        }
+        if (menu.DropDownItems.Count == 0)
+        {
+            menu.DropDownItems.Add(new ToolStripMenuItem("nenhum celular no cabo") { Enabled = false });
+        }
+    }
+
+    private static string PhoneText(PhoneInfo phone) => phone.Message ?? phone.State switch
+    {
+        PhoneState.NoApp => "instalar o app",
+        PhoneState.OldApp => "atualizar o app",
+        PhoneState.Installing => "instalando (confirme no celular, se ele pedir)",
+        PhoneState.Off => "desligada",
+        PhoneState.Opening => "abrindo",
+        PhoneState.On => "ligada",
+        PhoneState.Closed => "app fechado no celular (clique para abrir)",
+        PhoneState.Unauthorized => "autorize a depuração USB no celular",
+        PhoneState.NoDriver => "falta o monitor virtual no PC",
+        _ => "erro",
+    };
+
     /// <summary>
     /// Leva <paramref name="action"/> para a thread da bandeja. Nunca lança: quem chama é o túnel (ou o
@@ -394,12 +491,5 @@ internal sealed class TrayContext : ApplicationContext, ICommandTarget
     {
         _settings.Monitor = output.DeviceName;
-        try
-        {
-            _settings.Save();
-        }
-        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
-        {
-            _log.Write($"não deu para salvar a escolha do monitor: {e.Message}");
-        }
+        SaveSettings("a escolha do monitor");
         _log.Write($"monitor transmitido: {output.DeviceName} (vale na próxima conexão)");
     }
@@ -442,5 +532,12 @@ internal sealed class TrayContext : ApplicationContext, ICommandTarget
         _monitor.WantsVideo,
         _monitor.WantsDark,
-        DisplayCatalog.Choose(StreamableMonitors(), _settings.Monitor)?.DeviceName));
+        DisplayCatalog.Choose(StreamableMonitors(), _settings.Monitor)?.DeviceName)
+    {
+        Phones = _screens?.Phones() ?? [],
+    });
+
+    bool ICommandTarget.SetSecondScreen(string id, bool on) => OnUi(() => _screens?.Select(id, on) ?? false);
+
+    bool ICommandTarget.InstallApp(string id) => OnUi(() => _screens?.Install(id) ?? false);
 
     bool ICommandTarget.SetMonitor(bool on) => OnUi(() =>
@@ -521,5 +618,6 @@ internal sealed class TrayContext : ApplicationContext, ICommandTarget
         try
         {
-            _android.Wait(TimeSpan.FromSeconds(2));
+            // Inclui a segunda tela no Android, que solta o monitor antes de terminar.
+            _android.Wait(ExitWait);
         }
         catch (AggregateException)
diff --git a/windows/src/TelaDois.Tray/TraySettings.cs b/windows/src/TelaDois.Tray/TraySettings.cs
index 743be87..e4a3793 100644
--- a/windows/src/TelaDois.Tray/TraySettings.cs
+++ b/windows/src/TelaDois.Tray/TraySettings.cs
@@ -11,4 +11,7 @@ internal sealed class TraySettings
     public string? AdbPath { get; set; }
 
+    /// <summary>Serial do Android escolhido como segunda tela; vazio = nenhum. Fica só neste PC.</summary>
+    public string? SecondScreenPhone { get; set; }
+
     private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TelaDois", "settings.json");
 
```

- [ ] **Step 4: Conferir a suíte inteira**

Run: `dotnet test windows/TelaDois.sln -c Release`
Expected: todos passam, sem avisos.

- [ ] **Step 5: Commit**

```bash
git add windows
git commit -m "feat(windows): segunda tela no Android pelos comandos e pela bandeja

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

### Task 6: App Android com vídeo e painel

**Interfaces:**
- Consumes: a abertura da tarefa 3 e o protocolo do iPhone.
- Produces: artefato `TelaDois-apk` com `TelaDois-sem-assinatura.apk`, `versao.txt` e `apksigner.jar`; versão 2 do app.

- [ ] **Step 1: Teste do protocolo e arquivos de apoio**

```bash
git rm -q android/src/app/teladois/ProbeServer.kt
mkdir -p android/res/mipmap-xxxhdpi android/res/xml android/test
cp web/app/icons/icon-192.png android/res/mipmap-xxxhdpi/icone.png
```

`android/versao.txt` (arquivo inteiro):

```text
2
```

`android/res/xml/rede.xml` (arquivo inteiro):

```xml
<?xml version="1.0" encoding="utf-8"?>
<!-- Sem criptografia só para o painel, que chega pelo cabo em localhost. -->
<network-security-config>
    <base-config cleartextTrafficPermitted="false" />
    <domain-config cleartextTrafficPermitted="true">
        <domain includeSubdomains="false">localhost</domain>
    </domain-config>
</network-security-config>
```

`android/test/LinkProtocolTest.kt` (arquivo inteiro):

```kotlin
package app.teladois

import java.io.ByteArrayInputStream
import java.io.DataInputStream
import java.io.IOException
import kotlin.system.exitProcess

private var failures = 0

private fun test(name: String, body: () -> Unit) {
    try {
        body()
        println("ok: $name")
    } catch (e: Throwable) {
        failures++
        println("FALHOU: $name: $e")
    }
}

private fun same(expected: Any?, actual: Any?) {
    if (expected != actual) throw AssertionError("esperava $expected, veio $actual")
}

private fun hex(bytes: ByteArray) = bytes.joinToString("") { "%02X".format(it) }

private fun bytes(hex: String) = ByteArray(hex.length / 2) { hex.substring(it * 2, it * 2 + 2).toInt(16).toByte() }

private fun input(hex: String) = DataInputStream(ByteArrayInputStream(bytes(hex)))

private fun fails(body: () -> Unit) {
    try {
        body()
    } catch (_: IOException) {
        return
    }
    throw AssertionError("deveria falhar")
}

/** Os bytes são os mesmos dos testes do PC (LinkProtocolTests.cs). */
fun main() {
    test("HELLO tem os bytes de referência") {
        same("010000000A0001000009FC0000049B", hex(Link.hello(2556, 1179)))
    }
    test("PONG devolve os dados do PING") {
        val ping = Link.read(input("05000000080000000000000007"))
        same(Link.PING, ping.type)
        same("06000000080000000000000007", hex(Link.encode(Link.PONG, ping.payload)))
    }
    test("BYE não tem dados") { same("0700000000", hex(Link.encode(Link.BYE))) }
    test("STATS tem 9 contadores") {
        same("0900000024" + (1..9).joinToString("") { "%08X".format(it) }, hex(Link.stats(IntArray(9) { it + 1 })))
    }
    test("CONFIG traz o tamanho") {
        same(Link.Config(1338, 618), Link.config(Link.read(input("020000000A0000053A0000026A003C"))))
    }
    test("CONFIG impossível é recusado") {
        same(null, Link.config(Link.read(input("020000000A000000000000026A003C"))))
        same(null, Link.config(Link.read(input("02000000020001"))))
    }
    test("VIDEO traz marca e tempo") {
        val video = Link.read(input("030000000D01000000000000410000000165"))
        same(true, Link.isKeyframe(video))
        same(0x4100L, Link.timestamp(video))
    }
    test("mensagens grudadas saem separadas") {
        val stream = input("07000000000500000008000000000000000A")
        same(Link.BYE, Link.read(stream).type)
        same(Link.PING, Link.read(stream).type)
    }
    test("mensagem cortada ou grande demais falha") {
        fails { Link.read(input("0500000008000000")) }
        fails { Link.read(input("03FFFFFFFF")) }
        fails { Link.read(input("0301000001")) }
    }
    test("código de abertura") {
        same("00FF10AB" + "00".repeat(12), hex(parseCode("00ff10AB" + "00".repeat(12))!!))
        same(null, parseCode(null))
        same(null, parseCode("00"))
        same(null, parseCode("zz".repeat(16)))
    }
    test("a imagem mantém a proporção") {
        same(Pair(2340, 1080), fit(2340, 1080, 1338, 618))
        same(Pair(1600, 719), fit(1600, 720, 1334, 600))
        same(Pair(1000, 500), fit(1000, 800, 200, 100))
    }
    if (failures > 0) exitProcess(1)
}
```

`android/montar.sh` (arquivo inteiro):

```bash
#!/usr/bin/env bash
# Testa e monta o APK sem assinatura. Precisa de ANDROID_HOME, kotlinc, zip e Java 17 ou mais novo (o GitHub Actions tem tudo).
# Saída em android/build/saida: TelaDois-sem-assinatura.apk, versao.txt e apksigner.jar (para assinar no PC do Pedro)
set -euo pipefail
cd "$(dirname "$0")"
FERRAMENTAS="$ANDROID_HOME/build-tools/36.0.0"
ANDROID_JAR="$ANDROID_HOME/platforms/android-36/android.jar"
VERSAO="$(tr -d '[:space:]' < versao.txt)"
rm -rf build && mkdir -p build/dex build/saida
kotlinc src/app/teladois/LinkProtocol.kt test/LinkProtocolTest.kt -jvm-target 11 -include-runtime -d build/testes.jar
java -cp build/testes.jar app.teladois.LinkProtocolTestKt
kotlinc src -cp "$ANDROID_JAR" -jvm-target 11 -include-runtime -d build/classes.jar
"$FERRAMENTAS/d8" --release --min-api 29 --lib "$ANDROID_JAR" --output build/dex build/classes.jar
"$FERRAMENTAS/aapt2" compile --dir res -o build/res.zip
"$FERRAMENTAS/aapt2" link -o build/base.apk --manifest AndroidManifest.xml -I "$ANDROID_JAR" build/res.zip \
  --min-sdk-version 29 --target-sdk-version 36 --version-code "$VERSAO" --version-name "0.$VERSAO.0"
(cd build/dex && zip -q ../base.apk ./*.dex)
"$FERRAMENTAS/zipalign" -f 4 build/base.apk build/saida/TelaDois-sem-assinatura.apk
cp "$FERRAMENTAS/lib/apksigner.jar" versao.txt build/saida/
"$FERRAMENTAS/aapt2" dump badging build/saida/TelaDois-sem-assinatura.apk | grep -E "^(package|minSdk|sdkVersion|targetSdk|launchable|uses-permission)"
```

`android/AndroidManifest.xml` (arquivo inteiro):

```xml
<?xml version="1.0" encoding="utf-8"?>
<manifest xmlns:android="http://schemas.android.com/apk/res/android" package="app.teladois">
    <uses-permission android:name="android.permission.INTERNET" />
    <application
        android:allowBackup="false"
        android:icon="@mipmap/icone"
        android:label="TelaDois"
        android:networkSecurityConfig="@xml/rede"
        android:theme="@android:style/Theme.DeviceDefault.NoActionBar.Fullscreen">
        <activity
            android:name=".MainActivity"
            android:exported="true"
            android:launchMode="singleTask"
            android:turnScreenOn="true"
            android:screenOrientation="sensorLandscape"
            android:configChanges="orientation|screenSize|smallestScreenSize|screenLayout|keyboardHidden|density|uiMode">
            <intent-filter>
                <action android:name="android.intent.action.MAIN" />
                <category android:name="android.intent.category.LAUNCHER" />
            </intent-filter>
        </activity>
    </application>
</manifest>
```

Alterações (aplicar com `git apply`):

```diff
diff --git a/.gitignore b/.gitignore
index ced595b..d404edb 100644
--- a/.gitignore
+++ b/.gitignore
@@ -63,2 +63,4 @@ Thumbs.db
 # App Android (android/montar.sh)
 /android/build/
+# App assinado, pronto para acompanhar o TelaDois (tools/android/assinar.sh)
+/android/pronto/
```

- [ ] **Step 2: Implementar o app**

`android/src/app/teladois/LinkProtocol.kt` (arquivo inteiro):

```kotlin
package app.teladois

import java.io.DataInputStream
import java.io.IOException
import java.nio.ByteBuffer

/** Mensagens entre o PC e o celular: [tipo: 1 byte][tamanho: 4 bytes][dados], sempre big-endian. Sem nada do Android. */
object Link {
    const val HELLO = 1
    const val CONFIG = 2
    const val VIDEO = 3
    const val PING = 5
    const val PONG = 6
    const val BYE = 7
    const val VIDEO_END = 8
    const val STATS = 9
    const val VERSION = 1
    const val VIDEO_HEADER = 9
    private const val MAX_PAYLOAD = 16 * 1024 * 1024

    class Frame(val type: Int, val payload: ByteArray)

    data class Config(val width: Int, val height: Int)

    fun encode(type: Int, payload: ByteArray = ByteArray(0)): ByteArray =
        ByteBuffer.allocate(5 + payload.size).put(type.toByte()).putInt(payload.size).put(payload).array()

    fun hello(width: Int, height: Int): ByteArray =
        encode(HELLO, ByteBuffer.allocate(10).putShort(VERSION.toShort()).putInt(width).putInt(height).array())

    /** Os 9 contadores do STATS, na ordem do protocolo. */
    fun stats(fields: IntArray): ByteArray {
        require(fields.size == 9)
        val payload = ByteBuffer.allocate(36)
        fields.forEach { payload.putInt(it) }
        return encode(STATS, payload.array())
    }

    /** A próxima mensagem inteira; lança [IOException] no fim da conexão ou num tamanho impossível. */
    fun read(input: DataInputStream): Frame {
        val type = input.readUnsignedByte()
        val size = input.readInt()
        if (size !in 0..MAX_PAYLOAD) throw IOException("tamanho inválido: $size")
        return Frame(type, ByteArray(size).also(input::readFully))
    }

    fun config(frame: Frame): Config? {
        if (frame.type != CONFIG || frame.payload.size != 10) return null
        val data = ByteBuffer.wrap(frame.payload)
        val config = Config(data.getInt(), data.getInt())
        return config.takeIf { it.width in 2..8192 && it.height in 2..8192 }
    }

    fun isKeyframe(video: Frame) = video.payload[0].toInt() and 1 != 0

    fun timestamp(video: Frame) = ByteBuffer.wrap(video.payload).getLong(1)
}

/** 32 dígitos hexadecimais viram 16 bytes; qualquer outra coisa vira null. */
fun parseCode(hex: String?): ByteArray? {
    if (hex == null || !Regex("[0-9a-fA-F]{32}").matches(hex)) return null
    return ByteArray(16) { hex.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
}

/** O maior tamanho com a proporção do vídeo que cabe na tela. */
fun fit(screenWidth: Int, screenHeight: Int, videoWidth: Int, videoHeight: Int): Pair<Int, Int> {
    val byWidth = screenWidth.toLong() * videoHeight / videoWidth
    return if (byWidth <= screenHeight) Pair(screenWidth, byWidth.toInt())
    else Pair((screenHeight.toLong() * videoWidth / videoHeight).toInt(), screenHeight)
}
```

`android/src/app/teladois/ScreenDecoder.kt` (arquivo inteiro):

```kotlin
package app.teladois

import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.os.Build
import android.view.Surface
import java.io.IOException
import java.util.concurrent.ConcurrentHashMap
import kotlin.concurrent.thread

/**
 * H.264 direto para a tela. Toda imagem é decodificada, porque a seguinte depende dela; se mais de uma ficar pronta ao
 * mesmo tempo, só a mais nova aparece.
 */
class ScreenDecoder(surface: Surface, width: Int, height: Int) {
    private val codec = MediaCodec.createDecoderByType(MIME)
    private val receivedAt = ConcurrentHashMap<Long, Long>()
    private val counters = Any()
    private var received = 0
    private var shown = 0
    private var dropped = 0
    private var bytes = 0
    private var delaySum = 0L
    private var delayMax = 0L
    @Volatile private var running = true
    private val output: Thread

    init {
        try {
            val format = MediaFormat.createVideoFormat(MIME, width, height)
            format.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, MAX_IMAGE)
            format.setInteger(MediaFormat.KEY_PRIORITY, 0)
            if (Build.VERSION.SDK_INT >= 30 &&
                codec.codecInfo.getCapabilitiesForType(MIME).isFeatureSupported(MediaCodecInfo.CodecCapabilities.FEATURE_LowLatency)
            ) {
                format.setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
            }
            codec.configure(format, surface, null, 0)
            codec.start()
        } catch (e: RuntimeException) {
            codec.release()
            throw e
        }
        output = thread(name = "teladois-imagem") { showLoop() }
    }

    fun feed(video: Link.Frame) {
        val size = video.payload.size - Link.VIDEO_HEADER
        val time = Link.timestamp(video)
        val index = codec.dequeueInputBuffer(INPUT_WAIT_US)
        if (index < 0) throw IOException("o decodificador parou")
        val buffer = codec.getInputBuffer(index) ?: throw IOException("sem espaço para a imagem")
        if (size > buffer.capacity()) throw IOException("imagem grande demais")
        buffer.clear()
        buffer.put(video.payload, Link.VIDEO_HEADER, size)
        receivedAt[time] = System.nanoTime()
        synchronized(counters) {
            received++
            bytes += size
        }
        codec.queueInputBuffer(index, 0, size, time, if (Link.isKeyframe(video)) MediaCodec.BUFFER_FLAG_KEY_FRAME else 0)
    }

    /** Os contadores do STATS desde a última chamada. O tempo vai da chegada até a entrega para a tela. */
    fun takeStats(): IntArray = synchronized(counters) {
        val average = if (shown == 0) 0 else (delaySum / shown).toInt()
        val fields = intArrayOf(received, shown, dropped, bytes, 0, 0, average, delayMax.toInt(), 0)
        received = 0
        shown = 0
        dropped = 0
        bytes = 0
        delaySum = 0
        delayMax = 0
        fields
    }

    fun close() {
        running = false
        output.join(1000)
        try {
            codec.stop()
        } catch (_: IllegalStateException) {
            // Já tinha parado (a tela sumiu primeiro).
        }
        codec.release()
    }

    private fun showLoop() {
        val info = MediaCodec.BufferInfo()
        try {
            while (running) {
                var index = codec.dequeueOutputBuffer(info, OUTPUT_WAIT_US)
                if (index < 0) continue
                var time = info.presentationTimeUs
                while (true) {
                    val newer = codec.dequeueOutputBuffer(info, 0)
                    if (newer < 0) break
                    codec.releaseOutputBuffer(index, false)
                    receivedAt.remove(time)
                    synchronized(counters) { dropped++ }
                    index = newer
                    time = info.presentationTimeUs
                }
                codec.releaseOutputBuffer(index, true)
                val delay = receivedAt.remove(time)?.let { (System.nanoTime() - it) / 1000 } ?: 0
                synchronized(counters) {
                    shown++
                    delaySum += delay
                    delayMax = maxOf(delayMax, delay)
                }
            }
        } catch (_: IllegalStateException) {
            // A tela sumiu ou o decodificador falhou: a próxima imagem recebida encerra a conexão.
        }
    }

    private companion object {
        const val MIME = MediaFormat.MIMETYPE_VIDEO_AVC
        const val MAX_IMAGE = 2 * 1024 * 1024
        const val INPUT_WAIT_US = 1_000_000L
        const val OUTPUT_WAIT_US = 10_000L
    }
}
```

`android/src/app/teladois/PcLink.kt` (arquivo inteiro):

```kotlin
package app.teladois

import android.net.LocalServerSocket
import android.net.LocalSocket
import android.util.Log
import android.view.Surface
import java.io.DataInputStream
import java.io.IOException
import java.io.OutputStream
import kotlin.concurrent.thread

/** O que a conexão usa da tela. Chamado na thread da conexão. */
interface PcScreen {
    /** Em primeiro plano e com o celular desbloqueado. */
    val visible: Boolean

    /** Tamanho da tela deitada, em pixels. */
    val size: Pair<Int, Int>

    /** Prepara a tela para o vídeo; null se ela não ficou pronta. */
    fun showVideo(width: Int, height: Int): Surface?

    fun showPanel()
}

/**
 * Escuta o PC em localabstract:teladois enquanto o processo viver, uma conexão por vez. Só atende o serviço do adb e só
 * depois de um código entregue pelo PC na abertura do app; cada código vale para uma conexão.
 */
object PcLink {
    private const val ADB_UID = 2000
    private const val UNLOCK_WAIT_MS = 25_000L
    private const val SILENCE_MS = 5_000
    private const val STATS_MS = 1_000L

    @Volatile private var screen: PcScreen? = null
    private var code: ByteArray? = null
    private var current: LocalSocket? = null
    private var live = false
    private var started = false

    fun attach(target: PcScreen) {
        screen = target
    }

    fun detach(target: PcScreen) {
        if (screen === target) screen = null
    }

    /** Um código novo encerra a conexão anterior. */
    @Synchronized
    fun open(newCode: ByteArray) {
        code = newCode
        current?.let(::closeQuietly)
    }

    @Synchronized
    fun start() {
        if (started) return
        started = true
        thread(name = "teladois-pc", isDaemon = true) {
            try {
                val server = LocalServerSocket("teladois")
                while (true) {
                    val socket = server.accept()
                    try {
                        serve(socket)
                    } catch (e: Exception) {
                        // Conexão perdida ou decodificador com falha: a próxima abertura recomeça.
                        Log.w("TelaDois", "conexão encerrada: ${e.message}")
                    } finally {
                        release(socket)
                    }
                }
            } catch (e: IOException) {
                Log.e("TelaDois", "não deu para escutar o PC", e)
                synchronized(this) { started = false }
            }
        }
    }

    /** O app saiu da tela: avisa o PC e encerra. Antes do HELLO não faz nada, porque o celular pode estar só bloqueado. */
    fun leave() {
        val socket = synchronized(this) { current?.takeIf { live } } ?: return
        thread(name = "teladois-saida") {
            try {
                send(socket.outputStream, Link.encode(Link.BYE))
            } catch (_: IOException) {
                // O PC já tinha saído.
            }
            closeQuietly(socket)
        }
    }

    private fun serve(socket: LocalSocket) {
        if (socket.peerCredentials.uid != ADB_UID) return
        val opening = synchronized(this) {
            val taken = code ?: return
            code = null
            current = socket
            taken
        }
        val output = socket.outputStream
        output.write(opening)
        val target = waitVisible() ?: return
        output.write(1)
        val (width, height) = target.size
        socket.soTimeout = SILENCE_MS
        send(output, Link.hello(width, height))
        synchronized(this) { live = true }
        receive(DataInputStream(socket.inputStream), output, target)
    }

    private fun receive(input: DataInputStream, output: OutputStream, target: PcScreen) {
        var decoder: ScreenDecoder? = null
        var lastStats = System.currentTimeMillis()
        try {
            while (true) {
                val frame = Link.read(input)
                when (frame.type) {
                    Link.CONFIG -> {
                        val config = Link.config(frame) ?: throw IOException("formato de vídeo inválido")
                        decoder?.close()
                        decoder = null
                        val surface = target.showVideo(config.width, config.height) ?: throw IOException("a tela não ficou pronta")
                        decoder = ScreenDecoder(surface, config.width, config.height)
                    }
                    Link.VIDEO -> if (frame.payload.size > Link.VIDEO_HEADER) decoder?.feed(frame)
                    Link.VIDEO_END -> {
                        decoder?.close()
                        decoder = null
                        target.showPanel()
                    }
                    Link.PING -> send(output, Link.encode(Link.PONG, frame.payload))
                    Link.BYE -> return
                }
                val now = System.currentTimeMillis()
                if (now - lastStats >= STATS_MS) {
                    lastStats = now
                    decoder?.let { send(output, Link.stats(it.takeStats())) }
                }
            }
        } finally {
            decoder?.close()
            target.showPanel()
        }
    }

    /** Null se o prazo acabou ou se veio um código novo. */
    private fun waitVisible(): PcScreen? {
        val deadline = System.currentTimeMillis() + UNLOCK_WAIT_MS
        while (System.currentTimeMillis() < deadline) {
            if (synchronized(this) { code != null }) return null
            screen?.takeIf { it.visible }?.let { return it }
            Thread.sleep(100)
        }
        return null
    }

    private fun send(output: OutputStream, bytes: ByteArray) = synchronized(output) { output.write(bytes) }

    private fun release(socket: LocalSocket) {
        synchronized(this) {
            if (current === socket) {
                current = null
                live = false
            }
        }
        closeQuietly(socket)
    }

    /** O shutdown acorda a leitura da outra thread; só o close não acorda. */
    private fun closeQuietly(socket: LocalSocket) {
        try {
            socket.shutdownInput()
            socket.shutdownOutput()
        } catch (_: IOException) {
            // Já estava fechado.
        }
        try {
            socket.close()
        } catch (_: IOException) {
            // Idem.
        }
    }
}
```

`android/src/app/teladois/MainActivity.kt` (arquivo inteiro):

```kotlin
package app.teladois

import android.annotation.SuppressLint
import android.app.Activity
import android.app.KeyguardManager
import android.content.Intent
import android.graphics.Color
import android.graphics.Point
import android.os.Build
import android.os.Bundle
import android.view.Gravity
import android.view.Surface
import android.view.SurfaceHolder
import android.view.SurfaceView
import android.view.View
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.WindowManager
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.FrameLayout

/** Painel (relógio, clima, música) e, quando o PC liga, a segunda tela por cima dele. */
class MainActivity : Activity(), PcScreen {
    private lateinit var root: FrameLayout
    private lateinit var video: SurfaceView
    private lateinit var panel: WebView
    private var videoSize: Pair<Int, Int>? = null
    @Volatile private var surface: Surface? = null
    @Volatile private var resumed = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        window.attributes = window.attributes.apply {
            layoutInDisplayCutoutMode = if (Build.VERSION.SDK_INT >= 30) WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS
            else WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
        }
        root = FrameLayout(this).apply { setBackgroundColor(Color.BLACK) }
        video = SurfaceView(this)
        video.holder.addCallback(object : SurfaceHolder.Callback {
            override fun surfaceCreated(holder: SurfaceHolder) {
                surface = holder.surface
            }

            override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) = Unit

            override fun surfaceDestroyed(holder: SurfaceHolder) {
                surface = null
            }
        })
        panel = createPanel()
        root.addView(video, FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT, Gravity.CENTER))
        root.addView(panel)
        root.addOnLayoutChangeListener { _, left, top, right, bottom, oldLeft, oldTop, oldRight, oldBottom ->
            if (right - left != oldRight - oldLeft || bottom - top != oldBottom - oldTop) root.post(::placeVideo)
        }
        setContentView(root)
        PcLink.attach(this)
        PcLink.start()
        // Uma recriação da tela traz de volta o intent antigo, com um código já usado.
        if (savedInstanceState == null) use(intent)
        panel.loadUrl(PANEL)
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        use(intent)
    }

    override fun onResume() {
        super.onResume()
        resumed = true
        hideBars()
    }

    override fun onPause() {
        resumed = false
        super.onPause()
    }

    override fun onStop() {
        PcLink.leave()
        super.onStop()
    }

    override fun onDestroy() {
        PcLink.detach(this)
        panel.destroy()
        super.onDestroy()
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) hideBars()
    }

    private fun use(intent: Intent) {
        parseCode(intent.getStringExtra("codigo"))?.let(PcLink::open)
    }

    override val visible: Boolean
        get() = resumed && !getSystemService(KeyguardManager::class.java).isKeyguardLocked

    override val size: Pair<Int, Int>
        get() {
            val (a, b) = if (Build.VERSION.SDK_INT >= 30) {
                val bounds = windowManager.maximumWindowMetrics.bounds
                Pair(bounds.width(), bounds.height())
            } else {
                val point = Point()
                @Suppress("DEPRECATION")
                windowManager.defaultDisplay.getRealSize(point)
                Pair(point.x, point.y)
            }
            return Pair(maxOf(a, b), minOf(a, b))
        }

    override fun showVideo(width: Int, height: Int): Surface? {
        runOnUiThread {
            videoSize = Pair(width, height)
            placeVideo()
            panel.visibility = View.GONE
            panel.onPause()
        }
        val deadline = System.currentTimeMillis() + SURFACE_WAIT_MS
        while (surface == null && System.currentTimeMillis() < deadline) Thread.sleep(20)
        return surface
    }

    override fun showPanel() = runOnUiThread {
        if (videoSize == null) return@runOnUiThread
        videoSize = null
        panel.onResume()
        panel.visibility = View.VISIBLE
    }

    private fun placeVideo() {
        val (width, height) = videoSize ?: return
        if (root.width == 0 || root.height == 0) return
        val (w, h) = fit(root.width, root.height, width, height)
        video.layoutParams = FrameLayout.LayoutParams(w, h, Gravity.CENTER)
    }

    private fun hideBars() {
        if (Build.VERSION.SDK_INT >= 30) {
            window.insetsController?.let {
                it.systemBarsBehavior = WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
                it.hide(WindowInsets.Type.systemBars())
            }
        } else {
            @Suppress("DEPRECATION")
            window.decorView.systemUiVisibility = View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY or View.SYSTEM_UI_FLAG_FULLSCREEN or
                View.SYSTEM_UI_FLAG_HIDE_NAVIGATION or View.SYSTEM_UI_FLAG_LAYOUT_STABLE or
                View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN or View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION
        }
    }

    @SuppressLint("SetJavaScriptEnabled")
    private fun createPanel() = WebView(this).apply {
        setBackgroundColor(Color.BLACK)
        settings.javaScriptEnabled = true
        settings.domStorageEnabled = true
        settings.allowFileAccess = false
        settings.allowContentAccess = false
        webViewClient = object : WebViewClient() {
            // Só o painel do PC abre aqui dentro.
            override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest) =
                request.url.host != "localhost" || request.url.port != 7101

            override fun onReceivedError(view: WebView, request: WebResourceRequest, error: WebResourceError) {
                if (!request.isForMainFrame) return
                view.loadDataWithBaseURL(null, WAITING, "text/html", "utf-8", null)
                view.postDelayed({ if (!isDestroyed) view.loadUrl(PANEL) }, PANEL_RETRY_MS)
            }
        }
    }

    private companion object {
        const val PANEL = "http://localhost:7101/"
        const val SURFACE_WAIT_MS = 3_000L
        const val PANEL_RETRY_MS = 5_000L
        const val WAITING = "<body style='background:#000;color:#bbb;font:24px sans-serif;display:flex;height:95vh;" +
            "align-items:center;justify-content:center;text-align:center'>Conecte o cabo e abra a Central do Celular no PC</body>"
    }
}
```

- [ ] **Step 3: Commit e envio**

```bash
git add .gitignore android
git commit -m "feat(android): app com segunda tela e painel

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

- [ ] **Step 4: Conferir no GitHub Actions**

Run: `gh run list --branch etapa-7b-android-tela --workflow android-build --limit 1` e, no fim, `gh run view <id> --log | grep -E "ok:|FALHOU|error:|package:|uses-permission"`
Expected: 11 linhas `ok:`, nenhuma `FALHOU`, `versionCode='2'` e só a permissão `INTERNET`. Se o Kotlin não compilar, corrigir e enviar de novo antes de seguir.

### Task 7: Instalar, testar com o Pedro e medir

**Files:**
- Create: `docs/medicoes/2026-12-21-segunda-tela-android.md` (data do dia da medição)
- Modify: `CLAUDE.md` (estrutura, comandos e estado da etapa)

- [ ] **Step 1: Pedir a autorização do Pedro**

Uma mensagem só, com: fechar a Central e o TelaDois; baixar o artefato `TelaDois-apk` do próprio repositório (dizer o tamanho); instalar o app nos dois celulares; rodar o instalador do driver como administrador, que ele aceita na tela. Esperar o sim.

- [ ] **Step 2: Assinar o app e guardar ao lado do TelaDois**

```bash
rm -rf builds/android/ci && gh run download <id> -n TelaDois-apk -D builds/android/ci
bash tools/android/assinar.sh builds/android/ci/TelaDois-sem-assinatura.apk builds/android/ci/apksigner.jar android/pronto/TelaDois.apk
cp builds/android/ci/versao.txt android/pronto/versao.txt
```

Expected: `ok: android/pronto/TelaDois.apk`. A chave já existe em `~/.teladois-android`; nunca mostrar o conteúdo.

- [ ] **Step 3: Voltar o driver para 1 monitor (o Pedro aceita o administrador)**

```powershell
$r = 'D:\Projetos\TelaDois'
$p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$r\tools\vdd\instalar-vdd.ps1`" -DriverZip `"$r\installer\cache\VirtualDisplayDriver-x86.Driver.Only.zip`" -LogPath `"$r\builds\vdd-instalacao.log`""
$p.ExitCode
```

Expected: 0 (3010 = pede reinício: avisar o Pedro).

- [ ] **Step 4: Publicar**

Run: `dotnet publish windows/src/TelaDois.Tray/TelaDois.Tray.csproj -c Release -o "$LOCALAPPDATA/Programs/TelaDois"` e `ls "$LOCALAPPDATA/Programs/TelaDois/android"`
Expected: `TelaDois.apk` e `versao.txt`. O Pedro abre o `TelaDois.exe` direto dessa pasta, para ter o ícone na bandeja.

- [ ] **Step 5: Teste com o Pedro**

Pelo menu "Segunda tela no Android". Anotar o resultado de cada item:

1. Os dois celulares aparecem com "atualizar o app"; clicar atualiza.
2. Ligar o A54: a tela acende, o app abre e o monitor aparece no Windows. Arrastar uma janela.
3. Ligar o A12: o A54 volta ao painel e o monitor passa para o A12. Voltar para o A54.
4. Soltar o cabo do celular ligado: o monitor some. Recolocar: volta sozinho.
5. Fechar o app no celular: o monitor some e o menu diz "app fechado no celular". Clicar abre de novo.
6. Ligar com o celular bloqueado: o menu pede para desbloquear; desbloquear liga.
7. Webcam pela Central no outro celular enquanto a segunda tela está ligada.
8. Sair do TelaDois: nenhum monitor virtual sobra nas Configurações do Windows.

Conferir o registro: `grep -cE "<serial de cada celular>" "$LOCALAPPDATA/TelaDois/tela-dois.log"` deve dar 0 nas linhas novas, exceto nas do iPhone, que já eram assim.

- [ ] **Step 6: Medir a fluidez, um celular de cada vez**

Com a segunda tela ligada e o monitor em 100%, achar a posição dele e tocar um vídeo de teste em tela cheia por 5 minutos em cada celular (`-t 60` para a primeira olhada). Conferir que a janela cobriu o celular inteiro; se não, ajustar `-left` e `-top`:

```bash
L="$LOCALAPPDATA/TelaDois/tela-dois.log"
M=$(grep -oE 'monitor virtual \\\\\.\\DISPLAY[0-9]+ na DXGI' "$L" | tail -1 | grep -oE 'DISPLAY[0-9]+')
read X Y W H < <(M=$M powershell -NoProfile -Command 'Add-Type -Namespace W -Name U -MemberDefinition "[System.Runtime.InteropServices.DllImport(`"user32.dll`")] public static extern bool SetProcessDPIAware();"; [void][W.U]::SetProcessDPIAware(); Add-Type -A System.Windows.Forms; [Windows.Forms.Screen]::AllScreens | ? DeviceName -like "*$env:M" | % { "{0} {1} {2} {3}" -f $_.Bounds.X, $_.Bounds.Y, $_.Bounds.Width, $_.Bounds.Height }' | tr -d '\r')
N=$(wc -l < "$L")
timeout -k 2 300 ffplay -hide_banner -loglevel error -nostats -noborder -left $X -top $Y -f lavfi -i "testsrc2=size=${W}x${H}:rate=60"
tail -n +$((N+1)) "$L" | grep "na tela" | sed -E 's/.*enviadas ([0-9]+).*na tela ([0-9]+).*receber→decodificar méd ([0-9]+) \/ máx ([0-9]+).*/\1 \2 \3 \4/' | sort -n -k2 |
  awk '{n++; e+=$1; t+=$2; d+=$3; v[n]=$2; if($4>m) m=$4} END {printf "segundos %d; enviadas %.1f/s; na tela %.1f/s; pior 5%% %d/s; no celular média %.0f ms, máximo %d ms\n", n, e/n, t/n, v[int(n*0.05)+1], d/n, m}'
```

Expected: média "na tela" de pelo menos 55 por segundo em cada celular, no tamanho inicial (1338×618 e 1334×600). Se não passar, usar `superpowers:systematic-debugging` antes de mudar qualquer número: comparar "enviadas" (PC) com "na tela" (celular) diz de que lado está a perda.

- [ ] **Step 7: Medir o atraso com foto**

O Pedro fotografa o PC e o celular juntos, 5 fotos por celular, com um cronômetro que aparece nos dois monitores ao mesmo tempo (janela atravessando a divisa entre o monitor principal e o virtual):

```bash
timeout -k 2 120 ffplay -hide_banner -loglevel error -nostats -noborder -left $((X-500)) -top $Y -f lavfi -i "color=black:size=1000x300:rate=60,drawtext=fontfile='C\:/Windows/Fonts/consola.ttf':fontcolor=white:fontsize=60:x=30:y=100:text='%{pts\:hms}',drawtext=fontfile='C\:/Windows/Fonts/consola.ttf':fontcolor=white:fontsize=60:x=530:y=100:text='%{pts\:hms}'"
```

O comando supõe o monitor virtual à direita do principal; se não estiver, ajustar `-left`. Metas: até 80 ms no A54 e até 120 ms no A12. Registrar o resultado mesmo que a meta não seja atingida.

- [ ] **Step 8: Decidir o tamanho com o Pedro**

Perguntar se o texto está confortável em cada celular. Se ele quiser outro tamanho dos que já estão no driver, mudar só o divisor em `VirtualMonitorSize.ForAndroid` e o teste dele, e repetir o Step 6 nesse tamanho. Um tamanho abaixo de 55 por segundo não é oferecido.

- [ ] **Step 9: Registrar e enviar**

Relatório em `docs/medicoes/` com a tabela dos 8 itens, fluidez, atraso e tamanho escolhido, só com modelos de celular. Atualizar o `CLAUDE.md`: arquivos novos, `segundaTela` e `instalarApp` nos comandos, como assinar e publicar o app, estado da Etapa 7b.

```bash
git add docs CLAUDE.md windows
git commit -m "docs: medições da segunda tela no Android e guia do projeto

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

### Task 8: Revisão final

- [ ] **Step 1: Suíte e CI**

Run: `dotnet test windows/TelaDois.sln -c Release` e `gh run list --branch etapa-7b-android-tela --limit 5`
Expected: tudo verde, incluindo `windows-test`, `windows-installer` e `android-build`.

- [ ] **Step 2: Revisão única pelo `revisor-final`**

Pedido: repositório `D:\Projetos\TelaDois`, `BASE` = commit anterior à tarefa 1, este plano, foco em disputa pelo monitor virtual, vazamento da tela para outro app, serial ou código no registro e travas entre threads. Limites aceitos: um celular por vez; a temperatura não aparece no painel dentro do app; o instalador montado no GitHub Actions sai sem o app, porque a chave de assinatura só existe neste PC.

- [ ] **Step 3: Triagem**

Conferir cada achado no código. Confirmado vira correção com teste; falso é descartado com o motivo em uma linha; o que contradiz o plano vai para o Pedro. Rodar a suíte, fazer o commit e enviar. Atualizar a nota `Projetos/` do cofre com a data.

- [ ] **Step 4: Seguir para o plano 7b-3**

Só depois do "deu certo" do Pedro na tarefa 7.
