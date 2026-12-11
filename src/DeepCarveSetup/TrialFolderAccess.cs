using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace DeepCarve.Setup
{
    /// <summary>
    /// The Trial edition only (called under DEEPCARVE_TRIAL; docs\Trial-Merge.md). Owner, 2026-12-11 ("Setup allows quiet removal"): setup, which
    /// runs with administrator rights, lets the Windows users of this PC change the add-on folder
    /// (&lt;CorelDRAW&gt;\Programs64\Addons\DeepCarve), so DeepCarve can take its working files out after the trial, and put
    /// them back after a sign-in, without the Windows "allow changes" box. Only that one folder; nothing above it.
    /// Honest limit: other programs run by a user of this PC could then change DeepCarve's files too.
    /// </summary>
    internal static class TrialFolderAccess
    {
        /// <summary>Adds "Users: Modify" (this folder, its sub-folders and files) to the add-on folder. Never throws.</summary>
        public static void Allow(string corel)
        {
            try
            {
                var dir = DeepCarve.Shared.SetupInstall.AddonTarget(DeepCarve.Shared.SetupInstall.Clean(corel));
                if (!Directory.Exists(dir)) return;
                var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
                var info = new DirectoryInfo(dir);
                var acl = info.GetAccessControl();
                acl.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.Modify,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                info.SetAccessControl(acl);
            }
            catch (Exception) { /* without it the removal only waits; the tools are locked either way */ }
        }
    }
}
