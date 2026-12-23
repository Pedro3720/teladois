using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;

namespace TelaDois.Core.Video.Podcast;

public enum SearchOutcome { Ok, BadKey, Quota, Unavailable }

public sealed record SearchReply(SearchOutcome Outcome, IReadOnlyList<VideoCandidate> Videos);

public interface IVideoSearch
{
    /// <summary>Só lança por cancelamento de quem chama.</summary>
    Task<SearchReply> SearchAsync(string key, string title, CancellationToken ct);
}

/// <summary>YouTube Data API: uma busca pelo título e uma leitura das durações. A chave vai só no cabeçalho.</summary>
public sealed class YouTubeClient : IVideoSearch, IDisposable
{
    public const int MaxBytes = 1024 * 1024;
    private const string Root = "https://www.googleapis.com/youtube/v3/";
    private const int MaxTitle = 200;
    private static readonly string[] KeyReasons = ["keyInvalid", "API_KEY_INVALID", "accessNotConfigured", "SERVICE_DISABLED", "API_KEY_SERVICE_BLOCKED"];
    private static readonly string[] QuotaReasons = ["quotaExceeded", "dailyLimitExceeded", "rateLimitExceeded", "RATE_LIMIT_EXCEEDED"];
    private readonly HttpClient _http;
    private volatile Tuple<string, List<string>>? _found; // a busca custa caro: se só a leitura das durações falhar, ela não se repete

    public YouTubeClient(HttpMessageHandler? handler = null) =>
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = MaxBytes,
        };

    public async Task<SearchReply> SearchAsync(string key, string title, CancellationToken ct)
    {
        try
        {
            var query = Uri.EscapeDataString(title.Length > MaxTitle ? title[..MaxTitle] : title);
            if (_found is not { } last || last.Item1 != title)
            {
                var (searched, reply) = await GetAsync(key,
                    $"search?part=snippet&type=video&videoEmbeddable=true&maxResults=10&fields=items(id/videoId)&q={query}", ct);
                if (searched != SearchOutcome.Ok)
                {
                    return new SearchReply(searched, []);
                }
                _found = last = Tuple.Create(title, Items(reply).Select(i => (string?)i["id"]?["videoId"]).OfType<string>().ToList());
            }
            if (last.Item2.Count == 0)
            {
                _found = null;
                return new SearchReply(SearchOutcome.Ok, []);
            }
            var (outcome, found) = await GetAsync(key,
                $"videos?part=snippet,contentDetails,status&fields=items(id,snippet(title,channelId,channelTitle),contentDetails/duration,status(embeddable,privacyStatus))&id={Uri.EscapeDataString(string.Join(',', last.Item2))}", ct);
            if (outcome == SearchOutcome.Ok)
            {
                _found = null;
            }
            return new SearchReply(outcome, outcome == SearchOutcome.Ok ? [.. Items(found).Select(Candidate).OfType<VideoCandidate>()] : []);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or FormatException
            || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return new SearchReply(SearchOutcome.Unavailable, []);
        }
    }

    private async Task<(SearchOutcome, JsonNode?)> GetAsync(string key, string call, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Root + call);
        if (!request.Headers.TryAddWithoutValidation("X-Goog-Api-Key", key))
        {
            return (SearchOutcome.BadKey, null);
        }
        using var response = await _http.SendAsync(request, ct);
        var body = await response.Content.ReadAsByteArrayAsync(ct);
        if (response.StatusCode == HttpStatusCode.OK)
        {
            return (SearchOutcome.Ok, JsonNode.Parse(body));
        }
        var reasons = response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden ? Reasons(JsonNode.Parse(body)) : [];
        if (response.StatusCode == HttpStatusCode.TooManyRequests || reasons.Any(QuotaReasons.Contains))
        {
            return (SearchOutcome.Quota, null);
        }
        // 403 sem ser cota: a chave não pode usar esta API daqui (restrição por site, IP ou API).
        return (response.StatusCode == HttpStatusCode.Forbidden || reasons.Any(KeyReasons.Contains) ? SearchOutcome.BadKey : SearchOutcome.Unavailable, null);
    }

    private static List<string> Reasons(JsonNode? body) =>
        [.. new[] { "errors", "details" }
            .SelectMany(list => ((body as JsonObject)?["error"] as JsonObject)?[list] as JsonArray ?? [])
            .Select(e => (string?)(e as JsonObject)?["reason"]).OfType<string>()];

    private static IEnumerable<JsonObject> Items(JsonNode? body) => (body?["items"] as JsonArray ?? []).OfType<JsonObject>();

    private static VideoCandidate? Candidate(JsonObject item)
    {
        var id = (string?)item["id"];
        var title = (string?)item["snippet"]?["title"];
        var channel = (string?)item["snippet"]?["channelId"];
        var duration = (string?)item["contentDetails"]?["duration"];
        return id is null || title is null || channel is null || duration is null
            || (bool?)item["status"]?["embeddable"] != true || (string?)item["status"]?["privacyStatus"] == "private"
            ? null
            : new VideoCandidate(id, channel, title, XmlConvert.ToTimeSpan(duration), (string?)item["snippet"]?["channelTitle"] ?? "");
    }

    public void Dispose() => _http.Dispose();
}
