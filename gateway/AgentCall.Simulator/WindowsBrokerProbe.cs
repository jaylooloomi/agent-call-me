using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace AgentCall;

[SupportedOSPlatform("windows")]
internal static class WindowsBrokerProbe
{
    internal static int Run(string expectedSid) =>
        Execute(expectedSid, Guid.NewGuid(), null, probe: true);

    internal static int CallOnce(string expectedSid)
    {
        var id = Guid.NewGuid();
        Console.WriteLine($"request_id={id:D}");
        Console.Out.Flush(); // Preserve the ID before sending, even if the outcome is unknown.
        return Execute(expectedSid, id, DateTimeOffset.UtcNow.AddSeconds(90));
    }

    internal static int Status(string expectedSid, string value) =>
        Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty ? Execute(expectedSid, id, null) : 2;

    private static int Execute(string expectedSid, Guid id, DateTimeOffset? expiry, bool probe = false)
    {
        try
        {
            var reply = Exchange(expectedSid, WindowsBrokerService.Pipe, id, expiry);
            if (probe && reply != "not_found") throw new InvalidDataException();
            Console.WriteLine(probe ? "broker_status_verified_no_call" : reply);
            return reply is "delivery_unknown" or "unavailable" or "blocked" or "expired" or "conflict" or "rate_limited" ? 1 : 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            ArgumentException or InvalidDataException or Win32Exception or JsonException or
            InvalidOperationException or KeyNotFoundException or OperationCanceledException or TimeoutException)
        {
            // Once the call command has started, never assume transport failure means no dial.
            Console.Error.WriteLine(expiry.HasValue ? "delivery_unknown; check status using the printed request ID; do not retry" : "broker_probe_unavailable");
            return 1;
        }
    }

    internal static string Exchange(string expectedSid, string pipeName, Guid id, DateTimeOffset? expiry)
    {
        var expected = new SecurityIdentifier(expectedSid);
        using var self = WindowsIdentity.GetCurrent();
        if (!expected.IsAccountSid() || expected.Value != expectedSid || self.User is not SecurityIdentifier user ||
            expected.Equals(user) || id == Guid.Empty) throw new InvalidDataException();
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        pipe.Connect(5_000);
        if (!expected.Equals(GetOwner(pipe.SafePipeHandle))) throw new UnauthorizedAccessException();
        using var deadline = new CancellationTokenSource(expiry.HasValue ? TimeSpan.FromSeconds(55) : TimeSpan.FromSeconds(5));
        var payload = expiry is DateTimeOffset expiresAt
            ? JsonSerializer.Serialize(new { operation = "call_me", request_id = id, expires_at = expiresAt, reason_code = "review_needed" })
            : JsonSerializer.Serialize(new { operation = "status", request_id = id });
        PipeFrame.Write(pipe, payload, deadline.Token).GetAwaiter().GetResult();
        var raw = PipeFrame.Read(pipe, deadline.Token).GetAwaiter().GetResult();
        pipe.WriteByte(1);
        using var result = JsonDocument.Parse(raw);
        var reply = result.RootElement.GetProperty("status").GetString();
        return reply switch
        {
            "not_found" or "submitted" or "answered" or "declined" or "no_answer" or "delivery_unknown"
            or "unavailable" or "blocked" or "expired" or "conflict" or "rate_limited" => reply,
            _ => throw new InvalidDataException()
        };
    }

    private static SecurityIdentifier GetOwner(SafePipeHandle pipe)
    {
        const int kernelObject = 6;
        const int ownerSecurityInformation = 1;
        var code = GetSecurityInfo(pipe, kernelObject, ownerSecurityInformation,
            out var owner, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var descriptor);
        try
        {
            if (code != 0) throw new Win32Exception((int)code);
            if (owner == IntPtr.Zero) throw new InvalidDataException();
            return new SecurityIdentifier(owner);
        }
        finally { if (descriptor != IntPtr.Zero) _ = LocalFree(descriptor); }
    }

    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern uint GetSecurityInfo(SafePipeHandle handle, int objectType, int securityInfo,
        out IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl, out IntPtr descriptor);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr LocalFree(IntPtr memory);
}
