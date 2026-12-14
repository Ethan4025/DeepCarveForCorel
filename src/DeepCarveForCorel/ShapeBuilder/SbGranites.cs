using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// The granites the Shape Builder offers, and the Gemstone Memorials granite photos (the shop's own) added to
    /// DeepCarve's granite library.
    ///
    /// Gemstone photos: the Shape Builder page ships them in ui\shapebuilder\granites (one JPEG or PNG per granite, named
    /// by the builder's granite id, e.g. "african-red.jpg"; an optional index.json there gives each one's name and photo
    /// size: [{ "id", "name", "file", "size" }] or { "&lt;id&gt;": { "name", "file", "size" } }). <see cref="AutoImport"/> puts each
    /// one into Documents\DeepCarve\Granite Fills\Fills\&lt;Name&gt; in the library's own format (Fill.settings, Thumbnail.png,
    /// Polish.fil) with a gemstone.json mark. A folder there that has no gemstone.json is the shop's own granite and is
    /// never touched. Nothing is ever written into the read-only Granite Textures folder.
    ///
    /// Preference: where a Gemstone granite and a Granite Textures granite have the same name, <see cref="BridgeList"/> offers
    /// the Gemstone one (and <see cref="FillsLibrary.FindByName"/> already prefers DeepCarve's own).
    /// </summary>
    internal static class SbGranites
    {
        public const string Mark = "gemstone.json";
        private static readonly object Gate = new object();
        private static bool _autoDone;

        /// <summary>Where the Shape Builder page keeps the Gemstone photos (inside the add-on folder).</summary>
        public static string SourceFolder => Path.Combine(DockerUI.Folder, "ui", "shapebuilder", "granites");

        public static bool IsGemstone(Granite g)
        {
            try { return g != null && g.Own && File.Exists(Path.Combine(g.Folder, Mark)); } catch { return false; }
        }

        // ------------------------------------------------------------------ choosing among granites of the same name

        private static Granite Best(IEnumerable<Granite> same)
        {
            var g = same.ToList();
            return g.FirstOrDefault(IsGemstone) ?? g.FirstOrDefault(x => x.Own) ?? g.First();
        }

        /// <summary>
        /// The granite to fill a piece with: the key asked for, or (a builder granite id or a name) the best granite of that
        /// name. When it has no picture for the finish, another granite of the same name that has one; when none has, a
        /// granite whose name is the same by <see cref="Twin"/> (Grey / Gray, a trailing "HD": "Georgia Grey" takes the Rock
        /// Pitch picture of "Georgia Gray", "Silver Cloud Grey" of "Silver Cloud HD"; Grey / Gray, a trailing "HD", then a
        /// trailing "Gray"; "Impala Black (South African)" of "Impala Black HD", see SameStone). Only that last step uses the looser name; which granite is chosen (the key, the best of that
        /// exact name) does not. Null when none.
        /// </summary>
        public static Granite Resolve(string keyOrName, GraniteFinish finish, out string note) => Resolve(keyOrName, finish, out note, out _);

        /// <summary>
        /// <see cref="Resolve(string, GraniteFinish, out string)"/>, and <paramref name="owner"/>: the granite the piece IS
        /// (its tag's key and name, what the builder saves). That is the granite returned, except when the picture comes from
        /// a <see cref="Twin"/> granite (another name): then the twin only lends its picture and the piece stays the granite
        /// asked for (Georgia Grey filled with Georgia Gray's Rock Pitch picture is still Georgia Grey).
        /// </summary>
        public static Granite Resolve(string keyOrName, GraniteFinish finish, out string note, out Granite owner) => Resolve(keyOrName, finish, out note, out owner, null);

        /// <summary>
        /// As above; <paramref name="basePiece"/> (owner, 2026-12-10): the picture is for a base (true) or a top piece (false),
        /// which only matters for Rock Pitch (Horizontal.fil / Vertical.fil on a base, Rough.fil on a top piece). Null: either.
        /// </summary>
        public static Granite Resolve(string keyOrName, GraniteFinish finish, out string note, out Granite owner, bool? basePiece) =>
            Resolve(keyOrName, finish, out note, out owner, basePiece, FillsLibrary.All(), FillsLibrary.Find);

        /// <summary>
        /// <see cref="Resolve(string, GraniteFinish, out string, out Granite, bool?)"/> among <paramref name="all"/> granites
        /// (<paramref name="find"/>: a granite by its key). For the self-test.
        /// </summary>
        internal static Granite Resolve(string keyOrName, GraniteFinish finish, out string note, out Granite owner, bool? basePiece,
                                        IReadOnlyList<Granite> all, Func<string, Granite> find)
        {
            // owner, 2026-12-10: Steeled and Dusted are made from a granite's Frost.fil. One made from Polish.fil only (the
            // Gemstone photos, 256 px for some) comes out darker than Sawn and coarse, so a granite of the same name, or a
            // twin, that has Frost.fil is taken first; the Polish.fil only picture is the last resort
            if (FillsFinish.Picture(finish) == GraniteFinish.Frost)
            {
                var r = Pick(keyOrName, finish, x => FillsSteeled.HasFrost(x), all, find, out note, out owner, out var found);
                if (r == null || found) return r;
            }
            // owner, 2026-12-12: Sawn and Rock Pitch are made from Polish.fil for a granite with no real picture (FillsMade), so
            // every computer shows the granite's color; a real picture (its own, a granite of the same name, a twin) is taken
            // first, the made one only when none has one
            else if (FillsMade.KindFor(finish, true, basePiece == true) != null)
            {
                var r = Pick(keyOrName, finish, x => HasFinish(x, finish, basePiece, true), all, find, out note, out owner, out var found);
                if (r == null || found) return r;
            }
            return Pick(keyOrName, finish, x => HasFinish(x, finish, basePiece), all, find, out note, out owner, out _);
        }

        // the granite asked for, or the best of that name; when it has no picture (has false) another of that name, then a
        // twin, that has one. found: a granite with a picture was returned (false: the one asked for, without a picture)
        private static Granite Pick(string keyOrName, GraniteFinish finish, Func<Granite, bool> has, IReadOnlyList<Granite> all, Func<string, Granite> find,
                                    out string note, out Granite owner, out bool found)
        {
            note = null;
            owner = null;
            found = false;
            if (string.IsNullOrWhiteSpace(keyOrName)) return null;
            var g = find(keyOrName);
            var name = g?.Name ?? Words(keyOrName.Contains("/") ? keyOrName.Substring(keyOrName.LastIndexOf('/') + 1) : keyOrName);
            var same = all.Where(x => Simple(x.Name) == Simple(name) || Simple(Path.GetFileName(x.Folder)) == Simple(name)).ToList();
            if (g == null && same.Count > 0) g = Best(same);
            if (g == null) return null;
            owner = g;
            if (FillsFinish.IsPlain(finish) || has(g)) { found = true; return g; }
            var other = same.Where(x => x != g).OrderBy(x => IsGemstone(x) ? 0 : x.Own ? 1 : 2).FirstOrDefault(has);
            if (other == null)
            {
                // the same granite spelled another way (the Granite textures say Gray and add HD): only by the granites'
                // names, never their folders (folder CatsEyeHD is "Cat's Eye Red", not "Cat's Eye Brown")
                var twin = Twin(g.Name);
                if (twin.Length > 0)
                    other = all.Where(x => x != g && !same.Contains(x) && Twin(x.Name) == twin)
                        .OrderBy(x => IsGemstone(x) ? 0 : x.Own ? 1 : 2).FirstOrDefault(has);
            }
            if (other != null)
            {
                bool twinned = Simple(other.Name) != Simple(g.Name);
                if (!twinned) owner = other;   // a copy of the same name: the piece takes it, as before 2026-12-06
                var from = twinned ? other.Name + " in " : "";
                note = g.Name + ": the " + FillsFinish.Words(finish) + " picture comes from " + from + (other.Own ? "DeepCarve's granite library." : "the Granite textures folder.");
                found = true;
                return other;
            }
            return g;
        }

        /// <summary>
        /// A looser <see cref="Simple"/> name, used only to find a picture the chosen granite lacks: Grey is Gray, and a
        /// trailing "HD", then a trailing "Gray", is left out ("Silver Cloud Grey", "SIlverCloudHD", "Silver Cloud Gray" are
        /// all "silvercloud"). Never empty for a name that has letters ("Gray" stays "gray"). Two different colors must never
        /// share a twin (checked against the real Gemstone and Granite textures names when it was written, 2026-12-06; check
        /// again when either library gains granites: dropping "Gray" could join a new "X" with an "X Gray").
        /// Then <see cref="SameStone"/>: a stone known by two different names.
        /// </summary>
        public static string Twin(string s)
        {
            var t = Simple(s).Replace("grey", "gray");
            if (t.Length > 2 && t.EndsWith("hd", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 2);
            if (t.Length > 4 && t.EndsWith("gray", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 4);
            return SameStone.TryGetValue(t, out var same) ? same : t;
        }

        /// <summary>
        /// Stones the two libraries name differently (the owner said they are the same stone): the <see cref="Twin"/> of
        /// one name -> the <see cref="Twin"/> of the other. Like the rest of <see cref="Twin"/>, it only lends pictures; the
        /// piece keeps the granite asked for. Exact names only ("Indian Impala" is another stone and is not here).
        /// 2026-12-07: Gemstone "Impala Black (South African)" is the Granite textures' "Impala Black HD" (folder NightBlackHD).
        /// </summary>
        private static readonly Dictionary<string, string> SameStone = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["impalablacksouthafrican"] = "impalablack",
        };

        // a picture for the finish, without making one (Steeled: FillsSteeled.CanMake; Sawn, Rock Pitch: FillsMade.CanMake);
        // basePiece null: a top piece's or a base's. real: only a real picture counts (Granite.HasReal), not one DeepCarve makes
        private static bool HasFinish(Granite g, GraniteFinish f, bool? basePiece = null, bool real = false)
        {
            Func<bool, bool, bool> has = (wide, b) => real ? g.HasReal(f, wide, b) : g.Has(f, wide, b);
            if (basePiece != true && (has(true, false) || has(false, false))) return true;
            return basePiece != false && (has(true, true) || has(false, true));
        }

        // ------------------------------------------------------------------ the Gemstone photos into the library

        /// <summary>Once per CorelDRAW session, when the Shape Builder opens (setting on): adds new photos on a worker thread.</summary>
        public static void AutoImport(Action<ImportResult> done)
        {
            if (_autoDone) return;
            _autoDone = true;
            if (!ToolSettings.Switch(ShapeBuilderTools.AutoGemstoneKey, true)) return;
            if (!Directory.Exists(SourceFolder)) return;
            // OwnRoot is resolved here (CorelDRAW's thread): the settings are read once
            string root;
            try { root = FillsLibrary.OwnRoot; } catch (Exception ex) { Log.Write("shape builder: granite library folder not usable: " + ex.Message); return; }
            var size = ToolSettings.Number(ShapeBuilderTools.PhotoSizeKey);
            var t = new Thread(() =>
            {
                ImportResult r;
                try { r = ImportInto(root, size, false); }
                catch (Exception ex) { Log.Write("shape builder: Gemstone granites not added: " + ex.Message); return; }
                try { done?.Invoke(r); } catch { }
            }) { IsBackground = true, Name = "DeepCarve Gemstone granites" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        public sealed class ImportResult
        {
            public int Added, Updated, Same, Skipped, Failed;
            public List<string> SkippedNames = new List<string>();
            public string Message;
            public bool Changed => Added + Updated > 0;
        }

        private sealed class Photo { public string Id, Name, File, Folder; public double Size; }

        private static ImportResult ImportInto(string root, double size, bool tellAll)
        {
            lock (Gate)
            {
                var r = new ImportResult();
                if (size <= 0) size = 12;
                foreach (var p in Photos())
                {
                    try
                    {
                        var name = FillsLibrary.Clean(p.Name);
                        var folderName = FillsLibrary.FolderName(string.IsNullOrWhiteSpace(p.Folder) ? name : p.Folder);
                        if (folderName.Length == 0) { r.Failed++; continue; }
                        var dir = Path.Combine(root, folderName);
                        var mark = Path.Combine(dir, Mark);
                        var hash = Hash(p.File);
                        if (Directory.Exists(dir) && !File.Exists(mark)) { r.Skipped++; r.SkippedNames.Add(name); continue; }   // the shop's own granite
                        if (!Directory.Exists(dir) && ShopHas(root, folderName)) { r.Skipped++; r.SkippedNames.Add(name); continue; }
                        bool update = File.Exists(mark);
                        if (update)
                        {
                            string had = null;
                            try { had = (string)JObject.Parse(File.ReadAllText(mark))["hash"]; } catch { }
                            if (had == hash && File.Exists(Path.Combine(dir, "Polish.fil"))) { r.Same++; continue; }
                        }
                        Directory.CreateDirectory(dir);
                        WritePictures(p.File, dir);
                        var tileSize = p.Size > 0 ? p.Size : size;
                        File.WriteAllText(Path.Combine(dir, "Fill.settings"),
                            name + "|" + tileSize.ToString("0.##", CultureInfo.InvariantCulture) + "|gemstone photo " + Words(p.Id).ToLowerInvariant(), new UTF8Encoding(false));
                        File.WriteAllText(mark, new JObject
                        {
                            ["source"] = "Gemstone Memorials photo (Shape Builder)", ["id"] = p.Id, ["file"] = Path.GetFileName(p.File),
                            ["hash"] = hash, ["size"] = tileSize, ["added"] = DateTime.Now.ToString("s")
                        }.ToString(), new UTF8Encoding(false));
                        if (update) r.Updated++; else r.Added++;
                    }
                    catch (Exception ex) { r.Failed++; Log.Write("shape builder: Gemstone granite " + p.Id + " not added: " + ex.Message); }
                }
                var words = new List<string>();
                if (r.Added > 0) words.Add(r.Added + " added");
                if (r.Updated > 0) words.Add(r.Updated + " brought up to date");
                if (r.Same > 0 && tellAll) words.Add(r.Same + " already there");
                if (r.Failed > 0) words.Add(r.Failed + " could not be added (see the log)");
                r.Message = (words.Count == 0 ? "No Gemstone granite photos were found." : "Gemstone granites: " + string.Join(", ", words) + ".")
                    + (r.SkippedNames.Count > 0 && tellAll ? "\n\nLeft as they are, because the shop made its own granite with that name: " + string.Join(", ", r.SkippedNames) + "." : "")
                    + (r.Added + r.Updated + r.Same > 0 && tellAll ? "\n\nThey are in DeepCarve's granite library (Documents\\DeepCarve\\Granite Fills). Each has the Polished picture; other finishes come from a granite of the same name when there is one." : "");
                Log.Write("shape builder: Gemstone granites " + r.Added + " added, " + r.Updated + " updated, " + r.Same + " same, " + r.Skipped + " kept, " + r.Failed + " failed");
                return r;
            }
        }

        // a folder of the shop's own (no gemstone mark) whose name is the same once spaces and signs are left out
        private static bool ShopHas(string root, string folderName)
        {
            try
            {
                if (!Directory.Exists(root)) return false;
                var n = Simple(folderName);
                return Directory.GetDirectories(root).Any(d => Simple(Path.GetFileName(d)) == n && !File.Exists(Path.Combine(d, Mark)));
            }
            catch { return false; }
        }

        /// <summary>
        /// Bridge 3.3 "granites": every granite of the library (DeepCarve's own first, then the read-only Granite Textures),
        /// with the Shape Builder granite id when the names match (a Gemstone photo's own id first).
        /// { granites: [{ key, name, thumb, tileIn, source: "dc" | "textures", builderId }] }
        /// </summary>
        public static object BridgeList()
        {
            var ids = new Dictionary<string, string>();
            foreach (var p in ReadIndex(SourceFolder))
                if (!string.IsNullOrWhiteSpace(p.Id))
                {
                    var n = Simple(string.IsNullOrWhiteSpace(p.Name) ? Words(p.Id) : p.Name);
                    if (n.Length > 0 && !ids.ContainsKey(n)) ids[n] = p.Id;
                }
            var list = new List<object>();
            foreach (var g in FillsLibrary.All().OrderBy(x => x.Own ? 0 : 1).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                string builderId = null;
                if (IsGemstone(g)) { try { builderId = (string)JObject.Parse(File.ReadAllText(Path.Combine(g.Folder, Mark)))["id"]; } catch { } }
                if (builderId == null) ids.TryGetValue(Simple(g.Name), out builderId);
                list.Add(new { key = g.Key, name = g.Name, thumb = g.Thumb, tileIn = g.Size > 0 ? g.Size : 12, source = g.Own ? DcRoot : TexturesRoot, builderId });
            }
            return new { granites = list };
        }

        // ------------------------------------------------------------------ the pictures the drawing is filled with

        /// <summary>
        /// The docker's address of the granite pictures: https://dcart.local/fills/{dc|textures}/{folder}/{file}. Not on
        /// deepcarve.local (owner, 2026-12-09): that host is mapped to the ui folder, so WebView2 never asked the add-on for
        /// these and every one was a 404 (Proof3D.Proof3DArt.ArtHost says more). Served with <see cref="FillHeaders"/>.
        /// </summary>
        public const string FillsPrefix = Proof3D.Proof3DArt.ArtOrigin + "/fills/";
        /// <summary>The headers of a granite picture (a JPEG, kept an hour), readable by the docker pages (CORS).</summary>
        public const string FillHeaders = "Content-Type: image/jpeg\r\nCache-Control: max-age=3600\r\nX-Content-Type-Options: nosniff\r\n" + Proof3D.Proof3DArt.AllowPage;

        /// <summary>The root tokens of a picture address: DeepCarve's own granite library, the read-only Granite Textures.</summary>
        public const string DcRoot = "dc", TexturesRoot = "textures";

        /// <summary>The read-only Granite Textures folder (Documents\DeepCarve\Granite Textures), or null when it is not there.</summary>
        public static string TexturesFolder
        {
            get { var p = FillsLibrary.TexturesRoot; return p != null && Directory.Exists(p) ? p : null; }
        }

        /// <summary>
        /// Bridge 3.12 "fills" { granite: { id, name, key }, finishes: [finish ids], looks: { shop finish id: look } } -> { granite, key, name, finishes, notes }.
        /// For each builder finish: the picture CorelDRAW fills a face of that finish with when the piece is put on the
        /// page, worked out by the same code: <see cref="SbDraw.GraniteWord"/>, <see cref="SbDraw.MapFinish"/>,
        /// <see cref="Resolve"/>, <see cref="FillsGranite.PictureFor"/> (wide = the face is wider than tall) and
        /// <see cref="FillsGranite.TileSize"/>. finishes[id] = { finish: "Polish" | "Frost" | "Dusted" | "Rough" | "Pitched" |
        /// "Starburst" | "Lettering" | "White" (the library's own names, shown as Polished, Steeled, Dusted, Sawn, Rock Pitch,
        /// Starburst; Dusted shows the Steeled picture), plain, stretch, wide: PIC | null, tall: PIC | null, baseWide: PIC |
        /// null, baseTall: PIC | null };
        /// PIC = { url, key, name, tileIn, tileH, cover?, bright? }. plain: a plain gray, no picture. stretch: one picture covers
        /// the face's box (Rock Pitch, Starburst); else repeated tiles tileIn × tileH inches. wide is used for a face wider than
        /// tall, tall otherwise. Owner, 2026-12-10: wide / tall are for a top piece (anything but a base), baseWide / baseTall
        /// for a base or sub-base (a columbarium's base too); they differ only for Rock Pitch: Rough.fil (the rock face photo,
        /// cover: true, one picture over the face in its own proportion, FillsFinish.Covered) on a top piece, Horizontal.fil /
        /// Vertical.fil stretched to the face on a base. bright: true when the Steeled picture could not be made and the
        /// Frost.fil picture stands in for it (the page shows it a little brighter). Null: no picture (CorelDRAW shows the
        /// finish's gray). k: that gray (CMYK K, 0-100), what CorelDRAW shows for a face with no picture.
        /// library: false when the granite is not in the granite library (every face is its finish's gray in CorelDRAW).
        /// </summary>
        public static object BridgeFills(JObject args)
        {
            var word = SbDraw.GraniteWord(args?["granite"]);
            var ids = new List<string>();
            if (args?["finishes"] is JArray list)
                foreach (var t in list)
                {
                    var s = t.Type == JTokenType.String ? ((string)t ?? "").Trim() : null;
                    if (!string.IsNullOrEmpty(s) && s.Length <= 80 && !ids.Contains(s)) ids.Add(s);
                    if (ids.Count >= 60) break;
                }
            if (ids.Count == 0) ids.AddRange(new[] { "polished", "steeled", "sawn", "rock", "starburst" });
            var notes = new List<string>();
            var finishes = new JObject();
            Granite main = null;
            if (!string.IsNullOrWhiteSpace(word)) main = Resolve(word, GraniteFinish.Polish, out _);
            foreach (var id in ids)
            {
                var f = SbDraw.MapFinish(id, SbDraw.LookOf(args?["looks"], id));
                var o = new JObject { ["finish"] = f.ToString(), ["k"] = FillsFinish.K(f), ["hex"] = FinishShades.HexOf(FillsFinish.K(f)), ["plain"] = FillsFinish.IsPlain(f), ["stretch"] = FillsFinish.Stretched(f), ["wide"] = null, ["tall"] = null };
                o["baseWide"] = null; o["baseTall"] = null;
                if (!FillsFinish.IsPlain(f) && main != null)
                {
                    var g = Resolve(word, f, out var note, out _, false);
                    if (note != null && !notes.Contains(note)) notes.Add(note);
                    if (g != null)
                    {
                        o["wide"] = Pic(g, f, 2, 1);
                        o["tall"] = Pic(g, f, 1, 2);
                    }
                    // a base's pictures (only Rock Pitch differs): the same granite as before when it has them
                    string nb = null;
                    var gb = FillsFinish.Picture(f) == GraniteFinish.Pitched ? Resolve(word, f, out nb, out _, true) : g;
                    if (nb != null && !notes.Contains(nb)) notes.Add(nb);
                    if (gb != null)
                    {
                        o["baseWide"] = Pic(gb, f, 2, 1, true);
                        o["baseTall"] = Pic(gb, f, 1, 2, true);
                    }
                }
                finishes[id] = o;
            }
            return new { granite = word, key = main?.Key, name = main?.Name, library = main != null, finishes, notes };
        }

        /// <summary>
        /// The granite picture of a face design's granite-filled shape for the 3D views' vector reading (Proof3D\FaceVector):
        /// { url, key, name, tileIn, tileH } of the library granite <paramref name="key"/> in <paramref name="finish"/>, or null
        /// (a plain finish, a granite not in the library). Files only, no CorelDRAW call.
        /// </summary>
        internal static JToken PictureFor(string key, GraniteFinish finish)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(key) || FillsFinish.IsPlain(finish)) return null;
                var g = Resolve(key, finish, out _);
                return g == null ? null : Pic(g, finish, 1, 1);
            }
            catch { return null; }
        }

        // the picture of a face of this box, as FillsGranite.Put picks and sizes it (basePiece: for a base, owner 2026-12-10)
        private static JToken Pic(Granite g, GraniteFinish f, double w, double h, bool basePiece = false)
        {
            var file = FillsGranite.PictureFor(g, f, w, h, basePiece);
            var url = FillUrl(g, file);
            if (url == null) return null;
            var (tw, th) = FillsGranite.TileSize(g, file);
            var o = new JObject { ["url"] = url, ["key"] = g.Key, ["name"] = g.Name, ["tileIn"] = Math.Round(tw, 4), ["tileH"] = Math.Round(th, 4) };
            if (FillsFinish.Covered(f, basePiece)) o["cover"] = true;
            // Steeled that could not be made shows Frost.fil: the page shows it a little brighter (never an error)
            if (FillsFinish.Picture(f) == GraniteFinish.Frost && !FillsSteeled.IsMade(file)) o["bright"] = true;
            return o;
        }

        /// <summary>The root tokens of a made Steeled picture's address (FillsSteeled: Granite Fills\Steeled\gt or dc).</summary>
        public const string SteeledTexturesRoot = "steeled-textures", SteeledDcRoot = "steeled-dc";
        /// <summary>The root tokens of a made Sawn or Rock Pitch picture's address (FillsMade: Granite Fills\Made\gt or dc, 2026-12-12).</summary>
        public const string MadeTexturesRoot = "made-textures", MadeDcRoot = "made-dc";

        internal static string FillUrl(Granite g, string file)
        {
            if (g == null || string.IsNullOrEmpty(file)) return null;
            string v = "";
            try { v = "?v=" + File.GetLastWriteTimeUtc(file).Ticks.ToString("x"); } catch { }
            var folder = Uri.EscapeDataString(Path.GetFileName(g.Folder.TrimEnd('\\', '/')));
            // owner, 2026-12-10: the Steeled picture DeepCarve made, from its own cache folder
            if (FillsSteeled.IsMade(file)) return FillsPrefix + (g.Own ? SteeledDcRoot : SteeledTexturesRoot) + "/" + folder + "/" + FillsSteeled.FileName + v;
            // owner, 2026-12-12: a Sawn or Rock Pitch picture DeepCarve made from Polish.fil (FillsMade), from its own cache folder
            var madeKind = FillsMade.IsMade(file) ? FillsMade.KindOf(Path.GetFileName(file)) : null;
            if (madeKind != null) return FillsPrefix + (g.Own ? MadeDcRoot : MadeTexturesRoot) + "/" + folder + "/" + FillsMade.NameOf(madeKind.Value) + v;
            return FillsPrefix + (g.Own ? DcRoot : TexturesRoot) + "/" + folder + "/" + Uri.EscapeDataString(Path.GetFileName(file)) + v;
        }

        /// <summary>
        /// The file behind a https://dcart.local/fills/... address, or null. Only a granite picture (.fil named for a
        /// finish) inside DeepCarve's own library (<paramref name="ownRoot"/>) or the Granite Textures folder
        /// (<paramref name="texturesRoot"/>, read only); nothing else is ever served.
        /// </summary>
        public static string FillFile(string uri, string ownRoot, string texturesRoot) => FillFile(uri, ownRoot, texturesRoot, null);

        /// <summary>
        /// As above, and (owner, 2026-12-10) the Steeled pictures DeepCarve made under <paramref name="steeledRoot"/>
        /// (Granite Fills\Steeled): .../fills/steeled-textures|steeled-dc/{folder}/Steeled.fil, that exact name only, in that
        /// granite's own folder of the cache (gt or dc), never anything else there.
        /// </summary>
        public static string FillFile(string uri, string ownRoot, string texturesRoot, string steeledRoot) => FillFile(uri, ownRoot, texturesRoot, steeledRoot, null);

        /// <summary>
        /// As above, and (owner, 2026-12-12) the Sawn and Rock Pitch pictures DeepCarve made under <paramref name="madeRoot"/>
        /// (Granite Fills\Made, FillsMade): .../fills/made-textures|made-dc/{folder}/Sawn.fil | Rock.fil | RockAcross.fil |
        /// RockDown.fil, those exact names only, in that granite's own folder of the cache, never anything else there.
        /// </summary>
        public static string FillFile(string uri, string ownRoot, string texturesRoot, string steeledRoot, string madeRoot)
        {
            try
            {
                if (string.IsNullOrEmpty(uri) || !uri.StartsWith(FillsPrefix, StringComparison.OrdinalIgnoreCase)) return null;
                var rest = uri.Substring(FillsPrefix.Length);
                int cut = rest.IndexOfAny(new[] { '?', '#' });
                if (cut >= 0) rest = rest.Substring(0, cut);
                var bits = rest.Split('/');
                if (bits.Length != 3) return null;
                bool made = bits[0].Equals(SteeledDcRoot, StringComparison.OrdinalIgnoreCase) || bits[0].Equals(SteeledTexturesRoot, StringComparison.OrdinalIgnoreCase);
                bool madeFin = bits[0].Equals(MadeDcRoot, StringComparison.OrdinalIgnoreCase) || bits[0].Equals(MadeTexturesRoot, StringComparison.OrdinalIgnoreCase);
                var root = bits[0].Equals(DcRoot, StringComparison.OrdinalIgnoreCase) ? ownRoot : bits[0].Equals(TexturesRoot, StringComparison.OrdinalIgnoreCase) ? texturesRoot
                    : made ? (string.IsNullOrEmpty(steeledRoot) ? null : Path.Combine(steeledRoot, bits[0].Equals(SteeledDcRoot, StringComparison.OrdinalIgnoreCase) ? FillsSteeled.OwnSub : FillsSteeled.TexturesSub))
                    : madeFin ? (string.IsNullOrEmpty(madeRoot) ? null : Path.Combine(madeRoot, bits[0].Equals(MadeDcRoot, StringComparison.OrdinalIgnoreCase) ? FillsSteeled.OwnSub : FillsSteeled.TexturesSub))
                    : null;
                if (string.IsNullOrEmpty(root)) return null;
                var folder = Uri.UnescapeDataString(bits[1]);
                var name = Uri.UnescapeDataString(bits[2]);
                var bad = Path.GetInvalidFileNameChars();
                if (folder.Length == 0 || name.Length == 0 || folder == "." || folder == ".." || folder.IndexOfAny(bad) >= 0 || name.IndexOfAny(bad) >= 0) return null;
                if (made ? !string.Equals(name, FillsSteeled.FileName, StringComparison.OrdinalIgnoreCase)
                    : madeFin ? FillsMade.KindOf(name) == null : FillsFinish.FromFileName(name) == null) return null;
                // a made Steeled, Sawn or Rock Pitch picture is served only from its cache, never from a granite folder
                if (!made && string.Equals(name, FillsSteeled.FileName, StringComparison.OrdinalIgnoreCase)) return null;
                if (!madeFin && FillsMade.KindOf(name) != null) return null;
                var full = Path.GetFullPath(Path.Combine(root, folder, name));
                var top = Path.GetFullPath(root).TrimEnd('\\') + "\\";
                if (!full.StartsWith(top, StringComparison.OrdinalIgnoreCase)) return null;
                if (!File.Exists(full)) return null;
                // a folder or picture that is a shortcut (junction, link) could point outside the library: never followed
                if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) return null;
                if ((File.GetAttributes(Path.GetDirectoryName(full)) & FileAttributes.ReparsePoint) != 0) return null;
                return full;
            }
            catch { return null; }
        }

        private static IEnumerable<Photo> Photos()
        {
            var src = SourceFolder;
            if (!Directory.Exists(src)) yield break;
            var files = Directory.GetFiles(src).Where(f => Regex.IsMatch(Path.GetExtension(f), @"^\.(jpe?g|png)$", RegexOptions.IgnoreCase)).ToList();
            var index = ReadIndex(src);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in index)
            {
                var file = e.File != null ? Path.Combine(src, Path.GetFileName(e.File)) : files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals(e.Id, StringComparison.OrdinalIgnoreCase));
                if (file == null || !File.Exists(file)) continue;
                seen.Add(file);
                if (string.IsNullOrWhiteSpace(e.Name)) e.Name = Words(e.Id ?? Path.GetFileNameWithoutExtension(file));
                if (string.IsNullOrWhiteSpace(e.Id)) e.Id = Path.GetFileNameWithoutExtension(file);
                e.File = file;
                yield return e;
            }
            foreach (var f in files.Where(f => !seen.Contains(f)))
            {
                var id = Path.GetFileNameWithoutExtension(f);
                yield return new Photo { Id = id, Name = Words(id), File = f };
            }
        }

        private static List<Photo> ReadIndex(string src)
        {
            var list = new List<Photo>();
            var p = Path.Combine(src, "index.json");
            if (!File.Exists(p)) return list;
            try
            {
                var t = JToken.Parse(File.ReadAllText(p, Encoding.UTF8));
                IEnumerable<(string Id, JToken V)> items = t is JArray a ? a.Select(x => ((string)x["id"], x))
                    : t is JObject o ? o.Properties().Select(x => (x.Name, x.Value)) : Enumerable.Empty<(string, JToken)>();
                foreach (var (id, v) in items)
                {
                    if (!(v is JObject vo)) continue;
                    double size = 0;
                    var sz = vo["tileIn"] ?? vo["size"] ?? vo["photoIn"] ?? vo["inches"];
                    if (sz != null && (sz.Type == JTokenType.Float || sz.Type == JTokenType.Integer)) size = (double)sz;
                    list.Add(new Photo { Id = id ?? (string)vo["id"], Name = (string)vo["name"], File = (string)vo["file"], Folder = (string)vo["folder"], Size = size > 0 && size < 240 ? size : 0 });
                }
            }
            catch (Exception ex) { Log.Write("shape builder: the Gemstone granite index could not be read: " + ex.Message); }
            return list;
        }

        // Polish.fil: the photo as JPEG (copied as it is when it is a JPEG); Thumbnail.png: 200 px wide
        private static void WritePictures(string photo, string dir)
        {
            BitmapSource frame;
            using (var fs = File.OpenRead(photo))
            {
                var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                frame = dec.Frames[0];
                frame.Freeze();
            }
            var fil = Path.Combine(dir, "Polish.fil");
            var tmp = fil + ".tmp";
            if (Regex.IsMatch(Path.GetExtension(photo), @"^\.jpe?g$", RegexOptions.IgnoreCase)) File.Copy(photo, tmp, true);
            else Save(new JpegBitmapEncoder { QualityLevel = 92 }, frame, tmp);
            Swap(tmp, fil);

            double k = frame.PixelWidth > 0 ? 200.0 / frame.PixelWidth : 1;
            BitmapSource thumb = k < 1 ? new TransformedBitmap(frame, new ScaleTransform(k, k)) : frame;
            var png = Path.Combine(dir, "Thumbnail.png");
            Save(new PngBitmapEncoder(), thumb, png + ".tmp");
            Swap(png + ".tmp", png);
        }

        private static void Save(BitmapEncoder enc, BitmapSource src, string path)
        {
            enc.Frames.Add(BitmapFrame.Create(src));
            using (var fs = File.Create(path)) enc.Save(fs);
        }

        private static void Swap(string tmp, string target)
        {
            if (File.Exists(target)) File.Delete(target);
            File.Move(tmp, target);
        }

        private static string Hash(string file)
        {
            using (var sha = SHA1.Create())
            using (var fs = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
        }

        // "african-red" -> "African Red", "AfricanRed" -> "African Red"
        public static string Words(string id)
        {
            var s = Regex.Replace(id ?? "", @"(?<=[a-z])(?=[A-Z0-9])", " ");
            s = Regex.Replace(s, @"[-_]+", " ").Trim();
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant());
        }

        public static string Simple(string s) => Regex.Replace((s ?? "").ToLowerInvariant(), @"[^a-z0-9]", "");
    }
}
