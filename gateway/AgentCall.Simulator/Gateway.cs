using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentCall;

// Only a trusted adapter may create this context. The executable ships no real adapter.
internal sealed record AuthenticatedSource(string Id);
internal sealed record Request(Guid RequestId, string ReasonCode, DateTimeOffset ExpiresAt);
internal sealed record Reply(string Status);
internal sealed record Entry(Guid RequestId, string Source, string ReasonCode, DateTimeOffset ExpiresAt,
    DateTimeOffset ReservedAt, string Status, string? Error);
internal sealed record Policy(
    IReadOnlySet<string> Sources, bool Paused, TimeOnly? QuietStart, TimeOnly? QuietEnd,
    TimeZoneInfo LocalZone, TimeSpan GlobalCooldown, TimeSpan SourceCooldown);
internal enum TransportResult { Submitted, Rejected, Unknown, Answered, Declined, NoAnswer, RateLimited }
internal interface ICallTransport
{
    TransportResult Submit(TimeSpan remaining);
}
internal sealed class FakeTransport(TransportResult result) : ICallTransport
{
    internal int Invocations { get; private set; }
    public TransportResult Submit(TimeSpan remaining)
    {
        Invocations++;
        return result;
    }
}

internal sealed class Gateway(string ledger, Func<Policy> currentPolicy, ICallTransport transport, Func<DateTimeOffset> clock)
{
    private const int MaxEntries = 4096;
    private const int MaxBytes = 4 * 1024 * 1024;
    private const string Reserved = "reserved";
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);
    private static readonly HashSet<string> Reasons = ["build_complete", "review_needed", "urgent_update"];
    private static readonly HashSet<string> StoredStatuses = [Reserved, "submitted", "blocked", "expired", "delivery_unknown", "answered", "declined", "no_answer", "rate_limited"];
    private static readonly JsonSerializerOptions JsonOptions = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    internal Reply Call(AuthenticatedSource? caller, Request request)
    {
        var policy = currentPolicy();
        if (!IsAllowed(policy, caller) || request.RequestId == Guid.Empty || !Reasons.Contains(request.ReasonCode))
            return new("blocked");
        var source = caller!.Id;
        var now = clock().ToUniversalTime();
        var key = Key(source, request.RequestId);
        try
        {
            using var lease = Lock();
            var entries = Read();
            if (entries.TryGetValue(key, out var existing))
            {
                if (existing.ReasonCode != request.ReasonCode || existing.ExpiresAt != request.ExpiresAt)
                    return new("conflict");
                return PublicStatus(existing.Status);
            }

            if (request.ExpiresAt <= now) return new("expired");
            if (request.ExpiresAt - now > TimeSpan.FromSeconds(120)) return new("blocked");
            if (policy.Paused || IsQuiet(policy, now)) return new("blocked");
            if (entries.Values.Any(e => now - e.ReservedAt < policy.GlobalCooldown ||
                (e.Source == source && now - e.ReservedAt < policy.SourceCooldown)))
                return new("rate_limited");

            // Unknown/reserved entries may represent in-flight dispatch. Never purge them here.
            foreach (var stale in entries.Where(kv => kv.Value.Status is not (Reserved or "delivery_unknown") &&
                now - kv.Value.ReservedAt > Retention && kv.Value.ExpiresAt < now).Select(kv => kv.Key).ToArray())
                entries.Remove(stale);
            if (entries.Count >= MaxEntries) return new("unavailable");

            var entry = new Entry(request.RequestId, source, request.ReasonCode, request.ExpiresAt, now, Reserved, null);
            entries.Add(key, entry);
            Write(entries); // No transport side effects until reservation is on disk.

            // Refresh authorization and time after committing the reservation.
            var dispatchPolicy = currentPolicy();
            var dispatchTime = clock().ToUniversalTime();
            var remaining = request.ExpiresAt - dispatchTime;
            if (remaining <= TimeSpan.Zero || remaining > TimeSpan.FromSeconds(120) ||
                !IsAllowed(dispatchPolicy, caller) || dispatchPolicy.Paused || IsQuiet(dispatchPolicy, dispatchTime))
            {
                var blockedStatus = remaining <= TimeSpan.Zero ? "expired" : "blocked";
                entries[key] = entry with { Status = blockedStatus, Error = "dispatch_gate" };
                Write(entries);
                return new(blockedStatus);
            }

            TransportResult result;
            try { result = transport.Submit(remaining); }
            catch (Exception) { result = TransportResult.Unknown; }
            var status = result switch
            {
                TransportResult.Submitted => "submitted",
                TransportResult.Rejected => "blocked",
                TransportResult.Answered => "answered",
                TransportResult.Declined => "declined",
                TransportResult.NoAnswer => "no_answer",
                TransportResult.RateLimited => "rate_limited",
                _ => "delivery_unknown"
            };
            entries[key] = entry with { Status = status, Error = result switch
            {
                TransportResult.Rejected => "transport_rejected",
                TransportResult.Unknown => "transport_ambiguous",
                _ => null
            }};
            try { Write(entries); }
            catch (Exception e) when (StorageError(e)) { return new("delivery_unknown"); }
            return new(status);
        }
        catch (Exception e) when (StorageError(e))
        {
            return new("unavailable");
        }
    }

    internal Reply Status(AuthenticatedSource? caller, Guid requestId)
    {
        if (!IsAllowed(currentPolicy(), caller)) return new("blocked");
        try
        {
            using var lease = Lock();
            return Read().TryGetValue(Key(caller!.Id, requestId), out var entry)
                ? PublicStatus(entry.Status) : new("not_found");
        }
        catch (Exception e) when (StorageError(e)) { return new("unavailable"); }
    }

    private static bool IsAllowed(Policy policy, AuthenticatedSource? caller) => caller is not null && policy.Sources.Contains(caller.Id);

    private static bool IsQuiet(Policy policy, DateTimeOffset now)
    {
        if (policy.QuietStart is not TimeOnly start || policy.QuietEnd is not TimeOnly end) return false;
        var local = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, policy.LocalZone).DateTime);
        return start < end ? local >= start && local < end : local >= start || local < end;
    }

    private FileStream Lock() => new(ledger + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    private static string Key(string source, Guid id) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source + ":" + id.ToString("D"))));
    private static Reply PublicStatus(string status) => new(status == Reserved ? "delivery_unknown" : status);
    private static bool StorageError(Exception e) => e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException;

    private Dictionary<string, Entry> Read()
    {
        using var stream = OpenSnapshot();
        if (stream is null) return [];
        if (stream.Length is <= 0 or > MaxBytes) throw new InvalidDataException();
        // Duplicate properties must not silently overwrite a reservation.
        using var document = JsonDocument.Parse(stream);
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
        foreach (var item in document.RootElement.EnumerateObject())
        {
            var entry = item.Value.Deserialize<Entry>(JsonOptions);
            if (entry is null || string.IsNullOrEmpty(entry.Source) || !Reasons.Contains(entry.ReasonCode) ||
                !StoredStatuses.Contains(entry.Status) || entry.RequestId == Guid.Empty ||
                entry.ExpiresAt <= entry.ReservedAt || entry.ExpiresAt - entry.ReservedAt > TimeSpan.FromSeconds(120) ||
                item.Name != Key(entry.Source, entry.RequestId) || !entries.TryAdd(item.Name, entry) ||
                entries.Count > MaxEntries)
                throw new InvalidDataException();
        }
        return entries;
    }

    private FileStream? OpenSnapshot()
    {
        try { return new(ledger, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (FileNotFoundException) { return null; }
    }

    private void Write(Dictionary<string, Entry> entries)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(entries);
        if (bytes.Length > MaxBytes) throw new InvalidDataException();
        var pending = ledger + ".pending";
        using (var stream = new FileStream(pending, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        File.Move(pending, ledger, overwrite: true);
    }
}
