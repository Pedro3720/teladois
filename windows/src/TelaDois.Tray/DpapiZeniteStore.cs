using System.Security.Cryptography;
using System.Text;
using TelaDois.Core.Day;

namespace TelaDois.Tray;

/// <summary>O código do Zênite em %LOCALAPPDATA%\TelaDois\zenite.bin, cifrado para esta conta do Windows.</summary>
internal sealed class DpapiZeniteStore(Action<string> log) : IZeniteStore
{
    private static readonly byte[] Purpose = "TelaDois.Zenite"u8.ToArray();
    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TelaDois", "zenite.bin");

    public ZeniteLink? Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? ZeniteLink.Parse(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Purpose, DataProtectionScope.CurrentUser)))
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            log($"Zênite: não deu para ler o código guardado ({e.GetType().Name})");
            return null;
        }
    }

    public void Save(ZeniteLink link)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllBytes(FilePath, ProtectedData.Protect(Encoding.UTF8.GetBytes(link.ToCode()), Purpose, DataProtectionScope.CurrentUser));
    }

    public void Clear()
    {
        try
        {
            File.Delete(FilePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"Zênite: não deu para apagar o código guardado ({e.GetType().Name})");
        }
    }
}
