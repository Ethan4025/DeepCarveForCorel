using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// What every DeepCarve design tool uses: the running CorelDRAW, the drawing the tool works on, and
    /// <see cref="Run"/>, which makes one tool's work a single undo step in inches and always gives the
    /// screen back (a failed tool never leaves CorelDRAW frozen or in other units).
    /// </summary>
    public static class ToolKit
    {
        private static Application _app;

        /// <summary>The running CorelDRAW. Null until a DeepCarve toolbar or docker has been drawn.</summary>
        public static Application App => _app;

        private static int _runDepth;
        /// <summary>True while a tool's work runs inside <see cref="Run(string, Action{Document}, bool)"/> (the DeepCarve
        /// window does not read the drawing then). Nested runs are counted.</summary>
        public static bool Running => _runDepth > 0;

        /// <summary>Called by every DeepCarve toolbar and docker as CorelDRAW creates it (and by test scripts).</summary>
        public static void Use(object corelApp)
        {
            var app = corelApp as Application;
            if (app == null || _app != null) return;
            _app = app;
            // crash review 2026-12-09 (0.1.5): the safety net, once per CorelDRAW, before anything else of the add-on runs
            CrashGuard.Start(app);
            DocumentEvents.Start(app);
        }

        /// <summary>The drawing the tool works on: the active one. Stops the tool with a message if there is none.</summary>
        public static Document Doc
        {
            get
            {
                if (_app == null) throw new ToolStop("CorelDRAW is not available to DeepCarve yet.");
                Document d = null;
                try { d = _app.ActiveDocument; } catch { }
                if (d == null) throw new ToolStop("Open a drawing first.");
                return d;
            }
        }

        /// <summary>The selected shapes. With <paramref name="need"/> &gt; 0, stops the tool with
        /// <paramref name="message"/> unless at least that many are selected.</summary>
        public static ShapeRange Selection(int need = 1, string message = null)
        {
            var doc = Doc;
            ShapeRange r = null;
            try { r = doc.SelectionRange; } catch { }
            if (need > 0 && (r == null || r.Count < need))
                throw new ToolStop(message ?? (need == 1 ? "Select the artwork first." : "Select at least " + need + " objects first."));
            return r;
        }

        /// <summary>
        /// Runs a tool's work on the active drawing as ONE undo step named <paramref name="undoName"/>,
        /// with the drawing's units set to inches while it runs (put back afterwards), and the screen
        /// redrawn at the end whatever happens.
        /// </summary>
        public static void Run(string undoName, Action<Document> work, bool fast = true)
        {
            var doc = Doc;
            var unit = doc.Unit;
            var app = _app;
            bool grouped = false, optimized = false, running = false;
            try
            {
                doc.BeginCommandGroup(undoName);
                grouped = true;
                doc.Unit = cdrUnit.cdrInch;
                if (fast) { app.Optimization = true; app.EventsEnabled = false; optimized = true; }
                _runDepth++;
                running = true;
                work(doc);
            }
            finally
            {
                if (running) _runDepth--;
                try { doc.Unit = unit; } catch { }
                if (optimized) { try { app.EventsEnabled = true; app.Optimization = false; } catch { } }
                if (grouped) { try { doc.EndCommandGroup(); } catch { } }
                Redraw();
                // Let listeners (the granite pieces' snapshot) catch up with what the tool moved or replaced.
                try { DocumentEvents.ToolFinishedNow(doc); } catch { }
            }
        }

        /// <summary>Like <see cref="Run"/> but returns a value.</summary>
        public static T Run<T>(string undoName, Func<Document, T> work, bool fast = true)
        {
            T result = default(T);
            Run(undoName, d => { result = work(d); }, fast);
            return result;
        }

        /// <summary>Reads the drawing in inches without making an undo step (for tools that only look). The drawing's unit is
        /// set (and put back) only when it is not inches already (crash review 2026-12-09: the automatic 3D refresh reads
        /// through here; a drawing in inches is then not written to at all).</summary>
        public static T Look<T>(Func<Document, T> read)
        {
            var doc = Doc;
            var unit = doc.Unit;
            bool set = unit != cdrUnit.cdrInch;
            try { if (set) doc.Unit = cdrUnit.cdrInch; return read(doc); }
            finally { if (set) { try { doc.Unit = unit; } catch { } } }
        }

        /// <summary>Redraws CorelDRAW's window (also what "Redraw the screen" does after a stuck tool elsewhere).</summary>
        public static void Redraw()
        {
            if (_app == null) return;
            try { _app.Optimization = false; } catch { }
            try { _app.EventsEnabled = true; } catch { }
            try { _app.Refresh(); } catch { }
            try { _app.ActiveWindow?.Refresh(); } catch { }
        }

        /// <summary>The CorelDRAW main window, to own DeepCarve's dialogs.</summary>
        public static IntPtr MainWindow
        {
            get { try { return _app == null ? IntPtr.Zero : new IntPtr(_app.AppWindow.Handle); } catch { return IntPtr.Zero; } }
        }

        /// <summary>The finish key (K, 0..100) of a shape's uniform fill, or -1 when the fill is not a shop shade (no fill,
        /// other fill types, any other color). A plain gray gives its K; a blue finish shade (since 2026-12-06,
        /// <see cref="FinishShades"/>) gives its finish's key (10 Steeled .. 50 Starburst), so old gray drawings and new
        /// blue ones read the same. The finish of a shop-grayscale drawing.</summary>
        public static int GrayK(Shape s)
        {
            try { return GrayK(s.Fill); } catch { return -1; }
        }

        /// <summary>As <see cref="GrayK(Shape)"/>, for one fill (e.g. one run of a text).</summary>
        public static int GrayK(Fill fill)
        {
            try
            {
                if (fill == null || fill.Type != cdrFillType.cdrUniformFill) return -1;
                return GrayK(fill.UniformColor);
            }
            catch { return -1; }
        }

        /// <summary>As <see cref="GrayK(Shape)"/>, for one color.</summary>
        public static int GrayK(Color c)
        {
            try
            {
                if (c == null) return -1;
                if (c.Type == cdrColorType.cdrColorCMYK) return FinishShades.KeyOfCmyk(c.CMYKCyan, c.CMYKMagenta, c.CMYKYellow, c.CMYKBlack);
                if (c.Type == cdrColorType.cdrColorGray) return 100 - (int)Math.Round(c.Gray * 100.0 / 255.0);
                if (c.Type == cdrColorType.cdrColorBlackAndWhite) return c.BW ? 0 : 100;
                if (c.Type == cdrColorType.cdrColorRGB) return FinishShades.KeyOfRgb(c.RGBRed, c.RGBGreen, c.RGBBlue);
                return -1;
            }
            catch { return -1; }
        }

        /// <summary>The K (0..100) of a PLAIN gray only (CMYK with C=M=Y=0, a Gray, black-and-white or neutral RGB color),
        /// or -1 (a blue finish shade too). For old drawings' plain-gray stains, which were always K grays.</summary>
        public static int PlainGrayK(Color c)
        {
            try
            {
                if (c == null) return -1;
                if (c.Type == cdrColorType.cdrColorCMYK)
                    return c.CMYKCyan == 0 && c.CMYKMagenta == 0 && c.CMYKYellow == 0 ? c.CMYKBlack : -1;
                if (c.Type == cdrColorType.cdrColorRGB && !(c.RGBRed == c.RGBGreen && c.RGBGreen == c.RGBBlue)) return -1;
                return GrayK(c);
            }
            catch { return -1; }
        }

        /// <summary>As <see cref="PlainGrayK(Color)"/>, for one fill (-1 for any fill that is not uniform).</summary>
        public static int PlainGrayK(Fill fill)
        {
            try { return fill == null || fill.Type != cdrFillType.cdrUniformFill ? -1 : PlainGrayK(fill.UniformColor); }
            catch { return -1; }
        }

        /// <summary>
        /// False when the color is a finish shade of the table NOT in use (an old K gray with Finish shades on Blue, or a
        /// blue shade with Finish shades on Gray); true for the shade in use and for any color that is no finish shade.
        /// </summary>
        public static bool ShadeInUse(Color c)
        {
            try
            {
                var sh = FinishShades.Of(GrayK(c));
                if (sh == null) return true;
                return c.Type == cdrColorType.cdrColorCMYK && c.CMYKCyan == sh.C && c.CMYKMagenta == sh.M && c.CMYKYellow == sh.Y && c.CMYKBlack == sh.K;
            }
            catch { return true; }
        }

        // ------------------------------------------------------------ tags kept in the drawing
        // DeepCarve's own marks on shapes and documents are string properties (Properties[name, 1]),
        // saved with the .cdr. The names in use (keep them in step with every group that reads them):
        //   "DeepCarveGranite"  on a shape: the granite that belongs on it (written by the Fills group;
        //                       a grayscale copy keeps it, so the granite can come back).
        //                       on a document: "Yes" while any shape in it carries a granite tag.
        //   "DeepCarvePlot"     on a shape: "omit" = left off the plot page (Plot group).
        //   "DeepCarveShape"    on a shape: the stone shape builder's part and settings (Shapes group).
        //   "DeepCarvePanel"    on a shape: a piece of a panel the Panels group built (so it can rebuild it).
        //   "DeepCarvePiece"    on a shape: "1" = a granite piece (marked by hand), "0" = not a piece (Pieces).
        //   "DeepCarveJoint"    on a joint line between pieces: "1" (on the locked "Joint lines" layer; never on a
        //                       plot page or in a cut file). "DeepCarveJointOf" = the StaticIDs of its two pieces.
        //   "DeepCarveEngrave"  on a shape or group: its engraving type, e.g. "V sunk" (EngravingTypes).
        //   "DeepCarveEngraveBy" on a shape: "color" = its DeepCarveEngrave was written by the shop's color table
        //                       (EngravingByColor), not set by the user; read again from the fill each time.
        //   "DeepCarveEngravePart" on a piece of an outline letter: "band", "inside" or "letters" (the hidden
        //                       original words, also tagged DeepCarvePlot = "omit").
        //   "DeepCarveProofInfo" on the proof info bar (on the "DeepCarve proof info" layer; never plotted).
        // Added 2026-12-04:
        //   Pieces/Shapes: "DeepCarvePieceRole" (piece type name, e.g. "First base"), "DeepCarveThickness" (inches),
        //                       "DeepCarveInsert" (JSON granite/gap/host) + "DeepCarveInsertPart" ("insert"/"recess"),
        //                       "DeepCarveBandBox" ("1"), "DeepCarveBand" (JSON options), "DeepCarveMolding" (pattern key),
        //                       "DeepCarveIso" (StaticIDs of the pieces an isometric view shows). "DeepCarvePiece" may
        //                       also hold JSON { thickness, role }.
        //   Panels:             "DeepCarvePanelId", "DeepCarvePanelRing" ("from;to;K"), "DeepCarvePanelEdges",
        //                       "DeepCarvePanelLine" (inches), "DeepCarvePanelShape" ("scallop;radius;inset"),
        //                       "DeepCarvePanelKind" ("family"/"names"/"epitaph").
        //   Lettering:          "DeepCarveLotNumber", "DeepCarveLotPiece" (StaticID), "DeepCarveLetterStyle",
        //                       "DeepCarveLetterRole" ("family"/"names"/"dates"/"epitaph": written by the Family name,
        //                       Names and dates and Epitaph tools; read by Panels for panel kind and by font sets).
        //                       "DeepCarveInscription" (the order number, on each text Place inscription makes;
        //                       read by Place inscription to ask before a second copy; added 2026-12-07).
        //   Paints and looks:   "DeepCarvePaint" (JSON paint/type/was), "DeepCarveFinish" (JSON finish/was/granite),
        //                       "DeepCarveLook" (Bas-relief, Laser etching ...: kept apart from the cut type),
        //                       "DeepCarveRelief" + "DeepCarveReliefPart", "DeepCarveEtch" + "DeepCarveEtchPart".
        //   Shape Builder:      "DeepCarveShape" with builder "sb" (part, partId, piece, types, finishGrid, quote),
        //                       "DeepCarveFinishes" (one-line finish grid on the main part), page property
        //                       "DeepCarveEngraveFace" { key, fileName, stone }.
        // Added 2026-12-09 (emblems; docs\Emblem-Editor-Plan.md section 11, Tools\Library\Emblems.cs):
        //   "DeepCarveEmblem"   "1" = a marked emblem, "set" = a compounded piece, "original" = the hidden originals
        //                       inside it (Leaves does not walk into it), "part" = a line Compound made. Panels built by
        //                       the Panels tools count as emblems with no tag (owner Q2, 2026-12-08).
        //   On a set:           "DeepCarveEmblemSet" (id), "DeepCarveEmblemOrder", "DeepCarveEmblemParts",
        //                       "DeepCarveEmblemPaint", "DeepCarveEmblemVersion". "DeepCarveEmblemRole" on a made shape
        //                       ("detail"/"outer"/"granite"/"leaf"); "DeepCarveEmblemAnchor" ("<set id>:<n>", several split by
        //                       spaces when one neighbour is in front of more than one original) on a neighbour.
        // Added 2026-12-09 (emblems round 5, Tools\Library\EmblemColours.cs; owner: the whole emblem is painted):
        //   "DeepCarveLinePaint" on a painted line leaf: JSON {"paint","type","was"} (was = the line colour before).
        //                       Trusted only while the line still shows that paint. Text in an emblem takes
        //                       "DeepCarvePaint" instead (on the text only, never the group).
        //   "DeepCarveEmblemRole" "granite" = an "Emblem granite" shape (the stone's granite inside the emblem, plot-omit),
        //                       "leaf" = a leaf overlay (the gradient on a gold/silver/copper leaf line, plot-omit).
        //   "DeepCarveEmblemFor" on an "Emblem granite" shape or leaf overlay kept loose by an outline-only built panel:
        //                       that panel's DeepCarvePanelId (so they stay one emblem; the panel's own tags are untouched).
        //   "DeepCarvePlotKey"  on a plot page copy only, while the plot page is made: its weld key (removed again).
        // Added 2026-12-09 (emblems round 6, Tools\Panels\PanelsRebuild.cs; owner Q10-2 / Q10-3):
        //   "DeepCarvePanelBuild" on a built panel's frost piece or cutting outline: JSON of its PanelsOptions (Type, Hard,
        //                       Frost, Bar, Scallop, Radius, Inside, Filled, Recreate, Offset), so Rebuild panel in the
        //                       DeepCarve window starts on the panel's own values. Copied when the panel is resized.
        //   "DeepCarvePanel"    new value "shadow": the very light shadow inside a sunk panel (CMYK K 12, plot-omit, not a
        //                       piece, the panel's DeepCarvePanelId). Never a panel, a ring or an outline to the Panels tools.
        //   "DeepCarveShadowFor" on a sunk panel's shadow only: the panel's box ("left top right bottom", inches) it was cut
        //                       for, so a panel stretched by hand gets its shadow made again (review, round 6, 2026-12-09).
        // Added 2026-12-14 (band builder, docs\BandBuilder-Plan.md B2; Tools\Bands):
        //   "DeepCarveSunkBand" on a band's strip: the band's record (JSON BandRecord: id, piece, place, height, pattern ...).
        //   "DeepCarveSunkBandPart" on every shape of a band: "<role> <band id>", role group, strip or pattern.
        //   "DeepCarveBandSection" on a band section frame (and the group it is kept in): JSON { v, id, kind, w, h }.
        // The "PlotPage" property that older drawings may carry (made before DeepCarve) is read by Plot, never written.

        // ------------------------------------------------------------------ shape kinds (one copy for every tool)

        /// <summary>True for a text object (artistic, paragraph or on a path). False when CorelDRAW can't say.</summary>
        public static bool IsText(Shape s)
        {
            try { return s.Type == cdrShapeType.cdrTextShape; } catch { return false; }
        }

        /// <summary>True for a group. False when CorelDRAW can't say.</summary>
        public static bool IsGroup(Shape s)
        {
            try { return s.Type == cdrShapeType.cdrGroupShape; } catch { return false; }
        }

        /// <summary>True for a shape locked with Lock object. False when CorelDRAW can't say.</summary>
        public static bool IsLocked(Shape s)
        {
            try { return s.Locked; } catch { return false; }
        }

        /// <summary>True for a locked shape, or a shape on a layer that can't be edited (a locked layer).</summary>
        public static bool IsLockedOrLayer(Shape s)
        {
            if (IsLocked(s)) return true;
            try { var l = s.Layer; if (l != null && !l.Editable) return true; } catch { }
            return false;
        }

        /// <summary>A shape and, for a group, everything inside it (not the group itself). Each group's parts are read
        /// first, so a tool may change them while it walks. A compounded emblem's hidden originals (a group inside it
        /// tagged DeepCarveEmblem = "original") are left out, so no tool changes them and Uncompound gets them back
        /// exactly (owner, 2026-12-08). Passing that group in itself still lists its parts.</summary>
        public static IEnumerable<Shape> Leaves(Shape s) => Leaves(s, true);

        private static IEnumerable<Shape> Leaves(Shape s, bool root)
        {
            if (!IsGroup(s)) { yield return s; yield break; }
            if (!root && Emblems.IsOriginal(s)) yield break;
            var kids = new List<Shape>();
            try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { }
            foreach (var c in kids)
                foreach (var l in Leaves(c, false)) yield return l;
        }

        /// <summary>A string kept on a shape under this name, or null.</summary>
        public static string GetTag(Shape s, string name)
        {
            try { return s.Properties.Exists(name, 1) ? Convert.ToString(s.Properties[name, 1]) : null; } catch { return null; }
        }

        /// <summary>Keeps a string on a shape under this name (null removes it).</summary>
        public static void SetTag(Shape s, string name, string value)
        {
            if (value == null) { try { if (s.Properties.Exists(name, 1)) s.Properties.Delete(name, 1); } catch { } return; }
            s.Properties[name, 1] = value;
        }

        /// <summary>A string kept on a document under this name, or null.</summary>
        public static string GetDocTag(Document d, string name)
        {
            try { return d.Properties.Exists(name, 1) ? Convert.ToString(d.Properties[name, 1]) : null; } catch { return null; }
        }

        /// <summary>Keeps a string on a document under this name (null removes it).</summary>
        public static void SetDocTag(Document d, string name, string value)
        {
            if (value == null) { try { if (d.Properties.Exists(name, 1)) d.Properties.Delete(name, 1); } catch { } return; }
            d.Properties[name, 1] = value;
        }

        /// <summary>
        /// The color a finish key is drawn with: the finish's shade in the shop's table (blue since 2026-12-06, or gray:
        /// setting "Finish shades", <see cref="FinishShades"/>) for 10..50; a plain gray for anything else (100 black
        /// lettering, 0 white). Use this, not <see cref="Gray"/>, wherever a FINISH is put on a shape.
        /// </summary>
        public static Color Shade(int key)
        {
            var sh = FinishShades.Of(key);
            if (sh == null) return Gray(key);
            var c = new Color();
            c.CMYKAssign(sh.C, sh.M, sh.Y, sh.K);
            return c;
        }

        /// <summary>A plain CMYK gray with this much black (0 white .. 100 black). Not for finishes: see <see cref="Shade"/>.</summary>
        public static Color Gray(int k)
        {
            var c = new Color();
            c.CMYKAssign(0, 0, 0, Math.Max(0, Math.Min(100, k)));
            return c;
        }

        /// <summary>
        /// "1 object", "2 objects" (the plural adds s unless given), for tool messages. The number has no
        /// thousands separator; the window's footer keeps its own <see cref="WindowKinds.Count"/>, which has one.
        /// </summary>
        public static string Count(int n, string one, string many = null) => DeepCarve.Shared.ShopSetupFile.Plural(n, one, many);
    }
}
