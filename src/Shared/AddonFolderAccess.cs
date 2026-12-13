using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace DeepCarve.Shared
{
    /// <summary>
    /// The one extra permission a setup may put on the add-on folder (&lt;CorelDRAW&gt;\Programs64\Addons\DeepCarve):
    /// "Users: Modify" (this folder, its sub-folders and files), so DeepCarve can change its own files without the Windows
    /// "allow changes" box (src\DeepCarveSetup says which setup adds it). Every other setup takes it away again
    /// (review, 2026-12-11): a PC that once had it must not keep running DeepCarve.dll, which CorelDRAW loads, from a
    /// folder any local user can write to. Only this one rule on this one folder; the rules inherited from Program Files
    /// stay as they are. Pure folder work, so the add-on's self-test (Tools\SetupFlowSelfTest.cs) checks it on a temp folder.
    /// </summary>
    internal static class AddonFolderAccess
    {
        private static SecurityIdentifier Users => new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

        /// <summary>The rule: Users, Modify, inherited by sub-folders and files, allowed.</summary>
        public static FileSystemAccessRule UsersModifyRule()
            => new FileSystemAccessRule(Users, FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                                        PropagationFlags.None, AccessControlType.Allow);

        /// <summary>True when the folder itself (not by inheritance) gives Users the right to change files.</summary>
        public static bool HasUsersModify(string dir)
        {
            if (!Directory.Exists(dir)) return false;
            var rules = new DirectoryInfo(dir).GetAccessControl().GetAccessRules(true, false, typeof(SecurityIdentifier));
            foreach (FileSystemAccessRule r in rules)
                if (r.AccessControlType == AccessControlType.Allow && Users.Equals(r.IdentityReference) &&
                    (r.FileSystemRights & (FileSystemRights.Write | FileSystemRights.Delete)) != 0) return true;
            return false;
        }

        /// <summary>
        /// Takes the rule off the folder when it is there. Needs the right to change the folder's permissions (setup runs
        /// with administrator rights). Null when the folder now has no such rule, else why not (never throws).
        /// </summary>
        public static string RemoveUsersModify(string dir)
        {
            try
            {
                if (!HasUsersModify(dir)) return null;
                var info = new DirectoryInfo(dir);
                var acl = info.GetAccessControl();
                acl.RemoveAccessRule(UsersModifyRule());
                info.SetAccessControl(acl);
                return HasUsersModify(dir) ? "the folder still lets Users change it" : null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }
    }
}
