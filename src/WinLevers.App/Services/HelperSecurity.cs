using System.Security.AccessControl;
using System.Security.Principal;
using WinLevers.Data.Elevation;

namespace WinLevers.App.Services;

/// <summary>The Windows checks the administrator helpers make before they act.</summary>
/// <remarks>
/// The helper is this app's own exe, started elevated after a UAC prompt.
/// Three things keep that from being a way in: the exe and its DLLs must be
/// where only administrators (or the approving account itself) can change
/// them; a policy for the user's own account is only written when the plan
/// came from that account; and the administrator sees the list of changes in
/// a window of the elevated process and approves it there.
/// </remarks>
internal static class HelperSecurity
{
    private const FileSystemRights WriteRights =
        FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteExtendedAttributes
        | FileSystemRights.WriteAttributes | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles
        | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

    // GENERIC_WRITE and GENERIC_ALL, which an ACE can carry instead of the
    // specific rights.
    private const int GenericWriteOrAll = 0x40000000 | 0x10000000;

    /// <summary>The checks, for both helpers.</summary>
    public static HelperChecks Checks { get; } = new()
    {
        FolderProblem = FolderProblem,
        FromThisAccount = FromThisAccount,
        Confirm = Confirm,
    };

    /// <summary>Why this copy of the app must not run as an administrator, or null when it may.</summary>
    /// <remarks>
    /// The folder may be changed by SYSTEM, Administrators, TrustedInstaller,
    /// and the account running the app, whose own copy it is. Anyone else
    /// being able to write there (another user, Everyone, Users) would let
    /// them swap a DLL the administrator then runs. A Debug build skips this,
    /// so a developer can test from a working copy; a release never does.
    /// </remarks>
    public static string? FolderProblem()
    {
#if DEBUG
        return null;
#else
        try
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            var security = folder.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
            using var identity = WindowsIdentity.GetCurrent();
            var me = identity.User;

            if (security.GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner && !Trusted(owner, me))
            {
                return Refusal(folder.FullName, owner);
            }

            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType != AccessControlType.Allow
                    || rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)
                    || rule.IdentityReference is not SecurityIdentifier sid
                    || Trusted(sid, me))
                {
                    continue;
                }

                if ((rule.FileSystemRights & WriteRights) != 0 || ((int)rule.FileSystemRights & GenericWriteOrAll) != 0)
                {
                    return Refusal(folder.FullName, sid);
                }
            }

            return null;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or InvalidOperationException or SystemException)
        {
            return $"WinLevers could not check who can change its folder ({exception.Message.Trim()}), so it does not make machine-wide changes from there.";
        }
#endif
    }

    /// <summary>Whether the open plan file is owned by this process's account.</summary>
    /// <remarks>
    /// A file a process creates is owned by its user even without elevation,
    /// and elevation keeps the account's SID, so the two match exactly when
    /// the person who asked is the person who approved. Anything unreadable
    /// is a no.
    /// </remarks>
    public static bool FromThisAccount(FileStream plan)
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var owner = plan.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
            return owner is not null && identity.User is not null && owner.Equals(identity.User);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or InvalidOperationException or IOException or IdentityNotMappedException)
        {
            return false;
        }
    }

    /// <summary>Shows the list in a message box of the elevated process and says whether OK was chosen.</summary>
    /// <remarks>
    /// A plain Windows message box: it needs no window of the app's, and as
    /// part of an elevated process it cannot be clicked by programs running
    /// as an ordinary user. Cancel is the default button.
    /// </remarks>
    public static bool Confirm(string heading, IReadOnlyList<string> lines)
    {
        var text = $"{heading}{Environment.NewLine}{Environment.NewLine}"
            + string.Join(Environment.NewLine, lines.Select(l => $"• {l}"))
            + $"{Environment.NewLine}{Environment.NewLine}Continue only if you asked for this in WinLevers just now.";

        return WinLevers.Windows.Elevation.NativeDialogs.OkCancelWarning(text, "WinLevers: administrator approval");
    }

    private static bool Trusted(SecurityIdentifier sid, SecurityIdentifier? me) =>
        sid.IsWellKnown(WellKnownSidType.LocalSystemSid)
        || sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
        || sid.Value.StartsWith("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", StringComparison.Ordinal)
        || (me is not null && sid.Equals(me));

    private static string Refusal(string folder, SecurityIdentifier who)
    {
        string name;

        try
        {
            name = who.Translate(typeof(NTAccount)).Value;
        }
        catch (IdentityNotMappedException)
        {
            name = who.Value;
        }

        return $"WinLevers is running from {folder}, which {name} can change. Making machine-wide changes from there would let them run code as an administrator, so WinLevers does not. Install WinLevers (it goes to Program Files) to make machine-wide changes.";
    }

}
