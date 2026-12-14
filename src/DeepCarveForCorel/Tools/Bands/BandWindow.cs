using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Band window's add-on side (docs\BandBuilder-Plan.md, B5 step 6; 2026-12-14): the one <b>Band</b> button (it
    /// replaces "Band section box" and "Build band" and keeps the id shapes.band-build, so toolbars keep it) opens the Band
    /// docker (<see cref="BandDocker"/>, ui\band\band.html), and the docker's calls come here:
    ///   - hello / look: which stone (or band) the window works on, from the selection. Selecting a band opens it for a
    ///     change; selecting the stone starts a new band; selecting art in a section frame keeps the stone.
    ///   - preview: the whole band on the stone's outline as an SVG, worked out in pure C# (<see cref="BandPreview"/>) from
    ///     the outline and the section art read once (both kept until the drawing changes), so moving a setting never calls
    ///     CorelDRAW.
    ///   - changed (the docker's DrawingWatch, debounced): the outline and the section art are read again and the page is
    ///     told the new preview only when it looks different (so the window's own preview on the drawing never loops).
    ///   - show: Show on drawing, a temporary preview group on the "DeepCarve preview (temporary)" layer (never printed,
    ///     never plotted, removed before saving).
    ///   - section: a new section (or centre piece) frame, the band's real height and the length asked for.
    ///   - build: the band is drawn (BandDraw.Draw), or the band picked is drawn again with the new settings
    ///     (BandDraw.Rebuild), one undo step. The settings used are remembered on this PC (ToolSettings.Remember*, never
    ///     Set*) as the next new band's start.
    /// An old band (the band tool before 2026-12-14, a PowerClip tagged DeepCarveBand) is never changed: plan B5 step 10.
    /// The name is not part of the band builder (owner, 2026-12-14: "After placing the band we will add in the name").
    /// </summary>
    internal static class BandWindow
    {
        // settings (plan B2: the shapes.band- prefix, so SettingSections still puts them under Bands; shapes.band-gap stays)
        internal const string PlaceKey = "shapes.band-place";
        internal const string OffsetKey = "shapes.band-offset";
        internal const string HeightKey = "shapes.band-height";
        internal const string YKey = "shapes.band-y";
        internal const string SectionLengthKey = "shapes.band-section-length";
        internal const string GapKey = "shapes.band-gap";
        internal const string MirrorKey = "shapes.band-mirror";
        internal const string FitKey = "shapes.band-fit";
        internal const string FinishKey = "shapes.band-finish";

        /// <summary>Plan B5 step 10: what an old band says when it is picked.</summary>
        internal const string OldBandWords = "Made with the old band tool. Delete it and build a new one.";

        // ------------------------------------------------------------------ the button

        /// <summary>The Band button (Design drop-down): opens the Band window on the selection. An old band stops here.</summary>
        internal static void Tool(ToolArgs a)
        {
            bool old = false;
            try { old = ToolKit.Look(d => OldIn(d.SelectionRange)); }
            catch (ToolStop) { /* no drawing open: the window opens and says what to select */ }
            if (old) throw new ToolStop(OldBandWords);
            BandDocker.Show();
        }

        /// <summary>Whether the selection holds an old band (or an old band section box), or a shape inside one.</summary>
        private static bool OldIn(ShapeRange sel)
        {
            if (sel == null) return false;
            foreach (Shape s in sel)
                for (var cur = s; cur != null;)
                {
                    if (ToolKit.GetTag(cur, ShapesBand.BandTag) != null || ToolKit.GetTag(cur, ShapesBand.BoxTag) != null) return true;
                    Shape parent = null;
                    try { parent = cur.ParentGroup; } catch (Exception ex) { Log.Write("bands: a shape's group was not read: " + ex.Message); }
                    cur = parent;
                }
            return false;
        }

        // ------------------------------------------------------------------ what the window works on

        private sealed class Target
        {
            public Document Doc;
            public int Page;
            /// <summary>The stone piece (kept for this session only: a link that is stored goes by the record, plan B2).</summary>
            public Shape Piece;
            public BandRecord.PieceRef Ref;
            public ShapesLine Line;
            public (double X, double Y)? Near;
            public string Name;
            /// <summary>The band being changed (its top shape, this session only) and its id; null for a new band.</summary>
            public Shape Band;
            public string BandId;
            /// <summary>The tablet end face page the band can wrap from (B5 step 8): the face page's key when it is an end
            /// (.right or .left), or the end a wrapped band was made from; null elsewhere. Stone: that page's stone.</summary>
            public string EndKey;
            public string Stone;
        }

        private static Target _target;
        private static JObject _settings;
        private static string _lastSvg;
        private static readonly Dictionary<string, BandGeometry.Art> _arts = new Dictionary<string, BandGeometry.Art>(StringComparer.Ordinal);
        /// <summary>The face pages round the target's end, read once for the wrapped preview (reading puts each page in front
        /// for a moment, quietly: BandWrap.Read, so it is not done per keystroke); read again when the window works on another
        /// stone and on Show on drawing, kept after a build.</summary>
        private static BandWrap.Ring _ring;

        /// <summary>The window is closed: nothing is held for it any more.</summary>
        internal static void Forget()
        {
            _target = null; _settings = null; _lastSvg = null; _ring = null;
            _arts.Clear();
        }

        /// <summary>
        /// Routes one call of the page. Stops (ToolStop) with plain words; anything else is logged by the docker.
        /// </summary>
        internal static object Call(string action, JObject args)
        {
            switch (action)
            {
                case "hello": return Hello();
                case "look": return Look();
                case "preview": return Preview(args["settings"] as JObject);
                case "section": return NewSection(args);
                case "selectFrame": return SelectFrame((string)args["id"]);
                case "show": return Show(args["settings"] as JObject, (bool?)args["on"] ?? false);
                case "build": return Build(args["settings"] as JObject);
                default: throw new ToolStop("The Band window cannot ask that.");
            }
        }

        private static object Hello()
        {
            var builtins = BandModel.Builtins.Select(p => new { key = p.Key, name = p.Name }).ToList();
            var defaults = BandPreview.Defaults(
                (k, f) => ToolSettings.Number(k, f),
                (k, f) => ToolSettings.Text(k, f),
                (k, f) => ToolSettings.Switch(k, f));
            return new { builtins, defaults, look = Look() };
        }

        // ------------------------------------------------------------------ the selection

        /// <summary>
        /// What the selection means for the window: { target: {kind, name, key} | null, settings (a band's, to change it),
        /// said (plain words) }. Selecting the stone starts a new band on it; selecting a band opens it; selecting anything
        /// else (the art in a section frame, notes) keeps what the window works on.
        /// </summary>
        private static object Look()
        {
            Document doc = null;
            try { doc = ToolKit.App?.ActiveDocument; } catch (Exception ex) { Log.Write("bands: the drawing in front was not read: " + ex.Message); }
            if (doc == null) { _target = null; return new { target = (object)null, said = "Open a drawing and select the stone the band goes on." }; }
            if (_target != null && !SameDoc(_target.Doc, doc)) _target = null;
            return ToolKit.Look(d =>
            {
                ShapeRange sel = null;
                try { sel = d.SelectionRange; } catch (Exception ex) { Log.Write("bands: the selection was not read: " + ex.Message); }
                if (sel != null && sel.Count > 0)
                {
                    if (OldIn(sel)) return new { target = Describe(), said = OldBandWords, old = true };
                    foreach (Shape s in sel)
                    {
                        var top = BandDraw.TopOf(s);
                        if (top == null) continue;
                        var rec = BandDraw.RecordOf(top);
                        if (rec == null) return new { target = Describe(), said = "This band's settings could not be read. Delete it and build a new one." };
                        var t = BandTarget(d, top, rec);
                        if (t == null) return new { target = Describe(), said = "The stone this band was built on is not on this page any more. Select the stone and build the band again." };
                        if (_target == null || _target.EndKey != t.EndKey || _target.Stone != t.Stone) _ring = null;
                        _target = t;
                        _arts.Clear();
                        return (object)new { target = Describe(), settings = BandPreview.SettingsOf(rec, _settings), edit = true };
                    }
                    if (sel.Count == 1 && !ArtOrFrame(sel[1]))
                    {
                        BandKeys.Piece piece = null;
                        string said = null;
                        try { piece = BandKeys.Of(sel[1]); }
                        catch (ToolStop ex) { said = ex.Message; }
                        if (piece != null && LooksLikeStone(piece))
                        {
                            var same = _target != null && _target.BandId == null && _target.Piece != null && SameShape(_target.Piece, piece.Source);
                            var next = PieceTarget(d, piece);
                            if (_target == null || _target.EndKey != next.EndKey || _target.Stone != next.Stone) _ring = null;
                            _target = next;
                            if (!same) _arts.Clear();
                            return new { target = Describe(), said = (string)null };
                        }
                        if (said != null) return new { target = Describe(), said };
                    }
                }
                return new { target = Describe(), said = _target == null ? "Select the die or tablet the band goes on (the stone, or its face page)." : null };
            });
        }

        private static object Describe() => _target == null ? null : new
        {
            kind = _target.BandId != null ? "band" : "piece",
            name = _target.Name,
            end = _target.EndKey != null,
            key = (_target.BandId ?? "") + "|" + (_target.Ref?.FaceKey ?? _target.Ref?.Stone + ":" + _target.Ref?.PieceId) + "|" + _target.Page
        };

        // a plain drawn shape is a stone only when it is big enough (a leaf drawn for a section is not); a Shape Builder part
        // or a face page's outline always is
        private static bool LooksLikeStone(BandKeys.Piece p)
        {
            if (p.Ref != null) return true;
            var (l, b, r, t) = p.Line.Box();
            return r - l >= 2 && t - b >= 2;
        }

        // a section frame, a shape kept on the Band sections layer, or a shape drawn in a frame on this page; and Show on
        // drawing's own preview (band builder review, 2026-12-14: clicking it made the preview strip the stone)
        private static bool ArtOrFrame(Shape s)
        {
            if (BandKeys.OnPreviewLayer(s)) return true;
            if (BandSection.RecordOf(s) != null) return true;
            try { if (s.Layer != null && s.Layer.Name == ShapesBand.SectionsLayerName) return true; }
            catch (Exception ex) { Log.Write("bands: a shape's layer was not read: " + ex.Message); }
            try
            {
                var page = s.Page;
                var box = ShapesDraw.Box(s);
                foreach (Shape f in page.Shapes.FindShapes())
                {
                    if (ToolKit.IsGroup(f) || BandSection.RecordOf(f) == null) continue;
                    if (BandSection.Belongs(ShapesDraw.Box(f), box)) return true;
                }
            }
            catch (Exception ex) { Log.Write("bands: the section frames were not looked at: " + ex.Message); }
            return false;
        }

        private static Target PieceTarget(Document d, BandKeys.Piece piece)
        {
            var (l, b, r, t) = piece.Line.Box();
            var target = new Target
            {
                Doc = d, Page = PageIndex(piece.Source, d), Piece = piece.Source, Ref = piece.Ref, Line = piece.Line,
                Near = ((l + r) / 2, (b + t) / 2), Name = PieceName(piece.Ref, r - l, t - b)
            };
            EndOf(d, target, null);
            return target;
        }

        private static Target BandTarget(Document d, Shape top, BandRecord rec)
        {
            int index = PageIndex(top, d);
            Page page = PageAt(d, index);
            (double X, double Y)? near = null;
            try { var strip = BandDraw.StripOf(top); var bx = ShapesDraw.Box(strip ?? top); near = (bx.X + bx.W / 2, bx.Y + bx.H / 2); }
            catch (Exception ex) { Log.Write("bands: the band's box was not read: " + ex.Message); }
            var piece = BandKeys.Find(page, rec.Piece, near);
            if (piece == null) return null;
            var (l, b, r, t) = piece.Line.Box();
            var target = new Target
            {
                Doc = d, Page = index, Piece = piece.Source, Ref = piece.Ref ?? rec.Piece, Line = piece.Line, Near = near,
                Name = "Band on " + Lower(PieceName(piece.Ref ?? rec.Piece, r - l, t - b)), Band = top, BandId = rec.Id
            };
            EndOf(d, target, rec);
            if (rec.Wrap != null) target.Name = "Band round the " + (rec.Wrap.All ? "tablet" : "end") + " (" + Lower(PieceName(target.Ref, r - l, t - b)) + ")";
            return target;
        }

        // the end face page a band can wrap from (B5 step 8): a wrapped band's own end, or the face page when it is an end
        private static void EndOf(Document d, Target t, BandRecord rec)
        {
            try
            {
                var page = PageAt(d, t.Page);
                var key = rec?.Wrap?.EndKey ?? t.Ref?.FaceKey;
                if (!BandRing.IsEnd(key) || BandWrap.KeyOf(page) == null) return;
                t.EndKey = key;
                t.Stone = BandWrap.StoneOf(page);
            }
            catch (Exception ex) { Log.Write("bands: the face page's end was not read: " + ex.Message); }
        }

        private static string Lower(string s) => string.IsNullOrEmpty(s) ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);

        private static string PieceName(BandRecord.PieceRef r, double w, double h)
        {
            string size = ShapesDraw.In(w) + " x " + ShapesDraw.In(h);
            if (r?.FaceKey != null) return "The face page's stone (" + size + ")";
            if (r?.Stone != null) return "Shape Builder piece " + (r.PieceId == "main" ? "" : r.PieceId + " ") + "(" + size + ")";
            return "The stone (" + size + ")";
        }

        // ------------------------------------------------------------------ the preview

        /// <summary>The live preview for the window's settings: { svg, summary, refusal, notes }.</summary>
        private static object Preview(JObject settings)
        {
            if (settings != null) _settings = (JObject)settings.DeepClone();
            var res = Work(false);
            _lastSvg = res.Svg;
            return Answer(res);
        }

        private static object Answer(BandPreview.Result res) => new
        {
            svg = res.Svg,
            summary = res.Summary,
            refusal = res.Refusal,
            notes = res.Notes.Distinct().ToList(),
            // owner, 2026-12-14 (answer 6): the running length the quote prices (inches; null when the band cannot be drawn)
            length = res.Refusal != null ? (double?)null : res.Wrap != null ? res.Wrap.Length : res.Strip?.Length
        };

        /// <summary>
        /// The drawing changed (the docker's DrawingWatch, debounced): the stone's outline and the section art are read again;
        /// the new preview is given back only when it looks different from the last one the page was given, else null.
        /// </summary>
        internal static object Changed()
        {
            if (_target == null || _settings == null) return null;
            try
            {
                _arts.Clear();
                var res = Work(true);   // the ring of face pages is kept: reading it puts pages in front, which is a change itself
                if (res.Svg == _lastSvg) return null;
                _lastSvg = res.Svg;
                return Answer(res);
            }
            catch (Exception ex) { Log.Write("bands: the preview was not worked out again after a change: " + ex.Message); return null; }
        }

        // the preview of the window's settings (read only); fresh: the stone's outline is read again first
        private static BandPreview.Result Work(bool fresh)
        {
            if (_target == null) return BandPreview.Make(null, null, null, null);
            Document doc = null;
            try { doc = ToolKit.App?.ActiveDocument; } catch (Exception ex) { Log.Write("bands: the drawing in front was not read: " + ex.Message); }
            if (doc == null || !SameDoc(_target.Doc, doc)) { _target = null; return BandPreview.Make(null, null, null, null); }
            return ToolKit.Look(d =>
            {
                if (fresh) Refresh(d);
                if (_target == null) return BandPreview.Make(null, null, null, null);
                var rec = BandPreview.RecordFrom(_settings, _target.Ref, null, _target.EndKey);
                BandGeometry.Art section = null, centre = null;
                var notes = new List<string>();
                if (rec.Patterned)
                {
                    try
                    {
                        if (rec.Pattern.SectionId != null) section = ArtOf(d, rec.Pattern.SectionId);
                        if (rec.Pattern.CentreId != null)
                        {
                            centre = ArtOf(d, rec.Pattern.CentreId);
                            if (centre == null) notes.Add("The centre piece's frame is not in the drawing any more: the band is shown without it.");
                            else if (centre.Items.Count == 0) { notes.Add("The centre piece's frame is empty: draw the centre piece in it."); centre = null; }
                        }
                    }
                    catch (ToolStop ex)
                    {
                        var stopped = BandPreview.Make(_target.Line, null, null, null);
                        stopped.Refusal = ex.Message;
                        return stopped;
                    }
                }
                BandPreview.Result res;
                if (rec.Wrap != null)
                {
                    if (_ring == null && !string.IsNullOrEmpty(_target.Stone)) _ring = BandWrap.Read(d, _target.Stone, _target.EndKey);
                    res = BandPreview.MakeWrap(_ring?.Input, rec, section, centre);
                    if (string.IsNullOrEmpty(_target.Stone)) res.Refusal = res.Refusal ?? NoStone;
                }
                else
                {
                    res = BandPreview.Make(_target.Line, rec, section, centre);
                    // a Rock Pitch face page: said whatever the wrap choice, in the same words as a build (band builder
                    // review, 2026-12-14)
                    if (!string.IsNullOrEmpty(_target.Ref?.FaceKey))
                    {
                        var rock = BandWrap.RockWords(PageAt(d, _target.Page));
                        if (rock != null) res.Refusal = rock;
                    }
                }
                res.Notes.AddRange(notes);
                return res;
            });
        }

        // the section art of a frame, read once (read only: text by its drawn curve) and kept until the drawing changes
        private static BandGeometry.Art ArtOf(Document d, string id)
        {
            if (_arts.TryGetValue(id, out var art)) return art;
            var frame = BandSection.FindFrame(d, PageAt(d, _target.Page), id);
            art = frame == null ? null : BandSection.Read(frame, true);
            _arts[id] = art;
            return art;
        }

        // the stone may have changed (moved, resized in the Shape Builder): its outline is read again
        private static void Refresh(Document d)
        {
            var t = _target;
            if (t == null) return;
            try
            {
                if (t.Piece != null && LinesGeometry.Alive(t.Piece))
                {
                    var l = ShapesLine.FromShape(t.Piece);
                    if (l != null && l.Closed) { t.Line = l; return; }
                }
                var piece = BandKeys.Find(PageAt(d, t.Page), t.Ref, t.Near);
                if (piece == null) { _target = null; return; }
                t.Piece = piece.Source; t.Line = piece.Line;
            }
            catch (Exception ex) { Log.Write("bands: the stone's outline was not read again: " + ex.Message); }
        }

        // ------------------------------------------------------------------ section frames

        /// <summary>A new section (or centre piece) frame beside the stone, the band's height and the length asked for.</summary>
        private static object NewSection(JObject args)
        {
            bool centre = (bool?)args["centre"] ?? false;
            double length = Number(args["length"], BandPreview.DefaultSectionLength);
            double height = Number(args["height"], BandPreview.DefaultHeight);
            if (!(length >= 0.25) || length > 240) throw new ToolStop("Type a section length from 0.25 to 240 inches.");
            if (!(height >= 0.05) || height > 96) throw new ToolStop("Type a band height from 0.05 to 96 inches.");
            if (!centre) ToolSettings.RememberNumber(SectionLengthKey, length);
            string id = null;
            ToolKit.Run(centre ? "Band centre piece frame" : "Band section frame", d =>
            {
                var frame = BandSection.NewFrame(d, length, height, centre, out var rec);
                id = rec.Id;
                ShapesDraw.Select(d, new[] { frame });
            });
            return new
            {
                id,
                said = centre
                    ? "Draw the centre piece inside the new frame. The band is fitted on each side of it."
                    : "Draw one section inside the new frame with the usual CorelDRAW tools. The preview follows as you draw."
            };
        }

        private static object SelectFrame(string id)
        {
            if (string.IsNullOrEmpty(id)) throw new ToolStop("There is no frame to show.");
            bool found = false;
            ToolKit.Look(d =>
            {
                Page first = _target != null ? PageAt(d, _target.Page) : d.ActivePage;
                var f = BandSection.FindFrame(d, first, id);
                if (f == null) return false;
                try { var p = f.Page; if (p != null && p.Index != d.ActivePage.Index) p.Activate(); } catch (Exception ex) { Log.Write("bands: the frame's page was not shown: " + ex.Message); }
                ShapesDraw.Select(d, new[] { f });
                found = true;
                return true;
            });
            if (!found) throw new ToolStop("That frame is not in the drawing any more. Design the section again.");
            return new { ok = true };
        }

        // ------------------------------------------------------------------ show on drawing

        /// <summary>Show on drawing: a temporary preview group on the stone (on: drawn again; off: removed).</summary>
        private static object Show(JObject settings, bool on)
        {
            if (settings != null) _settings = (JObject)settings.DeepClone();
            if (!on)
            {
                ToolKit.Run("Band preview off", d => ShapesPreview.RemoveFrom(d));
                return new { shown = false };
            }
            if (_target == null) throw new ToolStop("Select the stone the band goes on first.");
            _ring = null;
            var res = Work(true);
            _lastSvg = res.Svg;
            if (res.Refusal != null) throw new ToolStop(res.Refusal);
            if (res.Wrap != null)
            {
                var raised = BandPreview.RecordFrom(_settings).Raised;
                ToolKit.Run("Band preview", d => { ShapesPreview.RemoveFrom(d); BandWrap.Show(d, _ring, res.Wrap, raised); });
                return new { shown = true, summary = res.Summary };
            }
            ToolKit.Run("Band preview", d =>
            {
                var page = PageAt(d, _target.Page);
                ShapesPreview.RemoveFrom(d, page);
                var piece = _target.Piece != null && LinesGeometry.Alive(_target.Piece) ? _target.Piece : null;
                var outline = piece == null ? null : LinesGeometry.PathOf(piece);
                if (outline == null) throw new ToolStop("The stone's outline could not be read.");
                var layer = ShapesPreview.LayerOn(page);
                var made = new List<Shape>();
                var cut = EmblemClip.Weld(BandGeometry.PolygonPath(res.Strip.Polygon).ToCurve(d), outline, cdrWeldMethod.cdrWeldMethodIntersect);
                if (cut == null || !EmblemClip.HasArea(cut)) throw new ToolStop("The band could not be cut to the stone's outline. Check the band's place and height.");
                var strip = layer.CreateCurve(cut.GetCopy());
                strip.Fill.ApplyUniformFill(ToolKit.Shade(BandModel.StripFinish().K));
                strip.Outline.SetNoOutline();
                made.Add(strip);
                if (res.Plan != null)
                {
                    var rec = BandPreview.RecordFrom(_settings);
                    var k = BandModel.PatternFinish(rec.Raised).K;
                    foreach (var run in res.Plan.Styles)
                        foreach (var subs in run.Layers)
                        {
                            if (run.Filled)
                            {
                                var closed = subs.Where(x => x.Closed).ToList();
                                if (closed.Count == 0) continue;
                                var inBand = EmblemClip.Weld(BandGeometry.ToPath(closed).ToCurve(d), cut, cdrWeldMethod.cdrWeldMethodIntersect);
                                if (inBand == null || !EmblemClip.HasArea(inBand)) continue;
                                var p = layer.CreateCurve(inBand);
                                p.Fill.ApplyUniformFill(ToolKit.Shade(k));
                                p.Outline.SetNoOutline();
                                made.Add(p);
                            }
                            else if (run.Outline > 0)
                            {
                                // a drawn line: shown as it is drawn (the band itself makes it a shape)
                                var p = layer.CreateCurve(BandGeometry.ToPath(subs).ToCurve(d));
                                p.Fill.ApplyNoFill();
                                p.Outline.SetProperties(run.Outline, Color: ToolKit.Shade(k));
                                made.Add(p);
                            }
                        }
                }
                var g = ShapesDraw.Group(made, "Band preview (temporary)");
                ShapesPreview.Mark(g);
            });
            return new { shown = true, summary = res.Summary };
        }

        // ------------------------------------------------------------------ build

        /// <summary>Builds the band (or draws the band picked again with these settings): one undo step.</summary>
        private static object Build(JObject settings)
        {
            if (settings == null) throw new ToolStop("The band has no settings.");
            _settings = (JObject)settings.DeepClone();
            if (_target == null) throw new ToolStop("Select the die or tablet the band goes on first.");
            Document doc = null;
            try { doc = ToolKit.App?.ActiveDocument; } catch (Exception ex) { Log.Write("bands: the drawing in front was not read: " + ex.Message); }
            if (doc == null || !SameDoc(_target.Doc, doc)) { _target = null; throw new ToolStop("Select the die or tablet the band goes on first."); }
            var rec = BandPreview.RecordFrom(settings, _target.Ref, null, _target.EndKey);
            if (rec.Wrap != null && string.IsNullOrEmpty(_target.Stone)) throw new ToolStop(NoStone);
            var why = rec.Refusal();
            if (why != null) throw new ToolStop(why);
            BandDraw.Made made = null;
            bool changing = _target.BandId != null;
            ToolKit.Run(changing ? "Change band" : "Band", d =>
            {
                ShapesPreview.RemoveFrom(d);
                var page = PageAt(d, _target.Page);
                if (changing)
                {
                    var top = _target.Band != null && LinesGeometry.Alive(_target.Band) ? _target.Band
                        : BandDraw.Tops(page).Where(x => x.Id == _target.BandId).Select(x => x.Top).FirstOrDefault();
                    if (top == null) throw new ToolStop("The band being changed is not in the drawing any more. Select the stone and build the band again.");
                    made = BandDraw.Rebuild(d, top, rec);
                }
                else
                {
                    BandKeys.Piece piece = null;
                    if (_target.Piece != null && LinesGeometry.Alive(_target.Piece)) piece = BandKeys.Of(_target.Piece);
                    if (piece == null) piece = BandKeys.Find(page, _target.Ref, _target.Near);
                    if (piece == null) throw new ToolStop("The stone is not in the drawing any more. Select it and try again.");
                    rec.Id = null;
                    made = rec.Wrap != null ? BandWrap.Build(d, _target.Stone, rec, null) : BandDraw.Draw(d, piece, rec);
                }
                ShapesDraw.Select(d, new[] { made.Top });
            });
            Remember(settings);
            // the ring read before is kept (band builder review, 2026-12-14): a build does not change the face outlines, and
            // reading it again put every face page in front once more
            // the window now works on the band just made (the selection event says so too)
            if (made?.Top != null)
            {
                _target.Band = made.Top;
                try { _target.BandId = BandDraw.RecordOf(made.Top)?.Id ?? _target.BandId; }
                catch (Exception ex) { Log.Write("bands: the new band's id was not read: " + ex.Message); }
            }
            var said = (changing ? "Band changed" : "Band built") + (string.IsNullOrEmpty(made?.Summary) ? "." : ": " + made.Summary + ".");
            return new { said, notes = made?.Notes.Distinct().ToList() ?? new List<string>() };
        }

        // the settings a new band starts with next time, on this PC only (plan B2: Remember*, never Set*)
        private static void Remember(JObject s)
        {
            try
            {
                var rec = BandPreview.RecordFrom(s);
                ToolSettings.RememberText(PlaceKey, rec.Straight ? BandPreview.Places[1] : BandPreview.Places[0]);
                if (rec.Straight) ToolSettings.RememberNumber(YKey, rec.Y); else ToolSettings.RememberNumber(OffsetKey, rec.Offset);
                ToolSettings.RememberNumber(HeightKey, rec.Height);
                if (rec.Pattern != null)
                {
                    ToolSettings.RememberNumber(GapKey, rec.Pattern.Gap);
                    ToolSettings.RememberSwitch(MirrorKey, rec.Pattern.Mirror);
                    ToolSettings.RememberText(FitKey, rec.Pattern.Fit == "exact" ? BandPreview.Fits[1] : BandPreview.Fits[0]);
                    ToolSettings.RememberText(FinishKey, rec.Pattern.Finish == "sunk" ? BandPreview.Finishes[1] : BandPreview.Finishes[0]);
                }
            }
            catch (Exception ex) { Log.Write("bands: the band window's settings were not remembered: " + ex.Message); }
        }

        private const string NoStone = "This end face page is not linked with a Shape Builder stone, so the band cannot find the front and back pages. Bring the face pages up to date from the Shape Builder.";

        // ------------------------------------------------------------------ helpers

        private static double Number(JToken t, double fallback)
        {
            if (t == null || t.Type == JTokenType.Null) return fallback;
            try { var v = (double)t; return double.IsNaN(v) || double.IsInfinity(v) ? fallback : v; }
            catch { return fallback; }
        }

        private static bool SameDoc(Document a, Document b)
        {
            if (a == null || b == null) return false;
            if (ReferenceEquals(a, b)) return true;
            try { return a.Title == b.Title && a.FullFileName == b.FullFileName; }
            catch { return false; }
        }

        private static bool SameShape(Shape a, Shape b)
        {
            try { return a != null && b != null && a.StaticID == b.StaticID; } catch { return false; }
        }

        private static int PageIndex(Shape s, Document d)
        {
            try { return s.Page.Index; }
            catch (Exception ex) { Log.Write("bands: a shape's page was not read: " + ex.Message); }
            try { return d.ActivePage.Index; } catch { return 1; }
        }

        private static Page PageAt(Document d, int index)
        {
            try { if (index >= 1 && index <= d.Pages.Count) return d.Pages[index]; }
            catch (Exception ex) { Log.Write("bands: page " + index + " was not found: " + ex.Message); }
            return d.ActivePage;
        }
    }
}
