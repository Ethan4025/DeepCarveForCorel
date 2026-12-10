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
    // Undo and Redo of a link (the step record). Part of SbLinks (SbLinks.cs holds the links, the designs and the fingerprints).
    internal static partial class SbLinks
    {
        // ------------------------------------------------------------------ Undo and Redo of a link
        // Page marks and shape tags are CorelDRAW properties, and Undo does not take them back (seen 2026-12-05): after Undo
        // of a link the drawing is as it was before it, but the marks still hold the fingerprints taken after it and the
        // shapes it tagged as linked copies still say so. The next look then took the missing copies for a delete on that
        // side and deleted the user's original on the other side, and linking again right after Undo cleared Redo. So every
        // command that links keeps one step record on the drawing (document property StepTag): every linked face's two
        // fingerprints before and after it, every face page mark before and after it, and every linked-copy tag it changed
        // on a shape that was already there (StaticID, before, after). When the drawing is found exactly as it was before
        // the step (the fingerprints hold the shapes' StaticIDs, so only Undo brings that back), the marks and tags are put
        // back as they were before it, with the marks' fingerprints taken as the drawing is now: nothing is copied and no
        // undo step is made. Found exactly as after it again (Redo), they are put back as after it.
        // Deleting by hand exactly the copies a link has just made, with nothing else changed, looks the same as Undo: the
        // originals are then kept (never deleted).
        private const string StepTag = "DeepCarveFaceLinkStep";

        private sealed class StepRecord
        {
            public Dictionary<string, string[]> Pre;
            public Dictionary<string, string> Before;
            public readonly Dictionary<int, string[]> Tags = new Dictionary<int, string[]>();   // StaticID -> [before, after]
            public readonly Dictionary<string, List<int>> Made = new Dictionary<string, List<int>>();   // "stone|key" -> StaticIDs of the copies made (and of the shapes in them)
            public readonly Dictionary<string, List<int>> Gone = new Dictionary<string, List<int>>();   // "stone|key" -> StaticIDs of the old linked copies deleted
        }

        private static StepRecord _step;

        private static string KeyOf(Link l) => l.Stone + "|" + l.Key;

        // every linked face's two fingerprints (faces with a partner) and every face page's mark, by "stone|key"
        private static List<Link> Snapshot(Document d, out Dictionary<string, string[]> prints, out Dictionary<string, string> marks)
        {
            prints = new Dictionary<string, string[]>();
            marks = new Dictionary<string, string>();
            var links = Links(d, null);
            var mains = MainDesigns(links);
            foreach (var l in links)
            {
                var k = KeyOf(l);
                marks[k] = l.Mark.ToString(Formatting.None);
                if (l.Partner != null) prints[k] = new[] { Hash(FaceDesign(l), l.FX, l.FY), Hash(mains[l], l.MOX, l.MOY) };
            }
            return links;
        }

        // a linked-copy tag written on a shape that was there before: noted for the step record
        private static void SetTwin(Shape s, string text)
        {
            var rec = _step;
            if (rec != null)
            {
                try
                {
                    int id = s.StaticID;
                    if (rec.Tags.TryGetValue(id, out var e)) e[1] = text;
                    else rec.Tags[id] = new[] { ToolKit.GetTag(s, TwinTag), text };
                }
                catch { }
            }
            ToolKit.SetTag(s, TwinTag, text);
        }

        // a linked copy made by the step: noted for the step record, with the shapes inside it (ungrouping the copy leaves
        // those, so the copy is not taken for gone)
        private static void Made(Link l, Shape c)
        {
            var rec = _step;
            if (rec == null) return;
            try
            {
                var all = new HashSet<int>();
                AddIds(all, c, 0);
                if (all.Count == 0) return;
                var k = KeyOf(l);
                if (!rec.Made.TryGetValue(k, out var m)) rec.Made[k] = m = new List<int>();
                m.AddRange(all);
            }
            catch { }
        }

        // an old linked copy the step deletes: noted for the step record (only Undo brings it back)
        private static void Gone(Link l, Shape s)
        {
            var rec = _step;
            if (rec == null) return;
            try
            {
                int id = s.StaticID;
                var k = KeyOf(l);
                if (!rec.Gone.TryGetValue(k, out var g)) rec.Gone[k] = g = new List<int>();
                g.Add(id);
            }
            catch { }
        }

        /// <summary>
        /// Starts the step record of a command that links (call in inches, before it changes anything; a nested call does
        /// nothing and returns false). Pass what it returns to <see cref="End"/>.
        /// </summary>
        internal static bool Begin(Document d)
        {
            if (_step != null || d == null) return false;
            var rec = new StepRecord();
            try
            {
                FollowUndo(d);
                Snapshot(d, out rec.Pre, out rec.Before);
            }
            catch (Exception ex) { Log.Write("shape builder: the face links were not noted before a step: " + ex.Message); rec.Pre = null; }
            _step = rec;
            return true;
        }

        /// <summary>Ends the step record <see cref="Begin"/> started (in inches) and keeps it on the drawing.</summary>
        internal static void End(Document d, bool opened)
        {
            if (!opened) return;
            var rec = _step;
            _step = null;
            if (rec == null || d == null) return;
            try
            {
                if (rec.Pre == null) { ToolKit.SetDocTag(d, StepTag, null); return; }
                Snapshot(d, out var post, out var after);
                bool changed = rec.Tags.Count > 0 || !SamePrints(rec.Pre, post) || !SameMarks(rec.Before, after);
                if (!changed) return;   // nothing linked changed: the record of the step before is kept
                var j = new JObject
                {
                    ["state"] = "done",
                    ["pre"] = PrintsJson(rec.Pre),
                    ["post"] = PrintsJson(post),
                    ["before"] = JObject.FromObject(rec.Before),
                    ["after"] = JObject.FromObject(after),
                    ["tags"] = new JArray(rec.Tags.Select(t => new JArray(t.Key, t.Value[0], t.Value[1]))),
                    ["made"] = new JObject(rec.Made.Select(m => new JProperty(m.Key, new JArray(m.Value.Cast<object>().ToArray())))),
                    ["gone"] = new JObject(rec.Gone.Select(g => new JProperty(g.Key, new JArray(g.Value.Cast<object>().ToArray()))))
                };
                ToolKit.SetDocTag(d, StepTag, j.ToString(Formatting.None));
            }
            catch (Exception ex)
            {
                Log.Write("shape builder: the face link step was not noted: " + ex.Message);
                try { ToolKit.SetDocTag(d, StepTag, null); } catch { }
            }
        }

        /// <summary>Drops the step record <see cref="Begin"/> started without keeping it (its command could not be noted).</summary>
        internal static void Abandon() { _step = null; }

        /// <summary>
        /// When the drawing is exactly as it was before the last linking step (Undo) or after it (Redo of it), puts the face
        /// page marks and linked-copy tags back to match and returns true (nothing is copied, no undo step). Inches.
        /// </summary>
        internal static bool FollowUndo(Document d) => FollowUndo(d, out _);

        // seen: the drawing's links when they were read and it returns false (else null); Needed uses them again in the
        // same look. Never handed across Begin, SyncNow and End: each of those reads the drawing again
        private static bool FollowUndo(Document d, out List<Link> seen)
        {
            seen = null;
            if (d == null) return false;
            var raw = ToolKit.GetDocTag(d, StepTag);
            if (string.IsNullOrEmpty(raw)) return false;
            JObject j;
            try { j = JObject.Parse(raw); }
            catch { try { ToolKit.SetDocTag(d, StepTag, null); } catch { } return false; }
            var state = (string)j["state"];
            var pre = ReadPrints(j["pre"] as JObject);
            var post = ReadPrints(j["post"] as JObject);
            if (pre == null || post == null || SamePrints(pre, post)) return false;
            var links = Snapshot(d, out var now, out _);
            bool undo;
            if (state == "done" && Matches(now, pre)) undo = true;
            else if (state == "undone" && Matches(now, post)) undo = false;
            else
            {
                // a step that unlinked a face page (SbFaces.Prune) took it out of the links: tried linked again (Undo) or
                // unlinked again (Redo), kept only when the drawing then matches
                var tried = TryUnlinked(d, j, state == "done", links);
                bool hit = false;
                if (tried.Count > 0)
                {
                    links = Snapshot(d, out now, out _);
                    hit = state == "done" ? Matches(now, pre) : Matches(now, post);
                    if (!hit)
                    {
                        foreach (var t in tried) WriteMark(t.Page, t.Was);
                        links = Snapshot(d, out now, out _);
                    }
                }
                if (hit) undo = state == "done";
                else
                {
                    if (state == "done" && !Matches(now, post)) KeepOriginals(d, j);
                    seen = links;
                    return false;
                }
            }

            var marks = (undo ? j["before"] : j["after"]) as JObject;
            var prints = undo ? pre : post;
            foreach (var l in links)
            {
                var k = KeyOf(l);
                var ms = marks?[k]?.Type == JTokenType.String ? (string)marks[k] : null;
                JObject mark = null;
                if (!string.IsNullOrEmpty(ms)) { try { mark = JObject.Parse(ms); } catch { } }
                if (mark == null) continue;
                if (prints.TryGetValue(k, out var p)) mark["sync"] = new JObject { ["f"] = p[0], ["m"] = p[1] };
                if (!JToken.DeepEquals(mark, l.Mark)) WriteMark(l.FacePage, mark);
            }
            int tagged = 0;
            if (j["tags"] is JArray tags && tags.Count > 0)
            {
                var byId = new Dictionary<int, Shape>();
                foreach (Page pg in d.Pages) foreach (var s in TopShapesAll(pg)) { try { byId[s.StaticID] = s; } catch { } }
                foreach (var t in tags.OfType<JArray>())
                {
                    if (t.Count < 3 || t[0].Type != JTokenType.Integer) continue;
                    var v = undo ? t[1] : t[2];
                    var val = v == null || v.Type == JTokenType.Null ? null : (string)v;
                    if (byId.TryGetValue((int)t[0], out var s)) { try { ToolKit.SetTag(s, TwinTag, val); tagged++; } catch { } }
                }
            }
            j["state"] = undo ? "undone" : "done";
            ToolKit.SetDocTag(d, StepTag, j.ToString(Formatting.None));
            Log.Write("shape builder: " + (undo ? "Undo" : "Redo") + " of a face link seen: face page marks and " + tagged + " linked-copy tags follow it, nothing copied");
            return true;
        }

        // Review 2026-12-09: a step that unlinked a face page (SbFaces.Prune: its face unchecked, a design on it) took the
        // page out of Links (its mark lost "link"), so after Undo the drawing never matched the fingerprints from before the
        // step, the Undo went unseen and the page stayed unlinked. The pages whose key the step took away (in its marks
        // from before, not in those from after) are tried: for Undo, a page marked unlinked gets its mark from before the
        // step back (linked); for Redo, a linked one is unlinked again as Prune did. Gives back what was written, with the
        // mark it had, so the caller can put it back when the drawing still does not match. A deleted page needs nothing
        // here: Undo brings it back with its mark.
        private static List<(Page Page, JObject Was)> TryUnlinked(Document d, JObject j, bool undo, List<Link> links)
        {
            var tried = new List<(Page Page, JObject Was)>();
            if (!(j["before"] is JObject before) || !(j["after"] is JObject after)) return tried;
            var linked = new HashSet<string>((links ?? new List<Link>()).Select(KeyOf));
            foreach (Page p in d.Pages)
            {
                var m = Mark(p);
                if (m == null) continue;
                var k = (string)m["stone"] + "|" + (string)m["key"];
                if (before[k]?.Type != JTokenType.String || after[k] != null) continue;
                try
                {
                    if (undo)
                    {
                        if ((bool?)m["unlinked"] != true || linked.Contains(k)) continue;
                        var was = JObject.Parse((string)before[k]);
                        if (!(was["link"] is JObject)) continue;
                        tried.Add((p, m));
                        WriteMark(p, was);
                        linked.Add(k);
                    }
                    else
                    {
                        if (!(m["link"] is JObject)) continue;
                        var un = (JObject)m.DeepClone();
                        un.Remove("link");
                        un.Remove("sync");
                        un["unlinked"] = true;
                        tried.Add((p, m));
                        WriteMark(p, un);
                    }
                }
                catch { }
            }
            return tried;
        }

        // Undo of the last link and then more drawn before the next look (the drawing is then not exactly as before the
        // link, so FollowUndo does not see the Undo): every copy that link made of a face is gone, yet the originals it
        // tagged still say "linked copy", and the look took the missing copies for a delete and deleted the originals. The
        // tags of that face's originals go back to what they were before the link: the originals are new shapes again and
        // are copied across, never deleted. (Deleting by hand all the copies a link has just made and drawing something
        // else before the next look looks the same: the originals are kept and copied back.) A copy counts as there while it
        // or any shape that was inside it is (ungrouped). When the link also deleted old linked copies of that face, the
        // face counts as undone only when all of those are back (only Undo does that); else a delete by hand of the new
        // copies is followed as usual. The record stays "done".
        private static void KeepOriginals(Document d, JObject j)
        {
            if (!(j["made"] is JObject made) || made.Count == 0 || !(j["tags"] is JArray tags) || tags.Count == 0) return;
            var ids = new HashSet<int>();
            var byId = new Dictionary<int, Shape>();
            foreach (Page pg in d.Pages)
                foreach (var s in TopShapesAll(pg))
                {
                    try { byId[s.StaticID] = s; } catch { }
                    AddIds(ids, s, 0);
                }
            var goneRec = j["gone"] as JObject;
            var undone = new HashSet<string>();
            foreach (var kv in made.Properties())
            {
                var list = (kv.Value as JArray)?.Where(x => x.Type == JTokenType.Integer).Select(x => (int)x).ToList();
                if (list == null || list.Count == 0 || list.Any(ids.Contains)) continue;
                // the link deleted old linked copies of this face: only Undo brings them back, so unless every one of them
                // is there again the new copies were deleted (or changed) by hand, and that delete is followed as usual
                var old = (goneRec?[kv.Name] as JArray)?.Where(x => x.Type == JTokenType.Integer).Select(x => (int)x).ToList();
                if (old != null && old.Count > 0 && !old.All(ids.Contains)) continue;
                undone.Add(kv.Name);
            }
            if (undone.Count == 0) return;
            int tagged = 0;
            foreach (var t in tags.OfType<JArray>())
            {
                if (t.Count < 3 || t[0].Type != JTokenType.Integer || t[2].Type != JTokenType.String) continue;
                var after = (string)t[2];
                JObject a;
                try { a = JObject.Parse(after); } catch { continue; }
                if (!undone.Contains((string)a["stone"] + "|" + (string)a["key"])) continue;
                if (!byId.TryGetValue((int)t[0], out var s)) continue;
                try
                {
                    if (ToolKit.GetTag(s, TwinTag) != after) continue;
                    ToolKit.SetTag(s, TwinTag, t[1].Type == JTokenType.String ? (string)t[1] : null);
                    tagged++;
                }
                catch { }
            }
            foreach (var k in undone) { made.Remove(k); goneRec?.Remove(k); }
            ToolKit.SetDocTag(d, StepTag, j.ToString(Formatting.None));
            Log.Write("shape builder: the copies the last face link made are gone and more was drawn since (Undo, then an edit?): " + tagged + " linked-copy tags put back, the originals are kept");
        }

        // the StaticIDs of a shape and of the shapes in it (a copy grouped with something is still there)
        private static void AddIds(HashSet<int> ids, Shape s, int depth)
        {
            try
            {
                ids.Add(s.StaticID);
                if (depth < 4 && s.Type == cdrShapeType.cdrGroupShape) foreach (Shape c in s.Shapes) AddIds(ids, c, depth + 1);
            }
            catch { }
        }

        // the drawing's fingerprints are exactly these, face for face (no other linked face is there)
        private static bool Matches(Dictionary<string, string[]> now, Dictionary<string, string[]> want)
        {
            foreach (var kv in want)
                if (!now.TryGetValue(kv.Key, out var n) || n[0] != kv.Value[0] || n[1] != kv.Value[1]) return false;
            foreach (var k in now.Keys) if (!want.ContainsKey(k)) return false;
            return true;
        }

        private static bool SamePrints(Dictionary<string, string[]> a, Dictionary<string, string[]> b)
        {
            if (a.Count != b.Count) return false;
            foreach (var kv in a)
                if (!b.TryGetValue(kv.Key, out var v) || v[0] != kv.Value[0] || v[1] != kv.Value[1]) return false;
            return true;
        }

        private static bool SameMarks(Dictionary<string, string> a, Dictionary<string, string> b)
        {
            if (a.Count != b.Count) return false;
            foreach (var kv in a) if (!b.TryGetValue(kv.Key, out var v) || v != kv.Value) return false;
            return true;
        }

        private static JObject PrintsJson(Dictionary<string, string[]> p)
        {
            var o = new JObject();
            foreach (var kv in p) o[kv.Key] = new JArray(kv.Value[0], kv.Value[1]);
            return o;
        }

        private static Dictionary<string, string[]> ReadPrints(JObject o)
        {
            if (o == null) return null;
            var p = new Dictionary<string, string[]>();
            foreach (var kv in o)
            {
                if (!(kv.Value is JArray a) || a.Count < 2) return null;
                p[kv.Key] = new[] { (string)a[0], (string)a[1] };
            }
            return p;
        }
    }
}
