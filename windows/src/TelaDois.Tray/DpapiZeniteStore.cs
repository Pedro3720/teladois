using System.Security.Cryptography;
using TelaDois.Core.Day;

namespace TelaDois.Tray;

/// <summary>O código do Zênite em %LOCALAPPDATA%\TelaDois\zenite.bin, cifrado para esta conta do Windows.</summary>
internal sealed class DpapiZeniteStore(Action<string> log) : IZeniteStore
{
    private readonly DpapiFile _file = new("zenite.bin", "TelaDois.Zenite");

    public ZeniteLink? Load()
    {
        try
        {
            return ZeniteLink.Parse(_file.Read());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            log($"Zênite: não deu para ler o código guardado ({e.GetType().Name})");
            return null;
        }
    }

    public void Save(ZeniteLink link) => _file.Write(link.ToCode());

    public void Clear() => _file.Delete();
}
