using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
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
            var fake = new FakeTransport(TransportResult.Submitted);
            var now = new DateTimeOffset(2026, 1, 1, 23, 30, 0, TimeSpan.Zero);
            var policy = new Policy(new HashSet<string> { "dot" }, false, null, null,
                TimeZoneInfo.Utc, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(60));
            var gateway = new Gateway(Path.Combine(dir.FullName, "ledger.json"), () => policy, fake, () => now);

            string Dispatch(string source, string payload)
            {
                if (!Guid.TryParse(payload, out var id) || id == Guid.Empty)
                    return EntryPoint.Format(new("blocked"));
                return EntryPoint.Format(gateway.Call(new(source), new(id, "build_complete", now.AddMinutes(1))));
            }

            Console.WriteLine("READY");
            Console.Out.Flush();
            for (int i = 0; i < (blockPeer ? 1 : 4); i++)
                broker.ServeOne(Dispatch, deadline.Token).GetAwaiter().GetResult();
            Console.WriteLine(fake.Invocations);
            return 0;
        }
        finally { dir.Delete(recursive: true); }
    }

    internal static void Verify()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var requestId = Guid.NewGuid().ToString("D");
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

                string Request()
                {
                    using var pipe = Connect();
                    PipeFrame.Write(pipe, requestId, deadline.Token).GetAwaiter().GetResult();
                    var output = PipeFrame.Read(pipe, deadline.Token).GetAwaiter().GetResult();
                    pipe.WriteByte(1);
                    using var json = JsonDocument.Parse(output);
                    return json.RootElement.GetProperty("status").GetString()!;
                }

                var expected = deny ? "blocked" : "submitted";
                if (Request() != expected || (!deny && Request() != expected))
                    throw new InvalidOperationException("Unexpected synthetic broker result.");
                if (Read() != (deny ? "0" : "1"))
                    throw new InvalidOperationException("Broker dispatched a blocked or repeated operation.");
                child.WaitForExitAsync(deadline.Token).GetAwaiter().GetResult();
                if (child.ExitCode != 0) throw new InvalidOperationException("Broker fixture returned failure.");
                Console.WriteLine(deny ? "PASS peer SID excluded: blocked and zero dispatch" :
                    "PASS cross-process authenticated pipe replay: exactly one fake dispatch");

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
