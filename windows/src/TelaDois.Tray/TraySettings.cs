using System.Text.Json;

namespace TelaDois.Tray;

/// <summary>Preferências guardadas em %LOCALAPPDATA%\TelaDois\settings.json.</summary>
internal sealed class TraySettings
{
    public string? Monitor { get; set; }

    /// <summary>Caminho do adb.exe; vazio = procurar no PATH e no SDK do Android.</summary>
    public string? AdbPath { get; set; }

    /// <summary>Serial do Android escolhido como segunda tela; vazio = nenhum. Fica só neste PC.</summary>
    public string? SecondScreenPhone { get; set; }

    /// <summary>Procurar no YouTube o vídeo do podcast que está tocando (envia o título ao Google).</summary>
    public bool PodcastVideo { get; set; }

    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TelaDois", "settings.json");

    public static TraySettings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<TraySettings>(File.ReadAllText(FilePath)) ?? new TraySettings();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new TraySettings();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
    }
}
