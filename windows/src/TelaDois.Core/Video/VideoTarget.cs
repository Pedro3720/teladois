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
