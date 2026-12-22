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
