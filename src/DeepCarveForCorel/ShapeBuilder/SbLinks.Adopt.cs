using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.ShapeBuilder
{
    // Face pages that lost their stone, or never had one, linked with the stone that was just drawn; face views that are
    // missing laid out. Part of SbLinks (SbLinks.cs holds the links, the designs and the fingerprints).
    internal static partial class SbLinks
    {
        // ------------------------------------------------------------------ adopting face pages (2026-12-08)

        /// <summary>
        /// Whether a face page whose mark names <paramref name="markStone"/> is taken over by the stone just drawn
        /// (<paramref name="newId"/>; pure, FaceLinksSelfTest). Owner, 2026-12-08: "faces imported before the stone is drawn
        /// must link once the stone is drawn". Yes for a page with no stone yet (imported before any stone was drawn), and
        /// for a page of <paramref name="oldId"/> (the stone the Shape Builder was editing) when that stone is on no page
        /// any more (it was drawn again as a new stone). Never a page of another stone, nor one already of the new stone.
        /// </summary>
        internal static bool Adoptable(string markStone, string oldId, string newId, Func<string, bool> hasMain)
        {
            if (string.IsNullOrEmpty(newId)) return false;
            if (string.IsNullOrEmpty(markStone)) return true;
            if (markStone == newId) return false;
            if (string.IsNullOrEmpty(oldId) || markStone != oldId) return false;
            return hasMain != null && !hasMain(oldId);
        }

        /// <summary>
        /// The link of a face page whose mark has none (pages imported with no stone before 2026-12-08 were marked without
        /// it), worked out from its key "part.face" as the Shape Builder does (sb-app.js sbFaceLink): the front and wing
        /// faces are the part's front view, the right end its end view, any other face gets a face view. Pure.
        /// </summary>
        internal static JObject LinkFromKey(string key)
        {
            var k = key ?? "";
            int dot = k.IndexOf('.');
            var part = dot > 0 ? k.Substring(0, dot) : "";
            var face = FaceIdOf(k);
            string view = part.Length == 0 ? null : face == "front" || face == "wingL" || face == "wingR" ? "front" : face == "right" ? "end" : null;
            return new JObject { ["view"] = view, ["part"] = part, ["at"] = null };
        }

        /// <summary>How many face pages of the drawing have no stone yet.</summary>
        internal static int Orphans(Document d)
        {
            int n = 0;
            foreach (Page p in d.Pages) { var m = Mark(p); if (m != null && string.IsNullOrEmpty((string)m["stone"])) n++; }
            return n;
        }

        /// <summary>
        /// The face pages of the drawing that <see cref="Adoptable"/> says belong to the stone just drawn are re-stamped
        /// with its id (everything else in their marks kept, their "primary" too; the old link fingerprints are dropped, so
        /// what is drawn on the face pages goes onto the new stone at the next link). Only when the new stone is on a page.
        /// With lay, their face views are laid out and their designs linked now (SbFaces.UpdatePages does that itself when it
        /// runs next, so the stone update passes false). Inches; inside the stone's own undo step and step record. Returns
        /// how many pages were taken over.
        /// </summary>
        internal static int Adopt(Document d, string newId, string oldId, List<string> notes, bool lay = true)
        {
            if (d == null || string.IsNullOrEmpty(newId)) return 0;
            if (MainPage(d, newId) == null) return 0;
            var mains = new Dictionary<string, bool>();
            Func<string, bool> hasMain = id =>
            {
                if (!mains.TryGetValue(id, out var b)) mains[id] = b = MainPage(d, id) != null;
                return b;
            };
            int n = 0;
            foreach (Page p in d.Pages)
            {
                var m = Mark(p);
                // owner, 2026-12-09: a page kept unlinked (its face unchecked, a design on it) is never linked again by itself
                if (m != null && (bool?)m["unlinked"] == true) continue;
                if (m == null || !Adoptable((string)m["stone"], oldId, newId, hasMain)) continue;
                m["stone"] = newId;
                if (!(m["link"] is JObject)) m["link"] = LinkFromKey((string)m["key"]);
                m.Remove("sync");
                WriteMark(p, m);
                n++;
            }
            if (n == 0) return 0;
            Log.Write("shape builder: " + n + " face pages linked with the stone just drawn (" + newId + ")");
            ToolKit.SetDocTag(d, DocTag, "1");
            if (lay)
            {
                LayViews(d, newId, notes);
                Sync(d, newId, null, null, notes);
            }
            notes?.Add(n == 1 ? "1 face page imported before the stone is now linked with it." : n + " face pages imported before the stone are now linked with it.");
            return n;
        }

        // ------------------------------------------------------------------ missing face views (2026-12-08)

        /// <summary>
        /// The links (of this stone, else of every stone) whose stone is on a page but which have no partner there. A face
        /// page with no outline is left out: it can never get a view, so it would count as missing for good and every
        /// Update and Link Drawing Now would lay all the views out again.
        /// </summary>
        internal static List<Link> Missing(Document d, string stone) =>
            Links(d, stone).Where(l => l.MainPage != null && l.Partner == null && HasOutline(l.FacePage)).ToList();

        private static bool HasOutline(Page p)
        {
            try { return Outline(p) != null; } catch { return false; }
        }

        /// <summary>
        /// Lays out the face views of every stone (this one, when given) that has a linked face with no partner on its page
        /// (no view yet: imported before the stone, or the view was deleted), then copies those faces' designs onto the new
        /// views. Only from Shape Builder actions (after a stone is drawn, Link Drawing Now), never from the automatic
        /// links. Inches; inside a <see cref="ToolKit.Run"/>. Returns how many faces were missing their view.
        /// </summary>
        internal static int LayMissing(Document d, string stone, List<string> notes) => LayMissing(d, stone, notes, out _);

        /// <summary>As <see cref="LayMissing(Document, string, List{string})"/>; <paramref name="copied"/>: what the links
        /// copied onto the new views (Sync's count).</summary>
        internal static int LayMissing(Document d, string stone, List<string> notes, out int copied)
        {
            copied = 0;
            var missing = Missing(d, stone);
            if (missing.Count == 0) return 0;
            foreach (var st in missing.Select(l => l.Stone).Distinct().ToList())
            {
                LayViews(d, st, notes);
                // the face page's design goes onto its new view whatever the fingerprints say (they were kept while the
                // face had no partner, so they would see nothing changed)
                var force = new HashSet<string>(missing.Where(l => l.Stone == st).Select(l => l.Stone + "|" + l.Key));
                copied += Sync(d, st, null, force, notes);
            }
            Log.Write("shape builder: " + missing.Count + " face views that were missing laid out");
            return missing.Count;
        }
    }
}
