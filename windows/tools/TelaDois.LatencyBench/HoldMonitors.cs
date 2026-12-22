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
            throw new ArgumentException($"no máximo {DriverCount} monitores");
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
            // Os monitores aparecem um a um: espera os pedidos, ou o prazo, para ver quais o Windows liga sozinho.
            var watch = Stopwatch.StartNew();
            while (monitors.List().Count < options.Sizes.Count && watch.Elapsed < Settle)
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
