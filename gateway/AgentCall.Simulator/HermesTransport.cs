using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace AgentCall;

// Internal production candidate. The simulator never instantiates this constructor.
// A future approved local entry point must supply the ring-only credential and device itself.
internal sealed class HermesTransport : ICallTransport, IDisposable
{
    private readonly HttpClient client;
    private readonly Uri endpoint;
    private readonly string deviceId;
    private readonly AuthenticationHeaderValue credential;
    private const int MaxResponseBytes = 4096;

    internal HermesTransport(int port, string configuredDevice, string ringOnlyToken)
        : this(port, configuredDevice, ringOnlyToken, new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    {
    }

    // Only the synthetic tests inject a handler.
    internal HermesTransport(int port, string configuredDevice, string ringOnlyToken, HttpMessageHandler handler)
    {
        if (configuredDevice.Length is < 1 or > 128 ||
            configuredDevice.Equals("all", StringComparison.OrdinalIgnoreCase) ||
            configuredDevice.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
            throw new ArgumentException("Exactly one configured device is required.", nameof(configuredDevice));
        if (string.IsNullOrWhiteSpace(ringOnlyToken) || ringOnlyToken.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new ArgumentException("A deployment credential is required.", nameof(ringOnlyToken));

        credential = new AuthenticationHeaderValue("Bearer", ringOnlyToken);
        endpoint = new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1", port, "/v1/calls").Uri;
        deviceId = configuredDevice;
        client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxResponseBytes };
    }

    public TransportResult Submit(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero) return TransportResult.Rejected;
        using var deadline = new CancellationTokenSource(remaining < TimeSpan.FromSeconds(48) ? remaining : TimeSpan.FromSeconds(48));
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { first_message = "您好，這是 Agent 來電。", reason = "Agent 來電", device = deviceId }), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = credential;
        try
        {
            using var response = client.SendAsync(request, HttpCompletionOption.ResponseContentRead, deadline.Token)
                .GetAwaiter().GetResult();
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return TransportResult.Rejected;
            if (response.StatusCode != HttpStatusCode.OK) return TransportResult.Unknown;

            using var json = JsonDocument.Parse(response.Content.ReadAsStream(deadline.Token));
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String)
                return TransportResult.Unknown;

            return status.GetString() switch
            {
                "answered" => TransportResult.Answered,
                "declined" => TransportResult.Declined,
                "no_answer" => TransportResult.NoAnswer,
                "rate_limited" => TransportResult.RateLimited,
                "busy" or "no_devices" => TransportResult.Rejected,
                _ => TransportResult.Unknown
            };
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            return TransportResult.Unknown;
        }
    }

    public void Dispose() => client.Dispose();
}
