using System.Text.Json;
using System.Net;
using AgentCall;

if (args is not ["--self-test"])
{
    Console.Error.WriteLine("Usage: dotnet run --project gateway/AgentCall.Simulator -- --self-test");
    Console.Error.WriteLine("Fixture only; no real dispatch, listeners, or credentials.");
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
