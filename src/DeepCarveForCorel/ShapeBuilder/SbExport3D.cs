using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
    /// With the drawing saved from an order the files go to the order's proofs\3D folder under a free numbered name (never
    /// replacing a file) and the folder opens; with no order Windows' Save window asks where (the .usdz goes beside the
    /// .glb with the same name). Nothing goes to DeepCarve.
    /// </summary>
    internal static class SbExport3D
    {
        public const string Nothing = "There is nothing to export. Build the stone first, then click Export 3D again.";

        public static object Export(JObject args)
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

            // the order of the drawing in front (read only); none: Windows' Save window
            string order = null;
            try { if (ToolKit.App != null && ToolKit.App.Documents.Count > 0) order = ToolKit.Look(d => SbFaces.OrderOf(d).Order); }
            catch (Exception ex) { Log.Write("shape builder: the drawing's order was not read for Export 3D: " + ex.Message); }

            string dir, stem;
            if (!string.IsNullOrWhiteSpace(order))
            {
                var root = ArtboardService.Root;
                dir = Proof3DFiles.ArFolder(root, order);
                if (!Proof3DFiles.Inside(root, dir)) throw new ToolStop("The order's folder is not usable for the 3D files.");
                stem = Proof3DFiles.FreeStem(dir, ProofService.SafeName(order) + " 3D", new[] { ".usdz", ".glb" });
            }
            else
            {
                var path = PickFile(DialogName(name));
                if (path == null) return new { message = "Export 3D was cancelled; nothing was saved.", folder = (string)null, files = new string[0] };
                dir = Path.GetDirectoryName(path);
                // never overwriting: a name already taken (either file) gets a number
                stem = Proof3DFiles.FreeStem(dir, Path.GetFileNameWithoutExtension(path), new[] { ".usdz", ".glb" });
            }

            var files = new List<string>();
            try
            {
                if (usdz != null)
                {
                    var (fu, fg) = Proof3DFiles.WritePair(dir, stem, usdz, glb);
                    files.Add(fu); files.Add(fg);
                }
                else files.Add(Proof3DFiles.WriteNew(dir, stem + ".glb", glb));
            }
            catch (IOException ex)
            {
                Log.Write("shape builder: 3D file not written: " + ex.Message);
                throw new ToolStop("The 3D files could not be saved (" + ex.Message.TrimEnd('.') + "). Try again.");
            }
            catch (UnauthorizedAccessException)
            {
                throw new ToolStop("Windows does not allow saving in this folder: " + dir);
            }
            Log.Write("shape builder: 3D files saved: " + string.Join(", ", files.Select(Path.GetFileName)) + " (" + Math.Max(1, pieces) + (pieces == 1 ? " piece)" : " pieces)"));
            try { Process.Start("explorer.exe", "/select,\"" + files[0] + "\""); }
            catch (Exception ex) { Log.Write("shape builder: folder not opened: " + ex.Message); }
            return new { message = SavedWords(files), folder = dir, files = files.Select(Path.GetFileName).ToArray() };
        }

        /// <summary>The message after saving (pure): both files, or the .glb alone.</summary>
        internal static string SavedWords(IList<string> files)
        {
            var names = (files ?? new string[0]).Select(Path.GetFileName).ToList();
            var usdz = names.FirstOrDefault(n => n.EndsWith(".usdz", StringComparison.OrdinalIgnoreCase));
            var glb = names.FirstOrDefault(n => n.EndsWith(".glb", StringComparison.OrdinalIgnoreCase));
            if (usdz != null && glb != null) return "3D files saved: " + usdz + " (iPhone, iPad) and " + glb + " (Android, web).";
            if (glb != null) return "3D file saved: " + glb + " (Android, web). The iPhone file (.usdz) could not be made this time.";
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
            if (string.IsNullOrEmpty(start) || !Directory.Exists(start)) start = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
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
            if (SbHost.LogText("a\r\nb") != "a  b" || SbHost.LogText(new string('x', 500)).Length != 400 || SbHost.LogText(null) != "") bad.Add("log: one line, at most 400 characters");
            return bad;
        }
    }
}
