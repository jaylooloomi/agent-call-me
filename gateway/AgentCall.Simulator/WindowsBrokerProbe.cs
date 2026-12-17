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
    // This command only asks about a fresh random UUID. It has no call operation.
    internal static int Run(string expectedSid)
    {
        try
        {
            var expected = new SecurityIdentifier(expectedSid);
            using var self = WindowsIdentity.GetCurrent();
            if (!expected.IsAccountSid() || expected.Value != expectedSid || self.User is not SecurityIdentifier user || expected.Equals(user))
                throw new InvalidDataException();
            using var pipe = new NamedPipeClientStream(".", WindowsBrokerService.Pipe,
                PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            pipe.Connect(5_000);
            if (!expected.Equals(GetOwner(pipe.SafePipeHandle)))
                throw new UnauthorizedAccessException();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var status = JsonSerializer.Serialize(new { operation = "status", request_id = Guid.NewGuid() });
            PipeFrame.Write(pipe, status, deadline.Token).GetAwaiter().GetResult();
            var raw = PipeFrame.Read(pipe, deadline.Token).GetAwaiter().GetResult();
            pipe.WriteByte(1);
            using var result = JsonDocument.Parse(raw);
            if (!result.RootElement.TryGetProperty("status", out var reply) || reply.GetString() != "not_found")
                throw new InvalidDataException();
            Console.WriteLine("broker_status_verified_no_call");
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            ArgumentException or InvalidDataException or Win32Exception or JsonException or
            InvalidOperationException or OperationCanceledException or TimeoutException)
        {
            Console.Error.WriteLine("broker_probe_unavailable");
            return 1;
        }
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
