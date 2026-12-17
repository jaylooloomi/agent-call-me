using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Net;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text.Json;

namespace AgentCall;

[SupportedOSPlatform("windows")]
internal static class BrokerAcceptance
{
    private const string Probe = "agent-call-fixture-";

    internal static int RunFixture(string name, bool blockPeer)
    {
        if (!name.StartsWith(Probe, StringComparison.Ordinal) ||
            !Guid.TryParseExact(name.AsSpan(Probe.Length), "N", out _)) return 2;
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User ?? throw new InvalidOperationException();
        var target = blockPeer ? new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) : sid;
        var dir = Directory.CreateTempSubdirectory("agent-call-broker-");
        try
        {
            using var broker = new WindowsPipeBroker(name, new Dictionary<SecurityIdentifier, string> { [target] = "dot" });
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            const string targetDevice = "synthetic-iphone";
            const string fixtureToken = "fixture-not-a-live-credential";
            const int injectedLoopbackPort = 11111;
            var calls = 0;
            var now = new DateTimeOffset(2026, 1, 1, 23, 30, 0, TimeSpan.Zero);
            var deployment = new Deployment(false, new() { ["dot"] = new(new string('a', 64), true) },
                injectedLoopbackPort, targetDevice, fixtureToken, null, null);
            var ledger = Path.Combine(dir.FullName, "ledger.json");

            string Dispatch(string source, string payload) => EntryPoint.Format(
                EntryPoint.HandlePeer(payload, source, () => deployment, ledger,
                    cfg => new HermesTransport(cfg.BridgePort, cfg.DeviceId, cfg.RingToken, new FixtureUpstream(Check)),
                    () => now, TimeZoneInfo.Utc));

            HttpResponseMessage Check(HttpRequestMessage request)
            {
                if (request.Method != HttpMethod.Post ||
                    request.RequestUri != new Uri($"http://127.0.0.1:{injectedLoopbackPort}/v1/calls") ||
                    request.Headers.Authorization?.Scheme != "Bearer" ||
                    request.Headers.Authorization?.Parameter != fixtureToken)
                    throw new InvalidOperationException("Fixture saw an unexpected outbound route.");
                using var body = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                if (body.RootElement.GetProperty("device").GetString() != targetDevice ||
                    body.RootElement.EnumerateObject().Count() != 3)
                    throw new InvalidOperationException("Fixture transport did not enforce its fixed recipient/body.");
                calls++;
                return new(HttpStatusCode.BadGateway); // Ambiguous upstream receipt: never retry this ID.
            }

            Console.WriteLine("READY");
            Console.Out.Flush();
            for (int i = 0; i < (blockPeer ? 1 : 10); i++)
                broker.ServeOne(Dispatch, deadline.Token).GetAwaiter().GetResult();
            Console.WriteLine(calls);
            return 0;
        }
        finally { dir.Delete(recursive: true); }
    }

    internal static void Verify()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var requestId = Guid.NewGuid();
        var expiry = new DateTimeOffset(2026, 1, 1, 23, 31, 0, TimeSpan.Zero);
        string Call(string operation = "call_me", string reason = "build_complete", Guid? id = null) =>
            JsonSerializer.Serialize(new { operation, request_id = id ?? requestId, reason_code = reason, expires_at = expiry });
        void Run(bool deny)
        {
            var name = Probe + Guid.NewGuid().ToString("N");
            var path = Environment.ProcessPath ?? throw new InvalidOperationException();
            var start = new ProcessStartInfo(path) { RedirectStandardOutput = true, RedirectStandardError = true,
                CreateNoWindow = true, UseShellExecute = false };
            if (Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(typeof(BrokerAcceptance).Assembly.Location);
            start.ArgumentList.Add("--broker-fixture");
            start.ArgumentList.Add(name);
            start.ArgumentList.Add(deny ? "deny" : "allow");
            // Synthetic worker uses an in-memory fake; no parent Agent key is inherited by it.
            start.Environment.Remove("AGENT_CALL_SOURCE_KEY");

            using var child = Process.Start(start) ?? throw new InvalidOperationException();
            try
            {
                string? Read() => child.StandardOutput.ReadLineAsync(deadline.Token).AsTask().GetAwaiter().GetResult();
                if (Read() != "READY")
                    throw new InvalidOperationException("Synthetic broker failed at startup: " + child.StandardError.ReadToEnd());
                if (!deny)
                {
                    using var identity = WindowsIdentity.GetCurrent();
                    var sid = identity.User ?? throw new InvalidOperationException();
                    bool secondRejected = false;
                    try { using var second = new WindowsPipeBroker(name, new Dictionary<SecurityIdentifier, string> { [sid] = "dot" }); }
                    catch (System.ComponentModel.Win32Exception) { secondRejected = true; }
                    if (!secondRejected) throw new InvalidOperationException("Pipe accepted a second writer.");
                    Console.WriteLine("PASS named pipe rejects competing server instance");

                    using (var pipe = Connect())
                    {
                        var bytes = new byte[4];
                        BinaryPrimitives.WriteInt32LittleEndian(bytes, PipeFrame.MaxFrameBytes + 1);
                        pipe.Write(bytes);
                        ExpectClosed(pipe, deadline.Token);
                    }
                    Console.WriteLine("PASS named pipe rejects oversized frame without dispatch");
                    using (var stalled = Connect()) ExpectClosed(stalled, deadline.Token);
                    Console.WriteLine("PASS named pipe cancels stalled frame");
                }

                string Request(string payload)
                {
                    using var pipe = Connect();
                    PipeFrame.Write(pipe, payload, deadline.Token).GetAwaiter().GetResult();
                    var output = PipeFrame.Read(pipe, deadline.Token).GetAwaiter().GetResult();
                    pipe.WriteByte(1);
                    using var json = JsonDocument.Parse(output);
                    return json.RootElement.GetProperty("status").GetString()!;
                }

                void Expect(string payload, string expected)
                {
                    if (Request(payload) != expected)
                        throw new InvalidOperationException("Unexpected narrow broker result; expected " + expected);
                }

                if (deny) Expect(Call(), "blocked");
                else
                {
                    Expect(Call(operation: "phone_query"), "blocked");
                    Expect(Call()[..^1] + ",\"device\":\"another-iphone\"}", "unavailable");
                    Expect("{not-json}", "unavailable");
                    Expect(Call(id: Guid.Empty), "blocked");
                    Expect(Call(), "delivery_unknown");
                    Expect(Call(), "delivery_unknown");
                    Expect(JsonSerializer.Serialize(new { operation = "status", request_id = requestId }), "delivery_unknown");
                    Expect(Call(reason: "review_needed"), "conflict");
                }
                if (Read() != (deny ? "0" : "1"))
                    throw new InvalidOperationException("Broker dispatched a blocked or repeated operation.");
                child.WaitForExitAsync(deadline.Token).GetAwaiter().GetResult();
                if (child.ExitCode != 0) throw new InvalidOperationException("Broker fixture returned failure.");
                Console.WriteLine(deny ? "PASS peer SID excluded: blocked and zero dispatch" :
                    "PASS cross-process fixed recipient, denied invalid operations/requests and ambiguous outcome never redialed");

                NamedPipeClientStream Connect()
                {
                    var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous,
                        TokenImpersonationLevel.Identification);
                    try
                    {
                        pipe.ConnectAsync(deadline.Token).GetAwaiter().GetResult();
                        return pipe;
                    }
                    catch { pipe.Dispose(); throw; }
                }
            }
            finally
            {
                if (!child.HasExited)
                {
                    child.Kill();
                    child.WaitForExit(3000);
                }
            }
        }
        Run(deny: false);
        Run(deny: true);
    }

    // This handler never opens a socket; it verifies the exact loopback HTTP request.
    private sealed class FixtureUpstream(Func<HttpRequestMessage, HttpResponseMessage> handle) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(handle(request));
    }

    private static void ExpectClosed(Stream stream, CancellationToken token)
    {
        try
        {
            if (stream.ReadAsync(new byte[1], token).AsTask().GetAwaiter().GetResult() != 0)
                throw new InvalidOperationException("Unexpected response for an invalid or incomplete frame.");
        }
        catch (IOException) { }
    }
}
