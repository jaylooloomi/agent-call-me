using System.Text.Json;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Security.Cryptography;
using AgentCall;

if (args is ["--broker-cross-sid-fixture", var pipe, var role, var expectedSid, var authorizedSid, var scratch, var fixtureOwnerSid])
{
    if (!OperatingSystem.IsWindows()) return 2;
    return CrossSidBrokerFixture.Run(pipe, role, expectedSid, authorizedSid, scratch, fixtureOwnerSid);
}
if (args is ["--broker-self-test"])
{
    if (!OperatingSystem.IsWindows()) return 2;
    BrokerAcceptance.Verify();
    return 0;
}
if (args is ["--broker-fixture", var name, "allow" or "deny"])
{
    if (!OperatingSystem.IsWindows()) return 2;
    return BrokerAcceptance.RunFixture(name, args[2] == "deny");
}
// Do not hand the bridge credential to a directly launched Agent MCP process.
if (args is ["--broker-production-policy-self-test"])
    return OperatingSystem.IsWindows() ? WindowsBrokerService.PolicySelfTest() : 2;
if (args is ["--broker-probe", var ownerSid])
    return OperatingSystem.IsWindows() ? WindowsBrokerProbe.Run(ownerSid) : 2;
if (args is ["--broker-call-once", var callOwnerSid, "--confirm-expected-call"])
    return OperatingSystem.IsWindows() ? WindowsBrokerProbe.CallOnce(callOwnerSid) : 2;
if (args is ["--broker-call-status", var statusOwnerSid, var priorId])
    return OperatingSystem.IsWindows() ? WindowsBrokerProbe.Status(statusOwnerSid, priorId) : 2;
if (args is ["--broker-serve"])
    return OperatingSystem.IsWindows() ? WindowsBrokerService.Run() : 2;
if (args is ["--mcp"])
{
    Console.Error.WriteLine("Shared Agent Call requires an independently provisioned Windows broker. Direct MCP calling is disabled.");
    return 1;
}
if (args is ["--preflight"] or ["--request"])
{
    if (!OperatingSystem.IsWindows())
    {
        Console.WriteLine(EntryPoint.Format(new("unavailable")));
        return 1;
    }
    var config = new WindowsConfiguration();
    if (args is ["--preflight"])
    {
        try
        {
            _ = config.Load();
            Console.WriteLine(EntryPoint.Format(new("config_verified")));
            return 0;
        }
        catch
        {
            Console.WriteLine(EntryPoint.Format(new("unavailable")));
            return 1;
        }
    }
    Console.InputEncoding = new UTF8Encoding(false);
    Console.OutputEncoding = new UTF8Encoding(false);
    var key = Environment.GetEnvironmentVariable("AGENT_CALL_SOURCE_KEY");
    Func<Deployment> loadConfig = config.Load;
    var ledgerPath = config.Ledger;
    Reply Request(string payload) => EntryPoint.Handle(payload, key, loadConfig, ledgerPath,
        cfg => new HermesTransport(cfg.BridgePort, cfg.DeviceId, cfg.RingToken),
        () => DateTimeOffset.UtcNow, TimeZoneInfo.Local);
    var line = EntryPoint.ReadBounded(Console.In);
    var result = line is null ? new Reply("blocked") : Request(line);
    Console.WriteLine(EntryPoint.Format(result));
    return result.Status is "submitted" or "answered" or "declined" or "no_answer" ? 0 : 1;
}
if (args is not ["--self-test"])
{
    Console.Error.WriteLine("Usage: dotnet run --project gateway/AgentCall.Simulator -- --self-test");
    Console.Error.WriteLine("Windows deployment: --preflight checks local config without calling; --request reads one JSON request on stdin.");
    return 2;
}
return Acceptance.Run();

internal static class Acceptance
{
    public static int Run()
    {
        var folder = Directory.CreateTempSubdirectory("agent-call-simulator-");
        try
        {
            var ledger = Path.Combine(folder.FullName, "ledger.json");
            var now = new DateTimeOffset(2026, 1, 1, 23, 30, 0, TimeSpan.Zero);
            var policy = new Policy(new HashSet<string> { "dot", "codex", "claude" },
                false, null, null, TimeZoneInfo.Utc, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30));
            var dot = new AuthenticatedSource("dot");
            var codex = new AuthenticatedSource("codex");
            var claude = new AuthenticatedSource("claude");
            var fake = new FakeTransport(TransportResult.Submitted);
            Gateway New(Policy? config = null, ICallTransport? adapter = null, string? path = null) =>
                new(path ?? ledger, () => config ?? policy, adapter ?? fake, () => now);
            Request Create() => new(Guid.NewGuid(), "build_complete", now.AddSeconds(90));
            void Expect(string label, object actual, object expected)
            {
                if (!actual.Equals(expected))
                    throw new InvalidOperationException(label + ": expected " + expected + ", got " + actual);
                Console.WriteLine("PASS " + label);
            }

            var stale = Create();
            var clocks = 0;
            var late = new Gateway(Path.Combine(folder.FullName, "late.json"), () => policy, fake,
                () => ++clocks == 1 ? now : stale.ExpiresAt);
            Expect("expiry rechecked just before dispatch", late.Call(dot, stale).Status, "expired");
            var policyReads = 0;
            var revoked = new Gateway(Path.Combine(folder.FullName, "revoked.json"),
                () => ++policyReads == 1 ? policy : policy with { Sources = new HashSet<string>() }, fake, () => now);
            Expect("revocation rechecked just before dispatch", revoked.Call(dot, Create()).Status, "blocked");

            var g = New();
            var req = Create();
            Expect("unknown identity", g.Call(new("unauthorized"), req).Status, "blocked");
            Expect("missing identity", g.Call(null, req).Status, "blocked");
            Expect("unapproved reason", g.Call(dot, req with { ReasonCode = "free form" }).Status, "blocked");
            Expect("expired", g.Call(dot, req with { ExpiresAt = now }).Status, "expired");
            Expect("far future", g.Call(dot, req with { ExpiresAt = now.AddSeconds(121) }).Status, "blocked");
            Expect("pause", New(policy with { Paused = true }).Call(dot, req).Status, "blocked");
            var quiet = policy with { QuietStart = new(23, 0), QuietEnd = new(7, 0) };
            Expect("overnight DND", New(quiet).Call(dot, req).Status, "blocked");
            Expect("reject paths did not dispatch", fake.Invocations, 0);
            Expect("transport ack is only submitted", g.Call(dot, req).Status, "submitted");
            Expect("retry survives gateway reconstruction", New().Call(dot, req).Status, "submitted");
            Expect("ID reuse conflicts", g.Call(dot, req with { ReasonCode = "review_needed" }).Status, "conflict");
            Expect("source scoped status", g.Status(codex, req.RequestId).Status, "not_found");
            Expect("cross-source cooldown", g.Call(codex, Create()).Status, "rate_limited");
            now = now.AddSeconds(20);
            Expect("same-source cooldown", g.Call(dot, Create()).Status, "rate_limited");
            Expect("dispatch count after replay and cooldown", fake.Invocations, 1);
            Expect("another trusted source after global cooldown", g.Call(codex, Create()).Status, "submitted");
            now = now.AddMinutes(2);
            Expect("expired accepted request returns saved result", New().Call(dot, req).Status, "submitted");

            var ambiguousReq = Create();
            var ambiguous = new FakeTransport(TransportResult.Unknown);
            Expect("ambiguous delivery", New(adapter: ambiguous).Call(claude, ambiguousReq).Status, "delivery_unknown");
            Expect("ambiguous replay from fresh gateway", New(adapter: ambiguous).Call(claude, ambiguousReq).Status, "delivery_unknown");
            Expect("ambiguous delivery never redials", ambiguous.Invocations, 1);

            now = now.AddMinutes(2);
            var interrupted = Create();
            Expect("fixture reservation setup", g.Call(dot, interrupted).Status, "submitted");
            // Inject only the missing-ack state of a crashed process using synthetic local storage.
            var snapshot = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(ledger))!;
            var interruptedKey = snapshot.Single(kv => kv.Value.RequestId == interrupted.RequestId).Key;
            snapshot[interruptedKey] = snapshot[interruptedKey] with { Status = "reserved" };
            File.WriteAllText(ledger, JsonSerializer.Serialize(snapshot));
            var beforeRecovery = fake.Invocations;
            Expect("interrupted reservation is unknown", New().Status(dot, interrupted.RequestId).Status, "delivery_unknown");
            Expect("interrupted request does not redial", New().Call(dot, interrupted).Status, "delivery_unknown");
            Expect("recovery dispatch count", fake.Invocations, beforeRecovery);

            now = now.AddMinutes(2);
            var race = Create();
            var racingFake = new FakeTransport(TransportResult.Submitted);
            var raceResults = new string[2];
            Parallel.For(0, 2, i => raceResults[i] = New(adapter: racingFake).Call(dot, race).Status);
            Expect("concurrent same key dispatched once", racingFake.Invocations, 1);
            Expect("concurrent replay settles to submitted", New().Call(dot, race).Status, "submitted");
            Expect("racing caller gets submitted or busy", raceResults.All(v => v is "submitted" or "unavailable"), true);

            var corrupt = Path.Combine(folder.FullName, "corrupt.json");
            File.WriteAllText(corrupt, "{ \"malformed\": true }");
            var beforeCorruption = fake.Invocations;
            Expect("corrupt ledger fails closed", New(path: corrupt).Call(dot, Create()).Status, "unavailable");
            Expect("corrupt ledger makes no dispatch", fake.Invocations, beforeCorruption);

            now = now.AddMinutes(2);
            var rejection = new FakeTransport(TransportResult.Rejected);
            Expect("known transport rejection is blocked", New(adapter: rejection).Call(claude, Create()).Status, "blocked");
            var direct = new FixtureHttp(HttpStatusCode.OK, "{\"status\":\"answered\"}");
            using var hermes = new HermesTransport(8765, "fixture-phone-1", "synthetic-ring-token", direct);
            Expect("documented answer does not imply audio", hermes.Submit(TimeSpan.FromSeconds(1)), TransportResult.Answered);
            Expect("fixed local bridge endpoint", direct.Endpoint, "http://127.0.0.1:8765/v1/calls");
            Expect("only one HTTP attempt", direct.Invocations, 1);
            Expect("fixed transport verb", direct.Method, HttpMethod.Post);
            using var payload = JsonDocument.Parse(direct.Body);
            Expect("one fixed device", payload.RootElement.GetProperty("device").GetString()!, "fixture-phone-1");
            Expect("generic locked-screen reason", payload.RootElement.GetProperty("reason").GetString()!, "Agent 來電");
            Expect("expired dispatch makes no request", hermes.Submit(TimeSpan.Zero), TransportResult.Rejected);
            Expect("HTTP attempts unchanged", direct.Invocations, 1);
            var rejectedAll = false;
            try { using var invalid = new HermesTransport(8765, "ALL", "fixture", new FixtureHttp(HttpStatusCode.OK, "{}")); }
            catch (ArgumentException) { rejectedAll = true; }
            Expect("broadcast target rejected", rejectedAll, true);

            void BridgeCase(string label, HttpStatusCode code, string json, TransportResult expected, bool timeout = false)
            {
                var handler = new FixtureHttp(code, json, timeout);
                using var adapter = new HermesTransport(8765, "fixture-phone", "fixture", handler);
                Expect(label, adapter.Submit(TimeSpan.FromMilliseconds(timeout ? 10 : 2000)), expected);
                Expect(label + " no retry", handler.Invocations, 1);
            }
            BridgeCase("401 definitely rejected", HttpStatusCode.Unauthorized, "{}", TransportResult.Rejected);
            BridgeCase("403 definitely rejected", HttpStatusCode.Forbidden, "{}", TransportResult.Rejected);
            BridgeCase("unrecognized 4xx ambiguous", HttpStatusCode.BadRequest, "{}", TransportResult.Unknown);
            BridgeCase("5xx ambiguous", HttpStatusCode.BadGateway, "{}", TransportResult.Unknown);
            BridgeCase("redirect not treated as delivery", HttpStatusCode.Redirect, "{}", TransportResult.Unknown);
            BridgeCase("malformed 200 ambiguous", HttpStatusCode.OK, "not JSON", TransportResult.Unknown);
            BridgeCase("unknown 200 ambiguous", HttpStatusCode.OK, "{\"status\":\"new\"}", TransportResult.Unknown);
            BridgeCase("test timeout ambiguous", HttpStatusCode.OK, "{}", TransportResult.Unknown, timeout: true);
            BridgeCase("declined is distinguishable", HttpStatusCode.OK, "{\"status\":\"declined\"}", TransportResult.Declined);
            BridgeCase("no answer is distinguishable", HttpStatusCode.OK, "{\"status\":\"no_answer\"}", TransportResult.NoAnswer);
            var key = new string('a', 40);
            var otherKey = new string('b', 40);
            var apiPath = Path.Combine(folder.FullName, "api.json");
            var authFake = new FakeTransport(TransportResult.Submitted);
            string Hex(string v) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(v)));
            var cfg = EntryPoint.Validate(new(false, new()
                { ["dot"] = new(Hex(key), true), ["codex"] = new(Hex(otherKey), true) },
                8080, "fixture-device", "fixture-token", null, null));
            var expiry = now.AddSeconds(90);
            var apiId = Guid.NewGuid();
            var apiCall = JsonSerializer.Serialize(new { operation = "call_me", request_id = apiId,
                expires_at = expiry, reason_code = "build_complete" });
            string Run(string raw, string? sourceKey) => EntryPoint.Handle(raw, sourceKey, () => cfg, apiPath,
                _ => authFake, () => now, TimeZoneInfo.Utc).Status;
            Expect("entry wrong source key rejected", Run(apiCall, new string('c', 40)), "blocked");
            Expect("entry source name cannot be passed", Run(apiCall.Insert(1, "\"source\":\"dot\","), key), "unavailable");
            Expect("entry arbitrary device cannot be passed", Run(apiCall.Insert(1, "\"device\":\"all\","), key), "unavailable");
            Expect("entry duplicate property rejected", Run(apiCall.Insert(1, "\"operation\":\"status\","), key), "unavailable");
            Expect("entry invalids submit nothing", authFake.Invocations, 0);
            Expect("entry authenticated request dispatches", Run(apiCall, key), "submitted");
            Expect("entry authenticated replay", Run(apiCall, key), "submitted");
            var apiStatus = JsonSerializer.Serialize(new { operation = "status", request_id = apiId });
            Expect("entry status authenticates source", Run(apiStatus, otherKey), "not_found");
            Expect("entry status gives owned result", Run(apiStatus, key), "submitted");
            Expect("entry replay made exactly one submit", authFake.Invocations, 1);

            var mcpCalls = 0;
            var mcp = new McpEndpoint(raw =>
            {
                mcpCalls++;
                return new(Run(raw, key));
            });
            string Frame(string method, object? parameters = null, int id = 42) =>
                JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = parameters });
            var tool = new { name = "call_me", arguments = new { request_id = apiId,
                expires_at = expiry, reason_code = "build_complete" } };
            Expect("MCP blocks calls before initialization", mcp.Receive(Frame("tools/call", tool))!.Contains("-32002"), true);
            Expect("MCP initialize negotiates supported version", mcp.Receive(Frame("initialize",
                new { protocolVersion = "2025-06-18" }))!.Contains("2025-06-18"), true);
            Expect("MCP waits for initialized notification", mcp.Receive(Frame("tools/call", tool))!.Contains("-32002"), true);
            Expect("MCP does not reply to notification", mcp.Receive("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}") is null, true);
            Expect("MCP lists known tools", mcp.Receive(Frame("tools/list"))!.Contains("call_status"), true);
            Expect("MCP tool call reaches real request parser", mcp.Receive(Frame("tools/call", tool))!.Contains("submitted"), true);
            Expect("MCP no duplicate call on replay", authFake.Invocations, 1);
            Expect("MCP exactly one request reached policy", mcpCalls, 1);
            Expect("MCP rejects arbitrary destinations", mcp.Receive(Frame("tools/call",
                new { name = "call_me", arguments = new { request_id = apiId, target = "all" } }))!.Contains("-32602"), true);
            Expect("MCP rejected extras don't reach policy", mcpCalls, 1);
            var asNotification = JsonSerializer.Serialize(new { jsonrpc = "2.0", method = "tools/call", @params = tool });
            Expect("MCP tool notification is never sent", mcp.Receive(asNotification) is null && mcpCalls == 1, true);

            // Explicitly bind IPv4 loopback only, no persistent service.
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var fakeResponse = Task.Run(async () =>
                {
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    using var tcp = await listener.AcceptTcpClientAsync(deadline.Token);
                    using var network = tcp.GetStream();
                    using var reader = new StreamReader(network, new UTF8Encoding(false), leaveOpen: true);
                    var first = await reader.ReadLineAsync(deadline.Token);
                    var authenticated = false;
                    string? header;
                    while (!string.IsNullOrEmpty(header = await reader.ReadLineAsync(deadline.Token)))
                        if (header.Equals("Authorization: Bearer fixture-token", StringComparison.OrdinalIgnoreCase))
                            authenticated = true;
                    var body = new StringBuilder();
                    var next = new char[1];
                    while (body.Length < 4096 && await reader.ReadAsync(next.AsMemory(), deadline.Token) == 1)
                    {
                        body.Append(next[0]);
                        if (next[0] == '}') break;
                    }
                    using var parsed = JsonDocument.Parse(body.ToString());
                    var correctDevice = parsed.RootElement.GetProperty("device").GetString() == "fixture-device";
                    var json = "{\"status\":\"no_answer\",\"call_id\":\"fixture\"}";
                    byte[] response = Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: " +
                        Encoding.UTF8.GetByteCount(json) + "\r\nConnection: close\r\n\r\n" + json);
                    // Let the runtime finish the request body before closing the mock connection.
                    // The fixture only checks routing and synthetic auth here; JSON body is independently asserted above.
                    await network.WriteAsync(response, deadline.Token);
                    return first == "POST /v1/calls HTTP/1.1" && authenticated && correctDevice;
                });
                var local = cfg with { BridgePort = port };
                var localPath = Path.Combine(folder.FullName, "loopback.json");
                string RunLocal() => EntryPoint.Handle(apiCall, key, () => local, localPath,
                    d => new HermesTransport(d.BridgePort, d.DeviceId, d.RingToken), () => now, TimeZoneInfo.Utc).Status;
                Expect("entire entry point to isolated loopback", RunLocal(), "no_answer");
                Expect("loopback bridge got correct method/path/auth", fakeResponse.GetAwaiter().GetResult(), true);
                Expect("loopback replay returns without another connection", RunLocal(), "no_answer");
                Expect("loopback replay created no pending connection", listener.Pending(), false);
            }
            finally { listener.Stop(); }
            return 0;
        }
        finally { folder.Delete(recursive: true); }
    }
}

internal sealed class FixtureHttp(HttpStatusCode status, string json, bool timeout = false) : HttpMessageHandler
{
    internal int Invocations { get; private set; }
    internal string Endpoint { get; private set; } = "";
    internal HttpMethod Method { get; private set; } = HttpMethod.Get;
    internal string Body { get; private set; } = "";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Invocations++;
        Endpoint = request.RequestUri!.AbsoluteUri;
        Method = request.Method;
        if (timeout) await Task.Delay(Timeout.InfiniteTimeSpan, token);
        Body = await request.Content!.ReadAsStringAsync(token);
        return new(status) { Content = new StringContent(json) };
    }
}
