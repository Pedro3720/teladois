using System.Security.Cryptography;
using TelaDois.Core.Video.Podcast;

namespace TelaDois.Tray;

/// <summary>A opção do vídeo do podcast e a chave do YouTube (%LOCALAPPDATA%\TelaDois\youtube.bin, cifrada).</summary>
internal sealed class VideoSettings : IVideoSettings
{
    private readonly TraySettings _settings;
    private readonly Action _save;
    private readonly DpapiFile _file = new("youtube.bin", "TelaDois.YouTube");
    private volatile string? _key;
    private volatile bool _enabled;

    public VideoSettings(TraySettings settings, Action save, Action<string> log)
    {
        (_settings, _save, _enabled) = (settings, save, settings.PodcastVideo);
        try
        {
            _key = _file.Read();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            log($"vídeo: não deu para ler a chave guardada ({e.GetType().Name})");
        }
    }

    public bool Enabled => _enabled;
    public string? Key => _key;

    public static bool LooksLikeKey(string text) => text.Length is >= 20 and <= 200 && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    public void SetEnabled(bool enabled)
    {
        _settings.PodcastVideo = _enabled = enabled;
        _save();
    }

    /// <summary>Lança se não conseguir guardar.</summary>
    public void SaveKey(string key)
    {
        _file.Write(key);
        _key = key;
    }

    /// <summary>Lança se a chave continuar guardada.</summary>
    public void DeleteKey()
    {
        _file.Delete();
        _key = null;
    }
}
