using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json;

namespace DeepCarve.Corel.Tools
{
    // FillsGranite, part: grayscale and bringing the granite back.
    internal static partial class FillsGranite
    {
        // ------------------------------------------------------------------ grayscale and back

        /// <summary>
        /// Grays every granite shape among <paramref name="parts"/> with its finish's gray (lettering black), keeping
        /// the granite and the tile placement in the tag.
        /// </summary>
        public static FillsResult Gray(IEnumerable<Shape> parts)
        {
            var done = Each(parts, "grayscale", (s, r) =>
            {
                var tag = ReadTag(s);
                var f = tag?.FinishValue;
                if (PaintedToBlack(s, tag)) { r.Done++; return; }
                if (f == null || !CanFill(s)) return;
                if (ShapeK(s) == tag.K && !IsPattern(s)) return;          // already gray
                var runs = MixedRuns(s);
                if (FillsFinish.IsPlain(f.Value))
                {
                    // painted lettering (a paint color or leaf) turns black and remembers the paint it shows now, which
                    // comes back with the granite (the paint shown wins over an old drawing's stain on the tag). An old
                    // drawing's colored stain still showing is grayed and comes back as its paint color; its plain-gray
                    // stain (Dark Gray K80...) is grayed as before and comes back. Any other color (or a text with letters
                    // of several fills) is left as it is, since it could not come back.
                    var paint = runs == null ? OwnPaint(s) : null;
                    if (paint != null) { tag.Paint = paint.Name; tag.Stain = null; }
                    else if (runs == null && FillsOldStains.PaintFor(tag.Stain) != null && ShapeK(s) < 0) { }
                    else if (!(FillsOldStains.PlainK(tag.Stain) is int old && PlainShapeK(s) == old)) return;
                }
                if (!FillsFinish.IsPlain(f.Value))
                {
                    // only a shape still showing its granite picture: one the user has since coloured or
                    // re-grayed by hand keeps its colour (graying it would throw that work away)
                    if (!IsPattern(s)) return;
                    if (runs != null && !runs.Any(x => IsGranitePicture(x.Fill))) return;
                    try
                    {
                        var pf = runs == null ? s.Fill : runs.Select(x => x.Fill).First(IsGranitePicture);
                        tag.Tile = Read(pf.Pattern);
                    }
                    catch { }
                }
                if (runs != null)
                {
                    // a text with letters of several fills: only the letters showing granite turn gray (an old leaf
                    // picture on a cross keeps it)
                    foreach (var run in runs)
                    {
                        try { if (IsGranitePicture(run.Fill)) run.Fill.ApplyUniformFill(ToolKit.Shade(tag.K)); }
                        catch (Exception ex) { Log.Write("tools: grayscale: a run of letters kept its fill: " + ex.Message); }
                    }
                }
                else s.Fill.ApplyUniformFill(ToolKit.Shade(tag.K));
                WriteTag(s, tag);
                r.Done++;
            });
            GrayViews(parts, done);
            return done;
        }

        /// <summary>
        /// Painted lettering or carving (owner's decision 2026-12-05) that no granite tag treats as lettering yet: never had
        /// granite (no tag), or its tag names a finish gray the shape no longer shows (painted since). In a grayscale copy it
        /// turns black like cut lettering (K100) and its tag remembers the paint it shows now (a Lithichrome or metallic color,
        /// or a leaf gradient), which "Bring the granite back" puts back exactly (<see cref="PutPlain"/>). A remembered granite
        /// stays in the tag. Only a part that shows the paint itself: a gray part of a painted group, a picture, a text with
        /// letters of several fills, or a color that is no paint of the list are left alone. False when nothing was done.
        /// Tags are not covered by CorelDRAW's undo: after Ctrl+Z the shape shows its paint again and the tag (finish
        /// Lettering, K100) is not used (<see cref="NeedsRestore"/> needs the black), so the fill wins.
        /// </summary>
        private static bool PaintedToBlack(Shape s, GraniteTag tag)
        {
            if (tag?.FinishValue is GraniteFinish tf && FillsFinish.IsPlain(tf)) return false;   // lettering / white: the usual way below
            if (!CanFill(s) || IsPattern(s) || MixedRuns(s) != null || ShapeK(s) >= 0) return false;
            try { if (s.Fill.Type == cdrFillType.cdrNoFill) return false; } catch { return false; }
            var paint = OwnPaint(s);
            if (paint == null) return false;
            var t = tag ?? new GraniteTag();
            t.Finish = GraniteFinish.Lettering.ToString();
            t.K = FillsFinish.K(GraniteFinish.Lettering);
            t.Paint = paint.Name;
            t.Stain = null;
            t.Tile = null;
            s.Fill.ApplyUniformFill(ToolKit.Shade(t.K));
            WriteTag(s, t);
            return true;
        }

        /// <summary>
        /// The paint a part shows itself, so it comes back exactly: the paint whose exact color its fill shows; else, for a
        /// shape that carries the paint mark itself, the paint the mark names (a color tweaked by hand). A part of a painted
        /// group that shows a color of its own that is no paint of the list (an emblem colored red by hand) gives null.
        /// </summary>
        private static PaintColor OwnPaint(Shape s)
        {
            var shown = FillsPaints.ShownPaint(s);
            if (shown == null) return null;
            var exact = FillsPaints.ExactColor(s);
            if (exact != null) return exact;
            Shape owner = null;
            try { owner = FillsPaints.PaintOwner(s); } catch { }
            return owner != null && ReferenceEquals(owner, s) ? shown : null;
        }

        /// <summary>
        /// Brings the remembered granite back on every grayed shape among <paramref name="parts"/>, from our tag.
        /// </summary>
        public static FillsResult Restore(IEnumerable<Shape> parts)
        {
            var done = Each(parts, "bring back", (s, r) =>
            {
                var tag = ReadTag(s);
                var f = tag?.FinishValue;
                if (f == null || !CanFill(s) || !NeedsRestore(s, tag)) return;
                // a finish waiting for its granite (the finish picker with no granite picked, or none with that finish): stays gray
                if (!IsGranite(tag) && !FillsFinish.IsPlain(f.Value)) return;
                var byKey = FillsLibrary.Find(tag.Key);
                var g = byKey ?? FillsLibrary.FindByName(tag.Name);
                if (g == null && !FillsFinish.IsPlain(f.Value)) { r.Miss((tag.Name ?? "A granite") + " is not in the library"); return; }
                var keep = g != null && ReferenceEquals(byKey, g) ? tag.Tile : null;
                if (!Put(s, g, f.Value, tag, keep)) { r.Miss("No " + FillsFinish.Words(f.Value) + " finish for " + g.Name); return; }
                if (g != null) { tag.Key = g.Key; tag.Name = g.Name; }
                WriteTag(s, tag);
                r.Done++;
            });
            RestoreViews(parts, done);
            return done;
        }

        // ------------------------------------------------------------------ Shape Builder end views (bugs batch 2026-12-07)

        /// <summary>
        /// The end view beside a Shape Builder stone shows its part's granite but carries no granite tag (no tool prices it,
        /// plots it or takes it for granite; SbDraw.EndViewLook). What it was filled with is kept in this tag instead (the
        /// same JSON as the granite tag), so Set Grayscale grays it and Bring back granite brings it back, in the same undo
        /// step as the stone. An end view that follows a linked face page (SbLinks.DressTag) is left to the link, which
        /// copies the face page's gray or granite. End views drawn before 2026-12-07 have no such tag: they stay as they
        /// are until the stone is updated once from the Shape Builder.
        /// </summary>
        public const string ViewTagName = "DeepCarveViewGranite";

        private static GraniteTag ReadViewTag(Shape s)
        {
            var json = ToolKit.GetTag(s, ViewTagName);
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonConvert.DeserializeObject<GraniteTag>(json); } catch { return null; }
        }

        private static void WriteViewTag(Shape s, GraniteTag t) => ToolKit.SetTag(s, ViewTagName, t == null ? null : JsonConvert.SerializeObject(t));

        // the end views that follow a face page now (fix 2026-12-07: the face dress tag alone stays on after the face pages
        // are deleted): read once per click, only when an end view carries the tag. Null: not read yet
        private static HashSet<int> _followers;
        private static bool _followersRead;

        private static bool FollowsFacePage(Shape s)
        {
            if (ToolKit.GetTag(s, DeepCarve.Corel.ShapeBuilder.SbLinks.DressTag) == null) return false;
            if (!_followersRead)
            {
                _followersRead = true;
                _followers = null;
                try
                {
                    var d = ToolKit.App?.ActiveDocument;
                    if (d != null)
                    {
                        var set = new HashSet<int>();
                        if (ToolKit.GetDocTag(d, DeepCarve.Corel.ShapeBuilder.SbLinks.DocTag) == "1")
                            foreach (var l in DeepCarve.Corel.ShapeBuilder.SbLinks.Links(d))
                                if (l.Partner != null && (l.Kind == "view" || l.Kind == "end")) { try { set.Add(l.Partner.StaticID); } catch { } }
                        _followers = set;
                    }
                }
                catch (Exception ex) { Log.Write("tools: face links not read for the end views (they are left to the link): " + ex.Message); }
            }
            if (_followers == null) return true;   // cannot tell: left to the link, as before
            try { return _followers.Contains(s.StaticID); } catch { return true; }
        }

        private static void GrayViews(IEnumerable<Shape> parts, FillsResult r)
        {
            _followersRead = false; _followers = null;
            foreach (var s in parts)
            {
                try
                {
                    var tag = ReadViewTag(s);
                    var f = tag?.FinishValue;
                    if (f == null || FillsFinish.IsPlain(f.Value) || !CanFill(s) || FollowsFacePage(s)) continue;
                    if (!IsPattern(s)) continue;   // already gray, or colored by hand since: kept
                    try { tag.Tile = Read(s.Fill.Pattern); } catch { }
                    s.Fill.ApplyUniformFill(ToolKit.Shade(tag.K));
                    WriteViewTag(s, tag);
                    r.Done++;
                }
                catch (Exception ex) { r.Failed++; Log.Write("tools: grayscale skipped an end view: " + ex.Message); }
            }
        }

        private static void RestoreViews(IEnumerable<Shape> parts, FillsResult r)
        {
            _followersRead = false; _followers = null;
            foreach (var s in parts)
            {
                try
                {
                    var tag = ReadViewTag(s);
                    var f = tag?.FinishValue;
                    if (f == null || FillsFinish.IsPlain(f.Value) || !CanFill(s) || FollowsFacePage(s) || !IsGranite(tag)) continue;
                    if (ShapeK(s) != tag.K) continue;   // not showing its gray (never grayed, or colored by hand since)
                    var byKey = FillsLibrary.Find(tag.Key);
                    var g = byKey ?? FillsLibrary.FindByName(tag.Name);
                    if (g == null) { r.Miss((tag.Name ?? "A granite") + " is not in the library"); continue; }
                    var keep = ReferenceEquals(byKey, g) ? tag.Tile : null;
                    if (!Put(s, g, f.Value, tag, keep)) { r.Miss("No " + FillsFinish.Words(f.Value) + " finish for " + g.Name); continue; }
                    WriteViewTag(s, tag);
                    r.Done++;
                }
                catch (Exception ex) { r.Failed++; Log.Write("tools: bring back skipped an end view: " + ex.Message); }
            }
        }

        /// <summary>True when the shape shows its gray and bringing the granite back would change it.</summary>
        public static bool NeedsRestore(Shape s, GraniteTag tag)
        {
            var f = tag.FinishValue;
            if (f == null || ShapeK(s) != tag.K) return false;
            if (!FillsFinish.IsPlain(f.Value)) return true;
            // Lettering / White: only a remembered paint, or an old drawing's stain colour (its paint color, or its own
            // gray), brings anything back
            if (FillsPaints.Find(tag.Paint) != null || FillsOldStains.PaintFor(tag.Stain) != null) return true;
            var old = FillsOldStains.PlainK(tag.Stain);
            return old != null && old.Value != tag.K;
        }
    }
}
