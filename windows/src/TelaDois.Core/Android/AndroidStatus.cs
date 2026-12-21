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
