using System.Text.Json;
using System.Text.Json.Nodes;
using TelaDois.Core.Media;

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
        var position = state.Position;
        if (state.Playback == MediaPlayback.Playing && state.PositionAt != DateTimeOffset.MinValue)
        {
            position += now - state.PositionAt;
        }
        if (state.Duration > TimeSpan.Zero && position > state.Duration)
        {
            position = state.Duration;
        }
        if (position < TimeSpan.Zero)
        {
            position = TimeSpan.Zero;
        }
        return new JsonObject
        {
            ["type"] = "media",
            ["state"] = state.Playback == MediaPlayback.Playing ? "playing" : "paused",
            ["title"] = state.Title,
            ["artist"] = state.Artist,
            ["app"] = state.App,
            ["positionMs"] = (long)position.TotalMilliseconds,
            ["durationMs"] = (long)state.Duration.TotalMilliseconds,
            ["canSeek"] = state.CanSeek,
            ["coverId"] = coverId,
            ["sentAt"] = now.ToUnixTimeMilliseconds(),
        }.ToJsonString();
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
