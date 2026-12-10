using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace DeepCarve.Setup
{
    /// <summary>
    /// The shop setup file (*.dcsetup) that comes with the company download from the DeepCarve site: all
    /// of the shop's settings in one file. Setup applies it for the Windows user who runs setup, after the
    /// add-on is installed, the same way Settings > Load shop setup does in CorelDRAW (a dated backup of
    /// the settings first, then the values in the file win and settings not in the file are kept). The
    /// reading, checking, backup and merge are the add-on's own code (src\Shared\ShopSetupFile.cs, linked
    /// into this program), so setup and the add-on always behave the same. This is the only class in setup
    /// that calls it.
    /// </summary>
    internal sealed class ShopSetupStep
    {
        private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

        /// <summary>The file, as found next to setup or given on the command line.</summary>
        public string FilePath { get; private set; }
        public string FileName => Path.GetFileName(FilePath ?? "");
        /// <summary>Plain words when the file can't be used (null when it can).</summary>
        public string Problem { get; private set; }
        /// <summary>Several shop setup files were next to setup; the one named "DeepCarve shop setup.dcsetup" (else the
        /// newest) is offered, and it is not ticked by itself (the person picks it on purpose).</summary>
        public int Others { get; private set; }
        /// <summary>The file was named on setup's command line (it is then ticked even when others are there).</summary>
        public bool Named { get; private set; }
        /// <summary>After <see cref="Apply"/>: what was applied and left out, in plain words (from the shared code).</summary>
        public string AppliedText { get; private set; } = "";
        /// <summary>After <see cref="Apply"/>: a note when the shop settings folder already holds settings that every PC
        /// uses (they win over the values setup wrote for this user), or "".</summary>
        public string ShopFolderNote { get; private set; } = "";
        /// <summary>What the file holds, in plain words (from the shared code).</summary>
        public string Summary { get; private set; } = "";
        /// <summary>The date the shop setup was saved, as words ("December 6, 2026"), or "".</summary>
        public string SavedText { get; private set; } = "";
        public bool Ready => Problem == null;

#if SHOP_SETUP
        private DeepCarve.Shared.ShopSetup _setup;
#endif

        /// <summary>
        /// The shop setup file to apply: one given on the command line, else a *.dcsetup beside this
        /// program (the newest, when there are several). Null when there is none.
        /// </summary>
        public static ShopSetupStep Find(string[] args)
        {
            string path = null;
            int others = 0;
            bool named = false;
            foreach (var a in args ?? new string[0])
            {
                var p = (a ?? "").Trim().Trim('"');
                if (p.Length == 0 || p.StartsWith("--")) continue;
                if (!p.EndsWith(".dcsetup", StringComparison.OrdinalIgnoreCase)) continue;
                try { p = Path.GetFullPath(p); } catch { continue; }
                path = p;
                named = true;
                break;
            }
            if (path == null)
            {
                try
                {
                    var dir = Path.GetDirectoryName(Application.ExecutablePath);
                    var found = new DirectoryInfo(dir).GetFiles("*.dcsetup")
                        .Where(f => f.Extension.Equals(".dcsetup", StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(f => f.LastWriteTimeUtc).ToList();
                    if (found.Count == 0) return null;
                    // the file the DeepCarve site names so wins over other (older or unrelated) ones
                    var pick = found.FirstOrDefault(f => f.Name.Equals("DeepCarve shop setup.dcsetup", StringComparison.OrdinalIgnoreCase)) ?? found[0];
                    path = pick.FullName;
                    others = found.Count - 1;
                }
                catch { return null; }   // a folder that can't be listed: no shop setup
            }
            var step = new ShopSetupStep { FilePath = path, Others = others, Named = named };
            step.Load();
            return step;
        }

        private void Load()
        {
            if (!File.Exists(FilePath)) { Problem = "The file was not found."; return; }
#if SHOP_SETUP
            try
            {
                _setup = DeepCarve.Shared.ShopSetupFile.Read(FilePath, out var error);
                if (_setup == null) { Problem = string.IsNullOrWhiteSpace(error) ? "It is not a DeepCarve shop setup." : error; return; }
                Summary = _setup.Summary ?? "";
                SavedText = _setup.Saved == default(DateTime) ? "" : _setup.Saved.ToLocalTime().ToString("MMMM d, yyyy", Us);
            }
            catch (Exception ex)
            {
                _setup = null;
                Problem = "It could not be read. " + Plain(ex);
            }
#else
            Problem = "This setup program was built without shop setup support.";
#endif
        }

        /// <summary>
        /// Applies the shop setup for the Windows user running setup: backup first, then the merge.
        /// Returns where the settings from before were saved (or null when there were none yet).
        /// Throws with a plain message when it could not be applied.
        /// </summary>
        public string Apply()
        {
            if (!Ready) throw new InvalidOperationException(Problem);
#if SHOP_SETUP
            var targets = DeepCarve.Shared.ShopSetupTargets.ForCurrentUser();
            var r = DeepCarve.Shared.ShopSetupFile.Apply(_setup, targets, DateTime.Now);
            AppliedText = r.Text ?? "";
            ShopFolderNote = ShopFolderWins(targets);
            return r.BackupFolder;
#else
            throw new InvalidOperationException(Problem);
#endif
        }

#if SHOP_SETUP
        // setup writes this user's own settings only; when the shop settings folder already has a settings file, the
        // values in it win on every PC (CorelDRAW reads them from there): say how many
        private static string ShopFolderWins(DeepCarve.Shared.ShopSetupTargets t)
        {
            try
            {
                var shop = (string)(t.Tools.Get("shop.folder") as Newtonsoft.Json.Linq.JValue);
                if (string.IsNullOrWhiteSpace(shop)) return "";
                shop = Environment.ExpandEnvironmentVariables(shop.Trim().Trim('"'));
                var look = System.Threading.Tasks.Task.Run(() =>
                {
                    var f = Path.Combine(shop, "DeepCarve shop settings.json");
                    if (!File.Exists(f) || new FileInfo(f).Length > DeepCarve.Shared.ShopSetupFile.MaxBytes) return -1;
                    var o = DeepCarve.Shared.ShopSetupFile.ParseJson(File.ReadAllText(f)) as Newtonsoft.Json.Linq.JObject;
                    return o == null ? -1 : o.Properties().Count(p => p.Value != null && p.Value.Type != Newtonsoft.Json.Linq.JTokenType.Null);
                });
                if (!look.Wait(3000)) return "The shop settings folder can't be reached now; CorelDRAW uses the settings in it once it can.";
                int n = look.Result;
                return n > 0 ? n + (n == 1 ? " setting comes" : " settings come") + " from the shop settings folder, which every PC of the shop uses." : "";
            }
            catch { return ""; }
        }
#endif

        private static string Plain(Exception ex) => (ex.InnerException ?? ex).Message;
    }

    /// <summary>
    /// The shared shop setup code reads JSON with Newtonsoft.Json, which the add-on ships. Setup is one
    /// file, so it takes that DLL (and any other the shared code needs) from the add-on files it carries.
    /// The small setup from the website carries no add-on files: the few DLLs it needs before the download (Newtonsoft.Json
    /// and WebView2 for the sign-in window) are inside it as resources named "lib.&lt;file&gt;" (DeepCarveSetup.csproj),
    /// and those are looked at first.
    /// </summary>
    internal static class PayloadAssemblies
    {
        private static readonly Dictionary<string, Assembly> Loaded = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        public static void Hook() => AppDomain.CurrentDomain.AssemblyResolve += Resolve;

        /// <summary>A file built into the small setup ("Newtonsoft.Json.dll", "WebView2Loader.dll"), or null.</summary>
        public static byte[] Library(string file)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("lib." + file))
            {
                if (s == null) return null;
                using (var m = new MemoryStream())
                {
                    s.CopyTo(m);
                    return m.ToArray();
                }
            }
        }

        private static Assembly Resolve(object sender, ResolveEventArgs e)
        {
            string name;
            try { name = new AssemblyName(e.Name).Name; } catch { return null; }
            if (string.IsNullOrEmpty(name) || name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) return null;
            lock (Loaded)
            {
                if (Loaded.TryGetValue(name, out var done)) return done;
                Assembly asm = null;
                try
                {
                    var own = Library(name + ".dll");
                    if (own != null) { Loaded[name] = asm = Assembly.Load(own); return asm; }
                }
                catch { asm = null; }
                // not found while the small setup has not downloaded its files yet: asked again later, not remembered
                if (Installer.Payload == null) return null;
                try
                {
                    using (var zip = Installer.OpenPayload())
                    {
                        var entry = zip.GetEntry(Installer.AddonFolder + "/" + name + ".dll");
                        if (entry != null)
                            using (var s = entry.Open())
                            using (var m = new MemoryStream())
                            {
                                s.CopyTo(m);
                                asm = Assembly.Load(m.ToArray());
                            }
                    }
                }
                catch { asm = null; }   // not in the payload: the normal "file not found" follows
                Loaded[name] = asm;
                return asm;
            }
        }
    }
}
