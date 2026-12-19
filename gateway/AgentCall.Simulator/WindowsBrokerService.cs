using System.ComponentModel;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentCall;

// A local console service host for an independently provisioned, non-admin Windows account.
[SupportedOSPlatform("windows")]
internal static class WindowsBrokerService
{
    internal const string Pipe = "agent-call-broker-v1";
    private const int ExistingBridgePort = 18765;
    private static readonly string[] Sources = ["dot", "codex", "claude"];
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };
    private sealed record IdentityFile([property: JsonRequired] string BrokerSid,
        [property: JsonRequired] Dictionary<string, string> Clients);

    internal static int Run()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var sid = identity.User ?? throw new InvalidDataException();
            // Reject filtered admin tokens too, not only effective/elevated administrators.
            var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            if (identity.IsSystem || !AccountSid(sid) ||
                identity.Groups?.Any(group => administrators.Equals(group)) != false ||
                new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                throw new InvalidDataException();
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "AgentCallGateway");
            var ledger = Path.Combine(folder, "ledger.json");
            var identities = LoadIdentities(folder, sid);
            ValidateLedgerFiles(ledger);
            _ = LoadDeployment(folder, sid, identities);
            using var broker = new WindowsPipeBroker(Pipe, identities);
            using var stop = new CancellationTokenSource();
            ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; stop.Cancel(); };
            Console.CancelKeyPress += cancel;
            try
            {
                string Handle(string source, string payload)
                {
                    try { ValidateLedgerFiles(ledger); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
                    { return EntryPoint.Format(new("unavailable")); }
                    return EntryPoint.Format(EntryPoint.HandlePeer(
                        payload, source, () => LoadDeployment(folder, sid, identities),
                        ledger, cfg => new HermesTransport(cfg.BridgePort, cfg.DeviceId, cfg.RingToken),
                        () => DateTimeOffset.UtcNow, TimeZoneInfo.Local));
                }
                while (!stop.IsCancellationRequested)
                    broker.ServeOne(Handle, stop.Token).GetAwaiter().GetResult();
                return 0;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return 0; }
            finally { Console.CancelKeyPress -= cancel; }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or
            JsonException or ArgumentException or FormatException or Win32Exception or InvalidDataException)
        {
            Console.Error.WriteLine("Production broker mode is unavailable: an independently provisioned Windows identity and protected deployment are required.");
            return 1;
        }
    }

    private static Deployment LoadDeployment(string folder, SecurityIdentifier current,
        IReadOnlyDictionary<SecurityIdentifier, string> started)
    {
        var currentIdentities = LoadIdentities(folder, current);
        if (currentIdentities.Count != started.Count ||
            currentIdentities.Any(pair => !started.TryGetValue(pair.Key, out var source) || source != pair.Value))
            throw new InvalidDataException();
        var deployment = EntryPoint.ParseConfig(ReadProtected(Path.Combine(folder, "deployment.json")));
        if (deployment.BridgePort != ExistingBridgePort ||
            deployment.Sources.Keys.Any(source => !started.Values.Contains(source)))
            throw new InvalidDataException();
        return deployment;
    }

    private static void ValidateLedgerFiles(string ledger)
    {
        foreach (var name in new[] { ledger, ledger + ".pending", ledger + ".lock" })
        {
            try
            {
                if ((File.GetAttributes(name) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                    throw new InvalidDataException();
                WindowsConfiguration.VerifyAcl(new FileInfo(name).GetAccessControl(
                    AccessControlSections.Access | AccessControlSections.Owner), requireProtected: false);
            }
            catch (FileNotFoundException) { } // Files are initialized inside the protected folder.
        }
    }

    private static IReadOnlyDictionary<SecurityIdentifier, string> LoadIdentities(string folder,
        SecurityIdentifier current)
    {
        var dir = new DirectoryInfo(folder);
        WindowsConfiguration.VerifyAttributes(dir);
        WindowsConfiguration.VerifyAcl(dir.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner));
        // The ledger, lock, and pending snapshot inherit security from this exclusively owned directory.
        // Do not permit an inherited creator/other account rule (the same general verifier disallows these).
        return ParseIdentities(ReadProtected(Path.Combine(folder, "broker-identity.json")), current);
    }

    private static string ReadProtected(string path)
    {
        var item = new FileInfo(path);
        WindowsConfiguration.VerifyAttributes(item);
        WindowsConfiguration.VerifyAcl(item.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner));
        using var stream = item.OpenRead();
        if (stream.Length is <= 0 or > 8192) throw new InvalidDataException();
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static IReadOnlyDictionary<SecurityIdentifier, string> ParseIdentities(string raw, SecurityIdentifier current)
    {
        var data = JsonSerializer.Deserialize<IdentityFile>(raw, Json);
        if (data?.Clients is null || data.BrokerSid != current.Value || !AccountSid(current) ||
            data.Clients.Count is < 1 or > 3)
            throw new InvalidDataException();
        var result = new Dictionary<SecurityIdentifier, string>();
        foreach (var (source, rawSid) in data.Clients)
        {
            if (!Sources.Contains(source) || rawSid is null || rawSid.Length is < 10 or > 160)
                throw new InvalidDataException();
            var sid = new SecurityIdentifier(rawSid);
            if (sid.Value != rawSid || !AccountSid(sid) || sid.Equals(current) || !result.TryAdd(sid, source))
                throw new InvalidDataException();
        }
        return result;
    }

    // A concrete account identity, not a service group, built-in authority or capability SID.
    private static bool AccountSid(SecurityIdentifier sid) => sid.IsAccountSid() &&
        sid.Value.StartsWith("S-1-5-21-", StringComparison.Ordinal);

    internal static int PolicySelfTest()
    {
        var broker = new SecurityIdentifier("S-1-5-21-101-102-103-1001");
        var client = new SecurityIdentifier("S-1-5-21-101-102-103-1002");
        var other = new SecurityIdentifier("S-1-5-21-101-102-103-1003");
        string Raw(SecurityIdentifier claimed, Dictionary<string, string> clients) =>
            JsonSerializer.Serialize(new { broker_sid = claimed.Value, clients });
        if (ParseIdentities(Raw(broker, new() { ["dot"] = client.Value }), broker)[client] != "dot")
            throw new InvalidOperationException("Distinct client was not mapped.");
        void Deny(string raw)
        {
            try { _ = ParseIdentities(raw, broker); }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or JsonException) { return; }
            throw new InvalidOperationException("Invalid or same-SID deployment was accepted.");
        }
        Deny(Raw(other, new() { ["dot"] = client.Value }));
        Deny(Raw(broker, new() { ["dot"] = broker.Value }));
        Deny(Raw(broker, new() { ["dot"] = client.Value, ["codex"] = client.Value }));
        Deny(Raw(broker, new() { ["unknown"] = client.Value }));
        Deny(Raw(broker, new() { ["dot"] = "S-1-5-18" }));
        Deny(Raw(broker, new()));
        Deny("{\"broker_sid\":\"ignored\",\"broker_sid\":\"" + broker.Value + "\",\"clients\":{}}");
        Console.WriteLine("PASS broker identity policy: distinct admitted; self/duplicate/built-in/unknown/missing/malformed rejected");
        return 0;
    }
}
