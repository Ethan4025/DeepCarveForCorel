using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using DeepCarve.Corel.Proofs;
using DeepCarve.Corel.ShapeBuilder;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// The order's 3D place (owner, 2026-12-10: "make a place for the 3D shape/object to be saved for each order, so that
    /// when we push the export 3D or Save STEP it can go into the PDM (It will only be able to save local for now)").
    /// Every order's folder has a "3D" folder beside proofs and plots: &lt;order's folder&gt;\3D. The Shape Builder's Export 3D
    /// (.glb and .usdz) and Save STEP (.step) save there when the drawing in front is an order's drawing, under
    /// "&lt;order&gt; &lt;stone&gt; &lt;date&gt;[ v2][ shape only]" - a name already taken gets the next version, a file is never
    /// replaced. With no order (or "Save somewhere else") Windows' Save window asks where. DeepCarve Files lists the
    /// folder with the order's other files and marks its files as kind "3d" (<see cref="KindOf"/>).
    /// LOCAL ONLY: nothing is uploaded. Every save makes one <see cref="Saved"/> record and passes it to
    /// <see cref="OnSaved"/>: the one place a later PDM upload hooks in (docs\Later.md).
    /// </summary>
    internal static class Order3D
    {
        public const string FolderName = "3D";
        public const string Kind = "3d";

        /// <summary>The 3D file formats (a file's extension, lower case, no dot).</summary>
        public static readonly string[] Formats = { "glb", "gltf", "usdz", "step", "stp", "iges", "igs", "obj", "stl", "3mf", "ply" };

        /// <summary>The 3D format of a file name ("glb", "step" ...), or null when it is not a 3D file. Pure.</summary>
        public static string FormatOf(string fileName)
        {
            string ext;
            try { ext = (Path.GetExtension(fileName ?? "") ?? "").TrimStart('.').ToLowerInvariant(); } catch { return null; }
            return Array.IndexOf(Formats, ext) >= 0 ? ext : null;
        }

        /// <summary>True for a folder that is an order's 3D place: "3D", or one ending in \3D (the AR files' proofs\3D too). Pure.</summary>
        public static bool InPlace(string rel)
        {
            var r = (rel ?? "").Replace('/', '\\').TrimEnd('\\');
            int cut = r.LastIndexOf('\\');
            return string.Equals(cut < 0 ? r : r.Substring(cut + 1), FolderName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The kind of a file in an order's folder listing: "3d" for a file in a 3D folder or of a 3D format,
        /// else null (rel: the file's folder inside the order's folder). Pure.</summary>
        public static string KindOf(string rel, string fileName) => InPlace(rel) || FormatOf(fileName) != null ? Kind : null;

        /// <summary>&lt;order's folder&gt;\3D.</summary>
        public static string Folder(string orderFolder) => Path.Combine(orderFolder, FolderName);

        /// <summary>Where a 3D file goes (pure): the order's 3D folder when the drawing is an order's and the user did not
        /// ask for somewhere else; null means Windows' Save window.</summary>
        public static string Target(string order, string orderFolder, bool elsewhere)
            => elsewhere || string.IsNullOrWhiteSpace(order) || string.IsNullOrWhiteSpace(orderFolder) ? null : Folder(orderFolder);

        /// <summary>A stone's (project's) name as part of a file name: what Windows does not allow taken out, at most 60
        /// characters, "Stone" when nothing is left. Pure.</summary>
        public static string SafePart(string name)
        {
            var bad = Path.GetInvalidFileNameChars();
            var s = new string((name ?? "").Select(c => bad.Contains(c) || char.IsControl(c) ? ' ' : c).ToArray()).Trim().TrimEnd('.');
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            if (s.Length > 60) s = s.Substring(0, 60).Trim();
            return s.Length == 0 ? "Stone" : s;
        }

        public const string ShapeOnlyWords = " shape only";

        /// <summary>
        /// The file name without its extension (pure): "&lt;order&gt; &lt;stone&gt; &lt;yyyy-MM-dd&gt;", then " v2", " v3" ... from
        /// the second version on, then " shape only" for a STEP file without lettering. A stone name that already starts
        /// with the order number does not say it twice. No order: "&lt;stone&gt; &lt;date&gt;...".
        /// </summary>
        public static string Stem(string order, string stone, DateTime day, int version, bool shapeOnly)
        {
            var o = string.IsNullOrWhiteSpace(order) ? "" : ProofService.SafeName(order.Trim());
            var s = SafePart(stone);
            if (o.Length > 0 && s.StartsWith(o, StringComparison.OrdinalIgnoreCase)) s = s.Substring(o.Length).TrimStart(' ', '-', '_');
            var stem = (o + " " + s).Trim() + " " + day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (version > 1) stem += " v" + version;
            return stem + (shapeOnly ? ShapeOnlyWords : "");
        }

        /// <summary>The first version of <see cref="Stem"/> for which no file with any of the extensions is in the folder:
        /// an older file is never replaced, the new one gets the next version (" v2", " v3" ...).</summary>
        public static string FreeStem(string dir, string order, string stone, DateTime day, bool shapeOnly, IList<string> exts, Func<string, bool> exists = null)
        {
            exists = exists ?? File.Exists;
            for (int v = 1; v < 10000; v++)
            {
                var s = Stem(order, stone, day, v, shapeOnly);
                if (!exts.Any(e => exists(Path.Combine(dir, s + e)))) return s;
            }
            throw new InvalidOperationException("Too many 3D files with the same name in " + dir + ".");
        }

        /// <summary>As <see cref="FreeStem"/>, for a name the user typed in Windows' Save window: the name, then " v2" ...</summary>
        public static string FreeTyped(string dir, string stem, IList<string> exts, Func<string, bool> exists = null)
        {
            exists = exists ?? File.Exists;
            for (int v = 1; v < 10000; v++)
            {
                var s = v == 1 ? stem : stem + " v" + v;
                if (!exts.Any(e => exists(Path.Combine(dir, s + e)))) return s;
            }
            throw new InvalidOperationException("Too many 3D files with the same name in " + dir + ".");
        }

        // ------------------------------------------------------------------ the record of one save (the PDM hook)

        /// <summary>One 3D save, as a later PDM upload needs it. Made by <see cref="Record"/> after the files are written.</summary>
        internal sealed class Saved
        {
            /// <summary>The main file's full path (the .step, or the .glb of an AR pair).</summary>
            public string Path;
            /// <summary>Every file of the save (the .usdz and the .glb of an AR pair; the .step alone).</summary>
            public string[] Files;
            /// <summary>Always "3d".</summary>
            public string Kind = Order3D.Kind;
            /// <summary>"step" or "glb" (the main file's format).</summary>
            public string Format;
            /// <summary>The order number, or null when the file was saved outside an order.</summary>
            public string Order;
            /// <summary>True when the file is in the order's own 3D folder (false: where the user picked).</summary>
            public bool InOrderFolder;
            /// <summary>A STEP file made with "Shape only (no lettering)".</summary>
            public bool ShapeOnly;
            public DateTime When;
        }

        /// <summary>
        /// Called once for every 3D file saved (after it is on disk). LOCAL ONLY today: nothing listens, nothing is
        /// uploaded. The PDM upload hooks in here later (docs\Later.md "3D files to the PDM"); a listener must not throw
        /// into the save (it is caught and logged).
        /// </summary>
        internal static Action<Saved> OnSaved;

        private static readonly HashSet<string> _session = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Makes the record of a save, remembers its files for "Open folder" (this session) and tells <see cref="OnSaved"/>.
        /// The log line holds no order number and no name: only the format and the flags (quiet: no log line, for the self-test).</summary>
        public static Saved Record(IList<string> files, string order, bool inOrderFolder, bool shapeOnly, bool quiet = false)
        {
            var list = (files ?? new string[0]).Where(f => !string.IsNullOrEmpty(f)).ToArray();
            var main = list.FirstOrDefault(f => FormatOf(f) == "step") ?? list.FirstOrDefault(f => FormatOf(f) == "glb") ?? list.FirstOrDefault();
            var rec = new Saved
            {
                Path = main, Files = list, Format = FormatOf(main), Order = string.IsNullOrWhiteSpace(order) ? null : order,
                InOrderFolder = inOrderFolder, ShapeOnly = shapeOnly, When = DateTime.Now
            };
            lock (_session) foreach (var f in list) _session.Add(f);
            if (!quiet) Log.Write("3d files: saved " + rec.Format + (inOrderFolder ? " in an order's 3D folder" : " where the user picked") + (shapeOnly ? ", shape only" : "") + " (local only, not uploaded)");
            try { OnSaved?.Invoke(rec); } catch (Exception ex) { if (!quiet) Log.Write("3d files: the saved-file listener failed: " + ex.GetType().Name); }
            return rec;
        }

        /// <summary>True for a file a 3D save of this session wrote (only those are shown by <see cref="Reveal"/>).</summary>
        internal static bool SavedNow(string path) { lock (_session) return !string.IsNullOrEmpty(path) && _session.Contains(path); }

        /// <summary>open3d { path }: shows a 3D file saved in this session in its folder, in Windows (the note's "Open
        /// folder"). Any other path is refused. -> { ok }</summary>
        public static object Reveal(JObject args)
        {
            var path = (string)args?["path"];
            if (!SavedNow(path)) throw new ToolStop("That 3D file was not saved in this session. Open the order's folder from DeepCarve Files.");
            try
            {
                if (File.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"");
                else Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(path) + "\"");
            }
            catch (Exception ex) { Log.Write("3d files: folder not opened: " + ex.GetType().Name); throw new ToolStop("Windows could not open the folder."); }
            return new { ok = true };
        }

        /// <summary>The order of the drawing in front and its folder (read only; null, null when it is not an order's
        /// drawing, CorelDRAW has no drawing, or it could not be read).</summary>
        public static (string Order, string Folder) FrontOrder()
        {
            try
            {
                var app = ToolKit.App;
                if (app == null || app.Documents.Count == 0) return (null, null);
                return SbFaces.OrderOf(app.ActiveDocument);      // only the drawing's file name is read
            }
            catch (Exception ex) { Log.Write("3d files: the drawing's order was not read: " + ex.GetType().Name); return (null, null); }
        }

        /// <summary>Where Windows' Save window starts with no order: the folder used last in this session, else the
        /// DeepCarve folder's 3D folder (made when <paramref name="create"/>), else Documents.</summary>
        public static string DialogStart(string last, bool create)
        {
            if (!string.IsNullOrEmpty(last) && Directory.Exists(last)) return last;
            try
            {
                var own = create ? ToolPaths.Own(FolderName) : ToolPaths.OwnPath(FolderName);
                if (Directory.Exists(own)) return own;
            }
            catch (Exception ex) { Log.Write("3d files: the DeepCarve 3D folder is not usable: " + ex.GetType().Name); }
            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        /// <summary>"in order 1234's 3D folder" / "" : where the message says the file went (pure).</summary>
        public static string WhereWords(string order, bool inOrderFolder)
            => inOrderFolder && !string.IsNullOrWhiteSpace(order) ? " in order " + order.Trim() + "'s 3D folder" : "";

        // ------------------------------------------------------------------ self-test (Proof3DSelfTest)

        internal static List<string> SelfTest()
        {
            var bad = new List<string>();
            void Check(bool ok, string what) { if (!ok) bad.Add("order 3d: " + what); }
            var day = new DateTime(2026, 12, 10);

            // names
            Check(Stem("24-1187", "Smith Tablet", day, 1, false) == "24-1187 Smith Tablet 2026-12-10", "the name: " + Stem("24-1187", "Smith Tablet", day, 1, false));
            Check(Stem("24-1187", "Smith Tablet", day, 3, false) == "24-1187 Smith Tablet 2026-12-10 v3", "the version suffix");
            Check(Stem("24-1187", "Smith Tablet", day, 1, true) == "24-1187 Smith Tablet 2026-12-10 shape only", "shape only marked in the name");
            Check(Stem("24-1187", "Smith Tablet", day, 2, true) == "24-1187 Smith Tablet 2026-12-10 v2 shape only", "version and shape only");
            Check(Stem("24-1187", "24-1187 Tablet", day, 1, false) == "24-1187 Tablet 2026-12-10", "the order number said twice");
            Check(Stem("A/7", "a/b:c", day, 1, false) == "A_7 a b c 2026-12-10", "unsafe characters kept: " + Stem("A/7", "a/b:c", day, 1, false));
            Check(Stem(null, "  ", day, 1, false) == "Stone 2026-12-10" && Stem("", "Tablet", day, 2, true) == "Tablet 2026-12-10 v2 shape only", "no order, empty name");
            Check(SafePart(new string('x', 200)).Length == 60 && SafePart("Tablet.") == "Tablet", "the stone's name is cut to 60 characters, no dot at the end");

            // versions: never over an older file, per kind of file
            var there = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\o\3D\7 T 2026-12-10.step", @"C:\o\3D\7 T 2026-12-10 v2.usdz" };
            Check(FreeStem(@"C:\o\3D", "7", "T", day, false, new[] { ".step" }, there.Contains) == "7 T 2026-12-10 v2", "a taken STEP name gets v2");
            Check(FreeStem(@"C:\o\3D", "7", "T", day, false, new[] { ".usdz", ".glb" }, there.Contains) == "7 T 2026-12-10", "the AR pair's free name");
            there.Add(@"C:\o\3D\7 T 2026-12-10.glb");
            Check(FreeStem(@"C:\o\3D", "7", "T", day, false, new[] { ".usdz", ".glb" }, there.Contains) == "7 T 2026-12-10 v3", "the AR pair skips a version either file has");
            Check(FreeStem(@"C:\o\3D", "7", "T", day, true, new[] { ".step" }, there.Contains) == "7 T 2026-12-10 shape only", "shape only has its own versions");
            Check(FreeStem(@"C:\o\3D", "7", "T", day.AddDays(1), false, new[] { ".step" }, there.Contains) == "7 T 2026-12-11", "a new day starts at the first version");
            Check(FreeTyped(@"C:\o\3D", "7 T 2026-12-10", new[] { ".step" }, there.Contains) == "7 T 2026-12-10 v2" && FreeTyped(@"C:\x", "Mine", new[] { ".step" }, there.Contains) == "Mine", "a typed name that is taken gets v2");

            // the order's folder or Windows' Save window
            Check(Target("24-1187", @"C:\Orders\24-1187", false) == @"C:\Orders\24-1187\3D", "an order's drawing saves in its 3D folder");
            Check(Target("24-1187", @"C:\Orders\24-1187", true) == null, "Save somewhere else asks where");
            Check(Target(null, null, false) == null && Target("", @"C:\x", false) == null && Target("7", " ", false) == null, "no order asks where");
            Check(WhereWords("24-1187", true) == " in order 24-1187's 3D folder" && WhereWords("24-1187", false) == "" && WhereWords(null, true) == "", "the words of where it went");

            // the folder listing's kind
            Check(KindOf("3D", "a.step") == "3d" && KindOf("3D", "notes.txt") == "3d" && KindOf(@"proofs\3D", "a.usdz") == "3d", "files in a 3D folder are kind 3d");
            Check(KindOf("", "stone.STEP") == "3d" && KindOf("plots", "a.glb") == "3d" && KindOf(@"D:\old\7\3D", "x.obj") == "3d", "a 3D format is kind 3d anywhere");
            Check(KindOf("proofs", "a.pdf") == null && KindOf("", "7.cdr") == null && KindOf("3Dx", "a.png") == null && KindOf(null, null) == null, "other files have no 3d kind");
            Check(FormatOf("a.STP") == "stp" && FormatOf("a.glb") == "glb" && FormatOf("a.pdf") == null && FormatOf("") == null, "the 3D formats");

            // the record of a save (the PDM hook): told once, with the main file, never uploaded here
            var was = OnSaved;
            try
            {
                var got = new List<Saved>();
                OnSaved = got.Add;
                var r = Record(new[] { @"C:\none\3D\7 T.usdz", @"C:\none\3D\7 T.glb" }, "7", true, false, quiet: true);
                Check(got.Count == 1 && got[0] == r && r.Kind == "3d" && r.Format == "glb" && r.Path.EndsWith(".glb") && r.Files.Length == 2 && r.Order == "7" && r.InOrderFolder && !r.ShapeOnly, "the record of an AR pair");
                var s = Record(new[] { @"C:\none\x shape only.step" }, null, false, true, quiet: true);
                Check(got.Count == 2 && s.Format == "step" && s.Order == null && !s.InOrderFolder && s.ShapeOnly, "the record of a shape-only STEP file");
                Check(SavedNow(@"C:\none\3D\7 T.usdz") && SavedNow(@"c:\NONE\x shape only.step") && !SavedNow(@"C:\none\other.step") && !SavedNow(null), "only this session's 3D files are shown in their folder");
                OnSaved = x => throw new InvalidOperationException("listener");
                Record(new[] { @"C:\none\y.step" }, null, false, false, quiet: true);     // a failing listener never fails the save
            }
            catch (Exception ex) { bad.Add("order 3d: the record: " + ex.Message); }
            finally { OnSaved = was; lock (_session) _session.RemoveWhere(p => p.StartsWith(@"C:\none\", StringComparison.OrdinalIgnoreCase)); }
            return bad;
        }
    }
}
