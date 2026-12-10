using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Threading;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    // Copying the side that changed to the other one, the granite of the face views. Part of SbLinks (SbLinks.cs holds the links, the designs and the fingerprints).
    internal static partial class SbLinks
    {
        // ------------------------------------------------------------------ sync

        internal enum Dir { None, FaceToMain, MainToFace }

        private sealed class Step { public Link L; public Dir D; public bool Force; public List<Shape> Face, Main; }

        /// <summary>
        /// Which side of one link is copied over the other (pure; FaceLinksSelfTest): faceNow / mainNow are the two sides'
        /// fingerprints now, sf / sm the ones kept at the last link (null: none yet, an empty design). Only one side changed:
        /// that side. Both: the main page when preferMain (the user was on it), else the face page. force: the face page.
        /// </summary>
        internal static Dir Decide(string faceNow, string mainNow, string sf, string sm, bool preferMain, bool force)
        {
            if (force) return Dir.FaceToMain;
            bool cf = faceNow != (sf ?? Empty), cm = mainNow != (sm ?? Empty);
            if (cf && !cm) return Dir.FaceToMain;
            if (cm && !cf) return Dir.MainToFace;
            if (cf && cm) return preferMain ? Dir.MainToFace : Dir.FaceToMain;
            return Dir.None;
        }

        // faces with no partner on the main page are said once per CorelDRAW session in the log (else nothing says why the
        // design on such a face page never reaches the stone)
        private static readonly HashSet<string> _noPartnerSaid = new HashSet<string>();

        /// <summary>
        /// Safeguard (owner, 2026-12-09, pure; SbLinksSelfTest): the stone side would be copied onto the face page while
        /// the stone side is empty (mainEmpty) and the stone's page still holds linked copies of this face outside its
        /// partner's box (strayTwins: the lettering was moved off the face on the stone, not deleted). Copying the empty
        /// side would wipe the face page's design, so that step is not taken (Dir.None) and the face page is left as is.
        /// Any other step is kept.
        /// </summary>
        internal static Dir GuardEmpty(Dir dir, bool mainEmpty, int strayTwins)
            => dir == Dir.MainToFace && mainEmpty && strayTwins > 0 ? Dir.None : dir;

        // faces whose empty stone side was not copied over the face page (said once per CorelDRAW session in the log)
        private static readonly HashSet<string> _guardSaid = new HashSet<string>();

        // the stone page's linked copies of this face that are no face's design on the stone (outside the partner, and not
        // copied or moved onto another face: such a copy is that face's now, OwnerOf, and the move empties this face)
        private static int StrayTwins(Link l, ISet<int> inside)
        {
            if (l.MainPage == null) return 0;
            int n = 0;
            foreach (var s in TopShapes(l.MainPage))
            {
                try { if (IsTwinOf(s, l) && !inside.Contains(s.StaticID)) n++; } catch { }
            }
            return n;
        }

        /// <summary>
        /// The direction of every face of one pass, once linked copies moved onto another face are settled (pure;
        /// FaceLinksSelfTest). count: the faces (0..count-1); moved: linked copies on the stone that sit on another face now
        /// (Id: the shape, Own: the face it is a copy of, Now: the face it sits on, OwnerOf); dirOf(i, pulled): face i's
        /// direction when the copies in pulled are its own face's again (not Now's). Review, 2026-12-09: when a copy's own face
        /// goes face page to stone in the same pass (its face page changed and wins, or it was rebuilt: forced), that face
        /// page's version wins and the move is undone: the copy is its own face's again (replaced with the rest of its
        /// design), and the face it sat on is decided again without it. Else a moved copy was either deleted before the other
        /// face copied it (a face page lost part of its design) or copied while its face page put it back (the lettering twice).
        /// A face that pulled its copies back keeps its direction. Returns the pulled copies; dirs: each face's direction.
        /// </summary>
        internal static HashSet<int> Settle(int count, IList<(int Id, int Own, int Now)> moved, Func<int, ISet<int>, Dir> dirOf, out Dir[] dirs)
        {
            var pulled = new HashSet<int>();
            var locked = new HashSet<int>();
            dirs = new Dir[count];
            for (int i = 0; i < count; i++) dirs[i] = dirOf(i, pulled);
            moved = moved ?? new List<(int Id, int Own, int Now)>();
            // each round pulls copies back (never puts one away again), so it ends
            for (int round = 0; round <= moved.Count; round++)
            {
                var again = new HashSet<int>();
                foreach (var m in moved)
                {
                    if (pulled.Contains(m.Id) || m.Own < 0 || m.Own >= count || dirs[m.Own] != Dir.FaceToMain) continue;
                    pulled.Add(m.Id);
                    locked.Add(m.Own);
                    again.Add(m.Now);
                }
                if (again.Count == 0) break;
                foreach (var i in again) if (i >= 0 && i < count && !locked.Contains(i)) dirs[i] = dirOf(i, pulled);
            }
            return pulled;
        }

        private static int IdOf(Shape s) { try { return s.StaticID; } catch { return int.MinValue; } }

        // which side of each link is copied over the other
        private static List<Step> Plan(List<Link> links, Page prefer, ISet<string> forceFace, out int pulledBack)
        {
            var mains = MainDesigns(links);
            var list = new List<Link>();
            foreach (var l in links)
            {
                if (l.Partner != null) { list.Add(l); continue; }
                if (_noPartnerSaid.Add(KeyOf(l)))
                    Log.Write("shape builder: face \"" + l.Key + "\" is not linked: " + (l.MainPage == null
                        ? "its stone is not on any page of the drawing (redrawn as a new stone, or deleted)"
                        : "its part has no view on the stone's page and the face has no face view (Import Engravable Faces again)"));
            }
            // linked copies that sit on another face of the stone now (OwnerOf)
            var moved = new List<(int Id, int Own, int Now)>();
            var byId = new Dictionary<int, Shape>();
            for (int i = 0; i < list.Count; i++)
                foreach (var s in mains[list[i]])
                {
                    var t = Json(s, TwinTag);
                    if (t == null) continue;
                    int own = list.FindIndex(x => x.Stone == (string)t["stone"] && x.Key == (string)t["key"]);
                    int id = IdOf(s);
                    if (own < 0 || own == i || id == int.MinValue) continue;
                    moved.Add((id, own, i));
                    byId[id] = s;
                }
            var faces = list.Select(FaceDesign).ToList();
            var force = list.Select(l => forceFace != null && forceFace.Contains(l.Stone + "|" + l.Key)).ToList();
            // face i's design on the stone, with the pulled copies back on their own face
            List<Shape> MainOf(int i, ISet<int> pulled)
                => mains[list[i]].Where(s => !pulled.Contains(IdOf(s)))
                    .Concat(moved.Where(m => m.Own == i && pulled.Contains(m.Id)).Select(m => byId[m.Id])).ToList();
            Dir DirOf(int i, ISet<int> pulled)
            {
                if (force[i]) return Dir.FaceToMain;
                var l = list[i];
                var sync = l.Mark["sync"] as JObject;
                return Decide(Hash(faces[i], l.FX, l.FY), Hash(MainOf(i, pulled), l.MOX, l.MOY), (string)sync?["f"], (string)sync?["m"],
                    prefer != null && l.MainPage != null && SamePage(prefer, l.MainPage), false);
            }
            var back = Settle(list.Count, moved, DirOf, out var dirs);
            pulledBack = back.Count;
            var main = Enumerable.Range(0, list.Count).Select(i => MainOf(i, back)).ToList();
            // every shape some face takes for its design on the stone
            var taken = new HashSet<int>();
            foreach (var m in main) foreach (var s in m) { var id = IdOf(s); if (id != int.MinValue) taken.Add(id); }
            var steps = new List<Step>();
            for (int i = 0; i < list.Count; i++)
            {
                var l = list[i];
                var dir = dirs[i];
                if (dir == Dir.MainToFace && main[i].Count == 0)
                {
                    var kept = GuardEmpty(dir, true, StrayTwins(l, taken));
                    if (kept == Dir.None)
                    {
                        if (_guardSaid.Add(KeyOf(l)))
                            Log.Write("shape builder: face " + l.Key + ": its lettering on the stone is outside the face; face page left as is");
                        dir = kept;
                    }
                }
                if (dir != Dir.None) steps.Add(new Step { L = l, D = dir, Force = force[i], Face = faces[i], Main = main[i] });
            }
            return steps;
        }

        /// <summary>
        /// The faces one link copied, for the log (pure; FaceLinksSelfTest): "main.front to stone, main.right from stone"
        /// (to stone: the face page was copied onto the stone; from stone: the stone onto the face page). Every face of the
        /// pass is listed, in the order copied (owner, 2026-12-09: the log said only how many).
        /// </summary>
        internal static string FacesLine(IEnumerable<(string Key, Dir D)> steps)
            => string.Join(", ", (steps ?? Enumerable.Empty<(string Key, Dir D)>())
                .Where(x => x.D != Dir.None)
                .Select(x => x.Key + (x.D == Dir.FaceToMain ? " to stone" : " from stone")));

        private static bool SamePage(Page a, Page b)
        {
            try { return a.Index == b.Index; } catch { return false; }
        }

        /// <summary>
        /// Copies the side that changed to the other side, for every linked face of the drawing (of this stone when given).
        /// <paramref name="prefer"/>: the page whose side wins when both changed. <paramref name="forceFace"/>: "stone|key"
        /// of faces whose face page is copied to the main page whatever changed (after the face page was rebuilt).
        /// Inches; call inside <see cref="ToolKit.Run"/>. Returns how many faces were copied.
        /// </summary>
        internal static int Sync(Document d, string stone, Page prefer, ISet<string> forceFace, List<string> notes)
        {
            // a link on its own is one step of its own (Undo / Redo of it is followed); inside a bigger command (import,
            // stone update) that command's step record is used
            bool opened = Begin(d);
            int n = 0;
            try { return n = SyncNow(d, stone, prefer, forceFace, notes); }
            finally
            {
                End(d, opened);
                // review 2026-12-09: every face link copy (automatic, manual, adopt) holds the 3D face pictures back
                // 1500 ms (Proof3DSteps.RunGate)
                if (n > 0) StampCopy();
            }
        }

        private static int SyncNow(Document d, string stone, Page prefer, ISet<string> forceFace, List<string> notes)
        {
            var links = Links(d, stone);
            if (links.Count == 0) return 0;
            int n = 0, shapes = 0;
            var done = new List<(string Key, Dir D)>();
            // several stones in the drawing: the log names each face with its stone (the same face key on two stones)
            bool stones = links.Select(l => l.Stone).Distinct().Count() > 1;
            // the shapes deleted so far in this pass: never copied after (review, 2026-12-09)
            var deleted = new HashSet<string>();
            var plan = Plan(links, prefer, forceFace, out int back);
            if (back > 0)
                Log.Write("shape builder: " + back + " linked copies moved onto another face on the stone went back to their own face (their face page changed too, or was rebuilt, and wins)");
            foreach (var st in plan)
            {
                try { shapes += Copy(st, deleted); n++; done.Add(((stones ? st.L.Stone + "/" : "") + st.L.Key, st.D)); }
                catch (Exception ex)
                {
                    Log.Write("shape builder: face \"" + st.L.Key + "\" was not linked: " + ex.Message);
                    notes?.Add("The design of one face could not be copied to the other side; it is left as it is.");
                }
            }
            // the face views and the end view show their face page's granite (also after a granite click there)
            int dressed = Redress(links, true);
            if (dressed > 0) Log.Write("shape builder: " + dressed + " face views given their face page's granite");
            // the new fingerprints (also for faces nothing was copied for: a mark from an older version gets one)
            var mains = MainDesigns(links);
            foreach (var l in links)
            {
                if (l.Partner == null) continue;
                var sync = new JObject { ["f"] = Hash(FaceDesign(l), l.FX, l.FY), ["m"] = Hash(mains[l], l.MOX, l.MOY) };
                if (JToken.DeepEquals(sync, l.Mark["sync"])) continue;
                l.Mark["sync"] = sync;
                WriteMark(l.FacePage, l.Mark);
            }
            if (n > 0) Log.Write("shape builder: " + n + " face designs copied between the face pages and the stone (" + shapes + " shapes copied): " + FacesLine(done));
            return n;
        }

        /// <summary><see cref="LastCopyTick"/> set to now (never 0, which means "none yet").</summary>
        internal static void StampCopy()
        {
            var t = Environment.TickCount;
            LastCopyTick = t == 0 ? 1 : t;
        }

        /// <summary>True when <see cref="Sync"/> would copy something (a look only, no undo step).</summary>
        internal static bool Needed(Document d, string stone, Page prefer)
        {
            // Undo or Redo of the last link: its marks and tags follow, and nothing is copied (that would undo the Undo)
            List<Link> seen = null;
            try { if (FollowUndo(d, out seen)) return false; }
            catch (Exception ex) { seen = null; Log.Write("shape builder: Undo / Redo of a face link not checked: " + ex.Message); }
            // the links FollowUndo has just read in this same look are used again (2026-12-07: one scan of the drawing
            // fewer); it changed no page mark and no stone part then, only linked-copy tags, which Links does not read
            var links = seen == null ? Links(d, stone) : stone == null ? seen : seen.Where(l => l.Stone == stone).ToList();
            return links.Count > 0 && (Plan(links, prefer, null, out _).Count > 0 || Redress(links, false) > 0);
        }

        // ------------------------------------------------------------------ the granite of the face views

        /// <summary>
        /// What a face view (or end view) is filled from, as a short key (pure; FaceLinksSelfTest): the face page outline's
        /// granite tag and fill (tagText), else the face page mark's granite, finish and "Looks Like". Equal keys: the view
        /// already shows that fill.
        /// </summary>
        internal static string DressKey(string tagText, string granite, string finish, string look)
        {
            var s = !string.IsNullOrWhiteSpace(tagText) ? "t:" + tagText.Trim() : "m:" + (granite ?? "").Trim() + "|" + (finish ?? "").Trim() + "|" + (look ?? "").Trim();
            using (var sha = SHA1.Create())
            {
                var b = sha.ComputeHash(Encoding.UTF8.GetBytes(s));
                return BitConverter.ToString(b, 0, 8).Replace("-", "").ToLowerInvariant();
            }
        }

        // the key of the fill a face page's outline has now (its granite tag, fill type and plain color, and the page mark)
        private static string DressOf(Link l, Shape outline)
        {
            string text = null;
            if (outline != null)
            {
                text = ToolKit.GetTag(outline, FillsGranite.TagName) ?? "";
                try
                {
                    var ft = outline.Fill.Type;
                    text += "#" + (int)ft;
                    if (ft == cdrFillType.cdrUniformFill) text += outline.Fill.UniformColor.HexValue;
                }
                catch { }
            }
            return DressKey(text, (string)l.Mark["granite"], (string)l.Mark["finish"], (string)l.Mark["look"]);
        }

        /// <summary>
        /// The face views and end views (partners "view" and "end") that do not show their face page outline's fill yet; with
        /// apply, each is given it (the fill only, copied from the outline: no granite tag, so no piece, plot or price takes
        /// it for granite). The front views are stone parts with their own granite and are left alone. Returns how many.
        /// </summary>
        private static int Redress(List<Link> links, bool apply)
        {
            int n = 0;
            foreach (var l in links)
            {
                if (l.Partner == null || (l.Kind != "view" && l.Kind != "end")) continue;
                Shape outline;
                string key;
                try
                {
                    outline = Outline(l.FacePage);
                    if (outline == null) continue;
                    key = DressOf(l, outline);
                    if (ToolKit.GetTag(l.Partner, DressTag) == key) continue;
                }
                catch (Exception ex) { Log.Write("shape builder: the granite of face view \"" + l.Key + "\" was not checked: " + ex.Message); continue; }
                n++;
                if (!apply) continue;
                try { l.Partner.Fill.CopyAssign(outline.Fill); }
                catch (Exception ex) { Log.Write("shape builder: face view \"" + l.Key + "\" was not given its face's granite: " + ex.Message); }
                // kept also when the fill failed: a fill that cannot be copied is not tried again on every link
                try { ToolKit.SetTag(l.Partner, DressTag, key); } catch { }
            }
            return n;
        }

        // a linked copy of this face (or the shape a linked copy was made from)
        private static bool IsTwinOf(Shape s, Link l)
        {
            var t = Json(s, TwinTag);
            return t != null && (string)t["stone"] == l.Stone && (string)t["key"] == l.Key;
        }

        // a shape's key for the pass's deleted list (its page and id)
        private static string DelKey(Shape s)
        {
            try { return s.Page.Index.ToString(CultureInfo.InvariantCulture) + "|" + s.StaticID.ToString(CultureInfo.InvariantCulture); }
            catch { return null; }
        }

        // returns how many shapes were copied (to either side). deleted: the shapes deleted so far in this pass (page|id):
        // one is never deleted twice nor copied after (review, 2026-12-09: one face's step deleted a shape another face's
        // step was to copy)
        private static int Copy(Step st, ISet<string> deleted)
        {
            var l = st.L;
            bool toMain = st.D == Dir.FaceToMain;
            // a shape already deleted in this pass (or one that can no longer be read: deleted) is left out
            bool Live(Shape s) { var k = DelKey(s); return k != null && !deleted.Contains(k); }
            var from = (toMain ? st.Face : st.Main).Where(Live).ToList();
            var other = (toMain ? st.Main : st.Face).Where(Live).ToList();
            // on the side that is written over only the linked copies go; a shape there that was never linked (drawn since
            // the last link while the other side changed too) is kept and copied over to the other side as well, so
            // nothing drawn is ever lost
            var gone = other.Where(s => IsTwinOf(s, l)).ToList();
            var fresh = st.Force ? new List<Shape>() : other.Where(s => !IsTwinOf(s, l)).ToList();
            // the face page was rebuilt (stone updated): every linked copy of it on the main page goes, also one the new
            // stone no longer reaches (else it would stay behind as a second copy)
            if (toMain && st.Force)
            {
                var have = new HashSet<string>(gone.Select(DelKey));
                foreach (var s in TopShapes(l.MainPage))
                    if (IsTwinOf(s, l) && Live(s) && have.Add(DelKey(s))) gone.Add(s);
            }

            foreach (var s in gone)
            {
                var k = DelKey(s);
                if (k == null || !deleted.Add(k)) continue;
                Gone(l, s);
                try { s.Delete(); } catch (Exception ex) { Log.Write("shape builder: an old linked copy was not deleted: " + ex.Message); }
            }
            int copied = CopyOver(l, from, toMain);
            if (fresh.Count > 0) copied += CopyOver(l, fresh, !toMain);
            return copied;
        }

        private static int CopyOver(Link l, List<Shape> from, bool toMain)
        {
            if (from.Count == 0) return 0;
            double dx = toMain ? l.MX - l.FX : l.FX - l.MX, dy = toMain ? l.MY - l.FY : l.FY - l.MY;
            var page = toMain ? l.MainPage : l.FacePage;
            Layer fallback = toMain ? LayerOf(l.Partner) : FaceLayer(l.FacePage);
            if (fallback == null || !Usable(fallback)) fallback = TopUsable(page);
            if (fallback == null) throw new InvalidOperationException("no unlocked layer on the page");
            // bottom shape first, so the copies keep the stacking order (each copy goes on top of its layer)
            for (int i = from.Count - 1; i >= 0; i--)
            {
                var s = from[i];
                var twin = Json(s, TwinTag) ?? new JObject();
                twin["stone"] = l.Stone; twin["key"] = l.Key;
                // correctness review 2026-12-09: a pair mark the shape and its copy share (the same tag text goes on both), so
                // the 3D views read each face page shape from its own copy on the stone (FaceText.PairTwins), never from an
                // alike shape's; written new on each copy
                twin["p"] = Guid.NewGuid().ToString("N").Substring(0, 12);
                // the main page layer the design was drawn on, so it goes back onto it
                if (!toMain) { try { twin["layer"] = s.Layer.Name; } catch { } }
                Layer target = fallback;
                if (toMain && (string)twin["layer"] is string ln && ln.Length > 0)
                {
                    try { var named = page.Layers.Find(ln); if (named != null && Usable(named)) target = named; } catch { }
                }
                s.GetBoundingBox(out var sx, out var sy, out _, out _);
                var c = CopyOne(s, target);
                c.GetBoundingBox(out var cx, out var cy, out _, out _);
                c.Move(sx + dx - cx, sy + dy - cy);
                var text = twin.ToString(Formatting.None);
                SetTwin(s, text);
                ToolKit.SetTag(c, TwinTag, text);
                Made(l, c);
            }
            return from.Count;
        }

        // one shape copied onto the layer (on top). Text fitted to a path or set inside another shape may refuse
        // CopyToLayer: then a duplicate is moved onto the layer instead; when that fails too the first error is thrown
        // (and logged with the face by the caller)
        private static Shape CopyOne(Shape s, Layer target)
        {
            try { return s.CopyToLayer(target); }
            catch (Exception first)
            {
                Shape dup = null;
                try
                {
                    dup = s.Duplicate();
                    dup.MoveToLayer(target);
                    try { dup.OrderToFront(); } catch { }
                    string what = "a shape";
                    try { what = s.Type == cdrShapeType.cdrTextShape ? "a text" : "a " + s.Type; } catch { }
                    Log.Write("shape builder: " + what + " would not copy to the other side (" + first.Message + "); a duplicate was moved there instead");
                    return dup;
                }
                catch
                {
                    if (dup != null) { try { dup.Delete(); } catch { } }
                    throw first;
                }
            }
        }

        private static Layer LayerOf(Shape s) { try { return s?.Layer; } catch { return null; } }

        private static Layer FaceLayer(Page p)
        {
            foreach (var s in TopShapesAll(p))
                if (ToolKit.GetTag(s, OutlineTag) != null || ToolKit.GetTag(s, SbFaces.Tag) != null) { var l = LayerOf(s); if (l != null && Usable(l)) return l; }
            return null;
        }

        private static IEnumerable<Shape> TopShapesAll(Page p)
        {
            var list = new List<Shape>();
            foreach (Layer l in p.Layers) { try { if (l.Master || l.IsSpecialLayer) continue; foreach (Shape s in l.Shapes) list.Add(s); } catch { } }
            return list;
        }

        private static Layer TopUsable(Page p)
        {
            try { var a = p.ActiveLayer; if (a != null && Usable(a)) return a; } catch { }
            foreach (Layer l in p.Layers) if (Usable(l)) return l;
            return null;
        }

        /// <summary>Moves the main page's linked copies of one face by this much (its partner moved).</summary>
        private static void MoveMainCopies(Page main, string stone, string key, double dx, double dy)
        {
            if (Math.Abs(dx) < 1e-6 && Math.Abs(dy) < 1e-6) return;
            foreach (var s in TopShapes(main))
            {
                var t = Json(s, TwinTag);
                if (t == null || (string)t["stone"] != stone || (string)t["key"] != key) continue;
                try { s.Move(dx, dy); } catch { }
            }
        }
    }
}
