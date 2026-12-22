using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace TelaDois.Core.Day;

public enum ZeniteOutcome { Ok, Revoked, Unavailable }

public sealed record ZeniteReply(ZeniteOutcome Outcome, DayData? Day = null);

public interface IDaySource
{
    /// <summary>Só lança por cancelamento de quem chama.</summary>
    Task<ZeniteReply> GetAsync(ZeniteLink link, CancellationToken ct);
}

public sealed class ZeniteClient : IDaySource, IDisposable
{
    public const int MaxBytes = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };
    private readonly HttpClient _http;

    /// <summary>Sem seguir redirecionamento: a chave só vai para o endereço do código.</summary>
    public ZeniteClient(HttpMessageHandler? handler = null) =>
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = MaxBytes,
        };

    public async Task<ZeniteReply> GetAsync(ZeniteLink link, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, link.Address);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", link.Key);
            using var response = await _http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return new ZeniteReply(ZeniteOutcome.Revoked);
            }
            if (response.StatusCode == HttpStatusCode.OK
                && JsonSerializer.Deserialize<DayData>(await response.Content.ReadAsByteArrayAsync(ct), Json) is { } day)
            {
                return new ZeniteReply(ZeniteOutcome.Ok, day);
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            // Sem internet, resposta grande demais, fora do formato ou limite de tempo: o DayHub mantém o que tem.
        }
        return new ZeniteReply(ZeniteOutcome.Unavailable);
    }

    public void Dispose() => _http.Dispose();
}
