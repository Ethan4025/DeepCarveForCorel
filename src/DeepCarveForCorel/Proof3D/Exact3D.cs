using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// Exact 3D (OpenCascade), branch opencascade (owner, 2026-12-09: "make a branch ... have one continue in opencascade.js
    /// ... you can start rebuilding the 3D model"). The Shape Builder's 3D view (and so the 3D Proof and Export 3D) builds
    /// each stone as an exact OpenCascade solid in a worker of the page (ui\proof3d\occ-load.js, ui\proof3d\occ\), and
    /// falls back to the standard mesh with a note. The add-on's part is only the setting (sent to the pages with their
    /// other settings) and saving the STEP file the page makes (in the order's 3D folder, Order3D.cs; the drawing is only
    /// asked for its file name, to know the order).
    /// </summary>
    internal static class Exact3D
    {
        public const string OnKey = "proof3d.exact-on";

        /// <summary>True when the 3D views build exact solids (Settings, default on in this branch).</summary>
        public static bool On
        {
            get { try { return ToolSettings.Number(OnKey, 1) >= 0.5; } catch { return true; } }
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = OnKey, Group = "Proofs", Section = "proofs", Label = "Exact 3D (OpenCascade)", Unit = "on/off", Default = 1, Min = 0, Max = 1,
                Help = "The Shape Builder's 3D view, the 3D Proof and Export 3D build each stone as an exact solid (smooth curves, true edge profiles and cut-outs) and can save it as a STEP file for CAD. When it cannot (or this is off) the stone is shown with the standard 3D mesh, with a note under the view."
            };
        }

        /// <summary>The largest STEP file saved (the page sends it in chunks).</summary>
        public const int MaxStepBytes = 60 * 1024 * 1024;

        /// <summary>A STEP file starts with this (ISO 10303-21).</summary>
        internal static bool IsStep(byte[] b) =>
            b != null && b.Length > 64 && System.Text.Encoding.ASCII.GetString(b, 0, 13) == "ISO-10303-21;";

        /// <summary>"&lt;name&gt;.step" ("&lt;name&gt; shape only.step" for a shape-only file) with what Windows does not allow
        /// in a file name taken out (pure).</summary>
        internal static string FileName(string name, bool shapeOnly = false)
        {
            var bad = Path.GetInvalidFileNameChars();
            var s = new string((name ?? "").Select(c => bad.Contains(c) ? ' ' : c).ToArray()).Trim().TrimEnd('.');
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            if (s.Length > 80) s = s.Substring(0, 80).Trim();
            if (s.Length == 0) s = "Stone";
            return s + (shapeOnly ? Order3D.ShapeOnlyWords : "") + ".step";
        }

        /// <summary>Save STEP's "Shape only (no lettering)" as chosen last on this PC (owner, 2026-12-10). Remembered on
        /// this PC only (never in the shop's settings); off until it is chosen.</summary>
        public const string ShapeOnlyKey = "proof3d.step-shape-only";

        public static bool ShapeOnlyLast
        {
            get { try { return ToolSettings.Switch(ShapeOnlyKey, false); } catch { return false; } }
        }

        private static string _folder;   // where the last STEP file was saved with Windows' Save window (this session)

        /// <summary>The words after saving (pure).</summary>
        internal static string SavedWords(string fileName, string order, bool inOrderFolder, bool shapeOnly)
            => "STEP file saved" + Order3D.WhereWords(order, inOrderFolder) + ": " + fileName +
               (shapeOnly ? " (the stone's shape only, exact solids in inches, for CAD)." : " (exact solids in inches, for CAD).");

        /// <summary>
        /// saveStep { step: chunk id, name, shapeOnly, elsewhere }: the STEP file the page made (exact solids, inches), checked
        /// and saved (owner, 2026-12-10) in the order's 3D folder when the drawing in front is an order's drawing
        /// (<see cref="Order3D"/>: "&lt;order&gt; &lt;stone&gt; &lt;date&gt;[ v2][ shape only].step"), else - or with elsewhere, the
        /// note's "Save somewhere else" - where the user picks in Windows' Save window. A file is never replaced: a taken
        /// name gets the next version. shapeOnly: the page left the lettering out (the name says "shape only"; the choice
        /// is remembered on this PC). The drawing is only read (its file name, to know the order). Local only: nothing is
        /// uploaded. -> { message, file, path, folder, inOrder, order, shapeOnly }
        /// </summary>
        public static object Save(JObject args)
        {
            var bytes = Proof3DSave.Pieces.Take((string)args?["step"]);
            if (bytes == null) throw new ToolStop(Proof3DFiles.NotWhole);
            if (bytes.Length > MaxStepBytes) throw new ToolStop("The STEP file would be too big (over 60 MB).");
            if (!IsStep(bytes)) { Log.Write("exact 3d: the STEP file did not pass its check"); throw new ToolStop("The STEP file did not pass its check and was not saved."); }
            bool shapeOnly = (bool?)args?["shapeOnly"] ?? false, elsewhere = (bool?)args?["elsewhere"] ?? false;
            var name = (string)args?["name"];
            if (ToolDialogs.Scripted == null) { try { ToolSettings.RememberFlag(ShapeOnlyKey, shapeOnly); } catch { } }

            var (order, orderFolder) = Order3D.FrontOrder();
            var dir = Order3D.Target(order, orderFolder, elsewhere);
            bool inOrder = dir != null;
            string stem;
            if (inOrder)
            {
                if (!Proof3DFiles.Inside(orderFolder, dir)) throw new ToolStop("The order's folder is not usable for the 3D files.");
                stem = Order3D.FreeStem(dir, order, name, DateTime.Now, shapeOnly, new[] { ".step" });
            }
            else
            {
                // no order: "<stone>[ shape only].step"; an order's file saved somewhere else keeps its order name
                var fileName = string.IsNullOrWhiteSpace(order) ? FileName(name, shapeOnly) : Order3D.Stem(order, name, DateTime.Now, 1, shapeOnly) + ".step";
                string path;
                if (ToolDialogs.Scripted != null)
                    path = ToolDialogs.Scripted("save", "Save STEP", Path.Combine(Order3D.DialogStart(_folder, false) ?? "", fileName)) as string;
                else
                {
                    var start = Order3D.DialogStart(_folder, true);
                    var dlg = new Microsoft.Win32.SaveFileDialog
                    {
                        Title = "Save STEP (CAD)", FileName = fileName, DefaultExt = ".step", AddExtension = true,
                        OverwritePrompt = false, Filter = "STEP file (*.step)|*.step"
                    };
                    if (Directory.Exists(start)) dlg.InitialDirectory = start;
                    path = dlg.ShowDialog() == true ? dlg.FileName : null;
                }
                if (string.IsNullOrWhiteSpace(path)) return new { message = "Save STEP was cancelled; nothing was saved.", file = (string)null };
                dir = Path.GetDirectoryName(path);
                _folder = dir;
                stem = Order3D.FreeTyped(dir, Path.GetFileNameWithoutExtension(path), new[] { ".step" });
            }
            string file;
            try { file = Proof3DFiles.WriteNew(dir, stem + ".step", bytes); }
            catch (IOException ex) { Log.Write("exact 3d: STEP not written: " + ex.GetType().Name); throw new ToolStop("The STEP file could not be saved (" + ex.Message.TrimEnd('.') + "). Try again."); }
            catch (UnauthorizedAccessException) { throw new ToolStop("Windows does not allow saving in this folder: " + dir); }
            Order3D.Record(new[] { file }, order, inOrder, shapeOnly);
            return new
            {
                message = SavedWords(Path.GetFileName(file), order, inOrder, shapeOnly),
                file = Path.GetFileName(file), path = file, folder = dir, inOrder, order = inOrder ? order : null, shapeOnly
            };
        }

        /// <summary>The pure parts (Proof3DSelfTest).</summary>
        internal static List<string> SelfTest()
        {
            var bad = new List<string>();
            if (FileName("Smith Tablet") != "Smith Tablet.step") bad.Add("exact 3d: file name");
            if (FileName("a/b:c") != "a b c.step") bad.Add("exact 3d: unsafe characters kept: " + FileName("a/b:c"));
            if (FileName(" ") != "Stone.step") bad.Add("exact 3d: empty name");
            if (FileName("Smith Tablet", true) != "Smith Tablet shape only.step") bad.Add("exact 3d: shape only is not in the file name");
            if (SavedWords("7 T 2026-12-10.step", "7", true, false) != "STEP file saved in order 7's 3D folder: 7 T 2026-12-10.step (exact solids in inches, for CAD).") bad.Add("exact 3d: the words of a save in the order's folder");
            if (SavedWords("T shape only.step", null, false, true) != "STEP file saved: T shape only.step (the stone's shape only, exact solids in inches, for CAD).") bad.Add("exact 3d: the words of a shape-only save");
            if (ShapeOnlyKey != "proof3d.step-shape-only" || ToolCatalog.Setting(ShapeOnlyKey) != null) bad.Add("exact 3d: shape only is a remembered choice of this PC, not a shop setting");
            var ok = System.Text.Encoding.ASCII.GetBytes("ISO-10303-21;\nHEADER;" + new string(' ', 80));
            if (!IsStep(ok) || IsStep(new byte[100]) || IsStep(null)) bad.Add("exact 3d: STEP check");
            if (!Settings().Any(s => s.Key == OnKey && s.Default == 1)) bad.Add("exact 3d: the setting is not listed, on by default");
            return bad;
        }
    }
}
