using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TelaDois.Core.Media;

namespace TelaDois.Core.Video.Podcast;

/// <summary>
/// O que já foi procurado e os ajustes de sincronia. O episódio é um SHA-256 de título, artista e duração: o arquivo
/// não mostra o que a pessoa ouve. Sem caminho, fica só na memória.
/// </summary>
public sealed class VideoMemory
{
    public const int MaxEpisodes = 500;

    public sealed record Entry(string? VideoId, string? ChannelId, DateTimeOffset At);

    private sealed class Data
    {
        public Dictionary<string, Entry> Episodes { get; set; } = [];
        public Dictionary<string, int> VideoOffsets { get; set; } = [];
        public Dictionary<string, int> ChannelOffsets { get; set; } = [];
    }

    private readonly string? _path;
    private readonly Action<string> _log;
    private readonly Lock _gate = new();
    private readonly Data _data;

    public VideoMemory(string? path, Action<string> log)
    {
        (_path, _log) = (path, log);
        _data = Load();
    }

    public static string KeyFor(MediaState media) => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes($"{media.Title}\n{media.Artist}\n{(long)media.Duration.TotalSeconds}")));

    /// <summary><c>null</c>: nunca procurado. Sem <see cref="Entry.VideoId"/>: procurado e não achado.</summary>
    public Entry? Find(string key)
    {
        lock (_gate)
        {
            return _data.Episodes.GetValueOrDefault(key);
        }
    }

    public void Remember(string key, VideoCandidate? video, DateTimeOffset now)
    {
        lock (_gate)
        {
            _data.Episodes[key] = new Entry(video?.Id, video?.ChannelId, now);
            foreach (var old in _data.Episodes.OrderByDescending(e => e.Value.At).Skip(MaxEpisodes).Select(e => e.Key).ToList())
            {
                if (_data.Episodes.Remove(old, out var gone) && gone.VideoId is { } id)
                {
                    _data.VideoOffsets.Remove(id);
                }
            }
            Save();
        }
    }

    /// <summary>O ajuste do vídeo; se ele não tem, o último do mesmo canal; senão, zero.</summary>
    public int OffsetFor(string videoId, string? channelId)
    {
        lock (_gate)
        {
            return _data.VideoOffsets.TryGetValue(videoId, out var own) ? own
                : channelId is not null ? _data.ChannelOffsets.GetValueOrDefault(channelId) : 0;
        }
    }

    public void SetOffset(string videoId, string? channelId, int ms)
    {
        lock (_gate)
        {
            _data.VideoOffsets[videoId] = ms;
            if (channelId is not null)
            {
                _data.ChannelOffsets[channelId] = ms;
            }
            Save();
        }
    }

    private Data Load()
    {
        try
        {
            if (_path is not null && File.Exists(_path)
                && JsonSerializer.Deserialize<Data>(File.ReadAllText(_path)) is { Episodes: not null, VideoOffsets: not null, ChannelOffsets: not null } data
                && data.Episodes.Values.All(e => e is not null))
            {
                return data;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            _log($"vídeo: memória ilegível, começando outra ({e.GetType().Name})");
        }
        return new Data();
    }

    private void Save()
    {
        if (_path is null)
        {
            return;
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path + ".novo", JsonSerializer.Serialize(_data));
            File.Move(_path + ".novo", _path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log($"vídeo: não deu para guardar a memória ({e.GetType().Name})");
        }
    }
}
