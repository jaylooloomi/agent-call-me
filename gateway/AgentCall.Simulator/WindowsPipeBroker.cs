using System.Buffers.Binary;
using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AgentCall;

[SupportedOSPlatform("windows")]
internal sealed class WindowsPipeBroker : IDisposable
{
    private const int FileFlagOverlapped = 0x40000000;
    private const int FileFlagFirstPipeInstance = 0x00080000;
    private const int PipeAccessDuplex = 3;
    private const int PipeRejectRemoteClients = 8;
    private readonly NamedPipeServerStream server;
    private readonly IReadOnlyDictionary<SecurityIdentifier, string> owners;
    private static readonly TimeSpan FrameDeadline = TimeSpan.FromSeconds(2);

    internal WindowsPipeBroker(string name, IReadOnlyDictionary<SecurityIdentifier, string> authorized)
    {
        if (name.Length is < 8 or > 96 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new ArgumentException("Invalid pipe name.", nameof(name));
        if (authorized.Count == 0) throw new ArgumentException("No authorized peers.", nameof(authorized));
        owners = new Dictionary<SecurityIdentifier, string>(authorized);
        using var identity = WindowsIdentity.GetCurrent();
        var serverSid = identity.User ?? throw new InvalidOperationException("No broker identity.");
        // Harden the DACL, with the server identity and SYSTEM as admins of this pipe.
        // One persistent server handle with maxInstances=1 prevents additional same-name instances.
        var descriptor = "D:P(A;;GA;;;SY)(A;;GA;;;" + serverSid.Value + ")" +
            string.Concat(owners.Keys.Where(sid => sid != serverSid)
                .Select(sid => "(A;;GRGW;;;" + sid.Value + ")"));
        var handle = CreateLocalPipe(name, descriptor);
        try { server = new NamedPipeServerStream(PipeDirection.InOut, true, false, handle); }
        catch { handle.Dispose(); throw; }
    }

    internal async Task ServeOne(Func<string, string, string> dispatch, CancellationToken cancellation)
    {
        await server.WaitForConnectionAsync(cancellation);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(FrameDeadline);
        try
        {
            // Read once before RunAsClient so Windows associates impersonation with this message.
            var payload = await PipeFrame.Read(server, deadline.Token);
            SecurityIdentifier? caller = null;
            server.RunAsClient(() =>
            {
                using var identity = WindowsIdentity.GetCurrent(ifImpersonating: true);
                caller = identity?.User;
            });
            deadline.Token.ThrowIfCancellationRequested();
            var authorized = caller is not null && owners.TryGetValue(caller, out _);
            var response = authorized && caller is not null
                ? dispatch(owners[caller], payload)
                : EntryPoint.Format(new("blocked"));
            using var writeDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            writeDeadline.CancelAfter(FrameDeadline);
            await PipeFrame.Write(server, response, writeDeadline.Token);
            // Do not disconnect while the response is still queued in Windows' pipe buffer.
            var acknowledgement = new byte[1];
            await server.ReadExactlyAsync(acknowledgement, writeDeadline.Token);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or DecoderFallbackException or
            UnauthorizedAccessException or OperationCanceledException or Win32Exception)
        {
            // Invalid, oversized, slow, or disconnected clients are closed without dispatch/retry.
        }
        finally
        {
            try { server.Disconnect(); }
            catch (IOException) { }
        }
    }

    public void Dispose() => server.Dispose();

    private static SafePipeHandle CreateLocalPipe(string name, string descriptor)
    {
        if (!ConvertDescriptor(descriptor, 1, out var securityDescriptor, out _))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var attr = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                SecurityDescriptor = securityDescriptor
            };
            var handle = CreateNamedPipe(@"\\.\pipe\" + name,
                PipeAccessDuplex | FileFlagOverlapped | FileFlagFirstPipeInstance,
                PipeRejectRemoteClients, 1, 4096, 4096, 0, ref attr);
            if (handle.IsInvalid)
            {
                var error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new Win32Exception(error);
            }
            return handle;
        }
        finally { _ = LocalFree(securityDescriptor); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        internal int Length;
        internal IntPtr SecurityDescriptor;
        internal int InheritHandle;
    }

    [DllImport("advapi32.dll", EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW",
        CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ConvertDescriptor(string descriptor, uint revision, out IntPtr pointer, out uint size);

    [DllImport("kernel32.dll", EntryPoint = "CreateNamedPipeW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafePipeHandle CreateNamedPipe(string name, int open, int mode, int instances, int outSize,
        int inSize, int timeout, ref SecurityAttributes security);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr LocalFree(IntPtr memory);
}

internal static class PipeFrame
{
    internal const int MaxFrameBytes = 4096;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal static async Task<string> Read(Stream stream, CancellationToken cancellation)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, cancellation);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is <= 0 or > MaxFrameBytes) throw new InvalidDataException();
        var body = new byte[length];
        await stream.ReadExactlyAsync(body, cancellation);
        return Utf8.GetString(body);
    }

    internal static async Task Write(Stream stream, string payload, CancellationToken cancellation)
    {
        var count = Utf8.GetByteCount(payload);
        if (count is <= 0 or > MaxFrameBytes) throw new InvalidDataException();
        var frame = new byte[4 + count];
        BinaryPrimitives.WriteInt32LittleEndian(frame, count);
        _ = Utf8.GetBytes(payload, frame.AsSpan(4));
        await stream.WriteAsync(frame, cancellation);
        await stream.FlushAsync(cancellation);
    }
}
