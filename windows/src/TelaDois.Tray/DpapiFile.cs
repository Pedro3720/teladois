using System.Security.Cryptography;
using System.Text;

namespace TelaDois.Tray;

/// <summary>Um texto secreto em %LOCALAPPDATA%\TelaDois, cifrado para esta conta do Windows.</summary>
internal sealed class DpapiFile(string name, string purpose)
{
    private readonly byte[] _purpose = Encoding.UTF8.GetBytes(purpose);
    private readonly string _path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TelaDois", name);

    public string? Read() => File.Exists(_path)
        ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(_path), _purpose, DataProtectionScope.CurrentUser))
        : null;

    public void Write(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllBytes(_path, ProtectedData.Protect(Encoding.UTF8.GetBytes(text), _purpose, DataProtectionScope.CurrentUser));
    }

    public void Delete() => File.Delete(_path);
}
