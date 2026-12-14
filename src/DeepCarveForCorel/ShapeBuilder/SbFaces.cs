using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Artboards;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// The Shape Builder's engraving faces (docs\ShapeBuilder_Bridge.md 3.9, 3.10): every face laid flat at true size, one
    /// SVG per face (engravable and non-engravable layers, 0.5" and 1" margin layers; 1 unit = 1 inch).
    ///   <see cref="Place"/> "facesToPages": each face on a NEW page of the drawing (page size = face size, named after the
    ///   face), imported at true size, the face outline filled as a granite piece (the face's granite and finish, granite
    ///   tag), margin outlines and non-engravable area locked, all in one undo step. Nothing is saved to disk here.
    ///   ("saveDesignedFaces", which saved the face pages that carry a design into the order folder, was taken out with
    ///   its button on 2026-12-06.)
    /// Face pages carry the page property "DeepCarveEngraveFace" = {"key", "fileName", "stone", "name", "label", "granite",
    /// "finish", "look"}; the shapes that came from the builder carry the shape tag "DeepCarveEngraveFace" (the face's key), so the design can be told apart.
    /// Since 2026-12-05 the mark also holds "w", "h", "link" { view, part, at } and "sync" { f, m }: every imported face is
    /// linked both ways with the stone on its main page (<see cref="SbLinks"/>, Bridge 3.9a), and <see cref="UpdatePages"/>
    /// rebuilds the face pages when the stone is updated (insert with updateFaces).
    /// </summary>
    internal static class SbFaces
    {
        public const string Tag = "DeepCarveEngraveFace";
        private const int MaxSvg = 20 * 1024 * 1024;

        /// <summary>The order whose drawing this is, and its folder (null, null when it is not an order drawing).</summary>
        public static (string Order, string Folder) OrderOf(Document d)
        {
            try
            {
                var file = d?.FullFileName;
                if (string.IsNullOrEmpty(file)) return (null, null);
                var order = ArtboardService.OrderOfFile(file);
                return order == null ? (null, null) : (order, Path.GetDirectoryName(file));
            }
            catch { return (null, null); }
        }

        private sealed class Face
        {
            public string Key, Id, Name, Svg, File, Granite, Finish, Look;
            // owner, 2026-12-08 (page names): the face's own name ("Front/Right End Edge"), the part it is on ("Tablet",
            // "Base", "Tablet, Left Wing") and, on an assembly, its piece's name and id ("main" for the root piece)
            public string FaceName, PartName, PieceName, Piece;
            public double W, H;
            // the two-way link (SbLinks): the view of the stone this face is ("front", "end" or null), its part's id, and
            // where the face's bottom left corner is in that view's box (null: centered on it)
            public string View, Part;
            public JArray At;
            /// <summary>Owner, 2026-12-08: "The one the shape builder imports first is the primary face." True for the
            /// first face of its piece in a first import, false for the piece's other faces, null when not decided here
            /// (an update, or the piece already has face pages: their marks keep what was decided then).</summary>
            public bool? First;
            /// <summary>Owner, 2026-12-08: "a toggle for engravable ... if it is off then it should keep it from being brought
            /// into the artboard as an individual or linked face." False: no new page, no link, no face view; a page it
            /// already has is left exactly as it is. A face sent without the field is engravable (older pages).</summary>
            public bool Engrave = true;
            /// <summary>Owner, 2026-12-09 (one Import / Update button): false for a face that may only be brought up to date
            /// (it has a page already) but gets no new page (an older page: a Rock Pitch face on a plain Update. Since 2026-12-10 the page sends true
            /// for every checked face). Missing means true.</summary>
            public bool Make = true;
        }

        /// <summary>The piece a face belongs to: its link part, else its key before the dot, else "".</summary>
        internal static string PieceOf(string part, string key)
        {
            var p = (part ?? "").Trim();
            if (p.Length > 0) return p;
            var k = key ?? "";
            int dot = k.IndexOf('.');
            return dot > 0 ? k.Substring(0, dot) : "";
        }

        /// <summary>
        /// The primary (first imported) face of each piece (owner, 2026-12-08): in the order Shape Builder sends the faces,
        /// the first face of each piece that has no face page yet is the primary face, the piece's other faces are not.
        /// A piece that already has face pages is left undecided (no entry): its first import decided it. Pure.
        /// </summary>
        internal static Dictionary<int, bool> Primaries(IList<(string Part, string Key)> faces, ICollection<string> piecesWithPages)
        {
            var result = new Dictionary<int, bool>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < (faces?.Count ?? 0); i++)
            {
                var piece = PieceOf(faces[i].Part, faces[i].Key);
                if (piecesWithPages != null && piecesWithPages.Contains(piece)) continue;
                result[i] = seen.Add(piece);
            }
            return result;
        }

        // the faces of facesToPages / insert's "faces" (Bridge 3.9), checked
        private static List<Face> ReadFaces(JObject args, string stem)
        {
            var list = args["faces"] as JArray;
            if (list == null || list.Count == 0) throw new ToolStop("There are no faces to put on pages.");
            // owner, 2026-12-09 (one button): every face of an assembly is sent with the stone (the unchecked ones without a drawing)
            if (list.Count > 200) throw new ToolStop("There are too many faces (" + list.Count + ") to put on pages at once.");
            var faces = new List<Face>();
            foreach (var t in list)
            {
                if (!(t is JObject o)) continue;
                var name = ((string)o["label"] ?? (string)o["name"] ?? (string)o["key"] ?? "Face").Trim();
                var svg = (string)o["svg"];
                // owner, 2026-12-08: a face switched off ("Engravable" off) is never put on a page, so it needs no drawing
                if (!Engraves(o["engrave"]))
                {
                    faces.Add(new Face
                    {
                        Key = (string)o["key"] ?? name, Name = name.Length > 120 ? name.Substring(0, 120) : name, Engrave = false,
                        Piece = Short(Str(o["piece"]), 60), Part = Short(Str((o["link"] as JObject)?["part"]), 60)
                    });
                    continue;
                }
                if (string.IsNullOrWhiteSpace(svg) || !svg.Contains("<svg")) throw new ToolStop("The face \"" + name + "\" has no drawing to put on a page.");
                if (Encoding.UTF8.GetByteCount(svg) > MaxSvg) throw new ToolStop("The face \"" + name + "\" is too big to put on a page.");
                double w = SbLinks.JNum(o["width"] ?? o["w"], 0), h = SbLinks.JNum(o["height"] ?? o["h"], 0);
                if (!(w >= 0.1 && w <= 2000 && h >= 0.1 && h <= 2000)) throw new ToolStop("The face \"" + name + "\" has no usable size (" + w + " x " + h + " in).");
                var key = (string)o["key"] ?? name;
                var file = SafeName((string)o["fileName"] ?? (stem + "-" + key));
                if (!file.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) file += ".svg";
                var link = o["link"] as JObject;
                var view = (string)link?["view"];
                JArray at = null;
                if (link?["at"] is JArray a && a.Count == 2 && a.All(v => v.Type == JTokenType.Float || v.Type == JTokenType.Integer) && a.All(v => Math.Abs((double)v) < 2000))
                    at = new JArray(Math.Round((double)a[0], 4), Math.Round((double)a[1], 4));
                faces.Add(new Face
                {
                    Key = key, Id = Short(Str(o["id"]), 120), Name = name.Length > 120 ? name.Substring(0, 120) : name, Svg = svg, W = w, H = h, File = file,
                    Granite = Short(GraniteOf(o["granite"]) ?? GraniteOf(args["granite"]), 200), Finish = Short(Str(o["finish"]), 60), Look = Short(Str(o["look"]), 40),
                    View = view == "front" || view == "end" ? view : null, Part = Short(Str(link?["part"]), 60), At = at,
                    FaceName = Short(Str(o["name"]), 80), PartName = Short(Str(o["part"]), 80),
                    PieceName = Short(Str(o["pieceName"]), 60), Piece = Short(Str(o["piece"]), 60),
                    Make = Engraves(o["make"])
                });
            }
            if (faces.Count == 0) throw new ToolStop("There are no faces to put on pages.");
            return faces;
        }

        /// <summary>The facet's "engrave" field (owner, 2026-12-08): false only when it says false; missing or anything
        /// else means engravable, so older pages and older builders keep working. Pure.</summary>
        internal static bool Engraves(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null || t.Type == JTokenType.Undefined) return true;
            if (t.Type == JTokenType.Boolean) return (bool)t;
            if (t.Type == JTokenType.String) return !string.Equals(((string)t).Trim(), "false", StringComparison.OrdinalIgnoreCase);
            if (t.Type == JTokenType.Integer) return (long)t != 0;
            return true;
        }

        /// <summary>
        /// Owner, 2026-12-08 (round 17, C2): "we should be able to just open the project instead of individual pieces". The
        /// faces of an assembly now come in with every piece's key ("p2.front" for an added piece; the first piece keeps
        /// "main.front"). Face pages imported one piece at a time all carried the first piece's keys and may have overwritten
        /// each other. True when the faces sent are an assembly's (a piece other than the first) and no face page of the stone
        /// belongs to another piece, while some page was made before pages kept their piece (no "piece" in its mark) and
        /// (review, owner 2026-12-08) shows the sign of it: its size is not its own face's but the same face of another piece
        /// (the base's 36 x 4 Front on the tablet's "main.front" page). Without that sign nothing was overwritten (only the first
        /// piece's faces were ever brought in) and nothing is said. Pure.
        /// </summary>
        internal static bool PiecewisePages(IEnumerable<(string Key, string Piece, double W, double H)> faces, IEnumerable<(string Key, bool HasPiece, double W, double H)> pages)
        {
            var fl = (faces ?? Enumerable.Empty<(string, string, double, double)>()).ToList();
            bool assembly = fl.Any(f => OtherPiece(f.Item2) || OtherPiece(KeyPart(f.Item1)));
            if (!assembly) return false;
            var list = (pages ?? Enumerable.Empty<(string, bool, double, double)>()).ToList();
            if (list.Count == 0) return false;
            if (list.Any(p => OtherPiece(KeyPart(p.Item1)))) return false;
            bool Same(double w1, double h1, double w2, double h2) =>
                w1 > 0 && h1 > 0 && w2 > 0 && h2 > 0 && ((Math.Abs(w1 - w2) <= 0.05 && Math.Abs(h1 - h2) <= 0.05) || (Math.Abs(w1 - h2) <= 0.05 && Math.Abs(h1 - w2) <= 0.05));
            foreach (var p in list.Where(x => !x.Item2))
            {
                var own = fl.FirstOrDefault(f => f.Item1 == p.Item1);
                if (own.Item1 != null && Same(own.Item3, own.Item4, p.Item3, p.Item4)) continue;      // still its own face's size
                var local = KeyLocal(p.Item1);
                if (fl.Any(f => OtherPiece(KeyPart(f.Item1)) && KeyLocal(f.Item1) == local && Same(f.Item3, f.Item4, p.Item3, p.Item4))) return true;
            }
            return false;
        }
        private static string KeyLocal(string key) { var k = key ?? ""; int dot = k.IndexOf('.'); return dot > 0 ? k.Substring(dot + 1) : k; }

        // "p2" (an added piece of an assembly), "p2-wingL" (its wing); the first piece is "main" (SBPlace.partId)
        private static bool OtherPiece(string part) => !string.IsNullOrEmpty(part) && Regex.IsMatch(part, @"^p\d+(-|$)");
        private static string KeyPart(string key) { var k = key ?? ""; int dot = k.IndexOf('.'); return dot > 0 ? k.Substring(0, dot) : k; }

        /// <summary>Checks of the pure parts of round 17 (owner, 2026-12-08): the engrave field and the piece-by-piece note.</summary>
        internal static List<string> SelfTest17()
        {
            var bad = new List<string>();
            if (!Engraves(null) || !Engraves(JValue.CreateNull()) || !Engraves(true) || Engraves(false) || Engraves("false") || !Engraves("yes"))
                bad.Add("engrave field: missing must mean true, false must mean false");
            // the owner's stone of 2026-12-08: tablet Front 34.36 x 23.21, base Front 36 x 4, sub-base Front 40 x 6
            var asm = new[] { ("main.front", "main", 34.36, 23.21), ("p2.front", "p2", 36.0, 4.0), ("p3.front", "p3", 40.0, 6.0) };
            if (!PiecewisePages(asm, new[] { ("main.front", false, 36.0, 4.0), ("main.back", false, 34.36, 23.21) })) bad.Add("piece-by-piece pages not noticed");
            if (PiecewisePages(asm, new[] { ("main.front", true, 34.36, 23.21), ("p2.front", true, 36.0, 4.0) })) bad.Add("pages of every piece noted as piece-by-piece");
            if (PiecewisePages(new[] { ("main.front", "main", 28.0, 24.0), ("main.back", "", 28.0, 24.0) }, new[] { ("main.front", false, 36.0, 4.0) })) bad.Add("a single stone noted as piece-by-piece");
            if (PiecewisePages(asm, new (string, bool, double, double)[0])) bad.Add("no pages noted as piece-by-piece");
            // review, owner 2026-12-08: only the first piece's faces brought in before (nothing overwritten): nothing said
            if (PiecewisePages(asm, new[] { ("main.front", false, 34.36, 23.21) })) bad.Add("first-piece-only pages noted as piece-by-piece");
            // owner, 2026-12-09: an unchecked face's page is only deleted when nothing but DeepCarve's own face shapes is on it
            if (HasDesign(new[] { (true, false), (true, false), (false, true) })) bad.Add("empty page: DeepCarve's face shapes and a guideline taken for a design");
            if (!HasDesign(new[] { (true, false), (false, false) })) bad.Add("empty page: a shape of the owner's not seen as a design");
            if (HasDesign(new (bool, bool)[0]) || HasDesign(null)) bad.Add("empty page: nothing on it taken for a design");
            if (!Engraves(null) || Engraves(new JValue(false))) bad.Add("make field: missing must mean true, false must mean false");
            return bad;
        }

        // the page mark of a face page (see the class summary); link: the two-way link with the stone. Since 2026-12-08 the
        // link is kept also when the stone is not known yet ("stone" stays null), so faces imported before the stone is
        // drawn are linked once it is (SbLinks.Adopt; owner, 2026-12-08). SbLinks.Links skips a mark with no stone.
        private static JObject NewMark(Face f, string stone, string pageName, JObject old = null)
        {
            var m = old ?? new JObject();
            m["key"] = f.Key; m["fileName"] = f.File; m["stone"] = stone; m["name"] = pageName; m["label"] = f.Name;
            m["granite"] = f.Granite; m["finish"] = f.Finish; m["look"] = f.Look;
            m["w"] = Math.Round(f.W, 4); m["h"] = Math.Round(f.H, 4);
            m["link"] = new JObject { ["view"] = f.View, ["part"] = f.Part, ["at"] = f.At };
            // owner, 2026-12-09: a page kept unlinked (its face was unchecked while it had a design) is linked again when the
            // face is checked again
            m.Remove("unlinked");
            if (f.First.HasValue) m["primary"] = f.First.Value;   // else an older mark keeps its own
            // owner, 2026-12-08 (round 17): the piece of an assembly the face is on ("main" for the first piece; "" on a
            // single stone), so a later update can tell pages imported one piece at a time (PiecewisePages)
            m["piece"] = f.Piece ?? "";
            return m;
        }

        // the face pages of this stone already in the drawing, by face key (the newest page when there are two)
        private static Dictionary<string, Page> FacePages(Document d, string stone)
        {
            var map = new Dictionary<string, Page>();
            if (string.IsNullOrEmpty(stone)) return map;
            foreach (Page p in d.Pages)
            {
                var m = SbLinks.Mark(p);
                if (m == null || (string)m["stone"] != stone) continue;
                var key = (string)m["key"];
                if (!string.IsNullOrEmpty(key)) map[key] = p;
            }
            return map;
        }

        // the face's SVG imported on its page at true size, centered, and laid out as a granite piece; false when it came in empty
        private static bool ImportFace(Document d, Page page, Face f, string temp, int i, string pageName, List<string> notes)
        {
            page.Activate();
            var layer = page.ActiveLayer;
            var file = Path.Combine(temp, "face-" + i + ".svg");
            File.WriteAllText(file, f.Svg, new UTF8Encoding(false));
            d.ClearSelection();
            layer.Import(file, cdrFilter.cdrSVG);
            ShapeRange got = null;
            try { got = d.SelectionRange; } catch { }
            if (got == null || got.Count == 0) { notes.Add("The face \"" + f.Name + "\" came in empty."); return false; }
            // CorelDRAW's SVG import brings elements that carry data-*, class or inkscape:* attributes in LOCKED
            // (seen 2026-12-05): a locked group is not taken apart, a locked shape is not deleted, filled or
            // tagged, and nothing says so. Everything is unlocked here (groups first, then what is in them);
            // Lay locks the margin outlines and the non-engravable area again.
            try
            {
                var top = new List<Shape>();
                foreach (Shape s in got.Shapes) top.Add(s);
                var opened = FillsGranite.UnlockAll(top);
                if (opened.Count > 0) Log.Write("shape builder: face page \"" + pageName + "\": " + opened.Count + " locked shapes from the SVG unlocked");
            }
            catch (Exception ex) { Log.Write("shape builder: face page \"" + pageName + "\" was not unlocked: " + ex.Message); }
            Fit(got, page, f);
            // one face that goes wrong is noted; the other faces still go on their pages
            try { Lay(d, page, got, f, pageName, notes); }
            catch (Exception ex)
            {
                Log.Write("shape builder: face page \"" + pageName + "\" was not laid out as a granite piece: " + ex.Message);
                notes.Add("The face \"" + f.Name + "\" came in, but not as a granite piece: select its outline and click a granite.");
            }
            return true;
        }

        // a page name not used yet, at most MaxPageName characters
        private static string FreeName(HashSet<string> names, Face f)
        {
            // CorelDRAW 2026 (27.3) closes itself (VGCore.dll, 0xc0000409) when a page name runs past about
            // 32 characters, so the page gets a short name and the full face name stays in the page mark.
            var shortName = PageName(f);
            var pageName = shortName;
            for (int n = 2; names.Contains(pageName); n++) pageName = Cut(shortName, MaxPageName - 1 - n.ToString(CultureInfo.InvariantCulture).Length) + " " + n;
            names.Add(pageName);
            return pageName;
        }

        /// <summary>
        /// Brings face pages that are already in the drawing up to date (insert with "updateFaces", and facesToPages for a face
        /// that already has a page): the page takes the face's new size, the builder's shapes are replaced by the new face
        /// (granite, finish, margins, non-engravable area), the page mark and name follow, and the design on the page keeps its
        /// place from the middle of the page and its link. Inches; call inside <see cref="ToolKit.Run"/>. Returns the keys
        /// rebuilt ("stone|key").
        /// </summary>
        private static HashSet<string> Rebuild(Document d, string stone, Dictionary<string, Page> pages, List<Face> faces, string temp, List<string> notes)
        {
            var done = new HashSet<string>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Page p in d.Pages) { try { names.Add(p.Name ?? ""); } catch { } }
            int i = 100;
            // the band builder (docs\BandBuilder-Plan.md B5 step 7, 2026-12-14): the ids of bands wrapped round the stone met on
            // these pages, drawn again round it once every page is up to date
            var wrapped = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in faces)
            {
                if (!pages.TryGetValue(f.Key, out var page)) continue;
                try
                {
                    var old = SbLinks.Mark(page) ?? new JObject();
                    // the builder's old shapes go; the design stays
                    var builder = new List<Shape>();
                    foreach (Layer l in page.Layers)
                    {
                        try
                        {
                            if (l.Master || l.IsSpecialLayer) continue;
                            if (!l.Editable && IsNot((l.Name ?? "").ToLowerInvariant())) l.Editable = true;
                            foreach (Shape s in l.Shapes) if (ToolKit.GetTag(s, Tag) != null) builder.Add(s);
                        }
                        catch { }
                    }
                    string pn = "";
                    try { pn = page.Name ?? ""; } catch { }
                    foreach (var s in Releasing(builder, pn, notes)) { try { if (s.Locked) s.Locked = false; s.Delete(); } catch (Exception ex) { Log.Write("shape builder: an old face shape was not deleted: " + ex.Message); } }
                    var design = new List<Shape>();
                    foreach (Layer l in page.Layers) { try { if (l.Master || l.IsSpecialLayer) continue; foreach (Shape s in l.Shapes) design.Add(s); } catch { } }
                    // the design keeps its place from the middle of the page. CorelDRAW reports boxes and page.CenterX/Y from
                    // the ACTIVE page's corner, so the middle read before and after the resize cannot be compared by itself
                    // (for the active page it moves with the resize, for any other page it does not): one design shape's
                    // offset from the middle is measured before and after, each in one reading, and the design is moved by
                    // the difference
                    Shape probe = design.FirstOrDefault();
                    double ox0 = 0, oy0 = 0;
                    if (probe != null)
                    {
                        try { probe.GetBoundingBox(out var px, out var py, out _, out _); ox0 = px - page.CenterX; oy0 = py - page.CenterY; }
                        catch { probe = null; }
                    }
                    if (Math.Abs(page.SizeWidth - f.W) > 1e-4 || Math.Abs(page.SizeHeight - f.H) > 1e-4) page.SetSize(f.W, f.H);
                    if (probe != null)
                    {
                        try
                        {
                            probe.GetBoundingBox(out var px, out var py, out _, out _);
                            double mx = ox0 - (px - page.CenterX), my = oy0 - (py - page.CenterY);
                            if (Math.Abs(mx) > 1e-6 || Math.Abs(my) > 1e-6) foreach (var s in design) { try { s.Move(mx, my); } catch { } }
                        }
                        catch (Exception ex) { Log.Write("shape builder: the design of a resized face page was not kept in its place: " + ex.Message); }
                    }
                    string pageName = page.Name ?? "";
                    names.Remove(pageName);
                    pageName = FreeName(names, f);
                    if (pageName != page.Name) page.Name = pageName;
                    SbLinks.WriteMark(page, NewMark(f, stone ?? (string)old["stone"], pageName, old));
                    ImportFace(d, page, f, temp, ++i, pageName, notes);
                    done.Add((stone ?? "") + "|" + f.Key);
                    // a band on the page is drawn again on the new face outline ("rebuilt, not re-centred": plan B5 step 7);
                    // it was moved with the design above, so one that no longer fits stays in its place
                    try { BandHooks.AfterFacePage(d, page, f.Key, wrapped, notes); }
                    catch (Exception ex) { Log.Write("shape builder: the bands of face page \"" + pageName + "\" were not drawn again: " + ex.Message); }
                }
                catch (Exception ex)
                {
                    Log.Write("shape builder: face page of \"" + f.Key + "\" was not brought up to date: " + ex.Message);
                    notes.Add("The page of \"" + f.Name + "\" could not be brought up to date; it was left as it was.");
                }
            }
            if (wrapped.Count > 0)
            {
                try { BandWrap.RedrawAll(d, stone, wrapped, notes); }
                catch (Exception ex) { Log.Write("shape builder: the bands wrapped round the stone were not drawn again: " + ex.Message); }
            }
            return done;
        }

        /// <summary>
        /// insert with "updateFaces": the stone's face pages rebuilt to the stone's new sizes and finishes (in the stone's own
        /// undo step: called by <see cref="SbDraw.Build"/>), then the face views laid out again and each rebuilt face's design
        /// copied onto the updated stone. Faces that are no longer on the stone keep their pages as they are.
        /// </summary>
        internal static void UpdatePages(Document d, string stone, JObject args, List<string> notes)
        {
            if (string.IsNullOrEmpty(stone) || !(args["faces"] is JArray arr) || arr.Count == 0) return;
            var pages = FacePages(d, stone);
            if (pages.Count == 0) return;
            var all = ReadFaces(args, SafeName((string)args["stem"] ?? (string)args["name"] ?? "face"));
            // owner, 2026-12-08: a face switched off (not engravable) keeps the page it has exactly as it is: it is not
            // rebuilt, and it is not counted as a face the stone no longer has
            var faces = all.Where(f => f.Engrave).ToList();
            try
            {
                var marks = pages.Select(kv => { JObject m = null; try { m = SbLinks.Mark(kv.Value); } catch { } return (kv.Key, m?["piece"] != null, SbLinks.JNum(m?["w"], 0), SbLinks.JNum(m?["h"], 0)); }).ToList();
                if (PiecewisePages(all.Select(f => (f.Key, f.Piece, f.W, f.H)), marks))
                    notes.Add("These face pages were imported one piece at a time and may have overwritten each other. Click Update in the Shape Builder to bring in every piece.");
            }
            catch (Exception ex) { Log.Write("shape builder: face pages not checked for piece-by-piece imports: " + ex.Message); }
            var temp = Path.Combine(Path.GetTempPath(), "DeepCarve-faces-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(temp);
            Page back = null;
            try { back = d.ActivePage; } catch { }
            try
            {
                var done = Rebuild(d, stone, pages, faces, temp, notes);
                var gone = pages.Keys.Where(k => !all.Any(f => f.Key == k)).Count();
                if (gone > 0) notes.Add(gone == 1 ? "1 face page is for a face the stone no longer has; it was left as it is." : gone + " face pages are for faces the stone no longer has; they were left as they are.");
                ToolKit.SetDocTag(d, SbLinks.DocTag, "1");
                SbLinks.LayViews(d, stone, notes);
                SbLinks.Sync(d, stone, null, done, notes);
                FillsGranite.MarkDoc(d);
                if (done.Count > 0) notes.Add(done.Count == 1 ? "Its face page was updated too." : "Its " + done.Count + " face pages were updated too.");
            }
            finally
            {
                try { back?.Activate(); } catch { }
                try { Directory.Delete(temp, true); } catch { }
            }
        }

        /// <summary>
        /// facesToPages { name, stem, stone?, granite?, faces: [{ key, id, label, name, part, finish, look, granite, width,
        /// height, engravable, reason, fileName, svg, link: { view, part, at } }] } -> { pages: [{ key, page }], linked, message }.
        /// granite: { id, name, key } as "insert" sends it (the face's part granite, else the stone's); look: the finish's
        /// "Looks Like" (a shop finish id). Each face page comes in as a granite piece: the face outline is filled with the
        /// granite in the face's finish (<see cref="SbDraw.FillPiece"/>) and tagged as granite; the margin outlines and the
        /// non-engravable area are locked. With the stone known, every face put on a page is linked both ways with the stone on
        /// its main page (<see cref="SbLinks"/>): faces with no view on that page get a labeled face view under the stone, and
        /// what is already drawn over the stone's faces comes onto the new face pages. A face of this stone that already has a
        /// page is brought up to date on that page instead of getting a second one. All in one undo step.
        /// </summary>
        public static object Place(JObject args)
        {
            var stem = SafeName((string)args["stem"] ?? (string)args["name"] ?? "face");
            // owner, 2026-12-08: faces switched off (not engravable) get no page, no link and no face view; one that already
            // has a page keeps it untouched
            var sent = ReadFaces(args, stem);
            var faces = sent.Where(f => f.Engrave).ToList();
            int off = sent.Count - faces.Count;
            if (faces.Count == 0) throw new ToolStop("Every face sent is switched off (Engravable off), so no face page was made.");
            var stone = (string)args["stone"];
            if (string.IsNullOrWhiteSpace(stone)) stone = null;

            var temp = Path.Combine(Path.GetTempPath(), "DeepCarve-faces-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(temp);
            var notes = new List<string>();
            var got = new Placed();
            SbLinks.Busy = true;
            // the whole import is one step record of the face links (Undo / Redo of it is followed: SbLinks.FollowUndo)
            bool noted = false;
            try { noted = ToolKit.Look(d => SbLinks.Begin(d)); } catch (Exception ex) { Log.Write("shape builder: face links not noted before the import: " + ex.Message); }
            try
            {
                ToolKit.Run(faces.Count == 1 ? "Engraving face on a new page" : "Engraving faces on new pages", d =>
                {
                    got = PlaceIn(d, stone, faces, temp, notes, true);
                    got.First?.Activate();
                    d.ClearSelection();
                });
            }
            finally
            {
                try { ToolKit.Look(d => { SbLinks.End(d, noted); return 0; }); } catch (Exception ex) { if (noted) SbLinks.Abandon(); Log.Write("shape builder: face links not noted after the import: " + ex.Message); }
                SbLinks.Busy = false;
                try { Directory.Delete(temp, true); } catch { }
            }

            Log.Write("shape builder: " + got.Pages.Count + " engraving face pages (" + got.Updated + " brought up to date, " + got.Linked + " linked)");
            int fresh = got.Pages.Count - got.Updated;
            var message = fresh == 1 ? "1 face is on a new page." : fresh + " faces are on new pages.";
            if (off > 0) message += off == 1 ? " 1 face is switched off (not engravable) and was left out." : " " + off + " faces are switched off (not engravable) and were left out.";
            if (got.Updated > 0) message += got.Updated == 1 ? " 1 face already had a page; it was brought up to date." : " " + got.Updated + " faces already had pages; they were brought up to date.";
            if (stone == null) message += " They are not linked with a stone yet: they link with the stone when you press Place in CorelDRAW.";
            else if (!got.MainFound) message += " The stone is not in this drawing, so the faces are not linked with it yet.";
            else if (got.Linked > 0) message += " Linked with the stone: what you draw on a face page shows on the stone, and the other way round, when you switch pages.";
            var said = notes.Distinct().ToList();
            foreach (var n in said) Log.Write("shape builder: " + n);
            if (said.Count > 0) message += " " + string.Join(" ", said);
            return new { pages = got.Pages, linked = got.Linked, message };
        }

        /// <summary>What <see cref="PlaceIn"/> did: the pages ({ key, page }), how many were brought up to date and are linked,
        /// whether the stone's page was found, and the first page made or updated.</summary>
        private sealed class Placed
        {
            public readonly List<object> Pages = new List<object>();
            public int Updated, Linked, Made;
            public bool MainFound;
            public Page First;
        }

        /// <summary>
        /// The work of <see cref="Place"/> and <see cref="Apply"/> inside the caller's ONE undo step (no ToolKit.Run, no
        /// step record of the face links here): a new page for each face with none (only when <c>Make</c>), the pages of
        /// faces that have one brought up to date (<see cref="Rebuild"/>), then, with the stone on its page, the face views
        /// laid out and the designs linked. preSync: what was drawn on either side goes across first (Place; the stone
        /// update has done that before the stone was replaced).
        /// </summary>
        private static Placed PlaceIn(Document d, string stone, List<Face> faces, string temp, List<string> notes, bool preSync)
        {
            var got = new Placed();
            // what was drawn on either side of faces that are already linked goes across first (the face pages
            // brought up to date below would otherwise give their older design to the stone over it), so the face
            // views can be laid out again with everything drawn on them linked
            if (preSync && stone != null)
            {
                try { if (SbLinks.MainPage(d, stone) != null) SbLinks.Sync(d, stone, null, null, notes); }
                catch (Exception ex) { Log.Write("shape builder: face designs not linked before the import: " + ex.Message); }
            }
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Page p in d.Pages) { try { names.Add(p.Name ?? ""); } catch { } }
            var have = FacePages(d, stone);
            var again = faces.Where(f => have.ContainsKey(f.Key)).ToList();
            // the first face of each piece imported for the first time is its primary face (sandblast included there)
            // (a piece that already has a page marked with its primary face: a new face of it is not the primary;
            // a piece whose pages were made before 2026-12-08 stays on the older rule)
            var withPages = new HashSet<string>(StringComparer.Ordinal);
            var decided = new HashSet<string>(StringComparer.Ordinal);
            foreach (var hp in have)
            {
                JObject hm = null;
                try { hm = SbLinks.Mark(hp.Value); } catch { }
                var piece = PieceOf((string)hm?["link"]?["part"], hp.Key);
                withPages.Add(piece);
                if (hm?["primary"]?.Type == JTokenType.Boolean) decided.Add(piece);
            }
            var fresh = faces.Where(f => have.ContainsKey(f.Key) || f.Make).ToList();
            var primary = Primaries(fresh.Select(x => (x.Part, x.Key)).ToList(), withPages);
            for (int k = 0; k < fresh.Count; k++)
            {
                if (primary.TryGetValue(k, out var isFirst)) fresh[k].First = isFirst;
                else if (!have.ContainsKey(fresh[k].Key) && decided.Contains(PieceOf(fresh[k].Part, fresh[k].Key))) fresh[k].First = false;
            }
            int i = 0;
            foreach (var f in fresh)
            {
                if (have.ContainsKey(f.Key)) continue;
                var page = d.AddPagesEx(1, f.W, f.H);
                got.First = got.First ?? page;
                var pageName = FreeName(names, f);
                page.Name = pageName;
                SbLinks.WriteMark(page, NewMark(f, stone, pageName));
                if (!ImportFace(d, page, f, temp, ++i, pageName, notes)) continue;
                got.Pages.Add(new { key = f.Key, page = page.Index });
                got.Made++;
            }
            HashSet<string> done = null;
            if (again.Count > 0)
            {
                done = Rebuild(d, stone, have, again, temp, notes);
                got.Updated = done.Count;
                foreach (var f in again) if (have.TryGetValue(f.Key, out var p)) { got.First = got.First ?? p; got.Pages.Add(new { key = f.Key, page = p.Index }); }
            }
            if (stone != null)
            {
                got.MainFound = SbLinks.MainPage(d, stone) != null;
                if (got.MainFound)
                {
                    ToolKit.SetDocTag(d, SbLinks.DocTag, "1");
                    SbLinks.LayViews(d, stone, notes);
                    // what is already drawn over the stone comes onto the new face pages; a page brought up to date
                    // gives its design to the stone
                    SbLinks.Sync(d, stone, null, done, notes);
                    got.Linked = SbLinks.Links(d, stone).Count(l => l.Partner != null);
                }
            }
            FillsGranite.MarkDoc(d);
            return got;
        }

        /// <summary>
        /// Owner, 2026-12-09 ("combine the functions of the Import engravable faces and update in CorelDRAW"): the one
        /// Import / Update button. Called by "insert" with syncFaces inside the stone's own undo step (SbDraw.Build's after,
        /// with the stone's id), so the stone and every face page change in ONE step: the checked faces (engrave) get a page
        /// when they have none (make: false for a face only brought up to date, e.g. Rock Pitch on a plain Update) and the
        /// pages they have are brought up to date; the pages of unchecked faces are removed when nothing is drawn on them,
        /// else kept and unlinked (<see cref="Prune"/>: never a design lost). The stone's page comes back to the front.
        /// </summary>
        internal static void Apply(Document d, string stone, JObject args, List<string> notes)
        {
            if (string.IsNullOrEmpty(stone) || !(args["faces"] is JArray arr) || arr.Count == 0) return;
            var sent = ReadFaces(args, SafeName((string)args["stem"] ?? (string)args["name"] ?? "face"));
            var want = sent.Where(f => f.Engrave).ToList();
            var offKeys = sent.Where(f => !f.Engrave).Select(f => f.Key).ToList();
            var temp = Path.Combine(Path.GetTempPath(), "DeepCarve-faces-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(temp);
            Page back = null;
            try { back = d.ActivePage; } catch { }
            try
            {
                var pr = Prune(d, stone, offKeys, notes);
                Placed got = null;
                if (want.Count > 0) got = PlaceIn(d, stone, want, temp, notes, false);
                else if (pr.Removed + pr.Unlinked > 0 && SbLinks.MainPage(d, stone) != null) SbLinks.LayViews(d, stone, notes);
                int made = got?.Made ?? 0, updated = got?.Updated ?? 0;
                Log.Write("shape builder: face pages with the stone: " + made + " made, " + updated + " brought up to date, " + pr.Removed + " removed, " + pr.Unlinked + " kept unlinked");
                var parts = new List<string>();
                if (made > 0) parts.Add(made == 1 ? "1 face page made" : made + " face pages made");
                if (updated > 0) parts.Add(updated == 1 ? "1 face page updated" : updated + " face pages updated");
                if (pr.Removed > 0) parts.Add(pr.Removed == 1 ? "1 empty face page of an unchecked face removed" : pr.Removed + " empty face pages of unchecked faces removed");
                if (parts.Count > 0) notes.Add(char.ToUpperInvariant(parts[0][0]) + string.Join(", ", parts).Substring(1) + ".");
            }
            finally
            {
                try { back?.Activate(); } catch { }
                try { Directory.Delete(temp, true); } catch { }
            }
        }

        /// <summary>What <see cref="Prune"/> did.</summary>
        internal struct Pruned { public int Removed, Unlinked; }

        /// <summary>
        /// Owner, 2026-12-09 (one button, item 6): the pages of faces that are no longer checked. A page with nothing drawn on
        /// it but DeepCarve's own face shapes (<see cref="HasDesign"/>) is deleted; a page with any design is kept, unlinked
        /// (its mark loses its link and says "unlinked", so <see cref="SbLinks.Adopt"/> never links it again; checking the
        /// face again links it, <see cref="NewMark"/>) and a note says so. Never the last page of the drawing. Inside the
        /// caller's undo step (Ctrl+Z brings a deleted page back).
        /// </summary>
        internal static Pruned Prune(Document d, string stone, IList<string> offKeys, List<string> notes)
        {
            var r = new Pruned();
            if (d == null || string.IsNullOrEmpty(stone) || offKeys == null || offKeys.Count == 0) return r;
            var pages = FacePages(d, stone);
            foreach (var key in offKeys.Distinct())
            {
                if (!pages.TryGetValue(key, out var page)) continue;
                var mark = SbLinks.Mark(page);
                if (mark == null || (bool?)mark["unlinked"] == true) continue;   // kept unlinked already: said once
                string name = "";
                try { name = page.Name ?? ""; } catch { }
                bool design = true;   // when it cannot be read, it counts as a design (kept)
                try { design = HasDesign(PageShapes(page)); }
                catch (Exception ex) { Log.Write("shape builder: face page \"" + name + "\" not checked for a design: " + ex.Message); }
                bool last = false;
                try { last = d.Pages.Count <= 1; } catch { last = true; }
                if (!design && !last)
                {
                    try
                    {
                        page.Delete();
                        r.Removed++;
                        Log.Write("shape builder: face page \"" + name + "\" removed (its face is unchecked and nothing is drawn on it)");
                        continue;
                    }
                    catch (Exception ex) { Log.Write("shape builder: face page \"" + name + "\" was not removed: " + ex.Message); }
                }
                mark.Remove("link");
                mark.Remove("sync");
                mark["unlinked"] = true;
                SbLinks.WriteMark(page, mark);
                r.Unlinked++;
                notes?.Add(design
                    ? "Face page \"" + name + "\" has a design on it, so it was kept and unlinked (its face is unchecked). Delete the page yourself if you do not need it, or check the face again to link it."
                    : "Face page \"" + name + "\" was kept and unlinked (its face is unchecked; it is the only page of the drawing).");
            }
            return r;
        }

        // every shape on a page's own layers (hidden and locked layers too; not the master layers), as (DeepCarve's face
        // shape, guideline) for HasDesign
        private static List<(bool Builder, bool Guide)> PageShapes(Page page)
        {
            var list = new List<(bool, bool)>();
            foreach (Layer l in page.Layers)
            {
                if (l.Master || l.IsSpecialLayer) continue;
                foreach (Shape s in l.Shapes)
                {
                    bool guide = false;
                    try { guide = s.Type == cdrShapeType.cdrGuidelineShape; } catch { }
                    // a face shape only counts as DeepCarve's own when nothing of the owner's is inside it (a photo
                    // PowerClipped into the face outline, a shape dragged into a margin group): review 2026-12-09
                    list.Add((ToolKit.GetTag(s, Tag) != null && !HoldsDesign(s, 0), guide));
                }
            }
            return list;
        }

        /// <summary>Whether one of DeepCarve's face shapes holds something of the owner's: PowerClip contents, or (a group)
        /// a shape without the face tag, at any depth (Lay tags every shape inside its groups). When it cannot be read it
        /// counts as holding a design.</summary>
        private static bool HoldsDesign(Shape s, int depth)
        {
            if (depth > 32) return true;
            try
            {
                PowerClip pc = null;
                try { pc = s.PowerClip; } catch { }
                if (pc != null && pc.Shapes.Count > 0) return true;
                if (!ToolKit.IsGroup(s)) return false;
                foreach (Shape c in s.Shapes)
                {
                    if (ToolKit.GetTag(c, Tag) == null) return true;
                    if (HoldsDesign(c, depth + 1)) return true;
                }
                return false;
            }
            catch { return true; }
        }

        /// <summary>
        /// Never a design lost (review 2026-12-09): before DeepCarve's old face shapes on a page are deleted (Rebuild), what
        /// the owner put inside them is taken out and stays on the page: a PowerClip's contents are extracted, a group holding
        /// a shape without the face tag is taken apart (its tagged pieces are looked at again). Gives back the face shapes
        /// that hold nothing (to delete); a shape that still holds a design loses its face tag and stays, said in a note.
        /// </summary>
        private static List<Shape> Releasing(List<Shape> builder, string pageName, List<string> notes)
        {
            var del = new List<Shape>();
            int kept = 0, freed = 0;
            var work = new Queue<(Shape S, int Depth)>();
            foreach (var b in builder) work.Enqueue((b, 0));
            while (work.Count > 0)
            {
                var (s, depth) = work.Dequeue();
                if (!HoldsDesign(s, 0)) { del.Add(s); continue; }
                try { if (s.Locked) s.Locked = false; } catch { }
                PowerClip pc = null;
                try { pc = s.PowerClip; } catch { }
                if (pc != null)
                {
                    try { if (pc.Shapes.Count > 0) { pc.ExtractShapes(); freed++; } }
                    catch (Exception ex) { Log.Write("shape builder: a PowerClip's contents on face page \"" + pageName + "\" were not taken out: " + ex.Message); }
                }
                if (ToolKit.IsGroup(s) && depth < 16 && HoldsDesign(s, 0))
                {
                    var parts = Ungroup(s);
                    if (parts != null)
                    {
                        freed++;
                        foreach (var c in parts) if (ToolKit.GetTag(c, Tag) != null) work.Enqueue((c, depth + 1));
                        continue;
                    }
                }
                if (!HoldsDesign(s, 0)) { del.Add(s); continue; }
                try { ToolKit.SetTag(s, Tag, null); } catch { }
                try { ToolKit.SetTag(s, SbLinks.OutlineTag, null); } catch { }
                kept++;
            }
            if (freed > 0) Log.Write("shape builder: face page \"" + pageName + "\": " + freed + " face shape(s) held a design; it was taken out and kept");
            if (kept > 0)
            {
                Log.Write("shape builder: face page \"" + pageName + "\": " + kept + " old face shape(s) still hold a design and were kept as design");
                notes?.Add("Face page \"" + pageName + "\": an old face shape had your design inside it (a PowerClip or a group), so it was kept as part of the design. Delete it yourself if you do not need it.");
            }
            return del;
        }

        /// <summary>Whether a face page has any design (pure): any shape that is not one of DeepCarve's own face shapes
        /// (the face tag) or a guideline, locked or not, on any of its own layers. Stricter than the links' design on
        /// purpose: a page is only ever deleted when nothing else is on it.</summary>
        internal static bool HasDesign(IEnumerable<(bool Builder, bool Guide)> shapes)
            => (shapes ?? Enumerable.Empty<(bool, bool)>()).Any(s => !s.Builder && !s.Guide);

        // the face's drawing at its true size (in case it comes in at another scale), in the middle of its page
        private static void Fit(ShapeRange got, Page page, Face f)
        {
            got.GetBoundingBox(out var x, out var y, out var w, out var h);
            if (w > 1e-6 && h > 1e-6)
            {
                double kx = f.W / w, ky = f.H / h;
                // the margin outlines make the drawing as big as the face: scale only when it clearly came in at another size
                double k = Math.Abs(kx - ky) / Math.Max(kx, ky) < 0.02 ? kx : Math.Min(kx, ky);
                if (Math.Abs(k - 1) > 0.01) got.SetSize(w * k, h * k);
            }
            got.SetPositionEx(cdrReferencePoint.cdrCenter, page.CenterX, page.CenterY);
        }

        // ------------------------------------------------------------------ a face page as a granite piece

        // What CorelDRAW's SVG import brings in (seen 2026-12-05): the file as one group ("face-1.svg") > the face's group
        // ("tablet-front") > the engravable group, the non-engravable group and the two margin groups, plus empty
        // placeholders (type 0, cdrNoShape: the file's <desc>, an empty group's <title>). A click then picks the outer group
        // or an empty placeholder, so a palette color never reached the face. Here the wrapper groups are taken apart (the
        // face outline stands on the layer by itself), the placeholders and empty groups are deleted, the face outline is
        // filled as a granite piece, the margin outlines (unfilled guides) and the non-engravable area are locked, and every
        // shape that came from the builder carries the face tag (after the groups are taken apart: a group's tag goes with it).
        private static void Lay(Document d, Page page, ShapeRange got, Face f, string pageName, List<string> notes)
        {
            var keep = Flatten(got, f);
            Shape face = null, notGroup = null;
            var margins = new List<Shape>();
            var others = new List<Shape>();
            foreach (var s in keep)
            {
                var n = NameOf(s);
                bool grp = ToolKit.IsGroup(s);
                if (grp && IsMargin(n, f)) { if (Clean(s)) margins.Add(s); continue; }
                if (grp && IsNot(n, f) && notGroup == null) { if (Clean(s)) notGroup = s; continue; }
                if (!grp && face == null && IsFace(n, f)) { face = s; continue; }
                others.Add(s);
            }

            // the face outline among the non-engravable group's shapes (a face with no engraving has it there): by name;
            // byBiggest: else its biggest filled shape (the outline holds every cut-out and addition, so it is the biggest)
            Shape InNotGroup(bool byBiggest)
            {
                var inner = new List<Shape>();
                try { foreach (Shape c in notGroup.Shapes) inner.Add(c); } catch { }
                return inner.FirstOrDefault(c => !ToolKit.IsGroup(c) && IsFace(NameOf(c), f)) ?? (byBiggest ? Biggest(inner) : null);
            }

            // 1. by name in the non-engravable group; 2. the biggest filled shape left outside it (an older or edited face
            // SVG, or a path CorelDRAW did not name); 3. the biggest filled shape in the non-engravable group
            Shape inGroup = null;
            if (face == null && notGroup != null) inGroup = InNotGroup(false);
            if (face == null && inGroup == null)
            {
                face = Biggest(others);
                if (face != null) others.Remove(face);
            }
            if (face == null && inGroup == null && notGroup != null) inGroup = InNotGroup(true);

            // the outline is the piece and is never locked: it is taken out of the non-engravable group, and what is left
            // (cut-outs, additions) is grouped again and locked
            if (inGroup != null)
            {
                var groupName = NameOf(notGroup);
                double ix = 0, iy = 0, iw = 0, ih = 0;
                try { inGroup.GetBoundingBox(out ix, out iy, out iw, out ih); } catch { }
                var inName = NameOf(inGroup);
                var oldGroup = notGroup;
                List<Shape> back = null;
                try
                {
                    back = Ungroup(notGroup);
                    if (back == null) throw new InvalidOperationException("the group could not be taken apart");
                    // found again among the shapes the group gives back: same name and same box
                    int at = -1;
                    for (int k = 0; k < back.Count && at < 0; k++)
                    {
                        try
                        {
                            if (ToolKit.IsGroup(back[k]) || NameOf(back[k]) != inName) continue;
                            back[k].GetBoundingBox(out double x, out double y, out double w, out double h);
                            if (Math.Abs(x - ix) < 1e-4 && Math.Abs(y - iy) < 1e-4 && Math.Abs(w - iw) < 1e-4 && Math.Abs(h - ih) < 1e-4) at = k;
                        }
                        catch { }
                    }
                    if (at < 0) { var big = Biggest(back); at = big == null ? -1 : back.IndexOf(big); }
                    if (at >= 0) { face = back[at]; back.RemoveAt(at); }
                    notGroup = Regroup(d, back, groupName);
                }
                catch (Exception ex)
                {
                    Log.Write("shape builder: the face outline was not taken out of the non-engravable group: " + ex.Message);
                    // never lock the non-engravable group while the face outline may still be in it; what it held still
                    // carries the face tag (else linking, SbLinks.Sync, takes it for a design)
                    notGroup = null;
                    if (back == null) others.Add(oldGroup);
                    else others.AddRange(back.Where(s => s != face));
                }
            }

            // the builder's shapes carry the face tag (linking and updating the face pages tell them from the design)
            var all = new List<Shape>();
            if (face != null) all.Add(face);
            if (notGroup != null) all.Add(notGroup);
            all.AddRange(margins);
            all.AddRange(others);
            foreach (var s in all)
            {
                try { ToolKit.SetTag(s, Tag, f.Key); } catch { }
                if (!ToolKit.IsGroup(s)) continue;
                try { foreach (Shape c in s.Shapes.FindShapes()) { try { ToolKit.SetTag(c, Tag, f.Key); } catch { } } } catch { }
            }

            if (face != null)
            {
                // the outline is the piece: never locked (the import may have locked it), so it takes the tag and the fill
                try { if (face.Locked) face.Locked = false; } catch (Exception ex) { Log.Write("shape builder: face outline not unlocked: " + ex.Message); }
                try { if (ToolKit.GetTag(face, Tag) == null) ToolKit.SetTag(face, Tag, f.Key); } catch { }
                // the outline the face view beside the stone is copied from (SbLinks.LayViews)
                try { ToolKit.SetTag(face, SbLinks.OutlineTag, "1"); } catch { }
                try
                {
                    face.OrderToBack();
                    SbDraw.FillPiece(face, f.Granite, SbDraw.MapFinish(f.Finish, f.Look), "face \"" + PageName(f) + "\"", notes);
                }
                catch (Exception ex)
                {
                    Log.Write("shape builder: face page \"" + pageName + "\" was not filled as granite: " + ex.Message);
                    notes.Add("The face \"" + f.Name + "\" could not be filled with granite: select it and click a granite.");
                }
            }
            else
            {
                Log.Write("shape builder: no face outline was found on face page \"" + pageName + "\"");
                notes.Add("The outline of \"" + f.Name + "\" was not found, so it is not granite yet: select it and click a granite.");
            }

            // the margin outlines are unfilled guides on top: locked, so a click goes to the face
            foreach (var m in margins)
            {
                try { m.Locked = true; } catch (Exception ex) { Log.Write("shape builder: margin outline not locked: " + ex.Message); }
            }

            // the non-engravable area (cut-outs, additions): only when the face has one; a face with no such area is fine
            foreach (Layer l in page.Layers) { try { if (IsNot((l.Name ?? "").ToLowerInvariant())) l.Editable = false; } catch { } }
            if (notGroup != null)
            {
                try { notGroup.Locked = true; }
                catch (Exception ex)
                {
                    Log.Write("shape builder: the non-engravable area on face page \"" + pageName + "\" was not locked: " + ex.Message);
                    notes.Add("The non-engravable area of \"" + f.Name + "\" could not be locked: lock it in Object Manager.");
                }
            }
        }

        // the imported file taken apart down to the face's own shapes: every group is taken apart (one level at a time, at
        // most 6) except the margin and non-engravable groups; empty placeholders (type 0) and empty groups are deleted
        private static List<Shape> Flatten(ShapeRange got, Face f)
        {
            var keep = new List<Shape>();
            var work = new List<Shape>();
            foreach (Shape s in got.Shapes) work.Add(s);
            for (int pass = 0; pass < 6 && work.Count > 0; pass++)
            {
                var next = new List<Shape>();
                foreach (var s in work)
                {
                    cdrShapeType t;
                    try { t = s.Type; } catch { continue; }
                    if (t == cdrShapeType.cdrNoShape) { Drop(s); continue; }
                    if (t != cdrShapeType.cdrGroupShape) { keep.Add(s); continue; }
                    int count = 0;
                    try { count = s.Shapes.Count; } catch { }
                    if (count == 0) { Drop(s); continue; }
                    var n = NameOf(s);
                    if (IsMargin(n, f) || IsNot(n, f)) { keep.Add(s); continue; }
                    var back = Ungroup(s);
                    if (back == null) { keep.Add(s); continue; }
                    next.AddRange(back);
                }
                work = next;
            }
            keep.AddRange(work);
            return keep;
        }

        // takes a group apart and gives back what was in it; null when the group is still there (it is kept as it is).
        // UngroupEx gives back nothing (and takes nothing apart) for a locked group, and on some imports it gives back
        // nothing although the group is gone: then the shapes the group held are the ones given back.
        private static List<Shape> Ungroup(Shape g)
        {
            var kids = new List<Shape>();
            try { foreach (Shape c in g.Shapes) kids.Add(c); } catch { }
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try { if (g.Locked) g.Locked = false; } catch { }
                try
                {
                    var back = new List<Shape>();
                    foreach (Shape c in g.UngroupEx()) back.Add(c);
                    if (back.Count > 0) return back;
                }
                catch (Exception ex)
                {
                    Log.Write("shape builder: a face group was not taken apart: " + ex.Message);
                    return StillGroup(g) ? null : kids;
                }
                if (!StillGroup(g)) return kids;
            }
            Log.Write("shape builder: a face group (\"" + NameOf(g) + "\") was not taken apart; it stays a group");
            return null;
        }

        // the group is still on the page with shapes in it (after a take-apart that may not have happened)
        private static bool StillGroup(Shape g)
        {
            try { return g.Type == cdrShapeType.cdrGroupShape && g.Shapes.Count > 0; } catch { return false; }
        }

        // a kept group without its empty placeholders; false (and deleted) when nothing is left in it
        private static bool Clean(Shape g)
        {
            var dead = new List<Shape>();
            try { foreach (Shape c in g.Shapes.FindShapes()) { try { if (c.Type == cdrShapeType.cdrNoShape) dead.Add(c); } catch { } } } catch { }
            foreach (var c in dead) Drop(c);
            try
            {
                if (g.Shapes.Count > 0) return true;
                Drop(g);
                return false;
            }
            catch { return false; }
        }

        private static Shape Regroup(Document d, List<Shape> rest, string name)
        {
            rest = rest.Where(s => { try { return s.Type != cdrShapeType.cdrNoShape || Drop(s); } catch { return false; } }).ToList();
            if (rest.Count == 0) return null;
            Shape g;
            if (rest.Count == 1) g = rest[0];
            else
            {
                var arr = rest.Cast<object>().ToArray();
                g = d.CreateShapeRangeFromArray(ref arr).Group();
            }
            try { if (!string.IsNullOrEmpty(name)) g.Name = name; } catch { }
            return g;
        }

        // deletes a shape; always false (so it can sit in a filter)
        private static bool Drop(Shape s)
        {
            // a locked shape is not deleted (and nothing says so): unlocked first
            try { if (s.Locked) s.Locked = false; } catch { }
            try { s.Delete(); } catch (Exception ex) { Log.Write("shape builder: an empty shape from the face SVG was not deleted: " + ex.Message); }
            return false;
        }

        private static string NameOf(Shape s) { try { return (s.Name ?? "").Trim().ToLowerInvariant(); } catch { return ""; } }

        // the biggest filled shape (not a group) of these, or null
        private static Shape Biggest(IEnumerable<Shape> shapes)
        {
            Shape face = null;
            double best = 0;
            foreach (var s in shapes)
            {
                try
                {
                    if (ToolKit.IsGroup(s) || !s.CanHaveFill || s.Fill.Type == cdrFillType.cdrNoFill) continue;
                    s.GetBoundingBox(out _, out _, out double w, out double h);
                    if (w * h > best) { best = w * h; face = s; }
                }
                catch { }
            }
            return face;
        }

        // "<face id>-non-engravable" exactly when the face's id is known (so a part or item whose name holds such words is
        // not taken for it); with no id the older loose names
        private static bool IsNot(string n, Face f)
        {
            if (!string.IsNullOrEmpty(f?.Id)) return (n ?? "") == (f.Id + "-non-engravable").ToLowerInvariant();
            return IsNot(n);
        }

        // "non-engravable", "not engravable", "Non_Engravable" (a layer name, or a face SVG with no ids)
        private static bool IsNot(string n)
        {
            var s = (n ?? "").Replace(" ", "").Replace("_", "-");
            return s.Contains("non-engrav") || s.Contains("nonengrav") || s.Contains("not-engrav") || s.Contains("notengrav");
        }

        // "<face id>-margin-0-5in", "<face id>-margin-1in" exactly when the face's id is known (a part named "Margin ..." gives
        // ids like "tablet-margin-base-front", which is no margin); with no id any "-margin-" name
        private static bool IsMargin(string n, Face f)
        {
            n = n ?? "";
            if (!string.IsNullOrEmpty(f?.Id))
            {
                var id = f.Id.ToLowerInvariant();
                return n == id + "-margin-0-5in" || n == id + "-margin-1in";
            }
            return n.Contains("-margin-") || n.StartsWith("margin");
        }

        // "<face id>-face" (the face outline; data-kind="face")
        private static bool IsFace(string n, Face f)
        {
            if (string.IsNullOrEmpty(n)) return false;
            if (!string.IsNullOrEmpty(f.Id)) return n == (f.Id + "-face").ToLowerInvariant();
            return n.EndsWith("-face");
        }

        private static string Str(JToken t) => t is JValue v && v.Value != null ? Convert.ToString(v.Value, CultureInfo.InvariantCulture) : null;

        private static string GraniteOf(JToken t) { try { return SbDraw.GraniteWord(t); } catch { return null; } }

        private static string Short(string s, int max)
        {
            s = s?.Trim();
            if (string.IsNullOrEmpty(s)) return null;
            return s.Length > max ? s.Substring(0, max) : s;
        }

        /// <summary>Longest page name given: CorelDRAW 2026 crashes on page names of about 33 characters or more.</summary>
        internal const int MaxPageName = 24;

        // "Tablet, Right End, Rock Pitch · 8" × 20.05" · no engraving" -> "Right End 8x20.05": the face's own name
        // (the label's middle parts) and its size, plain ASCII, at most MaxPageName characters.
        private static string PageName(Face f) => PageName(f.Name, f.FaceName, f.PartName, f.PieceName, f.Piece, f.W, f.H);

        /// <summary>
        /// A face page's name, at most <see cref="MaxPageName"/> characters, plain ASCII: the face ("Front", "Front/Right E"),
        /// a part's name before it ("Left Wing Front") and the size. Owner, 2026-12-08: round 15 put the assembly piece's name
        /// before every face ("Tablet Front/ 3.09x18.29"), which cut the face off. Now the face matters most: the root piece of
        /// an assembly gets no piece name ("Front/Right E 3.09x18.29", as for a single stone), and an added piece gets its short
        /// name ("Base Top 47.88x13.88"), cut before the face is. A face sent without its own name (faceName) is named from its
        /// label, as before. Pure (SbArtSelfTest).
        /// </summary>
        internal static string PageName(string label, string faceName, string partName, string pieceName, string piece, double w, double h)
        {
            string Clean(string x)
            {
                x = Regex.Replace(x ?? "", @"\s*/\s*", "/").Replace(" Corner", "").Trim();
                x = Regex.Replace(x, @"[^A-Za-z0-9 /\-]", "").Trim();
                return Regex.Replace(x, @"\s+", " ");
            }
            string N(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
            var size = " " + N(w) + "x" + N(h);
            if (size.Length > 12) size = "";
            int room = MaxPageName - size.Length;
            string face, prefix = null;
            if (!string.IsNullOrWhiteSpace(faceName))
            {
                // the part's own name without the piece's ("Tablet, Left Wing" on the piece "Tablet" -> "Left Wing")
                var parts = (partName ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                var pn = (pieceName ?? "").Trim();
                if (pn.Length > 0 && parts.Count > 0 && string.Equals(parts[0], pn, StringComparison.OrdinalIgnoreCase)) parts.RemoveAt(0);
                face = Clean(string.Join(" ", parts.Concat(new[] { faceName })));
                // only an added piece of an assembly says its piece ("Base"); the root piece is the stone itself
                var p = (piece ?? "").Trim();
                if (pn.Length > 0 && p.Length > 0 && !string.Equals(p, "main", StringComparison.OrdinalIgnoreCase)) prefix = Clean(pn);
            }
            else
            {
                var parts = (label ?? "").Split(',');
                // everything between the item name and the finish: "Front"; with a part "Left Wing Front"
                face = Clean(parts.Length >= 4 ? string.Join(" ", parts.Skip(1).Take(parts.Length - 2).Select(x => x.Trim()))
                    : parts.Length >= 2 ? parts[1] : parts[0]);
            }
            if (face.Length == 0) face = "Face";
            if (!string.IsNullOrEmpty(prefix))
            {
                if (prefix.Length + 1 + face.Length <= room) return prefix + " " + face + size;
                // a long piece name is cut first (to 4 letters at least), and the face keeps at least 10 characters
                var pre = Cut(prefix, Math.Min(prefix.Length, Math.Max(4, room - 1 - face.Length)));
                if (room - pre.Length - 1 >= 10) return pre + " " + Cut(face, room - pre.Length - 1) + size;
            }
            return Cut(face, room) + size;
        }

        private static string Cut(string s, int max) => s.Length <= max ? s : s.Substring(0, Math.Max(1, max)).TrimEnd();

        private static string SafeName(string s)
        {
            var sb = new StringBuilder();
            foreach (var ch in (s ?? "").Trim()) sb.Append(Path.GetInvalidFileNameChars().Contains(ch) ? '-' : ch);
            var r = sb.ToString().Trim('.', ' ');
            if (r.Length == 0) r = "face";
            return r.Length > 120 ? r.Substring(0, 120) : r;
        }

        /// <summary>
        /// The finish of a face page's face for a shape that came from the builder (it carries the face tag): the finish the
        /// page mark names (with its "Looks Like"), or null (not a builder shape, or a page marked before faces had finishes).
        /// A granite click falls back to it when the shape's own granite tag is gone (<see cref="FillsGranite.MakeGranite"/>).
        /// </summary>
        internal static GraniteFinish? FaceFinish(Shape s)
        {
            try
            {
                if (ToolKit.GetTag(s, Tag) == null) return null;
                var mark = SbLinks.Mark(s.Page);
                var finish = (string)mark?["finish"];
                if (string.IsNullOrWhiteSpace(finish)) return null;
                return SbDraw.MapFinish(finish, (string)mark["look"]);
            }
            catch { return null; }
        }
    }
}
