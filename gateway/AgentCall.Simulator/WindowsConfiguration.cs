using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace AgentCall;

[SupportedOSPlatform("windows")]
internal sealed class WindowsConfiguration
{
    internal string DirectoryPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentCallGateway");
    internal string Ledger => Path.Combine(DirectoryPath, "ledger.json");

    internal Deployment Load()
    {
        var folder = new DirectoryInfo(DirectoryPath);
        VerifyAttributes(folder);
        VerifyAcl(folder.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner));
        var file = new FileInfo(Path.Combine(DirectoryPath, "deployment.json"));
        VerifyAttributes(file);
        VerifyAcl(file.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner));
        using var stream = file.OpenRead();
        if (stream.Length is <= 0 or > 8192) throw new InvalidDataException();
        using var reader = new StreamReader(stream);
        return EntryPoint.ParseConfig(reader.ReadToEnd());
    }

    internal static void VerifyAttributes(FileSystemInfo item)
    {
        if (!item.Exists || (item.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException();
    }

    internal static void VerifyAcl(FileSystemSecurity acl, bool requireProtected = true)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User ?? throw new InvalidDataException();
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        if (!sid.Equals(acl.GetOwner(typeof(SecurityIdentifier))) || (requireProtected && !acl.AreAccessRulesProtected))
            throw new InvalidDataException();

        foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            if (rule.AccessControlType == AccessControlType.Allow &&
                !rule.IdentityReference.Equals(sid) && !rule.IdentityReference.Equals(system) &&
                !rule.IdentityReference.Equals(administrators))
                throw new InvalidDataException();
    }
}
