using System.Security.AccessControl;
using System.Security.Principal;

namespace HealthDataCollector.Web;

/// <summary>Legt Ordner an, die nur das eigene Benutzerkonto lesen darf.</summary>
internal static class PrivateDirectory
{
    public static void Ensure(string path)
    {
        if (Directory.Exists(path))
        {
            // Rechte eines bestehenden Ordners hat der Nutzer gesetzt.
            return;
        }

        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            return;
        }

        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        using var identity = WindowsIdentity.GetCurrent();
        SecurityIdentifier?[] allowed = [identity.User, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null)];
        foreach (var sid in allowed.OfType<SecurityIdentifier>())
        {
            security.AddAccessRule(new FileSystemAccessRule(
                sid,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
        }

        security.CreateDirectory(path);
    }
}
