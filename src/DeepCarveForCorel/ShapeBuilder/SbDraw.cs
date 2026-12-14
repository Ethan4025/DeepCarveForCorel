using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// Puts a Shape Builder design on the CorelDRAW page as granite pieces, and reads a built piece back.
    ///
    /// Each part becomes one curve drawn exactly from the builder's path data (lines, curves and arcs; holes and through
    /// cut-outs are holes of the same curve), named after the part, with:
    ///   "DeepCarveShape"     {"stone", "part" (role), "builder": "sb", "name", "itemType", "granite", "faces", "edges",
    ///                         "size", "offset", "mid", "set", "piece"} (the whole design, so it opens again for editing);
    ///                         Tools\Pieces treats the part as a granite piece (PieceKind.Builder) as for the old builder;
    ///   "DeepCarvePieceRole" the piece type (Tools\Pieces\PieceRoles) when the builder's role has one for certain;
    ///   "DeepCarveThickness" the part's front-to-back size;
    ///   "DeepCarveGranite"   the granite and finish, put on through the Granite tools' own code (FillsGranite).
    /// The whole design is ONE undo step. Editing replaces the old parts in place (new ones are made first, old ones
    /// deleted last), keeping a granite the old part had when the builder names none.
    /// </summary>
    internal static class SbDraw
    {
        public const string Tag = ShapesBuilder.Tag;   // "DeepCarveShape"
        public const string Builder = "sb";
        public const string EndViewRole = "end-view";

        private sealed class Part
        {
            public string Role, Name, Granite, Face, Finish, Look, PartId;
            // the finish of the part's right end (else left end, end, front: EndFinishWord) and its "Looks Like", for its end view
            public string EndFinish, EndLook;
            public SbPath Path;
            public double OffX, OffY, Z;
            public JObject Faces, Size;
            public JToken Edges;
            public double L, R, B, T;        // bounds with the offset, in the builder's inches
            public bool EndView;
            // round 14, assemblies (owner, 2026-12-08: a tablet or slant on a base, maybe on a sub-base, as ONE stone):
            // the piece's own item type (null: the stone's), the piece it belongs to ("main" for the first die, else its
            // uid "p2"...), the piece's role (die, base, subbase), the primary part of the stone (the first die's main part),
            // a part with no end view of its own (a die hidden behind another die's end), its place in insert's list, and the
            // piece's own finish grid and quote totals (null: none sent for this part)
            public string ItemType, PieceId, PieceRole;
            public bool Primary, NoEnd;
            public int Index;
            public JObject Keep, Position;
            // owner, 2026-12-08: the edge bands (margins, chamfers, bevels) and own-finish areas the builder's 2D front view
            // shows on this part, drawn over it in their own finish (DrawBands); empty for an older page
            public List<Band> Bands = new List<Band>();
        }

        /// <summary>
        /// One strip or area drawn over a part's front view (owner, 2026-12-08: "the margin is not showing on the artboard
        /// from the front view and I would like the chamfers to be jointed on the drawing. We should basically show the
        /// drawing on the artboard the same way we do in the 2D shape builder."). The page sends the exact polygon its own
        /// front view paints (bandsFor: the band's outer run and its inset inner line, mitred where two bands meet), so the
        /// artboard and the builder never drift apart. Kind: "band" (an edge finish), "wing" or "zone" (an area with a
        /// finish of its own). Inner: the band's inner line (the hairline the builder draws), part-local inches, y up.
        /// </summary>
        internal sealed class Band
        {
            public string Key, Kind, Name, Finish, Look;
            public double W;
            public SbPath Path;
            public List<(double X, double Y)> Inner = new List<(double, double)>();
        }

        /// <summary>The tag on a band or area drawn over a part (DrawBands): {"stone", "partId", "key", "kind"}. Such a shape
        /// is a drawing, not a piece: never snapped or plotted, never taken for granite or for a face's design.</summary>
        public const string BandTag = "DeepCarveShapeBand";

        /// <summary>
        /// The bands of a part's front view as the page sends them (front.bands: [{ key, kind, name, finish, look, w,
        /// points: [[x,y]...], inner: [[x,y]...] }]). A band that cannot be read is left out and logged, never a stop, so an
        /// older or odd page still draws the stone. Pure (FaceLinksSelfTest).
        /// </summary>
        internal static List<Band> ReadBands(JToken bands, string partName)
        {
            var list = new List<Band>();
            if (!(bands is JArray arr)) return list;
            foreach (var t in arr.Take(200))
            {
                if (!(t is JObject o)) continue;
                try
                {
                    var ring = Ring(o["points"] as JArray);
                    if (ring == null) continue;
                    var path = SbPath.Parse(new[] { ring }, false);
                    if (path.Empty || (path.Width < 0.01 && path.Height < 0.01) || path.Width > 2000 || path.Height > 2000) continue;
                    var b = new Band
                    {
                        Key = Word(o["key"]), Kind = Word(o["kind"]) ?? "band", Name = Word(o["name"]) ?? "edge",
                        Finish = Word(o["finish"]), Look = Word(o["look"]), W = N(o["w"]), Path = path
                    };
                    if (o["inner"] is JArray inner)
                        foreach (var q in inner)
                            if (q is JArray a && a.Count >= 2) b.Inner.Add((N(a[0]), N(a[1])));
                    list.Add(b);
                }
                catch (Exception ex) { Log.Write("shape builder: a band of the " + partName + " was left out: " + ex.Message); }
            }
            return list;
        }

        /// <summary>Whether a band's box (w x h inches) is given its granite picture (pure; CrashGuardSelfTest): not a sliver
        /// under 0.05" either way (crash review 2026-12-09), which shows its finish shade instead.</summary>
        internal static bool BandPictureFits(double w, double h) => w >= 0.05 && h >= 0.05 && !double.IsNaN(w) && !double.IsNaN(h);

        /// <summary>The hairline of a band (pure; FaceLinksSelfTest): dark on a polished band, light on any other, as the
        /// builder's 2D view draws it. Returns the percent black.</summary>
        internal static int BandLineK(string look) => string.Equals((look ?? "").Trim(), "polished", StringComparison.OrdinalIgnoreCase) ? 90 : 6;

        // ------------------------------------------------------------------ build

        /// <summary>
        /// Bridge 3.4 "insert": { stone, name, piece, types, itemType: { id, name, family, deepcarve }, parts: [PART],
        /// endView: { parts: [VIEW + id, name, position] } | null, finishGrid, quote } -> { stone, replaced, shapes, notes }.
        /// A PART's front VIEW is drawn (path, else outline + holes), y up, placed by position (centre x, bottom y).
        /// before / after: more work in the same undo step (the face pages: SbHost "insert" with updateFaces), before the old
        /// parts are looked for, and after the new parts are in (with the stone id).
        /// </summary>
        public static object Build(JObject args, Action<Document, List<string>> before = null, Action<Document, string, List<string>> after = null)
        {
            var list = args["parts"] as JArray;
            if (list == null || list.Count == 0) throw new ToolStop("There is nothing to put on the drawing yet.");
            if (list.Count > 60) throw new ToolStop("This design has too many parts (" + list.Count + ") to put on the drawing.");
            var piece = args["piece"];
            var types = args["types"];
            var itemType = ItemTypeId(args["itemType"]) ?? (string)(piece as JObject)?["itemType"];
            var defGranite = GraniteWord((piece as JObject)?["granite"]);
            var parts = new List<Part>();
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in list)
            {
                if (!(t is JObject o)) continue;
                var p = ReadPart(o, defGranite, false);
                p.Index = parts.Count;
                // two parts with the same name (two doors): numbered, so each can be found again
                var name = p.Name;
                for (int i = 2; !usedNames.Add(p.Name); i++) p.Name = name + " " + i;
                parts.Add(p);
            }
            // a part whose body has no end view (round 14: a die hidden behind another die's end view on the same base)
            var noEnd = new HashSet<string>(parts.Where(p => p.NoEnd && !string.IsNullOrEmpty(p.PartId)).Select(p => p.PartId), StringComparer.Ordinal);
            if (parts.Count == 0) throw new ToolStop("There is nothing to put on the drawing yet.");
            // z only orders the stacking: the part furthest back is drawn first
            parts = parts.OrderBy(p => p.Z).ToList();
            double setL = parts.Min(p => p.L), setR = parts.Max(p => p.R), setB = parts.Min(p => p.B), setT = parts.Max(p => p.T);

            // the end view: every part's end, placed by its own position, then the whole view beside the piece (gap from
            // Settings), bottoms level
            if (args["endView"] is JObject ev && ev["parts"] is JArray evParts && evParts.Count > 0)
            {
                var ends = new List<Part>();
                foreach (var t in evParts)
                {
                    if (!(t is JObject o)) continue;
                    if (o["path"] == null && o["outline"] == null) continue;
                    // round 14: no end view for a part marked noEnd (only the rightmost die's end shows; its face views
                    // stand in, SbLinks.HasOwnView)
                    if (Flag(o["noEnd"]) || noEnd.Contains((string)o["id"] ?? "")) continue;
                    Part p;
                    try { p = ReadPart(o, null, true); }
                    catch (ToolStop ex) { Log.Write("shape builder: an end view part was left out: " + ex.Message); continue; }
                    p.Role = EndViewRole; p.Granite = null; p.EndView = true;
                    // an end view names no piece: it takes its body's (an assembly's), so it is found again by its part id
                    if (p.PieceId == null && !string.IsNullOrEmpty(p.PartId)) p.PieceId = parts.FirstOrDefault(b => b.PartId == p.PartId)?.PieceId;
                    p.Name = p.Name + " end view";
                    var name = p.Name;
                    for (int i = 2; !usedNames.Add(p.Name); i++) p.Name = name + " " + i;
                    ends.Add(p);
                }
                if (ends.Count > 0)
                {
                    double el = ends.Min(p => p.L), eb = ends.Min(p => p.B);
                    double gap = ShapeBuilderTools.Gap;
                    foreach (var p in ends) Shift(p, setR + gap - el, setB - eb);
                    parts.AddRange(ends);
                }
            }
            double allR = parts.Max(p => p.R), allT = parts.Max(p => p.T);

            var stone = (string)args["stone"];
            var title = ((string)args["name"] ?? "").Trim();
            var undo = "Shape Builder: " + (title.Length > 0 ? (title.Length > 60 ? title.Substring(0, 60) : title) : "piece");
            var notes = new List<string>();
            var made = new List<Shape>();
            // the finish grid (bridge 4.4) and the quote's totals are kept on the main part, for the proof info bar
            var main = MainPart(parts);
            var keep = Keep(args["finishGrid"] as JObject, args["quote"] as JObject);
            // round 14: each piece of an assembly keeps its own grid and totals on its own main part (each is its own quote
            // line, owner 2026-12-08); the stone's own grid stays the fallback for the main part, as before
            Func<Part, JObject> keepFor = p => p.EndView ? null : p.Keep ?? (p == main ? keep : null);
            var result = ToolKit.Run(undo, d =>
            {
                // what StonePage moved or added, put back when anything below stops the update (ToolKit.Run undoes nothing)
                var moved = new StoneMove();
                var page = StonePage(d, d.ActivePage, stone, allR - setL, allT - setB, notes, moved);
                try { return DrawParts(d, page); }
                catch
                {
                    moved.Back();
                    throw;
                }
            });
            // the update itself, on the stone's page
            (string, bool) DrawParts(Document d, Page page)
            {
                before?.Invoke(d, notes);
                var old = OldParts(d, page, stone);
                // a stone of the old Shapes tab: the page opens only its die, so
                // only the die is replaced; its base, margin and vases stay as they are. The new piece gets an id of its
                // own, so updating it later never touches those old parts.
                bool legacy = old.Count > 0 && old.All(o => (string)RawTag(o)?["builder"] != Builder);
                if (legacy)
                {
                    var dies = old.Where(IsLegacyDie).ToList();
                    if (old.Count > dies.Count) notes.Add("The base and vases of the old stone were left as they are.");
                    old = dies;
                }
                var layer = old.Count > 0 ? old[0].Layer : d.ActiveLayer;
                if (layer == null || ShapesPreview.IsPreviewLayer(layer) || !Usable(layer))
                    throw new ToolStop("The active layer is locked or hidden. Pick another layer in Object Manager and try again.");
                CheckReplaceable(old);
                ShapesPreview.RemoveFrom(d);
                // the old parts' bands are gathered BEFORE the new ones are drawn (review, owner 2026-12-08): an update in place
                // keeps the stone id and draws its new bands where the old ones are, so looked for afterwards the new bands were
                // taken for old ones and deleted. Bands left behind when only a part was dragged are taken too (inside none of
                // this stone's parts on the page), so they never pile up as copies.
                var oldBands = OldBands(page, legacy ? null : stone, old, true);

                var (ox, oy) = Origin(page, old, setL, setR, allR, setB, allT);
                var id = old.Count > 0 && !legacy ? stone : Guid.NewGuid().ToString("N").Substring(0, 12);
                // owner, 2026-12-09: the project kept in the drawing (SbProject): each part carries the stone's revision and
                // time, the same as the drawing's project list written at the end of this step
                long rev = SbProject.NextRev(d);
                string at = SbProject.Now();
                var shapeOf = new Dictionary<Part, Shape>();
                try
                {
                    foreach (var p in parts)
                    {
                        var shape = layer.CreateCurve(p.Path.Path.Moved(ox + p.OffX, oy + p.OffY).ToCurve(d));
                        made.Add(shape);
                        shapeOf[p] = shape;
                        shape.Name = p.Name;
                        var was = old.FirstOrDefault(o => SameRole(o, p)) ?? (legacy && p == main ? old.FirstOrDefault() : null);
                        if (p.EndView)
                        {
                            // the end view shows its part's granite in the part's end finish (the body parts are drawn first)
                            var body = parts.FirstOrDefault(b => !b.EndView && !string.IsNullOrEmpty(p.PartId) && b.PartId == p.PartId) ?? main;
                            EndViewLook(shape, body, body != null && shapeOf.TryGetValue(body, out var bs) ? bs : null);
                        }
                        else Finish(shape, p, was, notes);
                        var pk = keepFor(p);
                        ToolKit.SetTag(shape, Tag, TagText(id, p, itemType, piece, types, setL, setB, setR, setT, pk, rev, at));
                        if (!p.EndView) RoleTags(shape, p);
                        if (p == main || pk != null) ToolKit.SetTag(shape, FinishesTag, FinishText(pk));
                        // the new part takes the old one's place in the stacking order (just in front of it), so what is drawn
                        // over the old part (the face pages' linked copies, lettering) stays over the new one; before
                        // 2026-12-06 the new part went on top of the layer and hid it
                        if (was != null)
                        {
                            try { shape.OrderFrontOf(was); }
                            catch (Exception ex) { Log.Write("shape builder: the new " + p.Name + " did not take the old one's place in the stacking order: " + ex.Message); }
                        }
                        // owner, 2026-12-08: the margins and chamfers over the part, as the builder's 2D front view shows them
                        if (!p.EndView && p.Bands.Count > 0) DrawBands(d, layer, shape, p, ox, oy, id, made, notes);
                    }
                }
                catch
                {
                    foreach (var m in made) { try { m.Delete(); } catch { } }
                    throw;
                }
                // the old parts' bands go with them (never another copy's: only those inside an old part's box)
                foreach (var o in oldBands) { try { o.Delete(); } catch (Exception ex) { Log.Write("shape builder: old band not deleted: " + ex.Message); } }
                foreach (var o in old) { try { o.Delete(); } catch (Exception ex) { Log.Write("shape builder: old part not deleted: " + ex.Message); } }
                // the band builder's sunk bands on this stone's parts are drawn again on the new parts (docs\BandBuilder-Plan.md
                // B5 step 7, 2026-12-14: "rebuilt, not re-centred"); a band that no longer fits is left and said
                if (old.Count > 0 && !legacy)
                {
                    try
                    {
                        var bodies = made.Where(m => { var t = RawTag(m); return t != null && (string)t["view"] != "end"; }).ToList();
                        BandHooks.AfterStone(d, page, id, bodies, notes);
                    }
                    catch (Exception ex) { Log.Write("shape builder: the bands on the stone were not drawn again: " + ex.Message); }
                }
                FillsGranite.MarkDoc(d);
                after?.Invoke(d, id, notes);
                // the whole project (every stone, its face pages and quote links) into the drawing, in this same undo step
                SbProject.Noted(d, id, rev);
                d.ClearSelection();
                foreach (var m in made) { try { m.AddToSelection(); } catch { } }
                Log.Write("shape builder: " + (old.Count > 0 ? "updated" : "built") + " a piece, " + made.Count + " shapes" + (itemType != null ? " (" + itemType + ")" : ""));
                return (id, old.Count > 0);
            }
            // the sizes used, per piece in its own item type (round 14: an assembly's base is remembered as a base)
            foreach (var (type, dims) in PieceSizes(parts.Where(p => !p.EndView).Select(p => (p.PartId, p.PieceId, p.ItemType)).ToList(), itemType, piece as JObject))
            {
                try { SbPricing.RememberSizes(type, dims); } catch { }
            }
            var said = notes.Distinct().ToList();
            foreach (var n in said) Log.Write("shape builder: " + n);
            return new { stone = result.Item1, replaced = result.Item2, shapes = made.Count, notes = said };
        }

        private static string ItemTypeId(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return null;
            if (t.Type == JTokenType.String) return (string)t;
            return (string)t["id"] ?? (string)t["name"];
        }

        // { id, name, key } -> the library key when known, else the name, else the builder id (both resolved by name).
        // Also the granite word of Bridge 3.12 "fills" (SbGranites.BridgeFills), so the docker resolves as the drawing does.
        internal static string GraniteWord(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return null;
            if (t.Type == JTokenType.String) return (string)t;
            if (t.Type != JTokenType.Object) return null;
            var key = (string)t["key"];
            if (!string.IsNullOrWhiteSpace(key)) return key;
            var name = (string)t["name"];
            if (!string.IsNullOrWhiteSpace(name)) return name;
            return (string)t["id"];
        }

        // "M0 0L36 0 ... Z" from [[x,y],...] (y up)
        private static string Ring(JArray pts)
        {
            if (pts == null || pts.Count < 2) return null;
            var sb = new System.Text.StringBuilder();
            foreach (var pt in pts)
            {
                if (!(pt is JArray a) || a.Count < 2) continue;
                sb.Append(sb.Length == 0 ? "M" : "L");
                sb.Append(N(a[0]).ToString("0.####", CultureInfo.InvariantCulture)).Append(' ').Append(N(a[1]).ToString("0.####", CultureInfo.InvariantCulture));
            }
            return sb.Length == 0 ? null : sb.Append('Z').ToString();
        }

        private static Part ReadPart(JObject o, string defGranite, bool endView)
        {
            var role = ((string)o["role"] ?? (endView ? EndViewRole : "die")).Trim();
            var name = ((string)o["name"] ?? Title(role)).Trim();
            if (name.Length == 0) name = "Piece";
            // the front view (insert's PART) or the part itself (an end view's VIEW)
            var view = o["front"] as JObject ?? o;
            var paths = new List<string>();
            var d = (string)view["path"] ?? (string)view["d"];
            if (!string.IsNullOrWhiteSpace(d)) paths.Add(d);
            else
            {
                var ring = Ring(view["outline"] as JArray);
                if (ring == null) throw new ToolStop("The " + name + " has no outline to draw.");
                paths.Add(ring);
                if (view["holes"] is JArray holes)
                    foreach (var h in holes)
                    {
                        var hd = h is JArray ha ? Ring(ha) : h.Type == JTokenType.String ? (string)h : null;
                        if (!string.IsNullOrWhiteSpace(hd)) paths.Add(hd);
                    }
            }
            SbPath path;
            try { path = SbPath.Parse(paths, false); }
            catch (FormatException ex) { throw new ToolStop("The outline of the " + name + " could not be read: " + ex.Message + "."); }
            if (path.Empty || path.Width < 0.01 || path.Height < 0.01) throw new ToolStop("The " + name + " is too small to draw (check its sizes).");
            if (path.Width > 2000 || path.Height > 2000) throw new ToolStop("The " + name + " is far too big (over 2000 in). Check its sizes.");
            // position: the part's centre x and bottom y (and depth z), relative to the main part
            double ox = 0, oy = 0, oz = 0;
            if (o["position"] is JObject pos)
            {
                ox = N(pos["x"]) - (path.Left + path.Right) / 2;
                oy = N(pos["y"]) - path.Bottom;
                oz = N(pos["z"]);
            }
            var faces = o["faces"] as JObject;
            var face = ((string)o["face"] ?? "").Trim();
            var p = new Part
            {
                Role = role, Name = name, PartId = (string)o["id"], Path = path, OffX = ox, OffY = oy, Z = oz, Faces = faces,
                Size = o["size"] as JObject, Edges = o["edges"], Granite = GraniteWord(o["granite"]) ?? defGranite, Face = face
            };
            p.Finish = FinishWord(faces, face);
            p.Look = LookOf(o["looks"], p.Finish);
            p.EndFinish = EndFinishWord(faces);
            p.EndLook = LookOf(o["looks"], p.EndFinish);
            p.L = path.Left + ox; p.R = path.Right + ox; p.B = path.Bottom + oy; p.T = path.Top + oy;
            // round 14, assemblies (bridge A4; owner, 2026-12-08): the piece this part belongs to, in its own item type
            p.ItemType = ItemTypeId(o["itemType"]);
            p.PieceId = Word(o["piece"]);
            p.PieceRole = Word(o["pieceRole"]);
            p.Primary = Flag(o["primary"]);
            p.NoEnd = Flag(o["noEnd"]);
            p.Position = o["position"] as JObject;
            // owner, 2026-12-08: the margins, chamfers and own-finish areas of the front view, as the builder draws them
            if (!endView) p.Bands = ReadBands(view["bands"], name);
            // a piece's own finish grid and totals go on its own main part only (the part whose id is the piece's uid)
            if (!endView && IsPieceMain(p.PartId, p.PieceId)) p.Keep = Keep(o["finishGrid"] as JObject, o["quote"] as JObject);
            return p;
        }

        // a string value, else null (never an object or a number turned into text)
        private static string Word(JToken t)
        {
            if (t == null || t.Type != JTokenType.String) return null;
            var s = ((string)t).Trim();
            return s.Length == 0 ? null : s;
        }

        private static bool Flag(JToken t) => t != null && t.Type == JTokenType.Boolean && (bool)t;

        /// <summary>
        /// True for the main part of a piece (round 14): the part whose id is the piece's uid ("p2"), or "main" for the first
        /// die. A piece's other parts (its wings, "p2-wingL") are not. A part that names no piece is the main part only when
        /// it is "main" (every stone before round 14). Pure (FaceLinksSelfTest).
        /// </summary>
        internal static bool IsPieceMain(string partId, string pieceId)
        {
            if (string.IsNullOrEmpty(partId)) return false;
            if (string.IsNullOrEmpty(pieceId)) return partId == "main";
            return partId == pieceId;
        }

        /// <summary>
        /// The sizes to remember after a build (round 14): the first die's dims in the stone's item type, as before, then
        /// each added piece's own dims (the "stack" of the saved piece, bridge A1) in that piece's own item type (the one
        /// its main part names, else the piece's own "itemType"). Pure (FaceLinksSelfTest).
        /// </summary>
        internal static List<(string Type, JObject Dims)> PieceSizes(IList<(string PartId, string PieceId, string ItemType)> parts, string itemType, JObject root)
        {
            var list = new List<(string, JObject)>();
            if (itemType != null && root?["dims"] is JObject dims) list.Add((itemType, dims));
            if (!(root?["stack"] is JArray stack)) return list;
            foreach (var s in stack.OfType<JObject>())
            {
                var uid = Word(s["uid"]);
                if (uid == null || !(s["piece"] is JObject pc) || !(pc["dims"] is JObject d)) continue;
                var type = (parts ?? new List<(string, string, string)>()).Where(x => x.PieceId == uid && IsPieceMain(x.PartId, x.PieceId)).Select(x => x.ItemType).FirstOrDefault(x => !string.IsNullOrEmpty(x))
                           ?? Word(pc["itemType"]);
                if (type != null) list.Add((type, d));
            }
            return list;
        }

        private static void Shift(Part p, double dx, double dy) { p.OffX += dx; p.OffY += dy; p.L += dx; p.R += dx; p.B += dy; p.T += dy; }

        private static double N(JToken t)
        {
            if (t == null) return 0;
            double v;
            if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) v = (double)t;
            else if (!double.TryParse(t.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) v = 0;
            return double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 100000 ? 0 : v;
        }

        private static string Title(string role)
        {
            if (string.IsNullOrEmpty(role)) return "Piece";
            var s = System.Text.RegularExpressions.Regex.Replace(role, @"(?<=[a-z])(?=[A-Z])", " ").Replace('-', ' ').Replace('_', ' ');
            return char.ToUpperInvariant(s[0]) + s.Substring(1).ToLowerInvariant();
        }

        /// <summary>
        /// The finish of a part's end view (pure; FaceLinksSelfTest): the right end's (the end view shows the right end), else
        /// the left end's, else an "end" face's, else the finish of the face seen on the front (FinishWord). Null when the part
        /// names no finish.
        /// </summary>
        internal static string EndFinishWord(JObject faces)
        {
            if (faces == null) return null;
            foreach (var k in new[] { "right", "left", "end" })
            {
                var v = faces[k];
                if (v == null) continue;
                var w = v.Type == JTokenType.Object ? (string)v["finish"] : v.Type == JTokenType.String ? (string)v : null;
                if (!string.IsNullOrWhiteSpace(w)) return w.Trim();
            }
            return FinishWord(faces, null);
        }

        // the finish of the face seen on the drawing: the one the page names, else front, face (slant), top
        private static string FinishWord(JObject faces, string face)
        {
            if (faces == null) return null;
            foreach (var k in new[] { face, "front", "face", "top", "main.front" })
            {
                if (string.IsNullOrEmpty(k)) continue;
                var v = faces[k];
                if (v == null) continue;
                var w = v.Type == JTokenType.Object ? (string)v["finish"] : v.Type == JTokenType.String ? (string)v : null;
                if (!string.IsNullOrWhiteSpace(w)) return w.Trim();
            }
            return null;
        }

        /// <summary>
        /// The builder's finishes on the shop's granite finishes: polished → Polish, steeled → Frost, sawn → Rough,
        /// rock pitch → Pitched, starburst → Starburst (Starburst.fil). Also takes the words the CorelDRAW tools show
        /// (Polished, Steeled, Sawn, Rock Pitch) and the library's old ones (Polish, Frost, Rough, Rock pitch, Pitched).
        /// "dusted" is the Dusted finish (key 15, shown with the Steeled picture) since 2026-12-06, as in the rest of
        /// DeepCarve (FillsFinish.Parse); it was drawn as Steeled before. look: the builder's "Looks Like" of a shop finish (polished, steeled, sawn, rock, starburst), used
        /// when the word is a shop finish id (e.g. "diamond-k3x9" that looks like Starburst), before the word is guessed
        /// at. Polish when none is named.
        /// </summary>
        public static GraniteFinish MapFinish(string word, string look = null)
        {
            if (KnownFinish(word, out var f)) return f;
            if (!string.IsNullOrWhiteSpace(look) && KnownFinish(look, out f)) return f;
            return FillsFinish.Parse(word) ?? GraniteFinish.Polish;
        }

        private static bool KnownFinish(string word, out GraniteFinish f)
        {
            var w = (word ?? "").Trim().ToLowerInvariant().Replace(" ", "");
            switch (w)
            {
                case "polished": case "polish": case "": f = GraniteFinish.Polish; return true;
                case "steeled": case "steel": case "frost": case "frosted": f = GraniteFinish.Frost; return true;
                case "dusted": f = GraniteFinish.Dusted; return true;
                case "sawn": case "saw": case "rough": f = GraniteFinish.Rough; return true;
                case "rock": case "rockpitch": case "pitched": case "pitch": f = GraniteFinish.Pitched; return true;
                case "starburst": case "star": f = GraniteFinish.Starburst; return true;
            }
            f = GraniteFinish.Polish;
            return false;
        }

        /// <summary>The "Looks Like" the page sends for a finish id (insert's part "looks", fills' "looks"): {id: look}.</summary>
        public static string LookOf(JToken looks, string id)
        {
            if (!(looks is JObject o) || string.IsNullOrWhiteSpace(id)) return null;
            var v = o[id.Trim()];
            var s = v != null && v.Type == JTokenType.String ? ((string)v ?? "").Trim() : null;
            return string.IsNullOrEmpty(s) || s.Length > 40 ? null : s;
        }

        private static void Finish(Shape shape, Part p, Shape was, List<string> notes)
        {
            var f = MapFinish(p.Finish, p.Look);
            if (p.Granite == null)
            {
                // the builder names no granite: an old part's granite stays, else the finish's shop gray
                if (was != null && KeepFinish(was, shape)) return;
                shape.Fill.ApplyUniformFill(ToolKit.Shade(FillsFinish.K(f)));
                return;
            }
            p.Granite = FillPiece(shape, p.Granite, f, p.Name, notes, IsBasePart(p)) ?? p.Granite;
        }

        // owner, 2026-12-10: a base, a sub-base or a columbarium's base part takes the base's Rock Pitch picture (the long strip);
        // every other part is a top piece (the rock face photo). The part's role ("base", "sub-base", "base margin") or the
        // assembly's piece role ("base", "subbase")
        private static bool IsBasePart(Part p) =>
            p != null && (FillsFinish.IsBaseRole(p.Role) || FillsFinish.IsBaseRole(PieceType(p.Role)) || FillsFinish.IsBaseRole(p.PieceRole));

        /// <summary>
        /// Fills one granite piece the way the Shape Builder does (the stone's parts, and the engraving faces put on new
        /// pages by <see cref="SbFaces"/>): the finish's shop gray, then the granite's library picture for the finish (which
        /// picture, tile size, Rock Pitch Horizontal/Vertical by the shape's box: <see cref="FillsGranite.Put"/>) and the
        /// granite tag ("DeepCarveGranite"), so every Granite and Finishes tool treats the shape as granite.
        /// <paramref name="granite"/>: library key or name; null gives the finish's gray with a finish-only tag (granite
        /// pending: the next granite click fills it in this finish). A granite not in the library keeps the gray and a
        /// name-only tag. <paramref name="what"/>: the piece's name for the notes. <paramref name="basePiece"/>: the piece is a
        /// base (Rock Pitch: the base strip) or a top piece (the rock face photo), owner 2026-12-10; null: worked out from the
        /// shape's tags (FillsGranite.IsBasePiece). Returns the granite's library key, or null when none was found.
        /// </summary>
        internal static string FillPiece(Shape shape, string granite, GraniteFinish f, string what, List<string> notes, bool? basePiece = null)
        {
            int k = FillsFinish.K(f);
            shape.Fill.ApplyUniformFill(ToolKit.Shade(k));
            if (string.IsNullOrWhiteSpace(granite))
            {
                FillsGranite.WriteTag(shape, new GraniteTag { Finish = f.ToString(), K = k });
                return null;
            }
            // g: where the picture comes from; owner: the granite the piece is (tag, return). They differ only when a granite
            // of another spelling lends its picture (SbGranites.Twin: Georgia Grey takes Georgia Gray's Rock Pitch picture)
            var g = SbGranites.Resolve(granite, f, out var note, out var owner, basePiece);
            if (note != null) notes?.Add(note);
            if (g == null)
            {
                // not in the library: the part keeps its gray and the granite's name, so it can be filled later
                FillsGranite.WriteTag(shape, new GraniteTag { Name = SbGranites.Words(granite.Contains("/") ? granite.Substring(granite.LastIndexOf('/') + 1) : granite), Finish = f.ToString(), K = k });
                notes?.Add("The granite \"" + granite + "\" is not in the granite library, so the " + what + " is shown in its finish shade.");
                return null;
            }
            owner = owner ?? g;
            var tag = new GraniteTag { Key = owner.Key, Name = owner.Name, Finish = f.ToString(), K = k };
            bool ok;
            try { ok = FillsGranite.Put(shape, g, f, tag, null, basePiece); }
            catch (Exception ex) { ok = false; Log.Write("shape builder: granite not put on: " + ex.Message); }
            if (!ok) notes?.Add(owner.Name + " has no " + FillsFinish.Words(f) + " picture, so the " + what + " is shown in its finish shade (Granite > Bring back granite fills it once the picture is there).");
            FillsGranite.WriteTag(shape, tag);
            return owner.Key;
        }

        // the end view is a drawing, not a piece: never snapped (DeepCarvePiece "0"), never plotted, no granite tag (no tool
        // prices it or takes it for granite). Since 2026-12-06 it shows its part's granite in the part's end finish, filled
        // the way the face pages are (FillPiece); it had no fill before. body: the part it is the end of (bodyShape: drawn).
        // In a drawing with linked face pages it then takes the right end face page's own fill (SbLinks.DressViews, Sync).
        private static void EndViewLook(Shape shape, Part body, Shape bodyShape)
        {
            try
            {
                var granite = body?.Granite;
                if (string.IsNullOrWhiteSpace(granite) && bodyShape != null)
                {
                    var g = FillsGranite.ReadTag(bodyShape);
                    granite = g?.Key ?? g?.Name;
                }
                var f = body?.EndFinish != null ? MapFinish(body.EndFinish, body.EndLook) : MapFinish(body?.Finish, body?.Look);
                FillPiece(shape, granite, f, "end view", null, IsBasePart(body));
            }
            catch (Exception ex)
            {
                Log.Write("shape builder: the end view was not filled with its granite: " + ex.Message);
                try { shape.Fill.ApplyNoFill(); } catch { }
            }
            // what it was filled with moves to the end view's own tag (not the granite tag), so Set Grayscale and Bring back
            // granite still reach it in a drawing without linked face pages (bugs batch 2026-12-07; FillsGranite.ViewTagName)
            try { ToolKit.SetTag(shape, FillsGranite.ViewTagName, ToolKit.GetTag(shape, FillsGranite.TagName)); } catch { }
            try { FillsGranite.WriteTag(shape, null); } catch { }
            ToolKit.SetTag(shape, Pieces.PieceTag, "0");
            ToolKit.SetTag(shape, PlotDraw.Tag, "omit");
        }

        /// <summary>
        /// Owner, 2026-12-08: the part's edge bands (a base's polished margin, a tablet's chamfers and bevels, mitred where
        /// they meet) and own-finish areas, drawn over the part exactly where the builder's 2D front view paints them. Each is
        /// a curve filled with the part's granite in the band's own finish (the library picture taken from the band's own
        /// box, as the builder's fillOf does), with a hairline (dark on polished, light otherwise). Like the end view it is a
        /// drawing, not a piece: the granite tag moves to the view tag (Set Grayscale and Bring back granite still reach it),
        /// never snapped or plotted, tagged <see cref="BandTag"/>. It sits just in front of its part, under the lettering.
        /// A band that fails is logged and left out; the stone itself is always drawn.
        /// </summary>
        private static void DrawBands(Document d, Layer layer, Shape partShape, Part p, double ox, double oy, string stone, List<Shape> made, List<string> notes)
        {
            int drawn = 0;
            foreach (var b in p.Bands)
            {
                Shape bs = null;
                try
                {
                    double dx = ox + p.OffX, dy = oy + p.OffY;
                    // a strip under 0.2" shows only its inner line in the builder: drawn here as an open line
                    bool line = b.Kind == "band" && b.W < 0.2 && b.Inner.Count >= 2;
                    if (line)
                    {
                        var sp = new ShapesPath().MoveTo(b.Inner[0].X + dx, b.Inner[0].Y + dy);
                        for (int i = 1; i < b.Inner.Count; i++) sp.LineTo(b.Inner[i].X + dx, b.Inner[i].Y + dy);
                        bs = layer.CreateCurve(sp.ToCurve(d));
                    }
                    else bs = layer.CreateCurve(b.Path.Path.Moved(dx, dy).ToCurve(d));
                    made.Add(bs);
                    try { bs.Name = p.Name + " " + b.Name; } catch { }
                    if (!line)
                    {
                        var f = MapFinish(b.Finish, b.Look);
                        // crash review 2026-12-09 (0.1.5, a base's polished margin): a sliver under 0.05" is never given a
                        // granite picture (a picture fill sized to almost nothing); it shows its finish shade
                        if (string.IsNullOrWhiteSpace(p.Granite) || !BandPictureFits(b.Path.Width, b.Path.Height)) bs.Fill.ApplyUniformFill(ToolKit.Shade(FillsFinish.K(f)));
                        else FillPiece(bs, p.Granite, f, p.Name + " " + b.Name, notes, IsBasePart(p));
                    }
                    else { try { bs.Fill.ApplyNoFill(); } catch { } }
                    try
                    {
                        // a band (an edge) shows its inner hairline; an own-finish area only its finish
                        if (b.Kind == "band") { bs.Outline.SetProperties(0.5 / 72.0, Color: ToolKit.Gray(BandLineK(b.Look ?? b.Finish))); try { bs.Outline.ScaleWithShape = false; } catch { } }
                        else bs.Outline.SetNoOutline();
                    }
                    catch { }
                    // a drawing, not a piece (as the end view): never priced or taken for granite, never snapped or plotted
                    try { ToolKit.SetTag(bs, FillsGranite.ViewTagName, ToolKit.GetTag(bs, FillsGranite.TagName)); } catch { }
                    try { FillsGranite.WriteTag(bs, null); } catch { }
                    ToolKit.SetTag(bs, Pieces.PieceTag, "0");
                    ToolKit.SetTag(bs, PlotDraw.Tag, "omit");
                    ToolKit.SetTag(bs, BandTag, new JObject { ["stone"] = stone, ["partId"] = p.PartId, ["key"] = b.Key, ["kind"] = b.Kind }.ToString(Formatting.None));
                    try { bs.OrderFrontOf(partShape); } catch { }
                    drawn++;
                }
                catch (Exception ex)
                {
                    Log.Write("shape builder: the " + b.Name + " of the " + p.Name + " was not drawn: " + ex.Message);
                    if (bs != null) { made.Remove(bs); try { bs.Delete(); } catch { } }
                }
            }
            if (drawn < p.Bands.Count) notes.Add("Some edge bands of the " + p.Name + " could not be drawn; the stone itself is drawn.");
        }

        /// <summary>
        /// The bands (<see cref="BandTag"/>) of the stone being replaced on this page: those of the stone whose box lies inside
        /// one of the old parts' boxes, so a copy of the stone elsewhere on the page keeps its own. Empty for no stone.
        /// </summary>
        private static List<Shape> OldBands(Page page, string stone, List<Shape> oldParts, bool orphans = false)
        {
            var list = new List<Shape>();
            if (string.IsNullOrEmpty(stone) || page == null || oldParts == null || oldParts.Count == 0) return list;
            var boxes = new List<(double L, double B, double R, double T)>();
            foreach (var o in oldParts)
            {
                try { o.GetBoundingBox(out var x, out var y, out var w, out var h); boxes.Add((x, y, x + w, y + h)); } catch { }
            }
            const double tol = 0.05;
            Func<(double L, double B, double R, double T), double, double, double, double, bool> inside =
                (bx, x, y, w, h) => x >= bx.L - tol && y >= bx.B - tol && x + w <= bx.R + tol && y + h <= bx.T + tol;
            // orphans (review, owner 2026-12-08): the boxes of every part of this stone on the page, any copy. A band inside
            // none of them was left behind when its part alone was dragged; it goes with the update instead of piling up.
            var anyPart = new List<(double L, double B, double R, double T)>();
            if (orphans)
            {
                try
                {
                    foreach (var (shape, _) in ShapesBuilder.Stones(page))
                    {
                        var r = RawTag(shape);
                        if (r == null || (string)r["stone"] != stone) continue;
                        try { shape.GetBoundingBox(out var x, out var y, out var w, out var h); anyPart.Add((x, y, x + w, y + h)); } catch { }
                    }
                }
                catch (Exception ex) { Log.Write("shape builder: the stone's parts were not looked for (bands left behind): " + ex.Message); orphans = false; }
                if (anyPart.Count == 0) orphans = false;
            }
            try
            {
                foreach (Shape s in page.Shapes.FindShapes())
                {
                    string text = null;
                    try { text = ToolKit.GetTag(s, BandTag); } catch { }
                    if (string.IsNullOrEmpty(text)) continue;
                    JObject t;
                    try { t = JObject.Parse(text); } catch { continue; }
                    if ((string)t["stone"] != stone) continue;
                    try
                    {
                        s.GetBoundingBox(out var x, out var y, out var w, out var h);
                        if (boxes.Any(bx => inside(bx, x, y, w, h))) list.Add(s);
                        else if (orphans && !anyPart.Any(bx => inside(bx, x, y, w, h))) list.Add(s);
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Log.Write("shape builder: the old bands were not looked for: " + ex.Message); }
            return list;
        }

        /// <summary>The part a band belongs to (its stone and part id), else null: clicking a band opens its stone.</summary>
        private static Shape PartOfBand(Page page, Shape band)
        {
            try
            {
                var text = ToolKit.GetTag(band, BandTag);
                if (string.IsNullOrEmpty(text)) return null;
                var t = JObject.Parse(text);
                string stone = (string)t["stone"], partId = (string)t["partId"];
                if (string.IsNullOrEmpty(stone)) return null;
                band.GetBoundingBox(out var x, out var y, out var w, out var h);
                double cx = x + w / 2, cy = y + h / 2;
                return ShapesBuilder.Stones(page).Select(z => z.Shape)
                    .Where(s => { var r = RawTag(s); return r != null && (string)r["stone"] == stone && (string)r["view"] != "end" && (partId == null || (string)r["partId"] == partId); })
                    .OrderBy(s => ShapesPath.Dist(s.CenterX, s.CenterY, cx, cy)).FirstOrDefault();
            }
            catch { return null; }
        }

        /// <summary>
        /// On the main part of a Shape Builder piece: the finish grid's one line (bridge 4.4 "text", e.g. "Front: Polished;
        /// Back: Polished; Top: Rock Pitch"), for the proof info bar. The whole grid and the quote's totals are in the
        /// main part's "DeepCarveShape" tag as "finishGrid" and "quote" ({ total, requestForQuote, priceBook, signedIn }).
        /// </summary>
        public const string FinishesTag = "DeepCarveFinishes";

        // the part the piece is: the one the page marks primary (round 14: the first die's main part of an assembly), else
        // the first one named main / die / tablet in the order the page sent them, else the biggest (never an end view)
        private static Part MainPart(List<Part> parts)
        {
            var body = parts.Where(p => !p.EndView).ToList();
            if (body.Count == 0) return null;
            var primary = body.Where(p => p.Primary).OrderBy(p => p.Index).FirstOrDefault();
            if (primary != null) return primary;
            var named = body.OrderBy(p => p.Index).FirstOrDefault(p => p.Role != null && (p.Role.Equals("main", StringComparison.OrdinalIgnoreCase)
                || p.Role.Equals("die", StringComparison.OrdinalIgnoreCase) || p.Role.Equals("tablet", StringComparison.OrdinalIgnoreCase)));
            return named ?? body.OrderByDescending(p => (p.R - p.L) * (p.T - p.B)).First();
        }

        // { finishGrid, quote: totals only } from insert's args; null when the page sent neither
        private static JObject Keep(JObject grid, JObject quote)
        {
            if (grid == null && quote == null) return null;
            var o = new JObject();
            if (grid != null) o["finishGrid"] = grid;
            if (quote != null)
                o["quote"] = new JObject
                {
                    ["total"] = quote["total"], ["requestForQuote"] = quote["requestForQuote"],
                    ["priceBook"] = quote["priceBook"], ["signedIn"] = quote["signedIn"]
                };
            return o;
        }

        private static string FinishText(JObject keep)
        {
            var text = ((string)(keep?["finishGrid"] as JObject)?["text"] ?? "").Trim();
            if (text.Length == 0) return null;
            return text.Length > 1000 ? text.Substring(0, 1000) : text;
        }

        // the die of an old Shapes-tab stone: the only part the page opens
        private static bool IsLegacyDie(Shape s)
        {
            var part = (string)RawTag(s)?["part"];
            return part != null && Roles.TryGetValue(part.Trim(), out var r) && r == "tablet";
        }

        private static string TagText(string id, Part p, string itemType, JToken piece, JToken types, double setL, double setB, double setR, double setT, JObject keep = null, long rev = 0, string at = null)
        {
            var o = new JObject
            {
                ["stone"] = id, ["part"] = p.Role, ["builder"] = Builder, ["name"] = p.Name, ["partId"] = p.PartId,
                ["mid"] = new JArray(Math.Round((p.L + p.R) / 2 - setL, 4), Math.Round((p.B + p.T) / 2 - setB, 4)),
                ["set"] = new JArray(Math.Round(setR - setL, 4), Math.Round(setT - setB, 4)),
                ["offset"] = new JArray(p.OffX, p.OffY)
            };
            // round 14: each piece of an assembly in its own item type, else the stone's (every stone before round 14)
            var type = p.ItemType ?? itemType;
            if (type != null) o["itemType"] = type;
            // the piece the part belongs to and its role in the assembly ("piece" is the whole design, so the uid is
            // "pieceId"); written only when the page sent them, so a single stone's tag is as before
            if (p.PieceId != null) o["pieceId"] = p.PieceId;
            if (p.PieceRole != null) o["pieceRole"] = p.PieceRole;
            if (p.Primary) o["primary"] = true;
            // the part's place only for a piece of an assembly, so a single stone's tag stays exactly as before
            if (p.Position != null && p.PieceId != null) o["position"] = p.Position;
            if (p.Granite != null) o["granite"] = p.Granite;
            if (p.Finish != null) o["finish"] = p.Finish;
            if (p.Faces != null) o["faces"] = p.Faces;
            if (p.Edges != null && p.Edges.Type != JTokenType.Null) o["edges"] = p.Edges;
            if (p.Size != null) o["size"] = p.Size;
            if (p.EndView) o["view"] = "end";
            if (piece != null && piece.Type != JTokenType.Null) o["piece"] = piece;
            if (types != null && types.Type != JTokenType.Null) o["types"] = types;
            if (keep != null) foreach (var k in keep.Properties()) o[k.Name] = k.Value;
            if (rev > 0) o["rev"] = rev;
            if (at != null) o["at"] = at;
            return o.ToString(Formatting.None);
        }

        // the builder's part role -> the piece type of Tools\Pieces (only where it is the same thing)
        private static readonly Dictionary<string, string> Roles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["die"] = "tablet", ["tablet"] = "tablet", ["main"] = "tablet", ["upright"] = "tablet",
            ["base"] = "base1", ["base margin"] = "base1", ["margin"] = "base1",
            // round 14 (owner, 2026-12-08): a sub-base under the base is its own piece type; the base on it stays the first base
            ["sub-base"] = "subbase", ["subbase"] = "subbase", ["sub base"] = "subbase",
            ["vase"] = "vase", ["vase left"] = "vase", ["vase right"] = "vase",
            ["wing"] = "wings", ["wings"] = "wings", ["wing left"] = "wings", ["wing right"] = "wings",
            ["slant"] = "slant", ["bevel"] = "bevel", ["flush"] = "flat", ["ledger"] = "ledger",
            ["bench top"] = "bench", ["benchTop"] = "bench", ["bench"] = "bench",
            ["bench legs"] = "benchleg", ["benchLegs"] = "benchleg", ["bench leg"] = "benchleg",
            ["bench pedestal"] = "pedestal", ["benchPed"] = "pedestal", ["pedestal"] = "pedestal",
            ["bench-top"] = "bench", ["bench-leg"] = "benchleg", ["bench-pedestal"] = "pedestal",
        };

        /// <summary>The Tools\Pieces piece type of a builder role ("sub-base" -> "subbase"), or null. Pure (FaceLinksSelfTest).</summary>
        internal static string PieceType(string role) => role != null && Roles.TryGetValue(role.Trim(), out var r) ? r : null;

        private static void RoleTags(Shape shape, Part p)
        {
            try
            {
                var key = Roles.TryGetValue(p.Role, out var r) ? r : null;
                var role = key == null ? null : PieceRoles.Find(key);
                if (role != null) ToolKit.SetTag(shape, PieceRoles.RoleTag, role.Name);
                var thick = p.Size == null ? 0 : N(p.Size["width"] ?? p.Size["thickness"]);
                if (thick > 0 && thick < 1000) ToolKit.SetTag(shape, PieceRoles.ThicknessTag, thick.ToString("0.###", CultureInfo.InvariantCulture));
            }
            catch (Exception ex) { Log.Write("shape builder: piece type not set: " + ex.Message); }
        }

        private static bool Usable(Layer l)
        {
            try { return l.Editable && l.Visible; } catch { return false; }
        }

        // ------------------------------------------------------------------ the old parts of the piece being edited

        private sealed class Found { public Shape Shape; public JObject Tag; public string Key; }

        private static JObject RawTag(Shape s)
        {
            var text = ToolKit.GetTag(s, Tag);
            if (string.IsNullOrEmpty(text)) return null;
            try { return JObject.Parse(text); } catch { return null; }
        }

        private static string PartKey(JObject t) => ((string)t["part"] ?? "") + "|" + ((string)t["name"] ?? "");

        private static bool SameRole(Shape old, Part p)
        {
            var t = RawTag(old);
            if (t == null) return false;
            // by part id only for an assembly (its parts name their piece); a single stone is matched by name exactly as before
            // round 14, so a stone whose item type changed (Die to Slant) is drawn as it always was
            var oldId = p.PieceId != null ? (string)t["partId"] : null;
            // round 14 review: a die is never taken for a base (or the other way round), even if a piece id came back
            var oldPieceRole = (string)t["pieceRole"];
            if (oldId != null && p.PieceRole != null && !string.IsNullOrEmpty(oldPieceRole) && !string.Equals(oldPieceRole, p.PieceRole, StringComparison.Ordinal)) return false;
            return SameRole(oldId, (string)t["view"] == "end", (string)t["name"], (string)t["part"], p.PartId, p.EndView, p.Name);
        }

        /// <summary>
        /// Whether an old part (its tag's partId, end view or not, name and role) is the new part (its id, end view or not,
        /// name). Round 14: by part id first (an assembly's pieces get new names when one is added, "Die" and "Die 2", but
        /// their ids never change), the end view apart from its body; when both have an id that is the answer. Else by name,
        /// as before; an old builder's stone has parts named Die, Base ... with no name in the tag. Pure (FaceLinksSelfTest).
        /// </summary>
        internal static bool SameRole(string oldId, bool oldEnd, string oldName, string oldRole, string newId, bool newEnd, string newName)
        {
            if (!string.IsNullOrEmpty(oldId) && !string.IsNullOrEmpty(newId)) return oldId == newId && oldEnd == newEnd;
            if (oldName == newName) return true;
            return oldName == null && string.Equals(oldRole, newName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The page the stone is drawn on (2026-12-08): never an engraving face page. A stone drawn on a face page is not
        /// found by the face links (they look for the stone on pages without a face mark), so its faces never linked
        /// (owner's drawing, 2026-12-08: the faces were imported first and the first face page was still in front). When
        /// the page in front is a face page (or, with the stone to move, a "Black and white" linked copy page), the first
        /// page that is neither a face page nor a linked copy page comes to the front; when there is none, a page is added at the end (and a note says so). A stone that is only on a face page
        /// (drawn there before this fix, the owner's drawing) is first moved to that plain page, same place and stacking
        /// order, so it is updated there and its face pages link with it (owner, 2026-12-08: faces imported before the
        /// stone link once it is drawn, and the main page shows the faces). When it cannot be moved it is updated where it
        /// is, as before, and a note says what to do. The checks that would stop the update of those parts (locked, holding
        /// PowerClip contents, on a locked or hidden layer) are made BEFORE anything moves: such a stone is left where it
        /// is (Build's own checks then say what to do). What was moved or added is recorded in <paramref name="move"/>, so
        /// the caller can put it back when the update stops later on (ToolKit.Run undoes nothing by itself). Inches; inside
        /// the stone's undo step.
        /// </summary>
        private static Page StonePage(Document d, Page page, string stone, double w, double h, List<string> notes, StoneMove move)
        {
            if (page == null) return page;
            bool onFace = SbLinks.Mark(page) != null;
            // the stone being edited, when it is on no plain page: the face page holding it (the one in front first)
            Page facePage = null;
            List<Shape> stranded = null;
            if (!string.IsNullOrEmpty(stone))
            {
                try
                {
                    if (onFace || (OldParts(d, page, stone).Count == 0 && SbLinks.MainPage(d, stone) == null))
                    {
                        if (onFace)
                        {
                            var here = OldParts(d, page, stone);
                            if (here.Count > 0) { facePage = page; stranded = here; }
                        }
                        if (stranded == null)
                            foreach (Page p in d.Pages)
                            {
                                if (SbLinks.Mark(p) == null) continue;
                                var there = OldParts(d, p, stone);
                                if (there.Count > 0) { facePage = p; stranded = there; break; }
                            }
                    }
                }
                catch (ToolStop) { if (onFace) return page; }   // a copy on the face page: Build's own look asks which one
                catch (Exception ex)
                {
                    Log.Write("shape builder: the stone was not looked for on the face pages: " + ex.Message);
                    if (onFace) return page;
                }
            }
            // a stone opened from the drawing's list (or loaded by itself as the last one edited) while another page is in
            // front: it is updated on ITS page, never drawn a second time on the page in front
            if (!onFace && stranded == null)
            {
                var own = OwnPage(d, page, stone);
                if (own != null)
                {
                    move.Was = page;
                    own.Activate();
                    Log.Write("shape builder: the stone is on the page \"" + PageName(own) + "\"; updated there, not on the page in front");
                    return own;
                }
                return page;
            }
            // owner, 2026-12-08: the stone's margin and chamfer bands move with it
            if (stranded != null && facePage != null) stranded.AddRange(OldBands(facePage, stone, stranded));
            // a stone that could not be updated once moved (a part locked, holding PowerClip contents, or on a locked or
            // hidden layer) is not moved at all: it is looked at where it is, and Build's own checks say what is wrong
            if (stranded != null && !Movable(stranded)) return Stay(facePage, notes);
            // the page in front may also be a "Black and white" linked copy page: the stone never goes there either
            bool copyPage = false;
            try { copyPage = FillsGranite.IsCopyPage(page); } catch { }
            move.Was = page;
            var target = onFace || copyPage ? PlainPage(d, stone, w, h, notes, move) : page;
            if (stranded == null) return target;
            if (MoveParts(stranded, facePage, target, move))
            {
                notes.Add("The stone was on the engraving face page \"" + PageName(facePage) + "\"; it was moved to the page \""
                    + PageName(target) + "\", so its face pages link with it and their views are laid out beside it.");
                return target;
            }
            // not moved: what was moved goes back and a page added for it goes again, then the stone is updated where it is
            move.Back();
            notes.Remove(AddedNote);
            return Stay(facePage, notes);
        }

        // the stone is updated on the face page where it is, as before the move (no second stone), and the owner is told
        // what to do
        private static Page Stay(Page facePage, List<string> notes)
        {
            notes.Add("The stone is on the engraving face page \"" + PageName(facePage) + "\", so its face pages cannot link with it. "
                + "Move the stone to a page that is not a face page, or delete it there and use Place in CorelDRAW from another page.");
            try { facePage.Activate(); } catch { }
            return facePage;
        }

        // the parts can be moved and then updated: none locked or holding PowerClip contents (CheckReplaceable), each on a
        // layer that is unlocked and shown
        private static bool Movable(List<Shape> parts)
        {
            try { CheckReplaceable(parts); }
            catch (ToolStop) { return false; }
            foreach (var s in parts)
            {
                Layer l = null;
                try { l = s.Layer; } catch { }
                if (l == null || ShapesPreview.IsPreviewLayer(l) || !Usable(l)) return false;
            }
            return true;
        }

        private static string PageName(Page p)
        {
            try { return p?.Name ?? ""; } catch { return ""; }
        }

        /// <summary>
        /// What <see cref="StonePage"/> changed before the update itself: the stone's parts moved off a face page and the
        /// page added for them. <see cref="Back"/> puts it all back (the parts on their own layers, in their own place in
        /// the stacking order and on their page, the added page deleted when nothing is on it, the page that was in front
        /// in front again); it never throws and does nothing the second time.
        /// </summary>
        private sealed class StoneMove
        {
            public Page Was, Added, From;
            public readonly List<MovedPart> Parts = new List<MovedPart>();

            public void Back()
            {
                // the back one first, as they were moved: each goes on top of its own layer, then just behind the shape
                // that was in front of it there, so the stacking order is as it was
                foreach (var m in Parts)
                {
                    try
                    {
                        m.S.MoveToLayer(m.From);
                        if (m.InFront != null) { try { m.S.OrderBackOf(m.InFront); } catch { } }
                        if (From != null) KeepPlace(m.S, From, m.X, m.Y);
                    }
                    catch (Exception ex) { Log.Write("shape builder: a part of the stone did not go back to its face page: " + ex.Message); }
                }
                if (Parts.Count > 0) Log.Write("shape builder: the stone's " + Parts.Count + " parts went back to their face page");
                Parts.Clear();
                if (Added != null)
                {
                    try { if (Empty(Added)) Added.Delete(); }
                    catch (Exception ex) { Log.Write("shape builder: the page added for the stone was not deleted: " + ex.Message); }
                    Added = null;
                }
                if (Was != null) { try { Was.Activate(); } catch { } }
            }
        }

        // a part moved: its layer, the shape that was just in front of it there (not a part of the stone; null when only
        // parts were), and where it was (its box's bottom left from its page's bottom left)
        private sealed class MovedPart { public Shape S; public Layer From; public Shape InFront; public double X, Y; }

        // nothing on the page's own layers
        private static bool Empty(Page p)
        {
            foreach (Layer l in p.Layers)
            {
                if (l.Master || l.IsSpecialLayer) continue;
                if (l.Shapes.Count > 0) return false;
            }
            return true;
        }

        // the shape put where its box's bottom left is (x, y) from the page's bottom left: pages differ in size and origin,
        // and every box and page edge is read in the same frame (the page in front), so only the difference counts
        private static void KeepPlace(Shape s, Page p, double x, double y)
        {
            try
            {
                s.GetBoundingBox(out var cx, out var cy, out _, out _);
                double dx = p.LeftX + x - cx, dy = p.BottomY + y - cy;
                if (Math.Abs(dx) > 1e-6 || Math.Abs(dy) > 1e-6) s.Move(dx, dy);
            }
            catch (Exception ex) { Log.Write("shape builder: a part of the stone was not put back in its place: " + ex.Message); }
        }

        // the stone's parts moved from a face page onto a usable layer of this page, same place on the page, same stacking
        // order; all or nothing (when one will not move, false: the caller puts back the ones moved, move.Back)
        private static bool MoveParts(List<Shape> parts, Page from, Page target, StoneMove move)
        {
            Layer layer = null;
            try { var a = target.ActiveLayer; if (a != null && !a.Master && !a.IsSpecialLayer && !ShapesPreview.IsPreviewLayer(a) && Usable(a)) layer = a; } catch { }
            if (layer == null)
                foreach (Layer l in target.Layers)
                {
                    try { if (!l.Master && !l.IsSpecialLayer && !ShapesPreview.IsPreviewLayer(l) && Usable(l)) { layer = l; break; } } catch { }
                }
            if (layer == null) return false;
            move.From = from;
            var ids = new HashSet<int>();
            foreach (var s in parts) { try { ids.Add(s.StaticID); } catch { } }
            // the back one first, each goes on top of the target layer, so the stacking order stays: the face page's layers
            // from the bottom one up, and on each layer from the back (ZOrder 1 is the front)
            var layers = ArrangeShapes.LayersBottomUp(from);
            int LayerAt(Shape s)
            {
                try { var l = s.Layer; for (int i = 0; i < layers.Count; i++) if (layers[i].Name == l.Name) return i; } catch { }
                return layers.Count;
            }
            var order = parts.OrderBy(LayerAt).ThenByDescending(s => { try { return s.ZOrder; } catch { return 0; } }).ToList();
            // for going back: the shape just in front of each part on its own layer that is not a part (Shapes[1] is the front)
            var inFront = new Dictionary<int, Shape>();
            foreach (var l in order.Select(s => { try { return s.Layer; } catch { return null; } }).Where(l => l != null).GroupBy(l => l.Name).Select(g => g.First()))
            {
                try
                {
                    Shape last = null;
                    foreach (Shape s in l.Shapes)
                    {
                        int id = s.StaticID;
                        if (ids.Contains(id)) inFront[id] = last;
                        else last = s;
                    }
                }
                catch { }
            }
            double fl, fb, tl, tb;
            try { fl = from.LeftX; fb = from.BottomY; tl = target.LeftX; tb = target.BottomY; }
            catch (Exception ex) { Log.Write("shape builder: the pages of the stone were not measured: " + ex.Message); return false; }
            foreach (var s in order)
            {
                try
                {
                    var m = new MovedPart { S = s, From = s.Layer };
                    s.GetBoundingBox(out var x, out var y, out _, out _);
                    m.X = x - fl; m.Y = y - fb;
                    try { m.InFront = inFront.TryGetValue(s.StaticID, out var f) ? f : null; } catch { }
                    s.MoveToLayer(layer);
                    move.Parts.Add(m);
                    // same place from the page's bottom left, whatever the two pages' sizes and origins
                    KeepPlace(s, target, m.X, m.Y);
                }
                catch (Exception ex)
                {
                    Log.Write("shape builder: a part of the stone was not moved off the face page: " + ex.Message);
                    return false;
                }
            }
            Log.Write("shape builder: the stone's " + move.Parts.Count + " parts moved from a face page to a plain page");
            return true;
        }

        /// <summary>
        /// The plain page the stone is already drawn on (not a face page, not a linked copy page), when it is not the page
        /// given (null: any) and the page given holds none of its parts; else null. Never throws.
        /// </summary>
        private static Page OwnPage(Document d, Page page, string stone)
        {
            if (string.IsNullOrEmpty(stone)) return null;
            try
            {
                if (page != null && OldParts(d, page, stone).Count > 0) return null;
                var main = SbLinks.MainPage(d, stone);
                if (main == null || FillsGranite.IsCopyPage(main)) return null;
                if (page != null && main.Index == page.Index) return null;
                return main;
            }
            catch (ToolStop) { return null; }   // copies on the page in front: Build's own look asks which one
            catch (Exception ex) { Log.Write("shape builder: the stone's own page was not looked for: " + ex.Message); return null; }
        }

        private const string AddedNote = "Every page of the drawing was an engraving face page, so a new page \"Stone\" was added for the stone.";

        // the first page that is neither a face page nor a linked copy page, brought to the front; one added at the end
        // when there is none (kept in move, so it can be deleted again)
        private static Page PlainPage(Document d, string stone, double w, double h, List<string> notes, StoneMove move)
        {
            // the stone's own page first (it is drawn there already: updating it anywhere else would draw it twice)
            var own = OwnPage(d, null, stone);
            if (own != null) { try { own.Activate(); return own; } catch (Exception ex) { Log.Write("shape builder: the stone's page was not brought to the front: " + ex.Message); } }
            foreach (Page p in d.Pages)
            {
                try
                {
                    if (SbLinks.Mark(p) != null || FillsGranite.IsCopyPage(p)) continue;
                    p.Activate();
                    return p;
                }
                catch (Exception ex) { Log.Write("shape builder: a page was not looked at for the stone: " + ex.Message); }
            }
            var added = d.AddPagesEx(1, Math.Max(11, w + 4), Math.Max(8.5, h + 4));
            move.Added = added;
            try { added.Name = "Stone"; } catch { }
            added.Activate();
            notes.Add(AddedNote);
            return added;
        }

        /// <summary>The parts of the piece being edited on this page (only one copy when the piece was copied).</summary>
        private static List<Shape> OldParts(Document d, Page page, string stone)
        {
            if (string.IsNullOrEmpty(stone)) return new List<Shape>();
            var all = new List<Found>();
            foreach (var (shape, _) in ShapesBuilder.Stones(page))
            {
                var t = RawTag(shape);
                if (t == null || (string)t["stone"] != stone) continue;
                all.Add(new Found { Shape = shape, Tag = t, Key = PartKey(t) });
            }
            if (all.Count == 0) return new List<Shape>();
            var groups = all.GroupBy(f => f.Key).ToList();
            if (groups.All(g => g.Count() == 1)) return all.Select(f => f.Shape).ToList();
            // a stone of the old builder with a copy on the page: its own rules find the right copy
            if (all.All(f => (string)f.Tag["builder"] != Builder)) return ShapesBuilder.Old(d, page, stone);

            Found anchor = null;
            ShapeRange sel = null;
            try { sel = d.SelectionRange; } catch { }
            if (sel != null && sel.Count > 0)
                foreach (Shape s in sel.Shapes.FindShapes())
                {
                    var hit = all.FirstOrDefault(f => f.Shape.StaticID == s.StaticID);
                    if (hit != null) { anchor = hit; break; }
                }
            if (anchor == null) throw new ToolStop("This piece has a copy on the page. Select the one to change, then try again.");
            var aMid = Pair(anchor.Tag["mid"]);
            var set = Pair(anchor.Tag["set"]);
            double reach = Math.Max(Math.Max(set.X, set.Y) / 2, 1);
            double bx = anchor.Shape.CenterX - aMid.X, by = anchor.Shape.CenterY - aMid.Y;
            var old = new List<Shape>();
            foreach (var g in groups)
            {
                var m = Pair(g.First().Tag["mid"]);
                double wx = bx + m.X, wy = by + m.Y;
                var best = g.OrderBy(f => ShapesPath.Dist(f.Shape.CenterX, f.Shape.CenterY, wx, wy)).First();
                if (ShapesPath.Dist(best.Shape.CenterX, best.Shape.CenterY, wx, wy) <= reach) old.Add(best.Shape);
            }
            return old;
        }

        private static (double X, double Y) Pair(JToken t)
            => t is JArray a && a.Count >= 2 ? (N(a[0]), N(a[1])) : (0, 0);

        /// <summary>
        /// Where the design's (0, 0) goes: so the new piece stands where the edited one stood (middles in line, bottoms
        /// level), else the preset gap right of the stones already on the page (bottoms level), else the page centre.
        /// Round 14, assemblies: positions are relative to the first die, so a base added under a die has a negative y and
        /// the new set's bottom is the base's. "Bottoms level" then puts the base where the die stood and lifts the die by the
        /// base's height: the stone grows upward, never into what is drawn below it. Removing the base lowers the die again.
        /// </summary>
        private static (double X, double Y) Origin(Page page, List<Shape> old, double l, double mainR, double r, double b, double t)
        {
            if (old.Count > 0)
            {
                double ol = double.MaxValue, or = double.MinValue, ob = double.MaxValue;
                foreach (var o in old.Where(o => (string)RawTag(o)?["part"] != EndViewRole).DefaultIfEmpty(old[0]))
                {
                    o.GetBoundingBox(out var x, out var y, out var w, out var h);
                    ol = Math.Min(ol, x); or = Math.Max(or, x + w); ob = Math.Min(ob, y);
                }
                return ((ol + or) / 2 - (l + mainR) / 2, ob - b);
            }
            var others = ShapesBuilder.Stones(page);
            if (others.Count > 0)
            {
                double right = double.MinValue, bottom = double.MaxValue;
                foreach (var (s, _) in others)
                {
                    s.GetBoundingBox(out var x, out var y, out var w, out var h);
                    right = Math.Max(right, x + w); bottom = Math.Min(bottom, y);
                }
                return (right + ToolSettings.Number("shapes.offset", 12) - l, bottom - b);
            }
            return (page.CenterX - (l + r) / 2, page.CenterY - (b + t) / 2);
        }

        private static void CheckReplaceable(List<Shape> old)
        {
            foreach (var o in old)
            {
                bool locked = false, clip = false;
                try { locked = o.Locked; } catch { }
                try { var pc = o.PowerClip; clip = pc != null && pc.Shapes.Count > 0; } catch { }
                string name = "a part";
                try { name = o.Name; } catch { }
                if (locked) throw new ToolStop("Part of this piece (" + name + ") is locked. Unlock it, then update again.");
                if (clip) throw new ToolStop("The " + name + " holds PowerClip contents. Take them out first (Object > PowerClip > Extract Contents), then update.");
                try { if (!o.Layer.Editable) throw new ToolStop("The " + name + " is on a locked layer. Unlock the layer in Object Manager, then update again."); }
                catch (ToolStop) { throw; }
                catch { }
            }
        }

        /// <summary>Granite (or any fill other than a plain gray) of the old part goes on the new one, with its tag. False when the old part had none.</summary>
        private static bool KeepFinish(Shape from, Shape to)
        {
            try
            {
                var granite = ToolKit.GetTag(from, FillsGranite.TagName);
                var type = from.Fill.Type;
                bool plain = type == cdrFillType.cdrNoFill || (type == cdrFillType.cdrUniformFill && ToolKit.GrayK(from) >= 0);
                if (granite == null && plain) return false;
                to.Fill.CopyAssign(from.Fill);
                if (granite != null) ToolKit.SetTag(to, FillsGranite.TagName, granite);
                return true;
            }
            catch (Exception ex) { Log.Write("shape builder: finish not carried over: " + ex.Message); return false; }
        }

        // ------------------------------------------------------------------ reading a piece back

        /// <summary>
        /// Bridge 3.5 "readSelection": the stone in the selection, to edit it. Never throws for an odd selection.
        /// { stone, name, piece, types, legacy, parts: [{ role, name, granite, graniteNow, finishNow, size, faces }] }
        /// A Shape Builder stone gives its piece back; a stone of the old Shapes tab gives its stored settings, unchanged,
        /// as legacy for the page to convert.
        /// </summary>
        public static object Load()
        {
            try
            {
                Document doc = null;
                try { doc = ToolKit.Doc; } catch (ToolStop) { }
                if (doc == null) return Nothing();
                return ToolKit.Look(d =>
                {
                    ShapeRange sel = null;
                    try { sel = d.SelectionRange; } catch { }
                    if (sel == null || sel.Count == 0) return Nothing();
                    foreach (Shape found in sel.Shapes.FindShapes())
                    {
                        var s = found;
                        var t = RawTag(s);
                        // owner, 2026-12-08: a click on a margin or chamfer band opens the stone it is drawn on
                        if (t == null)
                        {
                            var part = ToolKit.GetTag(s, BandTag) != null ? PartOfBand(d.ActivePage, s) : null;
                            if (part != null) { s = part; t = RawTag(s); }
                        }
                        if (t == null || ((bool?)t["preview"] ?? false) || string.IsNullOrEmpty((string)t["stone"])) continue;
                        var stone = (string)t["stone"];
                        string shapeName = null;
                        try { shapeName = s.Name; } catch { }
                        if ((string)t["builder"] == Builder) return Opened(d.ActivePage, stone, t, shapeName);
                        if (t["settings"] is JObject settings)
                            return new { stone, name = shapeName, piece = (JToken)null, types = (JToken)null, legacy = (JToken)settings, parts = new List<object>() };
                    }
                    // owner, 2026-12-09: a shape of a face page (its design, its outline, or a face view on the stone's page)
                    // opens the stone the face belongs to, wherever its parts are drawn
                    var faceStone = FaceStone(d, sel);
                    if (faceStone != null)
                        foreach (Page page in d.Pages)
                        {
                            List<(Shape Shape, ShapesBuilder.PartTag Tag)> found;
                            try { found = ShapesBuilder.Stones(page); } catch { continue; }
                            foreach (var (shape, pt) in found)
                            {
                                if (pt.Stone != faceStone) continue;
                                var t = RawTag(shape);
                                if (t == null || (string)t["builder"] != Builder || (string)t["part"] == EndViewRole || !(t["piece"] is JObject)) continue;
                                string shapeName = null;
                                try { shapeName = shape.Name; } catch { }
                                return Opened(page, faceStone, t, shapeName);
                            }
                        }
                    return Nothing();
                });
            }
            catch (Exception ex)
            {
                Log.Write("shape builder: the selection could not be read: " + ex.Message);
                return Nothing();
            }
        }

        // the stone's parts on this page and its design, as readSelection gives them
        private static object Opened(Page page, string stone, JObject t, string shapeName)
        {
            var parts = new List<object>();
            foreach (var (shape, _) in ShapesBuilder.Stones(page))
            {
                var pt = RawTag(shape);
                if (pt == null || (string)pt["stone"] != stone || (string)pt["part"] == EndViewRole) continue;
                var g = FillsGranite.ReadTag(shape);
                parts.Add(new
                {
                    role = (string)pt["part"], name = (string)pt["name"], granite = (string)pt["granite"],
                    graniteNow = g?.Key ?? g?.Name, finishNow = g?.Finish, size = pt["size"], faces = pt["faces"],
                    // round 14: which part and piece of an assembly this is, where it stands and its item type
                    partId = (string)pt["partId"], position = pt["position"], itemType = (string)pt["itemType"],
                    piece = (string)pt["pieceId"] ?? (pt["partId"] != null ? "main" : null)
                });
            }
            var piece = t["piece"];
            var name = (piece as JObject)?["name"]?.ToString();
            if (string.IsNullOrWhiteSpace(name)) name = shapeName;
            return new { stone, name, piece, types = t["types"], legacy = (JToken)null, parts, rev = (long?)t["rev"] ?? 0 };
        }

        // the stone a selected face shape belongs to: a linked copy or face view ({ stone } in its tag), else the face page
        // in front (its page mark names the stone). Null when the selection is not on or of a face.
        private static string FaceStone(Document d, ShapeRange sel)
        {
            try
            {
                foreach (Shape s in sel.Shapes.FindShapes())
                    foreach (var tag in new[] { SbLinks.TwinTag, SbLinks.ViewTag })
                    {
                        var text = ToolKit.GetTag(s, tag);
                        if (string.IsNullOrEmpty(text)) continue;
                        try { var st = SbProject.Str(JObject.Parse(text), "stone"); if (st != null) return st; } catch { }
                    }
            }
            catch { }
            try { return SbProject.Str(SbLinks.Mark(d.ActivePage), "stone"); } catch { return null; }
        }

        private static object Nothing() => new { stone = (string)null, name = (string)null, piece = (JToken)null, types = (JToken)null, legacy = (JToken)null, parts = new List<object>() };
    }
}
