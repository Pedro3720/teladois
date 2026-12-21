namespace TelaDois.Core.Android;

/// <summary>Acha o adb.exe: caminho configurado, depois o PATH, depois o SDK do Android do usuário.</summary>
public static class AdbLocator
{
    public static string? Find(string? configured) =>
        Find(configured, Environment.GetEnvironmentVariable("PATH"),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), File.Exists);

    public static string? Find(string? configured, string? pathVariable, string? localAppData, Func<string, bool> exists)
    {
        if (!string.IsNullOrWhiteSpace(configured) && exists(configured))
        {
            return configured;
        }
        foreach (var folder in (pathVariable ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = Path.Combine(folder.Trim('"'), "adb.exe");
            if (exists(candidate))
            {
                return candidate;
            }
        }
        if (!string.IsNullOrEmpty(localAppData))
        {
            var sdk = Path.Combine(localAppData, "Android", "Sdk", "platform-tools", "adb.exe");
            if (exists(sdk))
            {
                return sdk;
            }
        }
        return null;
    }
}
