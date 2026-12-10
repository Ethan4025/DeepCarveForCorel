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

        /// <summary>True for a folder that is, or is inside, an order's 3D place: "3D", "3D\old", the AR files' proofs\3D
        /// (any part of the folder's path is "3D"). Pure.</summary>
        public static bool InPlace(string rel)
            => (rel ?? "").Split('\\', '/').Any(part => string.Equals(part, FolderName, StringComparison.OrdinalIgnoreCase));

        /// <summary>The kind of a file in an order's folder listing: "3d" for a file in a 3D folder or of a 3D format,
        /// else null (rel: the file's folder inside the order's folder). Pure.</summary>
        public static string KindOf(string rel, string fileName) => InPlace(rel) || FormatOf(fileName) != null ? Kind : null;

        /// <summary>&lt;order's folder&gt;\3D.</summary>
        public static string Folder(string orderFolder) => Path.Combine(orderFolder, FolderName);

        /// <summary>Where a 3D file goes (pure): the order's 3D folder when the drawing is an order's and the user did not
        /// ask for somewhere else; null means Windows' Save window.</summary>
        public static string Target(string order, string orderFolder, bool elsewhere)
            => elsewhere || string.IsNullOrWhiteSpace(order) || string.IsNullOrWhiteSpace(orderFolder) ? null : Folder(orderFolder);

        /// <summary>
        /// Whose file this is and where it goes (pure; review 2026-12-10: a stone must never land in another order's
        /// folder). The page says which order it showed when the button was pressed (<paramref name="pageOrder"/>) and
        /// whether the stone in the builder is one of that order's drawing (<paramref name="linked"/>); the add-on reads the
        /// order of the drawing in front at the moment of saving. Only when all agree is the file the order's:
        /// Order is set (the name and the record carry it) and Dir is the order's 3D folder (null with elsewhere).
        /// Anything else - another drawing came to the front meanwhile, the stone was never put in this drawing, no order -
        /// is nobody's: Order and Dir are null (Windows' Save window, a name without an order number), and Why says so.
        /// </summary>
        public static (string Dir, string Order, string Why) Plan(string frontOrder, string frontFolder, string pageOrder, bool linked, bool elsewhere)
        {
            string front = string.IsNullOrWhiteSpace(frontOrder) ? null : frontOrder.Trim(), page = string.IsNullOrWhiteSpace(pageOrder) ? null : pageOrder.Trim();
            bool same = front != null && page != null && string.Equals(front, page, StringComparison.OrdinalIgnoreCase);
            // owner, 2026-12-10 ("it should save it in the order file", no Save window): the order of the drawing in front is
            // the file's order whenever the page showed that order or none; the stone need not be put in the drawing first.
            // Only a page that showed ANOTHER order is still refused (never another order's folder).
            if (front != null && (same || page == null) && !string.IsNullOrWhiteSpace(frontFolder)) return (Target(front, frontFolder, elsewhere), front, null);
            if (front == null && page == null) return (null, null, null);
            string why;
            if (same || page == null) why = "order " + front + "'s folder is not known";
            else if (front != null && page != null) why = "order " + front + "'s drawing is in front now, and this stone was shown with order " + page;
            else if (front != null) why = "order " + front + "'s drawing came to the front after this stone was built";
            else why = "order " + page + "'s drawing is no longer in front";
            return (null, null, why);
        }

        /// <summary>Where a 3D file goes that is no order's (owner, 2026-12-10: no Save window): the DeepCarve folder's 3D
        /// folder (Documents\DeepCarve\3D), made by the save itself.</summary>
        public static string GeneralDir() => ToolPaths.OwnPath(FolderName);

        /// <summary>" in DeepCarve's 3D folder": where the message says a file of no order went (pure).</summary>
        public const string GeneralWords = " in DeepCarve's 3D folder";

        /// <summary>" It was not put in an order's 3D folder: &lt;why&gt;." after the words of a save, "" with no reason (pure).</summary>
        public static string WhyWords(string why) => string.IsNullOrWhiteSpace(why) ? "" : " It was not put in an order's 3D folder: " + why.Trim().TrimEnd('.') + ".";

        public const string NoFolderWhy = "the order's folder could not be reached";
        public const string TooLongWhy = "the order's folder has too long a path for the file's name";

        /// <summary>The longest full path Windows takes here (the add-on runs without long path support).</summary>
        public const int MaxPath = 259;

        /// <summary>How many characters the stone's name may have in a file of this 3D folder so that the whole path -
        /// with the longest version (" v9999"), " shape only", the longest extension and the ".xxxxxxxx.part" the file is
        /// written through - still fits (pure). At most 60; under 1: nothing fits, Windows' Save window asks instead.</summary>
        public static int StoneRoom(string dir, string order, bool shapeOnly, IList<string> exts)
        {
            var o = string.IsNullOrWhiteSpace(order) ? "" : ProofService.SafeName(order.Trim());
            int ext = (exts ?? new string[0]).Select(e => (e ?? "").Length).DefaultIfEmpty(0).Max();
            int rest = (dir ?? "").Length + 1 + (o.Length > 0 ? o.Length + 1 : 0) + 11 + 6 + (shapeOnly ? ShapeOnlyWords.Length : 0) + ext + 14;
            if ((dir ?? "").Length >= 247) return 0;
            return Math.Min(60, MaxPath - rest);
        }

        /// <summary>
        /// Saves in the order's 3D folder (run off the window's thread: a slow or unreachable folder must not freeze
        /// CorelDRAW; review 2026-12-10). The order's folder is looked for first, the stone's name is cut to what the path
        /// allows, a free version is taken and <paramref name="write"/>(folder, name without extension) writes the files.
        /// Files null with Why: the folder is not there or its path is too long - nothing was written and the caller asks
        /// with Windows' Save window instead.
        /// </summary>
        public static (IList<string> Files, string Why) SaveInOrder(string orderFolder, string order, string stone, bool shapeOnly, IList<string> exts,
            Func<string, string, IList<string>> write, DateTime? day = null, Func<string, bool> folderThere = null, Func<string, bool> exists = null)
        {
            bool there;
            try { there = (folderThere ?? Directory.Exists)(orderFolder); } catch { there = false; }
            if (!there) return (null, NoFolderWhy);
            var dir = Folder(orderFolder);
            int room = StoneRoom(dir, order, shapeOnly, exts);
            if (room < 1) return (null, TooLongWhy);
            bool inside;
            try { inside = Proof3DFiles.Inside(orderFolder, dir); } catch (PathTooLongException) { return (null, TooLongWhy); }
            if (!inside) throw new ToolStop("The order's folder is not usable for the 3D files.");
            var stem = FreeStem(dir, order, stone, day ?? DateTime.Now, shapeOnly, exts, exists, room);
            try { return (write(dir, stem), null); }
            catch (PathTooLongException) { return (null, TooLongWhy); }
        }

        /// <summary>A stone's (project's) name as part of a file name: what Windows does not allow taken out, at most 60
        /// characters, "Stone" when nothing is left. Pure.</summary>
        public static string SafePart(string name, int max = 60)
        {
            var bad = Path.GetInvalidFileNameChars();
            var s = new string((name ?? "").Select(c => bad.Contains(c) || char.IsControl(c) ? ' ' : c).ToArray()).Trim().TrimEnd('.');
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            max = Math.Max(1, Math.Min(60, max));
            if (s.Length > max) s = s.Substring(0, max).Trim().TrimEnd('.');
            return s.Length == 0 ? "Stone".Substring(0, Math.Min(5, max)) : s;
        }

        public const string ShapeOnlyWords = " shape only";

        /// <summary>
        /// The file name without its extension (pure): "&lt;order&gt; &lt;stone&gt; &lt;yyyy-MM-dd&gt;", then " v2", " v3" ... from
        /// the second version on, then " shape only" for a STEP file without lettering. A stone name that already starts
        /// with the order number as a whole word ("24-1187 Tablet"; not "24-11870 Tablet") does not say it twice. No order:
        /// "&lt;stone&gt; &lt;date&gt;...". maxStone: the most characters of the stone's name (<see cref="StoneRoom"/>).
        /// </summary>
        public static string Stem(string order, string stone, DateTime day, int version, bool shapeOnly, int maxStone = 60)
        {
            var o = string.IsNullOrWhiteSpace(order) ? "" : ProofService.SafeName(order.Trim());
            var s = SafePart(stone, maxStone);
            if (o.Length > 0 && s.StartsWith(o, StringComparison.OrdinalIgnoreCase) && (s.Length == o.Length || " -_".IndexOf(s[o.Length]) >= 0))
                s = s.Substring(o.Length).TrimStart(' ', '-', '_');
            var stem = (o + " " + s).Trim() + " " + day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (version > 1) stem += " v" + version;
            return stem + (shapeOnly ? ShapeOnlyWords : "");
        }

        /// <summary>The first version of <see cref="Stem"/> for which no file with any of the extensions is in the folder:
        /// an older file is never replaced, the new one gets the next version (" v2", " v3" ...).</summary>
        public static string FreeStem(string dir, string order, string stone, DateTime day, bool shapeOnly, IList<string> exts, Func<string, bool> exists = null, int maxStone = 60)
        {
            exists = exists ?? File.Exists;
            for (int v = 1; v < 10000; v++)
            {
                var s = Stem(order, stone, day, v, shapeOnly, maxStone);
                if (!exts.Any(e => exists(Path.Combine(dir, s + e)))) return s;
            }
            throw new ToolStop(TooMany);      // a ToolStop: shown to the user, never written to the log (no folder or name there)
        }

        public const string TooMany = "There are too many 3D files with this name in the folder. Move the older ones away, or save somewhere else.";

        /// <summary>As <see cref="FreeStem"/>, for a name the user typed in Windows' Save window: the name, then " v2" ...</summary>
        public static string FreeTyped(string dir, string stem, IList<string> exts, Func<string, bool> exists = null)
        {
            exists = exists ?? File.Exists;
            for (int v = 1; v < 10000; v++)
            {
                var s = v == 1 ? stem : stem + " v" + v;
                if (!exts.Any(e => exists(Path.Combine(dir, s + e)))) return s;
            }
            throw new ToolStop(TooMany);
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
        /// DeepCarve folder's 3D folder when it is there, else the DeepCarve folder, else Documents. Nothing is made here
        /// (review 2026-12-10: no folder is left behind by a cancelled save); a save makes its folder itself.</summary>
        public static string DialogStart(string last, Func<string, bool> there = null, string own = null)
        {
            there = there ?? Directory.Exists;
            try
            {
                if (!string.IsNullOrEmpty(last) && there(last)) return last;
                own = own ?? ToolPaths.OwnPath(FolderName);
                if (there(own)) return own;
                var root = Path.GetDirectoryName(own);
                if (!string.IsNullOrEmpty(root) && there(root)) return root;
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
            // review 2026-12-10: the order number is only taken off the stone's name as a whole word
            Check(Stem("24-118", "24-1187 Smith", day, 1, false) == "24-118 24-1187 Smith 2026-12-10", "another order's number at the start of the name is kept whole: " + Stem("24-118", "24-1187 Smith", day, 1, false));
            Check(Stem("24-118", "24-118-Smith", day, 1, false) == "24-118 Smith 2026-12-10" && Stem("24-118", "24-118_Smith", day, 1, false) == "24-118 Smith 2026-12-10" && Stem("24-118", "24-118", day, 1, false) == "24-118 2026-12-10", "the order number before -, _ or the end");
            Check(Stem("7", "Smith Tablet", day, 1, false, 5) == "7 Smith 2026-12-10" && SafePart("", 3) == "Sto", "the stone's name cut to what the path allows");

            // review 2026-12-10: the path must fit (with the .part the file is written through), else the name is cut or Windows asks
            var deep = @"C:\" + new string('d', 180) + @"\3D";
            int room = StoneRoom(deep, "24-1187", true, new[] { ".usdz", ".glb" });
            Check(room > 0 && room < 60, "a deep folder leaves less room for the stone's name: " + room);
            Check((deep + "\\" + Stem("24-1187", new string('x', 200), day, 9999, true, room) + ".usdz").Length + 14 <= MaxPath, "the longest name of a deep folder still fits");
            Check(StoneRoom(@"C:\o\3D", "7", false, new[] { ".step" }) == 60 && StoneRoom(@"C:\" + new string('d', 250), "7", false, new[] { ".step" }) < 1, "room in a short and in a too deep folder");

            // review 2026-12-10: saving in the order's 3D folder, or the reason to ask with Windows' Save window (nothing is written here)
            {
                var wrote = new List<string>();
                Func<string, string, IList<string>> write = (d, s) => { wrote.Add(d + "|" + s); return new[] { Path.Combine(d, s + ".step") }; };
                var ok = SaveInOrder(@"C:\o\7", "7", "T", false, new[] { ".step" }, write, day, d => true, f => false);
                Check(ok.Why == null && ok.Files != null && ok.Files.Count == 1 && wrote.Count == 1 && wrote[0] == @"C:\o\7\3D|7 T 2026-12-10", "a save in the order's 3D folder");
                var gone = SaveInOrder(@"\\down\o\7", "7", "T", false, new[] { ".step" }, write, day, d => false, f => false);
                Check(gone.Files == null && gone.Why == NoFolderWhy && wrote.Count == 1, "an order's folder that is not reachable is not written to: Windows asks");
                var far = SaveInOrder(@"C:\" + new string('d', 250), "7", "T", false, new[] { ".step" }, write, day, d => true, f => false);
                Check(far.Files == null && far.Why == TooLongWhy && wrote.Count == 1, "a too long path is not written to: Windows asks");
                var late = SaveInOrder(@"C:\o\7", "7", "T", false, new[] { ".step" }, (d, s) => throw new PathTooLongException(), day, d => true, f => false);
                Check(late.Files == null && late.Why == TooLongWhy, "a path Windows finds too long asks instead of failing");
                bool stopped = false;
                try { FreeTyped(@"C:\x", "a", new[] { ".step" }, f => true); } catch (ToolStop ex) { stopped = !ex.Message.Contains(@"C:\x"); }
                Check(stopped, "too many files with one name stops with plain words (no folder, nothing for the log)");
            }

            // review 2026-12-10: Windows' Save window starts where a folder is; nothing is made
            Check(DialogStart(@"C:\last", d => true, @"C:\dc\3D") == @"C:\last" && DialogStart(@"C:\last", d => d == @"C:\dc\3D", @"C:\dc\3D") == @"C:\dc\3D"
                  && DialogStart(null, d => d == @"C:\dc", @"C:\dc\3D") == @"C:\dc", "the Save window starts in the last folder, the DeepCarve 3D folder, or the DeepCarve folder");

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

            // review 2026-12-10: a stone never goes to another order's folder. Only the order the page showed at the click,
            // with the stone one of that drawing's, and still in front when saving, is the file's order.
            {
                var mine = Plan("24-1187", @"C:\Orders\24-1187", "24-1187", true, false);
                Check(mine.Dir == @"C:\Orders\24-1187\3D" && mine.Order == "24-1187" && mine.Why == null, "the order's own stone saves in its 3D folder");
                var other = Plan("24-1190", @"C:\Orders\24-1190", "24-1187", true, false);
                Check(other.Dir == null && other.Order == null && other.Why != null && other.Why.Contains("24-1190") && other.Why.Contains("24-1187"), "another order's drawing in front: Windows asks, the file is no order's");
                // owner 2026-12-10: the order's drawing in front is enough (the stone need not be put in it first)
                var loose = Plan("24-1190", @"C:\Orders\24-1190", "24-1190", false, false);
                Check(loose.Dir == @"C:\Orders\24-1190\3D" && loose.Order == "24-1190" && loose.Why == null, "a stone not yet in the order's drawing is saved in that order's 3D folder");
                var came = Plan("24-1190", @"C:\Orders\24-1190", null, true, false);
                Check(came.Dir == @"C:\Orders\24-1190\3D" && came.Order == "24-1190", "the page showed no order: the order of the drawing in front");
                var left = Plan(null, null, "24-1187", true, false);
                Check(left.Dir == null && left.Order == null && left.Why != null, "the order's drawing no longer in front: Windows asks");
                var none = Plan(null, null, null, false, false);
                Check(none.Dir == null && none.Order == null && none.Why == null, "no order: Windows asks, with nothing to explain");
                var else1 = Plan("24-1187", @"C:\Orders\24-1187", "24-1187", true, true);
                Check(else1.Dir == null && else1.Order == "24-1187" && else1.Why == null, "Save somewhere else keeps the order in the name");
                Check(Plan("24-1187", " ", "24-1187", true, false).Dir == null && Plan("a7", @"C:\o\a7", " A7 ", true, false).Dir == @"C:\o\a7\3D", "no folder, and the order compared without case");
                Check(WhyWords(null) == "" && WhyWords(other.Why).StartsWith(" It was not put in an order's 3D folder: order 24-1190's drawing") && WhyWords(other.Why).EndsWith("."), "the words of why Windows asked");
            }

            // the folder listing's kind
            Check(KindOf("3D", "a.step") == "3d" && KindOf("3D", "notes.txt") == "3d" && KindOf(@"proofs\3D", "a.usdz") == "3d", "files in a 3D folder are kind 3d");
            Check(KindOf(@"3D\old", "notes.txt") == "3d" && KindOf("3d/old/more", "a.png") == "3d" && KindOf(@"old\3Dx\y", "a.png") == null, "files in a folder inside a 3D folder are kind 3d too");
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
