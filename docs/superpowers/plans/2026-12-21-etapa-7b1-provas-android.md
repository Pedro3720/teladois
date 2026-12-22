# Etapa 7b, parte 1: provas da segunda tela nos Androids. Plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Modo misto: execução no próprio chat, sem subagentes, com testes e commit por tarefa.

**Goal:** Responder com medições as três perguntas da seção 6 do desenho antes de construir a segunda tela: a placa aguenta dois monitores com dois vídeos, os monitores sem celular ficam fora do desktop e um app próprio troca bytes com o PC pelo cabo nos dois celulares.

**Architecture:** O driver passa a ter 3 monitores. Uma classe nova do Core (`DriverMonitors`) controla cada um pelo nome, e a bancada existente ganha dois modos: `--segurar` (mantém monitores ligados enquanto outras bancadas medem) e `--cabo` (abre o app no celular e mede o canal `localabstract`). Um APK mínimo em Kotlin é montado no GitHub Actions e assinado neste PC.

**Tech Stack:** C# / .NET 10, xUnit, FFmpeg (`h264_amf`), Virtual Display Driver 25.7.23, Kotlin sem bibliotecas externas, aapt2 / d8 / apksigner, adb.

**Desenho:** `docs/superpowers/specs/2026-12-21-etapa-7b-android-segunda-tela-design.md`

## Ajustes feitos durante a execução

- `amf-d3d11` falha nesta placa; entrou o perfil `amf-vpp`, e as variantes `amf` e `amf30` viraram `amf-vpp` e `amf-vpp30`.
- Com duas bancadas ao mesmo tempo o relógio delas se atrapalha; a prova passou a contar imagens novas com o `ddagrab`.
- A prova 1 não passou com os dois em movimento. O Pedro escolheu um celular por vez: o `count` do driver voltou para 1, e o modo `--segurar` só abre mais de um monitor em um driver configurado para isso.

## Divisão da etapa em planos

| Plano | Conteúdo | Quando é escrito |
| --- | --- | --- |
| 7b-1 (este) | Provas: seções 3.2, 3.3 e 6 do desenho | Agora |
| 7b-2 | App com vídeo, monitores por celular, conexão, instalação e comandos no TelaDois | Depois das medições, que definem quadros por segundo e tamanhos |
| 7b-3 | Linhas por celular no cartão da Central | Depois do 7b-2 |

## Global Constraints

- Branch `etapa-7b-android-tela`. Commit e push ao fim de cada tarefa, com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Avisos são erros no C#. Nomes de teste, textos e commits em português; código em inglês. Sem travessões em textos novos.
- O repositório é público: nenhum serial, caminho pessoal, chave ou senha em arquivos, registros ou relatórios versionados.
- O TelaDois nunca muda um monitor que não seja do driver (`Virtual Display Driver`).
- `minSdk 29`, `targetSdk 36`, socket `localabstract:teladois`, código de abertura de 16 bytes.
- Critério da prova 1: pelo menos **55 quadros por segundo** em cada monitor e atraso **p95 de até 60 ms**, com os dois juntos por 5 minutos.
- Pedro aceita os pedidos de administrador e as confirmações nos celulares. Nunca clicar por ele.
- Durante as medições, a Central e o TelaDois ficam fechados: eles usam o mesmo driver.

## Arquivos

| Arquivo | Papel |
| --- | --- |
| `tools/vdd/vdd_settings.xml` | 3 monitores e os tamanhos dos Androids |
| `windows/src/TelaDois.Core/Display/DriverMonitors.cs` | Listar, ligar e desligar cada monitor do driver |
| `windows/src/TelaDois.Core/Android/AdbServerClient.cs` | Abrir um serviço do celular pelo servidor do adb |
| `windows/tools/TelaDois.LatencyBench/HoldMonitors.cs` | Modo `--segurar` |
| `windows/tools/TelaDois.LatencyBench/CableProbe.cs` | Modo `--cabo` |
| `windows/tools/TelaDois.LatencyBench/BenchVariants.cs` | Variantes da placa AMD |
| `android/` | App mínimo e `montar.sh` |
| `tools/android/assinar.sh` | Chave local e assinatura do APK |
| `.github/workflows/android-build.yml` | Monta o APK sem assinatura |
| `docs/medicoes/2026-12-21-provas-android.md` | Resultados e decisão |

---

### Task 1: Driver com 3 monitores e os tamanhos dos Androids

**Files:**
- Modify: `tools/vdd/vdd_settings.xml`
- Modify: `.github/workflows/windows-test.yml`
- Modify: `windows/tests/TelaDois.Core.Tests/Android/AdbBridgeTests.cs`, `windows/tests/TelaDois.Core.Tests/Android/AdbServerClientTests.cs`, `docs/superpowers/plans/2026-12-20-etapa-7a-android-painel.md`
- Test: `windows/tests/TelaDois.Core.Tests/Display/VddSettingsTests.cs`

**Interfaces:**
- Produces: driver com `count` 3 e os modos 1338x618, 1560x720, 1872x864, 2340x1080, 1334x600 e 1600x720 a 60 Hz.

- [ ] **Step 1: Escrever o teste que falha**

```csharp
using System.Xml.Linq;

namespace TelaDois.Core.Tests.Display;

/// <summary>O vdd_settings.xml que o instalador grava: quantos monitores e quais tamanhos o driver oferece.</summary>
public class VddSettingsTests
{
    private static XElement Settings()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "tools", "vdd", "vdd_settings.xml");
            if (File.Exists(file))
            {
                return XDocument.Load(file).Root!;
            }
        }
        throw new FileNotFoundException("tools/vdd/vdd_settings.xml não achado a partir da pasta dos testes");
    }

    [Fact]
    public void Tem_um_monitor_para_cada_android_e_um_para_o_iphone() =>
        Assert.Equal("3", Settings().Element("monitors")!.Element("count")!.Value);

    [Theory]
    [InlineData(1338, 618)]
    [InlineData(1560, 720)]
    [InlineData(1872, 864)]
    [InlineData(2340, 1080)]
    [InlineData(1334, 600)]
    [InlineData(1600, 720)]
    [InlineData(1460, 674)]
    public void Oferece_o_tamanho_a_60_hz_uma_vez(int width, int height) =>
        Assert.Single(Settings().Element("resolutions")!.Elements("resolution"), r =>
            r.Element("width")!.Value == $"{width}" &&
            r.Element("height")!.Value == $"{height}" &&
            r.Element("refresh_rate")!.Value == "60");
}
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter VddSettingsTests`
Expected: "Com falha!", com 7 falhas (o `count` e os 6 tamanhos novos). O 1460x674 passa.

- [ ] **Step 3: Mudar o `vdd_settings.xml`**

Trocar o segundo comentário do arquivo e o `count`:

```xml
<!-- 3 monitores: dois Androids e uma reserva para o iPhone. O TelaDois só os põe e tira do desktop. -->
```

```xml
        <count>3</count>
```

E acrescentar antes de `</resolutions>`:

```xml
        <!-- Etapa 7b: Androids deitados. Galaxy A54 (2340x1080) e Galaxy A12 (1600x720), do menor para o maior. -->
        <resolution>
            <width>1338</width>
            <height>618</height>
            <refresh_rate>60</refresh_rate>
        </resolution>
        <resolution>
            <width>1560</width>
            <height>720</height>
            <refresh_rate>60</refresh_rate>
        </resolution>
        <resolution>
            <width>1872</width>
            <height>864</height>
            <refresh_rate>60</refresh_rate>
        </resolution>
        <resolution>
            <width>2340</width>
            <height>1080</height>
            <refresh_rate>60</refresh_rate>
        </resolution>
        <resolution>
            <width>1334</width>
            <height>600</height>
            <refresh_rate>60</refresh_rate>
        </resolution>
        <resolution>
            <width>1600</width>
            <height>720</height>
            <refresh_rate>60</refresh_rate>
        </resolution>
```

- [ ] **Step 4: Rodar a CI também quando o arquivo do driver mudar**

Em `.github/workflows/windows-test.yml`, dentro de `paths`:

```yaml
      - "windows/**"
      - "tools/vdd/**"
      - ".github/workflows/windows-test.yml"
```

- [ ] **Step 5: Tirar o serial de um celular real dos arquivos públicos**

Os testes e o plano da 7a usam um serial verdadeiro. Trocar pelo fictício `SERIAL0A54` nos três arquivos, lendo o serial do próprio teste para não o escrever aqui:

```bash
cd /d/Projetos/TelaDois
S=$(grep -oE 'A54 = "[A-Z0-9]+' windows/tests/TelaDois.Core.Tests/Android/AdbBridgeTests.cs | cut -d'"' -f2)
git grep -lF "$S" | while read -r f; do sed -i "s/$S/SERIAL0A54/g" "$f"; done
git grep -cF "$S" || echo "nenhum serial real"
```

Expected: `nenhum serial real`. O histórico do git continua com o serial; reescrevê-lo é decisão do Pedro.

- [ ] **Step 6: Rodar a suíte inteira**

Run: `dotnet test windows/TelaDois.sln -c Release`
Expected: "Aprovado!" nos dois projetos, 0 falhas.

- [ ] **Step 7: Commit**

```bash
git add tools/vdd/vdd_settings.xml .github/workflows/windows-test.yml windows/tests docs/superpowers/plans/2026-12-20-etapa-7a-android-painel.md
git commit -m "feat(vdd): 3 monitores virtuais e tamanhos dos Androids

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

---

### Task 2: Controlar cada monitor do driver pelo nome

**Files:**
- Create: `windows/src/TelaDois.Core/Display/DriverMonitors.cs`
- Modify: `windows/src/TelaDois.Core/Display/VirtualDisplay.cs` (`IsVirtual` de `private` para `internal`)
- Test: `windows/tests/TelaDois.Core.Tests/Display/DriverMonitorsTests.cs`

**Interfaces:**
- Consumes: `IDisplayApi`, `DisplayDeviceInfo`, `DisplayModeInfo`, `DisplayChangeException`, `VirtualDisplay.AdapterName`.
- Produces: `DriverMonitors(IDisplayApi api)` com `IReadOnlyList<DisplayDeviceInfo> List()`, `DisplayModeInfo Attach(string deviceName, int width, int height)` e `IReadOnlyList<string> DetachExcept(IReadOnlyCollection<string> inUse)`.

- [ ] **Step 1: Escrever os testes que falham**

```csharp
using TelaDois.Core.Display;
using TelaDois.Core.Tests.Fakes;

namespace TelaDois.Core.Tests.Display;

public class DriverMonitorsTests
{
    private const string Physical = @"\\.\DISPLAY1";
    private const string First = @"\\.\DISPLAY5";
    private const string Second = @"\\.\DISPLAY6";
    private const string Third = @"\\.\DISPLAY7";

    private static FakeDisplayApi Windows(bool attached = false)
    {
        var api = new FakeDisplayApi();
        api.DeviceList.Add(new(Physical, "AMD Radeon(TM) Graphics", true, true));
        api.ModeList[Physical] = [new(1600, 900, 60)];
        api.BoundsList[Physical] = new(0, 0, 1600, 900);
        foreach (var name in new[] { First, Second, Third })
        {
            api.DeviceList.Add(new(name, VirtualDisplay.AdapterName, attached, false));
            api.ModeList[name] = [new(1338, 618, 30), new(1338, 618, 60), new(1334, 600, 60)];
        }
        return api;
    }

    [Fact]
    public void Lista_so_os_monitores_do_driver() =>
        Assert.Equal([First, Second, Third], new DriverMonitors(Windows()).List().Select(d => d.DeviceName));

    [Fact]
    public void Saida_sem_nenhum_modo_nao_e_um_monitor()
    {
        var api = Windows();
        api.ModeList.Remove(Third);

        Assert.Equal([First, Second], new DriverMonitors(api).List().Select(d => d.DeviceName));
    }

    [Fact]
    public void Liga_cada_um_a_direita_do_anterior()
    {
        var api = Windows();
        var monitors = new DriverMonitors(api);

        Assert.Equal(new DisplayModeInfo(1338, 618, 60), monitors.Attach(First, 1338, 618));
        api.BoundsList[First] = new(1600, 0, 1338, 618);
        monitors.Attach(Second, 1334, 600);

        Assert.Equal([(First, 1600, 0, 1338, 618, 60), (Second, 2938, 0, 1334, 600, 60)], api.Applied);
    }

    [Fact]
    public void Recusa_tamanho_que_o_driver_nao_tem()
    {
        var api = Windows();

        Assert.Throws<InvalidOperationException>(() => new DriverMonitors(api).Attach(First, 1000, 500));
        Assert.Empty(api.Applied);
    }

    [Theory]
    [InlineData(Physical)]
    [InlineData(@"\\.\DISPLAY99")]
    public void Nunca_liga_um_monitor_que_nao_e_do_driver(string name)
    {
        var api = Windows();

        Assert.Throws<InvalidOperationException>(() => new DriverMonitors(api).Attach(name, 1600, 900));
        Assert.Empty(api.Applied);
    }

    [Fact]
    public void Tira_do_desktop_os_que_ninguem_usa_e_deixa_o_fisico()
    {
        var api = Windows(attached: true);

        Assert.Equal([Second, Third], new DriverMonitors(api).DetachExcept([First]));
        Assert.Equal([(Second, 0, 0, 0, 0, 0), (Third, 0, 0, 0, 0, 0)], api.Applied);
        Assert.True(api.Devices().Single(d => d.DeviceName == Physical).AttachedToDesktop);
    }

    [Fact]
    public void Nao_mexe_em_quem_ja_esta_fora()
    {
        var api = Windows();

        Assert.Empty(new DriverMonitors(api).DetachExcept([]));
        Assert.Empty(api.Applied);
    }

    [Fact]
    public void Recusa_do_windows_vira_excecao()
    {
        var api = Windows();
        api.Result = -1;

        Assert.Throws<DisplayChangeException>(() => new DriverMonitors(api).Attach(First, 1338, 618));
    }
}
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter DriverMonitorsTests`
Expected: erro de compilação, `DriverMonitors` não existe.

- [ ] **Step 3: Implementar**

Em `VirtualDisplay.cs`, trocar `private static bool IsVirtual(` por `internal static bool IsVirtual(`.

`DriverMonitors.cs`:

```csharp
namespace TelaDois.Core.Display;

/// <summary>
/// Os vários monitores do Virtual Display Driver, cada um pelo nome (Etapa 7b: um por celular). Só mexe em monitores do
/// driver: qualquer outro nome é recusado antes de chegar ao Windows. Ativar o dispositivo continua no
/// <see cref="VirtualDisplay"/>, que vale para todos ao mesmo tempo.
/// </summary>
public sealed class DriverMonitors(IDisplayApi api)
{
    /// <summary>Os monitores do driver, ligados ou não. Uma saída sem nenhum modo não tem monitor e fica de fora.</summary>
    public IReadOnlyList<DisplayDeviceInfo> List() =>
        [.. api.Devices().Where(d => VirtualDisplay.IsVirtual(d) && api.Modes(d.DeviceName).Count > 0)];

    /// <summary>Põe o monitor no desktop, no tamanho exato, à direita do que estiver mais à direita.</summary>
    /// <exception cref="InvalidOperationException">Não é um monitor do driver ou não tem esse tamanho.</exception>
    /// <exception cref="DisplayChangeException">O Windows recusou a mudança.</exception>
    public DisplayModeInfo Attach(string deviceName, int width, int height)
    {
        var device = List().FirstOrDefault(d => SameName(d.DeviceName, deviceName))
            ?? throw new InvalidOperationException($"{deviceName} não é um monitor do Virtual Display Driver");
        var modes = api.Modes(device.DeviceName).Where(m => m.Width == width && m.Height == height).ToList();
        if (modes.Count == 0)
        {
            throw new InvalidOperationException($"o monitor virtual não tem {width}×{height}");
        }
        var mode = modes.MinBy(m => Math.Abs(m.Frequency - VirtualDisplay.Fps));
        var others = api.Devices()
            .Where(d => d.AttachedToDesktop && !SameName(d.DeviceName, device.DeviceName))
            .Select(d => api.Bounds(d.DeviceName))
            .OfType<DisplayBounds>()
            .ToList();
        var (x, y) = (0, 0);
        if (others.Count > 0)
        {
            var rightmost = others.MaxBy(b => b.X + b.Width);
            (x, y) = (rightmost.X + rightmost.Width, rightmost.Y);
        }
        Check(api.Apply(device.DeviceName, x, y, mode.Width, mode.Height, mode.Frequency), "ligar");
        return mode;
    }

    /// <summary>Tira do desktop os monitores do driver que não estão em <paramref name="inUse"/>. Devolve quais saíram.</summary>
    /// <exception cref="DisplayChangeException">O Windows recusou a mudança.</exception>
    public IReadOnlyList<string> DetachExcept(IReadOnlyCollection<string> inUse)
    {
        var detached = new List<string>();
        foreach (var device in List().Where(d => d.AttachedToDesktop && !inUse.Any(name => SameName(name, d.DeviceName))))
        {
            Check(api.Apply(device.DeviceName, 0, 0, 0, 0, 0), "desligar");
            detached.Add(device.DeviceName);
        }
        return detached;
    }

    private static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static void Check(int code, string action)
    {
        if (code != 0)
        {
            throw new DisplayChangeException(code, action);
        }
    }
}
```

- [ ] **Step 4: Rodar e ver passar**

Run: `dotnet test windows/TelaDois.sln -c Release`
Expected: "Aprovado!" nos dois projetos.

- [ ] **Step 5: Commit**

```bash
git add windows
git commit -m "feat(windows): controle de cada monitor virtual pelo nome

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

---

### Task 3: Bancada segura vários monitores e mede a placa AMD

**Files:**
- Create: `windows/tools/TelaDois.LatencyBench/HoldMonitors.cs`
- Modify: `windows/tools/TelaDois.LatencyBench/Program.cs` (início do `Main`)
- Modify: `windows/tools/TelaDois.LatencyBench/BenchVariants.cs` (fim de `All`)
- Test: `windows/tests/TelaDois.LatencyBench.Tests/HoldMonitorsTests.cs`, `windows/tests/TelaDois.LatencyBench.Tests/BenchVariantsTests.cs`

**Interfaces:**
- Consumes: `DriverMonitors` (Task 2), `VirtualDisplay`, `DisplayCatalog.Enumerate()`.
- Produces: comando `--segurar LxA[,LxA...] [--seconds n]`; `HoldMonitors.Parse(IReadOnlyList<string>) -> HoldOptions(IReadOnlyList<(int Width, int Height)> Sizes, TimeSpan Duration)`; variantes `amf`, `amf-download`, `amf30`.

- [ ] **Step 1: Escrever os testes que falham**

`HoldMonitorsTests.cs`:

```csharp
using TelaDois.LatencyBench;

namespace TelaDois.LatencyBench.Tests;

public class HoldMonitorsTests
{
    [Fact]
    public void Le_os_tamanhos_e_a_duracao()
    {
        var options = HoldMonitors.Parse(["1338x618,1334x600", "--seconds", "400"]);

        Assert.Equal([(1338, 618), (1334, 600)], options.Sizes);
        Assert.Equal(TimeSpan.FromSeconds(400), options.Duration);
    }

    [Fact]
    public void Sem_duracao_segura_por_dez_minutos() =>
        Assert.Equal(TimeSpan.FromMinutes(10), HoldMonitors.Parse(["1338x618"]).Duration);

    [Theory]
    [InlineData("")]
    [InlineData("1338")]
    [InlineData("0x618")]
    [InlineData("1x1,2x2,3x3,4x4")]
    [InlineData("1338x618 --seconds")]
    [InlineData("1338x618 --seconds 0")]
    [InlineData("1338x618 --outra 5")]
    public void Recusa_pedido_invalido(string line) =>
        Assert.Throws<ArgumentException>(() => HoldMonitors.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
}
```

Em `BenchVariantsTests.NamesAreUniqueAndInTheAgreedOrder`, a última linha da lista passa a ser:

```csharp
            "passthrough", "vfr", "nobuffer", "graph", "grab120",
            "amf", "amf-download", "amf30",
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `dotnet test windows/tests/TelaDois.LatencyBench.Tests -c Release`
Expected: erro de compilação, `HoldMonitors` não existe.

- [ ] **Step 3: Implementar**

No fim de `BenchVariants.All`, depois de `grab120`:

```csharp

        // Etapa 7b: placa AMD (os perfis que o app escolhe nela). amf30 é a primeira saída se dois monitores não couberem.
        new("amf", "amf-d3d11", EncodeSettings.Default),
        new("amf-download", "amf-download", EncodeSettings.Default),
        new("amf30", "amf-d3d11", EncodeSettings.Default, Fps: 30),
```

`HoldMonitors.cs`:

```csharp
using System.Diagnostics;
using System.Globalization;
using TelaDois.Core.Display;
using TelaDois.Core.Video;

namespace TelaDois.LatencyBench;

public sealed record HoldOptions(IReadOnlyList<(int Width, int Height)> Sizes, TimeSpan Duration);

/// <summary>
/// <c>--segurar</c>: liga vários monitores virtuais e os mantém enquanto outras bancadas medem cada um com
/// <c>--monitor</c>. Também responde se o Windows liga sozinho os que ninguém pediu. No fim, tira todos do desktop e
/// desativa o dispositivo.
/// </summary>
internal static class HoldMonitors
{
    public const string Usage = "uso: TelaDois.LatencyBench --segurar LxA[,LxA[,LxA]] [--seconds n (padrão: 600)]";

    private const int DriverCount = 3;
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(10);

    public static HoldOptions Parse(IReadOnlyList<string> args)
    {
        if (args.Count is not (1 or 3))
        {
            throw new ArgumentException("--segurar espera os tamanhos e, se quiser, --seconds n");
        }
        var sizes = args[0].Split(',').Select(Size).ToList();
        if (sizes.Count > DriverCount)
        {
            throw new ArgumentException($"o driver tem {DriverCount} monitores");
        }
        var seconds = 600;
        if (args.Count == 3 && (args[1] != "--seconds"
            || !int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out seconds) || seconds is < 1 or > 3600))
        {
            throw new ArgumentException("--seconds espera um número inteiro de 1 a 3600");
        }
        return new HoldOptions(sizes, TimeSpan.FromSeconds(seconds));
    }

    private static (int Width, int Height) Size(string value)
    {
        var parts = value.Split('x');
        return parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var width) && width is >= 2 and <= 8192
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var height) && height is >= 2 and <= 8192
            ? (width, height)
            : throw new ArgumentException($"tamanho inválido \"{value}\" (exemplo: 1338x618)");
    }

    public static async Task<int> RunAsync(HoldOptions options, CancellationToken ct)
    {
        static void Log(string line) => Console.WriteLine(line);
        var api = Win32DisplayApi.ForVirtualMonitor();
        var monitors = new DriverMonitors(api);
        var power = new VirtualDisplay(api, new DriverPipe(), new ScheduledTaskSwitch(new SystemProcessRunner(), Log), Log);
        if (monitors.List().Any(d => d.AttachedToDesktop))
        {
            Console.Error.WriteLine("já existe um monitor virtual ligado: feche a Central e o TelaDois antes de medir");
            return 1;
        }
        try
        {
            if (!await power.PowerOnAsync(ct))
            {
                Console.Error.WriteLine(@"o monitor virtual não ativou (instale com tools\vdd\instalar-vdd.ps1)");
                return 1;
            }
            // Os monitores aparecem um a um: espera todos, ou o prazo, para ver quais o Windows liga sozinho.
            var watch = Stopwatch.StartNew();
            while (monitors.List().Count < DriverCount && watch.Elapsed < Settle)
            {
                await Task.Delay(100, ct);
            }
            await Task.Delay(1000, ct);
            var found = monitors.List();
            Log($"monitores do driver: {found.Count} em {watch.ElapsedMilliseconds} ms");
            Log($"ligados sozinhos pelo Windows: {found.Count(d => d.AttachedToDesktop)}");
            if (found.Count < options.Sizes.Count)
            {
                Console.Error.WriteLine($"o driver mostrou só {found.Count} monitor(es)");
                return 1;
            }
            Log($"tirados do desktop: {monitors.DetachExcept([]).Count}");

            var inUse = new List<string>();
            foreach (var ((width, height), device) in options.Sizes.Zip(found))
            {
                var mode = monitors.Attach(device.DeviceName, width, height);
                inUse.Add(device.DeviceName);
                Log($"LIGADO {device.DeviceName} {mode.Width}x{mode.Height}@{mode.Frequency}");
            }
            await Task.Delay(2000, ct);
            foreach (var output in DisplayCatalog.Enumerate())
            {
                Log($"DXGI saída {output.OutputIndex}: {output.DeviceName} {output.Width}x{output.Height}");
            }

            var held = Stopwatch.StartNew();
            var returned = 0;
            var lost = false;
            while (held.Elapsed < options.Duration)
            {
                await Task.Delay(1000, ct);
                returned += monitors.DetachExcept(inUse).Count;
                var attached = monitors.List().Count(d => d.AttachedToDesktop);
                if (attached < inUse.Count && !lost)
                {
                    lost = true;
                    Log($"AVISO: só {attached} de {inUse.Count} monitores continuam ligados ({held.Elapsed.TotalSeconds:0} s)");
                }
            }
            Log($"fim: ociosos que voltaram ao desktop: {returned}; algum caiu: {(lost ? "sim" : "não")}");
            return lost ? 1 : 0;
        }
        finally
        {
            try
            {
                monitors.DetachExcept([]);
            }
            catch (Exception e)
            {
                Log($"não deu para tirar do desktop: {e.Message}");
            }
            await power.PowerOffAsync(CancellationToken.None);
            Log($"sobraram ligados: {monitors.List().Count(d => d.AttachedToDesktop)}");
        }
    }
}
```

A classe é `internal`, e o projeto de testes precisa enxergá-la. No `.csproj` da bancada, junto do outro `ItemGroup`:

```xml
  <ItemGroup>
    <InternalsVisibleTo Include="TelaDois.LatencyBench.Tests" />
  </ItemGroup>
```

Em `Program.Main`, logo depois de `Application.SetHighDpiMode(...)`:

```csharp
        if (args is ["--segurar", ..])
        {
            return await RunModeAsync(ct => HoldMonitors.RunAsync(HoldMonitors.Parse(args[1..]), ct), HoldMonitors.Usage);
        }
```

E, na mesma classe, depois do `Main`:

```csharp
    /// <summary>Os modos que não são medição: Ctrl+C e fechar o console cancelam, e a limpeza do modo roda antes de sair.</summary>
    private static async Task<int> RunModeAsync(Func<CancellationToken, Task<int>> mode, string usage)
    {
        using var cts = new CancellationTokenSource();
        using var cleanedUp = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };
        using var hangup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, context =>
        {
            context.Cancel = true;
            cts.Cancel();
            cleanedUp.Wait(TimeSpan.FromSeconds(4));
        });
        try
        {
            return await mode(cts.Token);
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine(e.Message);
            Console.Error.WriteLine(usage);
            return 2;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("interrompido");
            return 130;
        }
        finally
        {
            cleanedUp.Set();
        }
    }
```

- [ ] **Step 4: Rodar e ver passar**

Run: `dotnet test windows/TelaDois.sln -c Release`
Expected: "Aprovado!" nos dois projetos.

- [ ] **Step 5: Commit**

```bash
git add windows
git commit -m "feat(bancada): segurar vários monitores virtuais e variantes da placa AMD

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

---

### Task 4: Provas 1 e 2 no PC (driver, dois monitores, dois vídeos)

**Files:**
- Create: `docs/medicoes/2026-12-21-provas-android.md`

**Interfaces:**
- Consumes: `--segurar`, variantes `amf*` (Task 3), `vdd_settings.xml` (Task 1).
- Produces: a decisão de quadros por segundo e tamanhos para o plano 7b-2.

- [ ] **Step 1: Preparar com o Pedro**

Pedir para fechar a Central pelo ícone (o TelaDois sai junto) e avisar que o Windows vai mostrar um pedido de administrador e, talvez, a confiança na "SignPath Foundation". Conferir:

```powershell
Get-Process CentralCelular, TelaDois -ErrorAction SilentlyContinue
```

Expected: nenhuma linha.

- [ ] **Step 2: Conferir o pacote do driver que já está no PC**

```bash
cd /d/Projetos/TelaDois && sha256sum installer/cache/VirtualDisplayDriver-x86.Driver.Only.zip
```

Expected: `e24210692b442b39af763536330ce78b423f19342b7a7792c26de3944e418b3a`. Nada é baixado.

- [ ] **Step 3: Instalar o driver (Pedro aceita o pedido de administrador)**

```powershell
$r = 'D:\Projetos\TelaDois'
$p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$r\tools\vdd\instalar-vdd.ps1`" -DriverZip `"$r\installer\cache\VirtualDisplayDriver-x86.Driver.Only.zip`" -LogPath `"$r\builds\vdd-instalacao.log`""
$p.ExitCode
```

Expected: `0`. Com `3010`, pedir ao Pedro para reiniciar o Windows antes de seguir. Com `1`, ler `builds\vdd-instalacao.log` e parar.

- [ ] **Step 4: Referência com um monitor só**

```bash
cd /d/Projetos/TelaDois && dotnet build windows/TelaDois.sln -c Release
B=windows/tools/TelaDois.LatencyBench/bin/Release/net10.0-windows/TelaDois.LatencyBench.exe
$B --monitor-size 1338x618 --variants amf,amf-download --scenarios rolagem,video --seconds 60 --out builds/bancada/um
```

Expected: relatório com `amf` e `amf-download`. Usar nas próximas medições a variante de menor p95 que chegue a 55 quadros por segundo. Se `amf` falhar e `amf-download` passar, seguir com `amf-download`.

- [ ] **Step 5: Dois monitores e dois vídeos por 5 minutos**

Em segundo plano, segurar os monitores e esperar as duas linhas `LIGADO`:

```bash
$B --segurar 1338x618,1334x600 --seconds 420 > builds/bancada/segurar.txt 2>&1
```

Com os dois nomes lidos de `segurar.txt` em `M1` e `M2`, medir os dois ao mesmo tempo:

```bash
M1=$(grep LIGADO builds/bancada/segurar.txt | sed -n 1p | cut -d' ' -f2)
M2=$(grep LIGADO builds/bancada/segurar.txt | sed -n 2p | cut -d' ' -f2)
$B --monitor "$M1" --variants amf --scenarios video --seconds 300 --out builds/bancada/dois-a > builds/bancada/dois-a.txt 2>&1 &
$B --monitor "$M2" --variants amf --scenarios video --seconds 300 --out builds/bancada/dois-b > builds/bancada/dois-b.txt 2>&1 &
wait; grep -h "mediana" builds/bancada/dois-a.txt builds/bancada/dois-b.txt; tail -3 builds/bancada/segurar.txt
```

Expected: cada um com pelo menos 55 imagens/s e p95 de até 60 ms; `algum caiu: não`; `sobraram ligados: 0`.

- [ ] **Step 6: Se não passar, testar as saídas na ordem do desenho**

Repetir o Step 5 parando na primeira que passar (com `amf30`, o mínimo aceito é 28 imagens/s):

1. `amf` no primeiro e `amf30` no segundo.
2. `amf30` nos dois.
3. Nenhuma passou: parar e levar os números ao Pedro antes de qualquer outra tarefa.

- [ ] **Step 7: Folga para tamanhos maiores**

Com a combinação aprovada, repetir por 60 s com `--segurar 1560x720,1600x720` e com `--segurar 2340x1080,1600x720`. Só informativo: diz quais tamanhos podem ser oferecidos ao Pedro no teste.

- [ ] **Step 8: Conferir a limpeza**

```powershell
Get-PnpDevice -Class Display | Select-Object Status, Problem, FriendlyName
```

Expected: a placa `OK` e o `Virtual Display Driver` com `CM_PROB_DISABLED`. O monitor do Pedro segue em 1600x900.

- [ ] **Step 9: Registrar e commitar**

Criar `docs/medicoes/2026-12-21-provas-android.md` com os números lidos nos passos 4, 5, 6 e 7, nestas seções: "Ambiente" (placa, versão do driver, FFmpeg), "Prova 1: dois monitores e dois vídeos" (tabela com monitor, tamanho, variante, imagens/s, mediana, p95 e duração), "Prova 2: monitores sem celular" (quantos o Windows ligou sozinho, quantos voltaram durante a medição, quantos sobraram no fim) e "Decisão" (variante, quadros por segundo e tamanhos permitidos).

```bash
git add docs/medicoes/2026-12-21-provas-android.md
git commit -m "docs: provas de dois monitores virtuais na placa AMD

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

---

### Task 5: Abrir um serviço do celular pelo servidor do adb

**Files:**
- Modify: `windows/src/TelaDois.Core/Android/AdbServerClient.cs`
- Test: `windows/tests/TelaDois.Core.Tests/Android/AdbServiceTests.cs`

**Interfaces:**
- Produces: `Task<NetworkStream> AdbServerClient.OpenServiceAsync(string serial, string service, CancellationToken ct)`. Lança `IOException` se o adb recusar, sem o serial na mensagem.

- [ ] **Step 1: Escrever os testes que falham**

```csharp
using System.Net;
using System.Net.Sockets;
using System.Text;
using TelaDois.Core.Android;

namespace TelaDois.Core.Tests.Android;

public class AdbServiceTests
{
    /// <summary>Atende uma conexão: lê cada pedido, manda a resposta combinada e devolve os pedidos.</summary>
    private static async Task<List<string>> ServeAsync(TcpListener listener, params string[] replies)
    {
        using var client = await listener.AcceptTcpClientAsync();
        var stream = client.GetStream();
        var requests = new List<string>();
        foreach (var reply in replies)
        {
            var header = new byte[4];
            await stream.ReadExactlyAsync(header);
            var body = new byte[Convert.ToInt32(Encoding.ASCII.GetString(header), 16)];
            await stream.ReadExactlyAsync(body);
            requests.Add(Encoding.ASCII.GetString(body));
            await stream.WriteAsync(Encoding.ASCII.GetBytes(reply));
        }
        return requests;
    }

    private static (TcpListener Listener, AdbServerClient Client) Start()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return (listener, new AdbServerClient((IPEndPoint)listener.LocalEndpoint));
    }

    [Fact]
    public async Task Escolhe_o_celular_e_depois_abre_o_servico()
    {
        var (listener, client) = Start();
        using (listener)
        {
            var serving = ServeAsync(listener, "OKAY", "OKAYoi");
            await using var stream = await client.OpenServiceAsync("SERIAL0A54", "localabstract:teladois", CancellationToken.None);
            var bytes = new byte[2];
            await stream.ReadExactlyAsync(bytes);

            Assert.Equal("oi"u8.ToArray(), bytes);
            Assert.Equal(["host:transport:SERIAL0A54", "localabstract:teladois"], await serving);
        }
    }

    [Theory]
    [InlineData("FAIL001Bdevice 'SERIAL0A54' missing", null)]
    [InlineData("OKAY", "FAIL0006closed")]
    public async Task Recusa_vira_erro_sem_o_serial(string first, string? second)
    {
        var (listener, client) = Start();
        using (listener)
        {
            var serving = ServeAsync(listener, second is null ? [first] : [first, second]);
            var error = await Assert.ThrowsAsync<IOException>(() =>
                client.OpenServiceAsync("SERIAL0A54", "localabstract:teladois", CancellationToken.None));

            Assert.StartsWith("o adb recusou", error.Message);
            Assert.DoesNotContain("SERIAL0A54", error.Message);
            await serving;
        }
    }
}
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `dotnet test windows/tests/TelaDois.Core.Tests -c Release --filter AdbServiceTests`
Expected: erro de compilação, `OpenServiceAsync` não existe.

- [ ] **Step 3: Implementar, em `AdbServerClient`, depois de `TrackDevicesAsync`**

```csharp
    /// <summary>
    /// Abre um serviço do celular (ex.: <c>localabstract:teladois</c>) sem criar porta no PC. Descartar o fluxo fecha o
    /// canal. Lança <see cref="IOException"/> se o adb recusar; o serial nunca vai na mensagem, que pode ir ao registro.
    /// </summary>
    public async Task<NetworkStream> OpenServiceAsync(string serial, string service, CancellationToken ct)
    {
        var socket = new Socket(endpoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        var stream = default(NetworkStream);
        try
        {
            await socket.ConnectAsync(endpoint, ct);
            stream = new NetworkStream(socket, ownsSocket: true);
            foreach (var request in new[] { $"host:transport:{serial}", service })
            {
                await stream.WriteAsync(Request(request), ct);
                var status = await ReadAsync(stream, 4, ct);
                if (status == "OKAY")
                {
                    continue;
                }
                var length = status == "FAIL"
                    ? int.Parse(await ReadAsync(stream, 4, ct), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                    : 0;
                var reason = length == 0 ? status : await ReadAsync(stream, length, ct);
                throw new IOException($"o adb recusou: {reason.Replace(serial, "celular", StringComparison.Ordinal)}");
            }
            return stream;
        }
        catch
        {
            if (stream is not null)
            {
                await stream.DisposeAsync();
            }
            socket.Dispose();
            throw;
        }
    }
```

- [ ] **Step 4: Rodar e ver passar**

Run: `dotnet test windows/TelaDois.sln -c Release`
Expected: "Aprovado!" nos dois projetos.

- [ ] **Step 5: Commit**

```bash
git add windows
git commit -m "feat(windows): canal direto com um app do celular pelo adb

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

---

### Task 6: App mínimo, montado no GitHub e assinado aqui

**Files:**
- Create: `android/AndroidManifest.xml`, `android/src/app/teladois/MainActivity.kt`, `android/src/app/teladois/ProbeServer.kt`, `android/montar.sh`
- Create: `.github/workflows/android-build.yml`, `tools/android/assinar.sh`

**Interfaces:**
- Produces: pacote `app.teladois`, tela `app.teladois/.MainActivity`, extra de texto `codigo` (32 dígitos hexadecimais) e socket abstrato `teladois`.
- Protocolo da prova: ao conectar, o app manda os 16 bytes do código. Depois recebe pedidos `tipo (1 byte) + tamanho (4 bytes, big-endian) + dados`: `E` devolve os dados; `S` descarta e responde 1 byte.

- [ ] **Step 1: Manifesto**

```xml
<?xml version="1.0" encoding="utf-8"?>
<manifest xmlns:android="http://schemas.android.com/apk/res/android" package="app.teladois">
    <application
        android:allowBackup="false"
        android:label="TelaDois"
        android:theme="@android:style/Theme.DeviceDefault.NoActionBar.Fullscreen">
        <activity
            android:name=".MainActivity"
            android:exported="true"
            android:launchMode="singleTask"
            android:screenOrientation="sensorLandscape"
            android:configChanges="orientation|screenSize|smallestScreenSize|screenLayout|keyboardHidden">
            <intent-filter>
                <action android:name="android.intent.action.MAIN" />
                <category android:name="android.intent.category.LAUNCHER" />
            </intent-filter>
        </activity>
    </application>
</manifest>
```

- [ ] **Step 2: Tela e servidor da prova**

`MainActivity.kt`:

```kotlin
package app.teladois

import android.app.Activity
import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import android.view.Gravity
import android.view.WindowManager
import android.widget.TextView

/** Tela da prova: guarda o código recebido do PC e mostra o que o servidor conta. */
class MainActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        val text = TextView(this).apply {
            gravity = Gravity.CENTER
            textSize = 24f
            setTextColor(Color.WHITE)
            setBackgroundColor(Color.BLACK)
        }
        setContentView(text)
        ProbeServer.onStatus = { message -> runOnUiThread { text.text = message } }
        use(intent)
        ProbeServer.start()
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        use(intent)
    }

    private fun use(intent: Intent) {
        ProbeServer.code = parseCode(intent.getStringExtra("codigo"))
        ProbeServer.onStatus("TelaDois\nEsperando o PC pelo cabo")
    }
}

/** 32 dígitos hexadecimais viram 16 bytes; qualquer outra coisa vira null. */
fun parseCode(hex: String?): ByteArray? {
    if (hex == null || !Regex("[0-9a-fA-F]{32}").matches(hex)) return null
    return ByteArray(16) { hex.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
}
```

`ProbeServer.kt`:

```kotlin
package app.teladois

import android.net.LocalServerSocket
import android.net.LocalSocket
import java.io.DataInputStream
import java.io.IOException
import kotlin.concurrent.thread

/** Escuta em localabstract:teladois enquanto o processo viver e atende uma conexão por vez. */
object ProbeServer {
    private const val MAX_SIZE = 1 shl 20

    @Volatile var code: ByteArray? = null
    @Volatile var onStatus: (String) -> Unit = {}
    private var started = false

    @Synchronized
    fun start() {
        if (started) return
        started = true
        thread(name = "teladois-servidor", isDaemon = true) {
            try {
                val server = LocalServerSocket("teladois")
                while (true) {
                    server.accept().use(::serve)
                }
            } catch (e: IOException) {
                onStatus("Não deu para escutar o PC: ${e.message}")
            }
        }
    }

    private fun serve(socket: LocalSocket) {
        val opening = code
        code = null // vale para uma conexão só
        if (opening == null) return
        try {
            // Quem conecta pelo cabo é o serviço do adb (uid 2000, "shell").
            onStatus("PC conectado\nuid ${socket.peerCredentials.uid}")
            val output = socket.outputStream
            val input = DataInputStream(socket.inputStream)
            output.write(opening)
            while (true) {
                val kind = input.read()
                if (kind < 0) break
                val size = input.readInt()
                if (size !in 0..MAX_SIZE) break
                val data = ByteArray(size)
                input.readFully(data)
                output.write(if (kind == 'E'.code) data else byteArrayOf(1))
            }
        } catch (_: IOException) {
            // O PC fechou no meio: a próxima conexão recomeça.
        }
        onStatus("TelaDois\nO PC desconectou")
    }
}
```

- [ ] **Step 3: Montagem com as ferramentas do Android SDK**

`android/montar.sh`:

```bash
#!/usr/bin/env bash
# Monta o APK sem assinatura. Precisa de ANDROID_HOME, kotlinc, zip e Java 17 ou mais novo (o GitHub Actions tem tudo).
# Saída: android/build/saida/TelaDois-sem-assinatura.apk e apksigner.jar (para assinar no PC do Pedro)
set -euo pipefail
cd "$(dirname "$0")"
FERRAMENTAS="$ANDROID_HOME/build-tools/36.0.0"
ANDROID_JAR="$ANDROID_HOME/platforms/android-36/android.jar"
rm -rf build && mkdir -p build/dex build/saida
kotlinc src -cp "$ANDROID_JAR" -jvm-target 11 -include-runtime -d build/classes.jar
"$FERRAMENTAS/d8" --release --min-api 29 --lib "$ANDROID_JAR" --output build/dex build/classes.jar
"$FERRAMENTAS/aapt2" link -o build/base.apk --manifest AndroidManifest.xml -I "$ANDROID_JAR" \
  --min-sdk-version 29 --target-sdk-version 36 --version-code 1 --version-name 0.1.0
(cd build/dex && zip -q ../base.apk ./*.dex)
"$FERRAMENTAS/zipalign" -f 4 build/base.apk build/saida/TelaDois-sem-assinatura.apk
cp "$FERRAMENTAS/lib/apksigner.jar" build/saida/
"$FERRAMENTAS/aapt2" dump badging build/saida/TelaDois-sem-assinatura.apk | grep -E "^(package|minSdk|sdkVersion|targetSdk|launchable)"
```

`.github/workflows/android-build.yml`:

```yaml
name: android-build
on:
  push:
    branches: [main, "etapa-*"]
    paths:
      - "android/**"
      - ".github/workflows/android-build.yml"
  workflow_dispatch:

permissions:
  contents: read

concurrency:
  group: ${{ github.workflow }}-${{ github.ref }}
  cancel-in-progress: true

jobs:
  apk:
    runs-on: ubuntu-24.04
    timeout-minutes: 15
    steps:
      - uses: actions/checkout@v6
      - name: Montar o APK
        run: bash android/montar.sh
      - uses: actions/upload-artifact@v7
        with:
          name: TelaDois-apk
          path: android/build/saida/
          if-no-files-found: error
```

Em `.gitignore`, no fim:

```
# App Android (android/montar.sh)
/android/build/
```

- [ ] **Step 4: Assinatura neste PC**

`tools/android/assinar.sh`:

```bash
#!/usr/bin/env bash
# Assina o APK com a chave deste PC, criada na primeira vez em ~/.teladois-android (fora do git).
# A senha é sorteada, fica num arquivo ao lado da chave e nunca aparece na tela.
# Uso: bash tools/android/assinar.sh <apk sem assinatura> <apksigner.jar> <apk de saída>
set -euo pipefail
[ $# -eq 3 ] || { echo "uso: assinar.sh <apk> <apksigner.jar> <saida>"; exit 2; }
PASTA="$HOME/.teladois-android"
CHAVE="$PASTA/chave.p12"
SENHA="$PASTA/senha.txt"
nativo() { if command -v cygpath >/dev/null; then cygpath -m "$1"; else echo "$1"; fi; }
if [ ! -f "$CHAVE" ]; then
  mkdir -p "$PASTA"
  (umask 077; openssl rand -hex 24 > "$SENHA")
  keytool -genkeypair -alias teladois -keyalg RSA -keysize 3072 -validity 10000 -storetype PKCS12 \
    -keystore "$(nativo "$CHAVE")" -storepass:file "$(nativo "$SENHA")" -dname "CN=TelaDois" >/dev/null
  echo "chave nova criada em $PASTA"
fi
mkdir -p "$(dirname "$3")"
java -jar "$(nativo "$2")" sign --ks "$(nativo "$CHAVE")" --ks-key-alias teladois \
  --ks-pass "file:$(nativo "$SENHA")" --out "$(nativo "$3")" "$(nativo "$1")"
java -jar "$(nativo "$2")" verify "$(nativo "$3")"
echo "ok: $3"
```

- [ ] **Step 5: Commit, push e montagem**

```bash
git add android tools/android .github/workflows/android-build.yml .gitignore
git commit -m "feat(android): app mínimo para provar o canal pelo cabo

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
gh run list --workflow android-build.yml --branch etapa-7b-android-tela --limit 1
```

Acompanhar com `gh run watch <id> --exit-status` em segundo plano. Expected: `success`, e o registro mostra `package: name='app.teladois'` e `targetSdkVersion:'36'`.

- [ ] **Step 6: Baixar e assinar (pedir permissão: artefato `TelaDois-apk` do repositório do Pedro, informando o tamanho lido com `gh api`)**

```bash
gh run download <id> -n TelaDois-apk -D builds/android/ci
bash tools/android/assinar.sh builds/android/ci/TelaDois-sem-assinatura.apk builds/android/ci/apksigner.jar builds/android/TelaDois.apk
git status --short
```

Expected: `ok: builds/android/TelaDois.apk` e nenhum arquivo novo no git.

---

### Task 7: Prova 3 nos dois celulares

**Files:**
- Create: `windows/tools/TelaDois.LatencyBench/CableProbe.cs`
- Modify: `windows/tools/TelaDois.LatencyBench/Program.cs`
- Test: `windows/tests/TelaDois.LatencyBench.Tests/CableProbeTests.cs`
- Modify: `docs/medicoes/2026-12-21-provas-android.md`

**Interfaces:**
- Consumes: `AdbServerClient.OpenServiceAsync` (Task 5), protocolo da prova (Task 6), `SystemAdbRunner`, `AdbLocator`, `RunModeAsync` (Task 3).
- Produces: comando `--cabo`; `CableProbe.MeasureAsync(Stream stream, byte[] code, int echoes, int megabytes, CancellationToken ct) -> CableResult(double MedianMs, double P95Ms, double MegabitsPerSecond)`.

- [ ] **Step 1: Escrever os testes que falham**

```csharp
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using TelaDois.LatencyBench;

namespace TelaDois.LatencyBench.Tests;

public class CableProbeTests
{
    /// <summary>Um celular de mentira com o mesmo protocolo do app: código, depois E (devolve) e S (descarta e confirma).</summary>
    private static async Task PhoneAsync(TcpListener listener, byte[] code)
    {
        using var client = await listener.AcceptTcpClientAsync();
        client.NoDelay = true;
        var stream = client.GetStream();
        await stream.WriteAsync(code);
        var header = new byte[5];
        while (await stream.ReadAtLeastAsync(header, 5, throwOnEndOfStream: false) == 5)
        {
            var data = new byte[BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(1))];
            await stream.ReadExactlyAsync(data);
            await stream.WriteAsync(header[0] == (byte)'E' ? data : [1]);
        }
    }

    private static async Task<CableResult> MeasureAsync(byte[] sent, byte[] expected)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var phone = PhoneAsync(listener, sent);
        CableResult result;
        using (var client = new TcpClient())
        {
            await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
            result = await CableProbe.MeasureAsync(client.GetStream(), expected, echoes: 20, megabytes: 2, CancellationToken.None);
        }
        await phone;
        return result;
    }

    [Fact]
    public async Task Mede_ida_e_volta_e_velocidade()
    {
        byte[] code = [.. Enumerable.Range(0, 16).Select(i => (byte)i)];

        var result = await MeasureAsync(code, code);

        Assert.True(result.MedianMs > 0 && result.P95Ms >= result.MedianMs);
        Assert.True(result.MegabitsPerSecond > 0);
    }

    [Fact]
    public async Task Codigo_errado_nao_segue()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => MeasureAsync(new byte[16], [.. Enumerable.Repeat((byte)7, 16)]));

        Assert.Equal("o código do app não confere", error.Message);
    }
}
```

- [ ] **Step 2: Rodar e ver falhar**

Run: `dotnet test windows/tests/TelaDois.LatencyBench.Tests -c Release --filter CableProbeTests`
Expected: erro de compilação, `CableProbe` não existe.

- [ ] **Step 3: Implementar**

`CableProbe.cs`:

```csharp
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Security.Cryptography;
using TelaDois.Core.Android;

namespace TelaDois.LatencyBench;

internal sealed record CableResult(double MedianMs, double P95Ms, double MegabitsPerSecond);

/// <summary>
/// <c>--cabo</c>: em cada Android autorizado, abre o app da prova com um código sorteado, conecta em
/// <c>localabstract:teladois</c>, confere o código e mede ida e volta e velocidade. Mostra só o modelo, nunca o serial.
/// </summary>
internal static class CableProbe
{
    public const string Usage = "uso: TelaDois.LatencyBench --cabo";

    private const int CodeLength = 16;
    private const int BlockSize = 64 * 1024;
    private static readonly TimeSpan OpenWait = TimeSpan.FromSeconds(15);
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    public static async Task<int> RunAsync(CancellationToken ct)
    {
        if (AdbLocator.Find(null) is not { } adb)
        {
            Console.Error.WriteLine("adb.exe não está no PATH");
            return 1;
        }
        var runner = new SystemAdbRunner(adb);
        await runner.RunAsync(["start-server"], ct);
        var client = new AdbServerClient(AdbServerClient.DefaultEndpoint);
        var phones = (await FirstListAsync(client, ct)).Where(d => d.State == AdbDeviceState.Device).ToList();
        Console.WriteLine($"celulares autorizados: {phones.Count}");
        var failed = phones.Count == 0;
        foreach (var phone in phones)
        {
            try
            {
                var r = await ProbeAsync(runner, client, phone.Serial, ct);
                Console.WriteLine(string.Create(Pt, $"{phone.Model}: código confere; ida e volta mediana {r.MedianMs:0.00} ms, p95 {r.P95Ms:0.00} ms; {r.MegabitsPerSecond:0} Mbps"));
            }
            catch (Exception e) when (e is IOException or SocketException or InvalidOperationException or TimeoutException)
            {
                failed = true;
                Console.WriteLine($"{phone.Model}: FALHOU: {e.Message}");
            }
        }
        return failed ? 1 : 0;
    }

    private static async Task<IReadOnlyList<AdbDevice>> FirstListAsync(AdbServerClient client, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        IReadOnlyList<AdbDevice> first = [];
        try
        {
            await client.TrackDevicesAsync(list =>
            {
                first = list;
                stop.Cancel();
                return Task.CompletedTask;
            }, stop.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
        }
        return first;
    }

    private static async Task<CableResult> ProbeAsync(SystemAdbRunner runner, AdbServerClient client, string serial, CancellationToken ct)
    {
        var code = RandomNumberGenerator.GetBytes(CodeLength);
        if (await runner.RunAsync(["-s", serial, "shell", "am", "start", "-n", "app.teladois/.MainActivity", "--es", "codigo", Convert.ToHexString(code)], ct) != 0)
        {
            throw new InvalidOperationException("o app não abriu (está instalado?)");
        }
        // O app leva um instante para escutar: até lá o adb recusa o canal.
        var watch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                await using var stream = await client.OpenServiceAsync(serial, "localabstract:teladois", ct);
                return await MeasureAsync(stream, code, echoes: 500, megabytes: 64, ct);
            }
            catch (IOException) when (watch.Elapsed < OpenWait)
            {
                await Task.Delay(200, ct);
            }
        }
    }

    public static async Task<CableResult> MeasureAsync(Stream stream, byte[] code, int echoes, int megabytes, CancellationToken ct)
    {
        var received = new byte[CodeLength];
        await stream.ReadExactlyAsync(received, ct);
        if (!CryptographicOperations.FixedTimeEquals(received, code))
        {
            throw new InvalidOperationException("o código do app não confere");
        }

        var small = Message('E', 64);
        var reply = new byte[64];
        var times = new List<double>(echoes);
        for (var i = 0; i < echoes; i++)
        {
            var start = Stopwatch.GetTimestamp();
            await stream.WriteAsync(small, ct);
            await stream.ReadExactlyAsync(reply, ct);
            times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        times.Sort();

        var block = Message('S', BlockSize);
        var blocks = megabytes * 1024 * 1024 / BlockSize;
        var watch = Stopwatch.StartNew();
        // Lê as confirmações em paralelo: a velocidade não fica presa à ida e volta de cada bloco.
        var confirmations = stream.ReadExactlyAsync(new byte[blocks], ct).AsTask();
        for (var i = 0; i < blocks; i++)
        {
            await stream.WriteAsync(block, ct);
        }
        await confirmations;
        var megabits = blocks * (double)BlockSize * 8 / 1_000_000;
        return new CableResult(times[times.Count / 2], times[(int)Math.Ceiling(times.Count * 0.95) - 1], megabits / watch.Elapsed.TotalSeconds);
    }

    private static byte[] Message(char kind, int size)
    {
        var message = new byte[5 + size];
        message[0] = (byte)kind;
        BinaryPrimitives.WriteInt32BigEndian(message.AsSpan(1), size);
        return message;
    }
}
```

Em `Program.Main`, depois do bloco `--segurar`:

```csharp
        if (args is ["--cabo"])
        {
            return await RunModeAsync(CableProbe.RunAsync, CableProbe.Usage);
        }
```

`CableResult` é `internal`, e o método auxiliar do teste que o devolve é `private`: compila com o `InternalsVisibleTo` da Task 3.

- [ ] **Step 4: Rodar e ver passar**

Run: `dotnet test windows/TelaDois.sln -c Release`
Expected: "Aprovado!" nos dois projetos.

- [ ] **Step 5: Commit**

```bash
git add windows
git commit -m "feat(bancada): medir o canal com o app do celular pelo cabo

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

- [ ] **Step 6: Instalar nos dois celulares (Pedro confirma se eles pedirem)**

Os números depois de `-t` vêm de `adb devices -l` e não são o serial:

```bash
ADB="$LOCALAPPDATA/Microsoft/WinGet/Packages/Google.PlatformTools_Microsoft.Winget.Source_8wekyb3d8bbwe/platform-tools/adb.exe"
for t in $("$ADB" devices -l | grep -oE 'transport_id:[0-9]+' | cut -d: -f2); do
  "$ADB" -t $t install -r "$(cygpath -m "$PWD/builds/android/TelaDois.apk")"
done
```

Expected: `Success` duas vezes. Se um celular bloquear, ler a mensagem e mostrar ao Pedro; não mudar configurações de segurança do celular.

- [ ] **Step 7: Rodar a prova com os dois desbloqueados**

```bash
PATH="$PATH:$(dirname "$ADB")" $B --cabo
```

Expected: uma linha por celular com `código confere`, p95 da ida e volta abaixo de 10 ms e pelo menos 100 Mbps (o vídeo usa cerca de 12 Mbps por celular). Pedir ao Pedro para confirmar que a tela mostrou `uid 2000`: se for esse nos dois, a versão final recusa qualquer conexão com outro uid.

- [ ] **Step 8: Repetir com um celular bloqueado**

Pedir ao Pedro para bloquear a tela do A54 e rodar de novo. Anotar se o app conecta com a tela bloqueada. O resultado define o texto do estado "Desbloqueie o celular".

- [ ] **Step 9: Registrar, decidir e commitar**

Acrescentar a `docs/medicoes/2026-12-21-provas-android.md` a seção "Prova 3: app e cabo" (tabela com celular, Android, instalação, ida e volta, Mbps, uid e comportamento bloqueado). Ajustar no desenho o que as provas mudaram: quadros por segundo, tamanhos, estado bloqueado e checagem do uid.

```bash
git add docs
git commit -m "docs: prova do app nos dois Androids e ajustes no desenho

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push
```

- [ ] **Step 10: Fechar as provas com o Pedro**

Conferir `windows-test`, `windows-installer` e `android-build` verdes. Apresentar os números em uma tabela curta e perguntar se pode escrever o plano 7b-2. A revisão da equipe Coral fica para o fim da etapa, quando houver o código final; as provas são conferidas pelos testes e pelas medições.
