using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DeepCarve.Corel.Artboards;
using DeepCarve.Corel.Proof3D;
using DeepCarve.Corel.Proofs;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// Export 3D from the Shape Builder's own 3D view (owner, 2026-12-08: "I want to see the engraving and be able to export
    /// the 3D artwork so we can use it for AR with all of the engraving and artwork"). The page builds the whole project
    /// (every piece) with the face designs baked in as pictures and sends the two files the same way the 3D Proof's Make AR
    /// file does (bridge action "chunk", Proof3DSave.Chunk), then asks for export3d { glb, usdz, name, pieces }:
    ///   glb  - the chunk id of the .glb (Android, the web; the AR standard there)
    ///   usdz - the chunk id of the .usdz (iPhone and iPad AR Quick Look; iOS cannot open a .glb in AR). May be missing:
    ///          then only the .glb is saved and the message says so.
    /// The files go to the order's 3D folder (owner, 2026-12-10; Order3D.cs: &lt;order's folder&gt;\3D, "&lt;order&gt; &lt;stone&gt;
    /// &lt;date&gt;[ v2]", never replacing a file) when the stone is the order's: the page showed that order at the click
    /// (order), the stone is one of its drawing (linked) and that order's drawing is still in front when saving
    /// (Order3D.Plan; review 2026-12-10: never another order's folder). With no order, with elsewhere (the note's "Save
    /// somewhere else"), or when the order's folder cannot be reached, Windows' Save window asks where (the .usdz goes
    /// beside the .glb with the same name) and the message says why. The files are written off the window's thread. The
    /// answer carries the file's path for the note's "Open folder". Nothing goes to DeepCarve.
    /// </summary>
    internal static class SbExport3D
    {
        public const string Nothing = "There is nothing to export. Build the stone first, then click Export 3D again.";

        public static async Task<object> Export(JObject args)
        {
            var glb = Proof3DSave.Pieces.Take((string)args?["glb"]);
            var usdzId = (string)args?["usdz"];
            var usdz = string.IsNullOrEmpty(usdzId) ? null : Proof3DSave.Pieces.Take(usdzId);
            var name = ((string)args?["name"] ?? "").Trim();
            int pieces = (int?)args?["pieces"] ?? 1;
            if (glb == null) throw new ToolStop(string.IsNullOrEmpty((string)args?["glb"]) ? Nothing : Proof3DFiles.NotWhole);
            if (!string.IsNullOrEmpty(usdzId) && usdz == null) throw new ToolStop(Proof3DFiles.NotWhole);
            if (glb.Length > Proof3DFiles.MaxArBytes || (usdz != null && usdz.Length > Proof3DFiles.MaxArBytes))
                throw new ToolStop("The 3D file would be too big (over 25 MB). Try again with fewer face designs, or smaller ones.");
            var g = Proof3DFiles.CheckGlb(glb);
            var u = usdz == null ? null : Proof3DFiles.CheckUsdz(usdz);
            if (g != null || u != null)
            {
                Log.Write("shape builder: 3D file check failed: " + (g != null ? "glb " + g : "") + (u != null ? " usdz " + u : ""));
                throw new ToolStop("The 3D file did not pass its check and was not saved.");
            }

            // the order of the drawing in front (read only): its 3D folder; none, or "Save somewhere else": Windows' Save window
            bool elsewhere = (bool?)args?["elsewhere"] ?? false;
            var (frontOrder, frontFolder) = Order3D.FrontOrder();
            var plan = Order3D.Plan(frontOrder, frontFolder, (string)args?["order"], (bool?)args?["linked"] ?? false, elsewhere);
            var order = plan.Order;
            string why = plan.Why, dir = plan.Dir;
            var exts = new[] { ".usdz", ".glb" };
            // the two files (or the .glb alone) under one name; never half a pair (WritePair)
            Func<string, string, IList<string>> write = (d, s) =>
            {
                if (usdz == null) return new[] { Proof3DFiles.WriteNew(d, s + ".glb", glb) };
                var (fu, fg) = Proof3DFiles.WritePair(d, s, usdz, glb);
                return new[] { fu, fg };
            };
            IList<string> files = null;
            bool general = false;
            try
            {
                if (dir != null)
                {
                    // the order's 3D folder, off the window's thread; null: not reachable or too long a path, Windows asks
                    var got = await Task.Run(() => Order3D.SaveInOrder(frontFolder, order, name, false, exts, write));
                    files = got.Files;
                    if (files == null) { why = got.Why; dir = null; }
                }
                if (files == null && !elsewhere)
                {
                    // owner, 2026-12-10: no Save window; a file of no order goes to DeepCarve's own 3D folder
                    var own = Order3D.GeneralDir();
                    var stem = Path.GetFileNameWithoutExtension(DialogName(name));
                    files = await Task.Run(() => { Directory.CreateDirectory(own); return write(own, Order3D.FreeTyped(own, stem, exts)); });
                    dir = own; general = true;
                }
                if (files == null)
                {
                    var path = PickFile(string.IsNullOrWhiteSpace(order) ? DialogName(name) : Order3D.Stem(order, name, DateTime.Now, 1, false) + ".glb");
                    if (path == null) return new { message = "Export 3D was cancelled; nothing was saved." + Order3D.WhyWords(why), folder = (string)null, files = new string[0] };
                    string picked = Path.GetDirectoryName(path), typed = Path.GetFileNameWithoutExtension(path);
                    dir = picked;
                    // never overwriting: a name already taken (either file) gets the next version
                    files = await Task.Run(() => write(picked, Order3D.FreeTyped(picked, typed, exts)));
                }
            }
            catch (PathTooLongException)
            {
                throw new ToolStop("That folder's path is too long for the 3D files. Pick a folder with a shorter path.");
            }
            catch (IOException ex)
            {
                Log.Write("shape builder: 3D file not written: " + ex.GetType().Name);
                throw new ToolStop("The 3D files could not be saved (" + ex.Message.TrimEnd('.') + "). Try again.");
            }
            catch (UnauthorizedAccessException)
            {
                throw new ToolStop("Windows does not allow saving in this folder: " + dir);
            }
            Log.Write("shape builder: 3D files saved: " + files.Count + (files.Count == 1 ? " file (" : " files (") + Math.Max(1, pieces) + (pieces == 1 ? " piece)" : " pieces)"));
            // the record of the save (local only today; the later PDM upload hooks in at Order3D.OnSaved)
            bool inOrder = plan.Dir != null && dir == plan.Dir;
            var rec = Order3D.Record(files, order, inOrder, false);
            return new
            {
                message = SavedWords(files, inOrder ? Order3D.WhereWords(order, true) : general ? Order3D.GeneralWords : "") + (inOrder ? "" : Order3D.WhyWords(why)), folder = dir, files = files.Select(Path.GetFileName).ToArray(),
                path = rec.Path, inOrder, order = inOrder ? order : null
            };
        }

        /// <summary>The message after saving (pure): both files, or the .glb alone.</summary>
        internal static string SavedWords(IList<string> files, string where = "")
        {
            var names = (files ?? new string[0]).Select(Path.GetFileName).ToList();
            var usdz = names.FirstOrDefault(n => n.EndsWith(".usdz", StringComparison.OrdinalIgnoreCase));
            var glb = names.FirstOrDefault(n => n.EndsWith(".glb", StringComparison.OrdinalIgnoreCase));
            if (usdz != null && glb != null) return "3D files saved" + where + ": " + usdz + " (iPhone, iPad) and " + glb + " (Android, web).";
            if (glb != null) return "3D file saved" + where + ": " + glb + " (Android, web). The iPhone file (.usdz) could not be made this time.";
            return "Nothing was saved.";
        }

        /// <summary>"&lt;project name&gt; 3D.glb" with what Windows does not allow in a file name taken out (pure).</summary>
        internal static string DialogName(string name)
        {
            var bad = Path.GetInvalidFileNameChars();
            var s = new string((name ?? "").Select(c => bad.Contains(c) ? ' ' : c).ToArray()).Trim().TrimEnd('.');
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            if (s.Length > 80) s = s.Substring(0, 80).Trim();
            if (s.Length == 0) s = "Stone";
            return s + " 3D.glb";
        }

        private static string _folder;   // where the last 3D file was saved (this session)

        private static string PickFile(string fileName)
        {
            var start = _folder;
            start = Order3D.DialogStart(start);     // last folder, else <DeepCarve folder>\3D when it is there (nothing is made)
            string path;
            if (ToolDialogs.Scripted != null)
                path = ToolDialogs.Scripted("save", "Export 3D", Path.Combine(start ?? "", fileName)) as string;
            else
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Export 3D", FileName = fileName, DefaultExt = ".glb", AddExtension = true,
                    // never overwriting: a taken name gets a number instead (FreeStem), so Windows need not ask
                    OverwritePrompt = false, Filter = "3D file (*.glb)|*.glb"
                };
                if (Directory.Exists(start)) dlg.InitialDirectory = start;
                path = dlg.ShowDialog() == true ? dlg.FileName : null;
            }
            if (string.IsNullOrWhiteSpace(path)) return null;
            try { _folder = Path.GetDirectoryName(path); } catch { }
            return path;
        }

        /// <summary>The pure parts, checked by Proof3DSelfTest (owner, 2026-12-08).</summary>
        internal static List<string> SelfTest()
        {
            var bad = new List<string>();
            if (DialogName("Tablet + Base + Sub-base") != "Tablet + Base + Sub-base 3D.glb") bad.Add("export 3d: project file name");
            if (DialogName("a/b:c") != "a b c 3D.glb") bad.Add("export 3d: unsafe characters kept: " + DialogName("a/b:c"));
            if (DialogName("  ") != "Stone 3D.glb") bad.Add("export 3d: empty name");
            if (!SavedWords(new[] { @"C:\x\A 3D.usdz", @"C:\x\A 3D.glb" }).StartsWith("3D files saved: A 3D.usdz (iPhone, iPad) and A 3D.glb (Android, web)")) bad.Add("export 3d: message of the pair");
            if (!SavedWords(new[] { @"C:\x\A 3D.glb" }).StartsWith("3D file saved: A 3D.glb")) bad.Add("export 3d: message of the .glb alone");
            if (!SavedWords(new[] { @"C:\x\3D\7 A.usdz", @"C:\x\3D\7 A.glb" }, Order3D.WhereWords("7", true)).StartsWith("3D files saved in order 7's 3D folder: 7 A.usdz")) bad.Add("export 3d: message of a save in the order's 3D folder");
            if (SbHost.LogText("a\r\nb") != "a  b" || SbHost.LogText(new string('x', 500)).Length != 400 || SbHost.LogText(null) != "") bad.Add("log: one line, at most 400 characters");
            return bad;
        }
    }
}
