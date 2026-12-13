using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

namespace DeepCarve.Setup
{
    /// <summary>
    /// The update mode (owner, 2026-12-09: "Ask, install on close"): DeepCarveSetup.exe /waitpid &lt;CorelDRAW&gt; /quiet
    /// /log "&lt;Documents&gt;\DeepCarve\Updates\update.log", started elevated by the add-on after the download was checked.
    /// No window. It waits until the user has closed CorelDRAW (it never closes it), backs up Addons\DeepCarve into
    /// Documents\DeepCarve\Updates\Backup, installs the new add-on files and puts the backup back if anything fails.
    /// Only the add-on folder changes: never the workspace, fonts, shortcuts, the shop setup, WebView2, the user's settings
    /// (%LOCALAPPDATA%\DeepCarveForCorel) or anything else in Documents\DeepCarve. Each step is one line of update.log.
    /// </summary>
    internal static class QuietUpdate
    {
        private static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan GiveUp = TimeSpan.FromHours(24);
        private static string _log;

        public static int Run(DeepCarve.Shared.UpdateArgs args)
        {
            _log = !string.IsNullOrWhiteSpace(args.Log) ? args.Log
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DeepCarve", "Updates", "update.log");
            var folder = Path.GetDirectoryName(Path.GetFullPath(_log));
            var cancelFlag = Path.Combine(folder, "cancel.flag");
            var pendingFile = Path.Combine(folder, "pending.json");
            var ver = OwnVersion();
            try
            {
                Directory.CreateDirectory(folder);
                Write("start " + ver + " waitpid=" + args.WaitPid);
                Installer.RequirePayloadHash = true;
                Installer.CheckPayload();

                // 1-3. CorelDRAW (the process that started us) closes first; then no CorelDRAW or DeepCarve Files at all
                var started = DateTime.UtcNow;
                Process corel = null;
                try
                {
                    var p = Process.GetProcessById(args.WaitPid);
                    if (string.Equals(p.ProcessName, "CorelDRW", StringComparison.OrdinalIgnoreCase)) corel = p; else p.Dispose();
                }
                catch { /* already gone */ }
                if (corel != null)
                {
                    using (corel)
                    {
                        while (!corel.WaitForExit((int)Poll.TotalMilliseconds))
                        {
                            if (File.Exists(cancelFlag)) return Cancelled(cancelFlag, pendingFile);
                            if (DateTime.UtcNow - started > GiveUp) { Write("gave up: CorelDRAW still open"); return 1; }
                        }
                    }
                }
                while (true)
                {
                    if (File.Exists(cancelFlag)) return Cancelled(cancelFlag, pendingFile);
                    if (!Installer.CorelRunning() && !Installer.FilesRunning()) break;
                    if (DateTime.UtcNow - started > GiveUp) { Write("gave up: CorelDRAW still open"); return 1; }
                    Thread.Sleep(Poll);
                }
                // one last look: the user may have cancelled just as CorelDRAW closed
                if (File.Exists(cancelFlag)) return Cancelled(cancelFlag, pendingFile);
                Write("CorelDRAW closed");
            }
            catch (Exception ex)
            {
                Write("error: " + ex.Message);   // nothing was changed yet
                return 1;
            }

            // Windows is shutting down or signing out (CorelDRAW was closed by it): Windows may stop this program at any
            // moment, which would leave the add-on half copied, so nothing is touched. The add-on offers the update
            // again the next time CorelDRAW opens (owner, 2026-12-09: never lose a working add-on).
            if (ShuttingDown()) { Write("postponed: Windows is shutting down"); return 1; }

            // 4-8. back up, install, put the backup back on any failure
            string target = null, backup = null;
            bool backupOk = false;   // only a finished backup may ever be copied over the add-on
            try
            {
                var corelDir = Installer.FindCorel();
                if (corelDir == null) throw new InvalidOperationException("CorelDRAW 2026 was not found");
                target = Path.Combine(Installer.AddonsDir(corelDir), Installer.AddonFolder);
                if (Directory.Exists(target))
                {
                    // the backup is never under Addons: CorelDRAW would load a second CorelDrw.addon from it
                    var oldVer = InstalledVersion(target);
                    var backups = Path.Combine(folder, "Backup");
                    backup = Path.Combine(backups, Safe(oldVer));
                    if (Directory.Exists(backup)) Directory.Delete(backup, true);
                    int n = CopyTree(target, backup);
                    int inTarget = Directory.GetFiles(target, "*", SearchOption.AllDirectories).Length;
                    if (n != inTarget) throw new InvalidOperationException("the backup holds " + n + " of " + inTarget + " files");
                    backupOk = true;
                    // only the newest backup is kept
                    foreach (var other in Directory.GetDirectories(backups))
                        if (!string.Equals(Path.GetFullPath(other).TrimEnd('\\'), Path.GetFullPath(backup).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                            try { Directory.Delete(other, true); } catch { /* an old backup left does no harm */ }
                    Write("backup ok " + n + " files");
                }
                else Write("backup: no add-on installed before");
                Directory.CreateDirectory(target);

                // a last look just before the first add-on file changes
                if (ShuttingDown()) { Write("postponed: Windows is shutting down"); return 1; }
                if (Installer.CorelRunning() || Installer.FilesRunning()) { Write("postponed: CorelDRAW was opened again"); return 1; }

                var written = new List<string>();
                int copied = Installer.Extract(Installer.AddonFolder + "/", target, written);
                if (copied == 0) throw new InvalidOperationException("this setup holds no add-on files");
                var stillThere = new List<string>();
                try { Installer.RemoveOldFiles(target, written, stillThere); } catch { /* the new files are in */ }
                try { Installer.WriteInstalledList(target, written.Concat(stillThere)); } catch { /* the next setup then removes nothing */ }
                Write("copied " + copied + " files");
#if DEEPCARVE_TRIAL
                TrialFolderAccess.Allow(corelDir);   // the Trial edition only: quiet removal after the trial (docs\Trial-Merge.md)
#else
                // a PC that once had the Trial: the Full add-on never runs from a folder every user can change
                var access = DeepCarve.Shared.AddonFolderAccess.RemoveUsersModify(target);
                if (access != null) Write("note: the add-on folder still lets Users change it: " + access);
#endif
                if (Installer.WebView2Version() == null) Write("WebView2 missing");
            }
            catch (Exception ex)
            {
                if (target == null || !backupOk)
                {
                    // the add-on folder was not changed (the failure came before or during the backup)
                    Write("error: " + ex.Message + " (the add-on was not changed)");
                }
                else if (Installer.ExtractRolledBack)
                {
                    // Extract already put each file back as it was: the old add-on is whole, nothing more to do
                    Write("restored backup after error: " + ex.Message);
                }
                else if (Installer.CorelRunning() || Installer.FilesRunning())
                {
                    // CorelDRAW holds the add-on's files: copying over them now would leave it half one version
                    Write("error: the backup could not be put back (CorelDRAW was opened again) after: " + ex.Message + ". The old files are in " + backup + ".");
                }
                else
                {
                    try
                    {
                        // file by file over the add-on (never deleting the folder first: a locked file would leave it half gone)
                        CopyTree(backup, target);
                        Write("restored backup after error: " + ex.Message);
                    }
                    catch (Exception again)
                    {
                        Write("error: the backup could not be put back (" + again.Message + ") after: " + ex.Message + ". The old files are in " + backup + ".");
                    }
                }
                return 1;
            }

            Write("done " + ver);
            try { if (File.Exists(pendingFile)) File.Delete(pendingFile); } catch { /* the add-on clears it too */ }
            return 0;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        /// <summary>Windows is shutting down or the user is signing out (SM_SHUTTINGDOWN).</summary>
        private static bool ShuttingDown()
        {
            try { return GetSystemMetrics(0x2000) != 0; } catch { return false; }
        }

        private static int Cancelled(string cancelFlag, string pendingFile)
        {
            Write("cancelled");
            try { File.Delete(cancelFlag); } catch { }
            try { File.Delete(pendingFile); } catch { }
            return 0;
        }

        private static void Write(string line)
        {
            try { File.AppendAllText(_log, DateTime.Now.ToString("s") + "  " + line + Environment.NewLine, new UTF8Encoding(false)); }
            catch { /* nothing else to tell */ }
        }

        private static string OwnVersion()
        {
            var v = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                    ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "unknown";
            int plus = v.IndexOf('+');
            return plus > 0 ? v.Substring(0, plus) : v;
        }

        /// <summary>The version of the installed DeepCarve.dll ("0.1.2"), or "previous".</summary>
        private static string InstalledVersion(string target)
        {
            try
            {
                var dll = Path.Combine(target, "DeepCarve.dll");
                if (!File.Exists(dll)) return "previous";
                var v = FileVersionInfo.GetVersionInfo(dll).ProductVersion ?? "";
                int plus = v.IndexOf('+');
                if (plus > 0) v = v.Substring(0, plus);
                return string.IsNullOrWhiteSpace(v) ? "previous" : v.Trim();
            }
            catch { return "previous"; }
        }

        private static string Safe(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }

        /// <summary>Copies every file of <paramref name="from"/> into <paramref name="to"/>; returns how many.</summary>
        private static int CopyTree(string from, string to)
        {
            int n = 0;
            var root = Path.GetFullPath(from).TrimEnd('\\') + "\\";
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                var dest = Path.Combine(to, f.Substring(root.Length));
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(f, dest, true);
                n++;
            }
            return n;
        }
    }
}
