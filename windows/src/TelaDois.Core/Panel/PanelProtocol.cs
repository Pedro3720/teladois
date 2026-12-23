using System.Text.Json;
using System.Text.Json.Nodes;
using TelaDois.Core.Day;
using TelaDois.Core.Media;
using TelaDois.Core.Video.Podcast;

namespace TelaDois.Core.Panel;

/// <summary>Mensagens JSON do WebSocket do painel (especificação da Etapa 7a, seção 3).</summary>
public static class PanelProtocol
{
    public const int Version = 1;

    public static string Hello() => new JsonObject { ["type"] = "hello", ["version"] = Version }.ToJsonString();

    public static string Media(MediaState state, string coverId, DateTimeOffset now)
    {
        if (state.Playback == MediaPlayback.None)
        {
            return new JsonObject { ["type"] = "media", ["state"] = "none" }.ToJsonString();
        }
        return new JsonObject
        {
            ["type"] = "media",
            ["state"] = state.Playback == MediaPlayback.Playing ? "playing" : "paused",
            ["title"] = state.Title,
            ["artist"] = state.Artist,
            ["app"] = state.App,
            ["positionMs"] = (long)state.PositionNow(now).TotalMilliseconds,
            ["durationMs"] = (long)state.Duration.TotalMilliseconds,
            ["canSeek"] = state.CanSeek,
            ["rate"] = state.Rate,
            ["coverId"] = coverId,
            ["sentAt"] = now.ToUnixTimeMilliseconds(),
        }.ToJsonString();
    }

    /// <summary>O dia do Zênite; os campos de dados só existem quando há dados. Horas em milissegundos desde 1970.</summary>
    public static string Day(DaySnapshot snapshot)
    {
        var message = new JsonObject
        {
            ["type"] = "day",
            ["state"] = snapshot.Kind switch
            {
                DayKind.Ready => "ok",
                DayKind.Stale => "stale",
                DayKind.Loading => "loading",
                _ => "none",
            },
        };
        if (snapshot.Data is { } day)
        {
            message["date"] = day.Date;
            message["fetchedAt"] = snapshot.FetchedAt?.ToUnixTimeMilliseconds();
            message["events"] = new JsonArray([.. day.Events.Select(e => (JsonNode)new JsonObject
            {
                ["title"] = e.Title,
                ["start"] = e.Start.ToUnixTimeMilliseconds(),
                ["end"] = e.End?.ToUnixTimeMilliseconds(),
                ["allDay"] = e.AllDay,
            })]);
            message["tasks"] = new JsonArray([.. day.Tasks.Select(t => (JsonNode)new JsonObject { ["title"] = t.Title })]);
            message["taskCount"] = day.TaskCount;
        }
        return message.ToJsonString();
    }

    /// <summary>O vídeo do episódio; <c>id</c> nulo quando não há.</summary>
    public static string Video(PodcastVideo? video) => PodcastVideo.IsId(video?.VideoId)
        ? new JsonObject { ["type"] = "video", ["title"] = video!.Title, ["id"] = video.VideoId, ["offsetMs"] = video.OffsetMs, ["rough"] = video.Rough }.ToJsonString()
        : new JsonObject { ["type"] = "video", ["id"] = null }.ToJsonString();

    /// <summary><c>{"type":"videoOffset","id":"...","ms":500}</c>: de meio em meio segundo, até 30 min.</summary>
    public static (string Id, int Ms)? ParseVideoOffset(string json) =>
        ParseMs(json, "videoOffset", PodcastVideo.MaxOffsetMs, out var id) is { } ms && ms % 500 == 0 && PodcastVideo.IsId(id) ? (id!, ms) : null;

    /// <summary><c>{"type":"videoDiff","ms":-120}</c>: quanto o vídeo do celular está do som, só para o registro.</summary>
    public static int? ParseVideoDiff(string json) => ParseMs(json, "videoDiff", 3_600_000, out _);

    private static int? ParseMs(string json, string wanted, int limit, out string? id)
    {
        id = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != wanted
                || !root.TryGetProperty("ms", out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var ms)
                || ms < -limit || ms > limit)
            {
                return null;
            }
            id = root.TryGetProperty("id", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;
            return ms;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Só aceita <c>{"type":"cmd","action":"toggle|next|prev|back15|forward15"}</c>; o resto vira <c>null</c>.</summary>
    public static MediaCommand? ParseCommand(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != "cmd"
                || !root.TryGetProperty("action", out var action) || action.ValueKind != JsonValueKind.String)
            {
                return null;
            }
            return action.GetString() switch
            {
                "toggle" => MediaCommand.Toggle,
                "next" => MediaCommand.Next,
                "prev" => MediaCommand.Previous,
                "back15" => MediaCommand.Back15,
                "forward15" => MediaCommand.Forward15,
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
