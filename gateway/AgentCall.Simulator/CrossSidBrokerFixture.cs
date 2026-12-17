using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text.Json;

namespace AgentCall;

[SupportedOSPlatform("windows")]
internal static class CrossSidBrokerFixture
{
    private const string Prefix = "agent-call-crosssid-fixture-";

    internal static int Run(string pipe, string role, string expectedSid, string authorizedSid, string scratch)
    {
        if (!pipe.StartsWith(Prefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(pipe.AsSpan(Prefix.Length), "N", out _)) return 2;
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.User?.Value != expectedSid ||
            new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return 3;
        var authorized = new SecurityIdentifier(authorizedSid);
        if (role == "server")
        {
            var vault = new DirectoryInfo(scratch);
            var parent = vault.Parent;
            const string rootPrefix = "agentcall-ci-";
            if (authorized.Value == expectedSid || !vault.Exists ||
                !vault.Name.Equals("vault", StringComparison.OrdinalIgnoreCase) ||
                parent is null || parent.Parent is null ||
                !parent.Parent.FullName.Equals(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    StringComparison.OrdinalIgnoreCase) ||
                !parent.Name.StartsWith(rootPrefix, StringComparison.Ordinal) ||
                parent.Name.Length != rootPrefix.Length + 10 ||
                !parent.Name.AsSpan(rootPrefix.Length).ToArray().All(Uri.IsHexDigit) ||
                (vault.Attributes & FileAttributes.ReparsePoint) != 0 ||
                (parent.Attributes & FileAttributes.ReparsePoint) != 0) return 4;
            using var broker = new WindowsPipeBroker(pipe, new Dictionary<SecurityIdentifier, string> { [authorized] = "dot" });
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
            var dispatchCount = 0;
            var dispatch = BrokerAcceptance.CreateFixtureDispatch(Path.Combine(scratch, "cross-sid-ledger.json"), () => dispatchCount++);
            File.WriteAllText(Path.Combine(scratch, "cross-sid-ready"), "ready");
            for (var index = 0; index < 3; index++) broker.ServeOne(dispatch, timeout.Token).GetAwaiter().GetResult();
            return dispatchCount == 1 ? 0 : 5;
        }
        if (role == "deny")
        {
            if (authorized.Value == expectedSid) return 6;
            try
            {
                using var denied = Connect(pipe);
                return 7; // It must be denied by the OS even before sending a frame.
            }
            catch (UnauthorizedAccessException) { return 0; }
        }
        if (role != "allow" || authorized.Value != expectedSid) return 8;
        var id = Guid.NewGuid();
        var expiresAt = new DateTimeOffset(2026, 1, 1, 23, 31, 0, TimeSpan.Zero);
        var call = JsonSerializer.Serialize(new { operation = "call_me", request_id = id, reason_code = "build_complete", expires_at = expiresAt });
        var status = JsonSerializer.Serialize(new { operation = "status", request_id = id });
        foreach (var payload in new[] { call, status, call })
        {
            using var client = Connect(pipe);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            PipeFrame.Write(client, payload, deadline.Token).GetAwaiter().GetResult();
            var response = PipeFrame.Read(client, deadline.Token).GetAwaiter().GetResult();
            client.WriteByte(1);
            using var json = JsonDocument.Parse(response);
            if (json.RootElement.GetProperty("status").GetString() != "delivery_unknown") return 9;
        }
        return 0;
    }

    private static NamedPipeClientStream Connect(string pipe)
    {
        var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);
        try
        {
            client.Connect(5_000);
            return client;
        }
        catch { client.Dispose(); throw; }
    }
}
