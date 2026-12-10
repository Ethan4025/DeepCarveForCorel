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
    /// other settings) and saving the STEP file the page makes: no CorelDRAW call (no COM) is added for it.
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

        /// <summary>"&lt;name&gt;.step" with what Windows does not allow in a file name taken out (pure).</summary>
        internal static string FileName(string name)
        {
            var bad = Path.GetInvalidFileNameChars();
            var s = new string((name ?? "").Select(c => bad.Contains(c) ? ' ' : c).ToArray()).Trim().TrimEnd('.');
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            if (s.Length > 80) s = s.Substring(0, 80).Trim();
            if (s.Length == 0) s = "Stone";
            return s + ".step";
        }

        private static string _folder;   // where the last STEP file was saved (this session)

        /// <summary>
        /// saveStep { step: chunk id, name }: the STEP file the page made (exact solids, inches), checked and saved where the
        /// user picks in Windows' Save window (never replacing a file). No CorelDRAW call. -> { message, file }
        /// </summary>
        public static object Save(JObject args)
        {
            var bytes = Proof3DSave.Pieces.Take((string)args?["step"]);
            if (bytes == null) throw new ToolStop(Proof3DFiles.NotWhole);
            if (bytes.Length > MaxStepBytes) throw new ToolStop("The STEP file would be too big (over 60 MB).");
            if (!IsStep(bytes)) { Log.Write("exact 3d: the STEP file did not pass its check"); throw new ToolStop("The STEP file did not pass its check and was not saved."); }
            var start = _folder;
            if (string.IsNullOrEmpty(start) || !Directory.Exists(start)) start = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var fileName = FileName((string)args?["name"]);
            string path;
            if (ToolDialogs.Scripted != null)
                path = ToolDialogs.Scripted("save", "Save STEP", Path.Combine(start ?? "", fileName)) as string;
            else
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save STEP (CAD)", FileName = fileName, DefaultExt = ".step", AddExtension = true,
                    OverwritePrompt = false, Filter = "STEP file (*.step)|*.step"
                };
                if (Directory.Exists(start)) dlg.InitialDirectory = start;
                path = dlg.ShowDialog() == true ? dlg.FileName : null;
            }
            if (string.IsNullOrWhiteSpace(path)) return new { message = "Save STEP was cancelled; nothing was saved.", file = (string)null };
            var dir = Path.GetDirectoryName(path);
            try { _folder = dir; } catch { }
            var stem = Proof3DFiles.FreeStem(dir, Path.GetFileNameWithoutExtension(path), new[] { ".step" });
            string file;
            try { file = Proof3DFiles.WriteNew(dir, stem + ".step", bytes); }
            catch (IOException ex) { Log.Write("exact 3d: STEP not written: " + ex.Message); throw new ToolStop("The STEP file could not be saved (" + ex.Message.TrimEnd('.') + "). Try again."); }
            catch (UnauthorizedAccessException) { throw new ToolStop("Windows does not allow saving in this folder: " + dir); }
            Log.Write("exact 3d: STEP saved: " + Path.GetFileName(file) + " (" + bytes.Length + " bytes)");
            return new { message = "STEP file saved: " + Path.GetFileName(file) + " (exact solids in inches, for CAD).", file = Path.GetFileName(file) };
        }

        /// <summary>The pure parts (Proof3DSelfTest).</summary>
        internal static List<string> SelfTest()
        {
            var bad = new List<string>();
            if (FileName("Smith Tablet") != "Smith Tablet.step") bad.Add("exact 3d: file name");
            if (FileName("a/b:c") != "a b c.step") bad.Add("exact 3d: unsafe characters kept: " + FileName("a/b:c"));
            if (FileName(" ") != "Stone.step") bad.Add("exact 3d: empty name");
            var ok = System.Text.Encoding.ASCII.GetBytes("ISO-10303-21;\nHEADER;" + new string(' ', 80));
            if (!IsStep(ok) || IsStep(new byte[100]) || IsStep(null)) bad.Add("exact 3d: STEP check");
            if (!Settings().Any(s => s.Key == OnKey && s.Default == 1)) bad.Add("exact 3d: the setting is not listed, on by default");
            return bad;
        }
    }
}
