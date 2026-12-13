using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace DeepCarve.Licensing.Helper
{
    /// <summary>
    /// DeepCarveLicenseHelper.exe --waitpid &lt;CorelDRAW&gt; --license &lt;folder&gt; --remove &lt;add-on folder&gt;
    /// DeepCarveLicenseHelper.exe --waitpid &lt;CorelDRAW&gt; --license &lt;folder&gt; --restore &lt;add-on folder&gt; &lt;download&gt; &lt;sha256&gt;
    /// Waits (up to 24 hours) until that CorelDRAW and every CorelDRAW and DeepCarve Files are closed, then does the one
    /// thing and writes what happened to license.log in the license folder. No window.
    /// </summary>
    internal static class Program
    {
        private static string _log;

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                int pid = 0;
                string license = null, verb = null, addon = null, file = null, sha = null;
                for (int i = 0; i < args.Length; i++)
                {
                    switch (args[i])
                    {
                        case "--waitpid": int.TryParse(Next(args, ref i), out pid); break;
                        case "--license": license = Next(args, ref i); break;
                        case "--remove": verb = "remove"; addon = Next(args, ref i); break;
                        case "--restore": verb = "restore"; addon = Next(args, ref i); file = Next(args, ref i); sha = Next(args, ref i); break;
                    }
                }
                if (license == null || verb == null || addon == null) return 2;
                _log = Path.Combine(license, "license.log");
                Write(verb + ": waiting for CorelDRAW to close");
                if (!WaitClosed(pid, TimeSpan.FromHours(24))) { Write(verb + ": CorelDRAW stayed open for 24 hours; tried again at the next start"); return 1; }
                var config = RestoreConfig.Load(license);
                if (verb == "remove")
                {
                    var r = AddonFiles.Remove(addon, license, config, DateTime.UtcNow);
                    Write("remove: " + r.Removed + " files taken out" + (r.StillThere.Count > 0 ? ", " + r.StillThere.Count + " in use (tried again later)" : ""));
                }
                else
                {
                    var payload = DeepCarve.Shared.SetupPayload.FromSetupFile(file, sha);
                    var n = AddonFiles.Restore(addon, payload, license, config, DateTime.UtcNow);
                    Write("restore: " + n + " files put in place");
                    // the Full add-on needs no "Users: Modify" on its folder: taken away when this PC lets it (it usually needs
                    // administrator rights; else the next Full setup or Full update takes it away, review 2026-12-11)
                    var access = DeepCarve.Shared.AddonFolderAccess.RemoveUsersModify(addon);
                    Write(access == null ? "restore: the Users: Modify rule is off the add-on folder" : "restore: the add-on folder still lets Users change it until the next update (" + access + ")");
                    try { File.Delete(file); } catch { }
                }
                return 0;
            }
            catch (Exception ex) { Write("failed: " + ex.Message); return 1; }
            finally
            {
                // the temp copy this runs from is taken out by the next start's temp cleanup; nothing else is left
            }
        }

        private static string Next(string[] a, ref int i) => ++i < a.Length ? a[i] : null;

        private static bool WaitClosed(int pid, TimeSpan limit)
        {
            var until = DateTime.UtcNow + limit;
            try { if (pid > 0) using (var p = Process.GetProcessById(pid)) p.WaitForExit((int)limit.TotalMilliseconds); }
            catch (ArgumentException) { /* already closed */ }
            while (DateTime.UtcNow < until)
            {
                if (!Running("CorelDRW") && !Running("DeepCarveFiles")) { Thread.Sleep(2000); if (!Running("CorelDRW")) return true; }
                Thread.Sleep(5000);
            }
            return false;
        }

        private static bool Running(string name)
        {
            var ps = Process.GetProcessesByName(name);
            try { return ps.Any(); } finally { foreach (var p in ps) p.Dispose(); }
        }

        private static void Write(string line)
        {
            try { if (_log != null) { Directory.CreateDirectory(Path.GetDirectoryName(_log)); File.AppendAllText(_log, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ") + " helper " + line + Environment.NewLine); } }
            catch { }
        }
    }
}
