using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentCall;

internal sealed record SourceSettings([property: JsonRequired] string KeySha256, [property: JsonRequired] bool Enabled);
internal sealed record Deployment(
    [property: JsonRequired] bool Paused, [property: JsonRequired] Dictionary<string, SourceSettings> Sources,
    [property: JsonRequired] int BridgePort, [property: JsonRequired] string DeviceId,
    [property: JsonRequired] string RingToken, string? QuietStart, string? QuietEnd);
internal sealed record WireRequest([property: JsonRequired] string Operation,
    [property: JsonRequired] Guid RequestId, string? ReasonCode, DateTimeOffset? ExpiresAt);

internal static class EntryPoint
{
    private static readonly string[] SourceIds = ["dot", "codex", "claude"];
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };

    internal static Reply Handle(string raw, string? key, Func<Deployment> load, string ledger,
        Func<Deployment, ICallTransport> transport, Func<DateTimeOffset> clock, TimeZoneInfo localZone)
    {
        if (key is null || key.Length is < 32 or > 256) return new("blocked");
        return HandleCore(raw, config => Authenticate(config, key), load, ledger, transport, clock, localZone);
    }

    // A verified OS pipe peer supplies the identity out of band; the JSON cannot choose it.
    internal static Reply HandlePeer(string raw, string peer, Func<Deployment> load, string ledger,
        Func<Deployment, ICallTransport> transport, Func<DateTimeOffset> clock, TimeZoneInfo localZone)
    {
        if (!SourceIds.Contains(peer)) return new("blocked");
        return HandleCore(raw, config => config.Sources.TryGetValue(peer, out var settings) && settings.Enabled
            ? peer : null, load, ledger, transport, clock, localZone);
    }

    private static Reply HandleCore(string raw, Func<Deployment, string?> authenticate,
        Func<Deployment> load, string ledger, Func<Deployment, ICallTransport> transport,
        Func<DateTimeOffset> clock, TimeZoneInfo localZone)
    {
        if (raw.Length > 4096) return new("blocked");
        try
        {
            var request = JsonSerializer.Deserialize<WireRequest>(raw, Wire);
            if (request is null || request.RequestId == Guid.Empty) return new("blocked");
            var initial = load();
            var source = authenticate(initial);
            if (source is null) return new("blocked");
            var adapter = new DeferredTransport(transport, initial);
            var gateway = new Gateway(ledger, () => ToPolicy(load(), authenticate, source, initial, localZone), adapter, clock);
            return request.Operation switch
            {
                "status" when request.ReasonCode is null && request.ExpiresAt is null =>
                    gateway.Status(new(source), request.RequestId),
                "call_me" when request.ReasonCode is not null && request.ExpiresAt is DateTimeOffset expiry =>
                    gateway.Call(new(source), new(request.RequestId, request.ReasonCode, expiry)),
                _ => new("blocked")
            };
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or
            InvalidDataException or ArgumentException or FormatException or CryptographicException)
        {
            return new("unavailable");
        }
    }

    internal static string Format(Reply reply) => JsonSerializer.Serialize(reply, Wire);
    internal static string? ReadBounded(TextReader input)
    {
        var line = new StringBuilder();
        for (int i = 0; i <= 4096; i++)
        {
            var value = input.Read();
            if (value is -1 or '\n') return line.ToString().TrimEnd('\r');
            line.Append((char)value);
        }
        return null;
    }

    internal static Deployment ParseConfig(string raw)
    {
        if (raw.Length > 8192) throw new InvalidDataException();
        return Validate(JsonSerializer.Deserialize<Deployment>(raw, Wire));
    }

    internal static Deployment Validate(Deployment? deployment)
    {
        if (deployment is null || deployment.Sources is null || deployment.Sources.Count == 0 ||
            deployment.BridgePort is < 1 or > 65535 || string.IsNullOrWhiteSpace(deployment.RingToken) ||
            deployment.RingToken.Length > 256 || deployment.RingToken.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) ||
            string.IsNullOrWhiteSpace(deployment.DeviceId) || deployment.DeviceId.Length > 128 ||
            deployment.DeviceId.Equals("all", StringComparison.OrdinalIgnoreCase) ||
            deployment.DeviceId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')) ||
            (deployment.QuietStart is null) != (deployment.QuietEnd is null))
            throw new InvalidDataException();

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (source, settings) in deployment.Sources)
        {
            if (!SourceIds.Contains(source) || settings?.KeySha256?.Length != 64 ||
                Convert.FromHexString(settings.KeySha256).Length != 32 || !keys.Add(settings.KeySha256))
                throw new InvalidDataException();
        }
        _ = ParseQuiet(deployment.QuietStart);
        _ = ParseQuiet(deployment.QuietEnd);
        return deployment;
    }

    private static string? Authenticate(Deployment deployment, string key)
    {
        var presented = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        string? match = null;
        foreach (var (source, settings) in deployment.Sources)
            if (CryptographicOperations.FixedTimeEquals(presented, Convert.FromHexString(settings.KeySha256)) && settings.Enabled)
                match = source;
        return match;
    }

    private static Policy ToPolicy(Deployment current, Func<Deployment, string?> authenticate, string source, Deployment original, TimeZoneInfo localZone)
    {
        bool sameTransport = original.DeviceId == current.DeviceId && original.RingToken == current.RingToken &&
            original.BridgePort == current.BridgePort;
        return new Policy(sameTransport && authenticate(current) == source ? new HashSet<string> { source } :
            new HashSet<string>(), current.Paused, ParseQuiet(current.QuietStart), ParseQuiet(current.QuietEnd), localZone,
            TimeSpan.FromSeconds(60), TimeSpan.FromMinutes(5));
    }

    private static TimeOnly? ParseQuiet(string? value) => value is null ? null :
        TimeOnly.ParseExact(value, "HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    private sealed class DeferredTransport(Func<Deployment, ICallTransport> factory, Deployment original) : ICallTransport
    {
        public TransportResult Submit(TimeSpan remaining)
        {
            var adapter = factory(original);
            try { return adapter.Submit(remaining); }
            finally { (adapter as IDisposable)?.Dispose(); }
        }
    }
}
