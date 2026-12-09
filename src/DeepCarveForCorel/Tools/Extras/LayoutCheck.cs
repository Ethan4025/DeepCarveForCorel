using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>What the layout check found on one face (granite piece).</summary>
    public sealed class FaceReport
    {
        public string Name;
        public double Width, Height;
        /// <summary>Share of the face (0..100) taken by lettering (and panels), by ornament, and left as open polish.</summary>
        public double LetteringPct, OrnamentPct, OpenPct;
        /// <summary>The family name's text, letter height (in), and where its middle sits (0 = bottom of the face, 100 = top).</summary>
        public string FamilyName;
        public double FamilyHeight, FamilyPct, FamilyAt;
        public double MarginLeft, MarginRight, MarginTop, MarginBottom;
        /// <summary>How far the artwork's middle is right (+) or left (-) of the face's middle, in.</summary>
        public double OffCenter;
        /// <summary>Left/right weight difference, 0..100.</summary>
        public double Imbalance;
        public readonly List<string> Problems = new List<string>();

        /// <summary>"Tablet 3'0" × 1'8": lettering 28%, ornament 9%, open polished face 63%."</summary>
        public string Summary()
        {
            var s = Name + " " + PieceSurvey.FeetInches(Width) + " × " + PieceSurvey.FeetInches(Height) + ": lettering " + Pct(LetteringPct)
                    + ", ornament " + Pct(OrnamentPct) + ", open polished face " + Pct(OpenPct) + ".";
            if (FamilyName != null)
                s += " Family name " + In(FamilyHeight) + " high (" + Pct(FamilyPct) + " of the face), its middle at " + Pct(FamilyAt) + " of the height.";
            s += " Margins: left " + In(MarginLeft) + ", right " + In(MarginRight) + ", top " + In(MarginTop) + ", bottom " + In(MarginBottom) + ".";
            return s;
        }

        internal static string Pct(double v) => Math.Round(v).ToString("0", CultureInfo.InvariantCulture) + "%";
        internal static string In(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture) + " in";
    }

    /// <summary>
    /// The layout balance check: for each face (granite piece) that has lettering or art on it, how much of it is
    /// lettering, ornament and open polish; the family name's letter height and how high it sits; the side, top and
    /// bottom margins; and whether the artwork is centered and balanced left to right. Flags crowded, too high or too
    /// low and lopsided layouts using the ranges on the Settings page (Proofs). Only reads the drawing.
    ///
    /// Defaults (all settings, group Proofs): crowded above 60% covered; sparse below 10% (0 turns it off); family name
    /// 6–25% of the face height with its middle between 50% and 90% of the height; side margins at least 1.5 in, top and
    /// bottom at least 1 in; the artwork's middle within 0.75 in of the face's middle; left and right weight within 35%.
    /// </summary>
    public static class LayoutCheck
    {
        internal const string OnKey = "proofs.layout-check";
        internal const string MaxFillKey = "proofs.layout-max-fill";
        internal const string MinFillKey = "proofs.layout-min-fill";
        internal const string NameMinKey = "proofs.layout-name-min";
        internal const string NameMaxKey = "proofs.layout-name-max";
        internal const string NameLowKey = "proofs.layout-name-low";
        internal const string NameHighKey = "proofs.layout-name-high";
        internal const string SideKey = "proofs.layout-side-margin";
        internal const string TopKey = "proofs.layout-top-margin";
        internal const string CenterKey = "proofs.layout-off-center";
        internal const string BalanceKey = "proofs.layout-balance";

        private const int Grid = 40;   // samples across each face, each way

        /// <summary>"Check layout" runs before every proof (setting, on unless turned off).</summary>
        public static bool Enabled => On(OnKey, true);

        internal static bool On(string key, bool fallback)
        {
            try { return ToolSettings.Switch(key, fallback); }
            catch { return fallback; }
        }

        private static double N(string key, double fallback) => ToolSettings.Number(key, fallback);

        // ------------------------------------------------------------------ settings

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef { Key = OnKey, Group = "Proofs", Label = "Check layout before a proof", Unit = "on/off", Default = 1, Min = 0, Max = 1,
                Help = "Before a proof is saved, each face is checked for crowding, family name size and height, margins and balance. The proof can still be saved." };
            yield return new SettingDef { Key = MaxFillKey, Group = "Proofs", Label = "Layout: crowded above", Unit = "%", Default = 60, Min = 10, Max = 100,
                Help = "A face with more than this share covered by lettering and ornament is flagged as crowded. Default 60%." };
            yield return new SettingDef { Key = MinFillKey, Group = "Proofs", Label = "Layout: sparse below", Unit = "%", Default = 10, Min = 0, Max = 90,
                Help = "A face with lettering but less than this share covered is flagged as sparse. 0 turns it off. Default 10%." };
            yield return new SettingDef { Key = NameMinKey, Group = "Proofs", Label = "Family name: smallest letter height", Unit = "%", Default = 6, Min = 1, Max = 80,
                Help = "The family name's letters as a share of the face height. Smaller is flagged as too small. Default 6%." };
            yield return new SettingDef { Key = NameMaxKey, Group = "Proofs", Label = "Family name: largest letter height", Unit = "%", Default = 25, Min = 2, Max = 100,
                Help = "The family name's letters as a share of the face height. Larger is flagged as too big. Default 25%." };
            yield return new SettingDef { Key = NameLowKey, Group = "Proofs", Label = "Family name: lowest position", Unit = "%", Default = 50, Min = 0, Max = 100,
                Help = "Where the middle of the family name may sit, measured up from the bottom of the face. Lower is flagged as too low. Default 50%." };
            yield return new SettingDef { Key = NameHighKey, Group = "Proofs", Label = "Family name: highest position", Unit = "%", Default = 90, Min = 0, Max = 100,
                Help = "Where the middle of the family name may sit, measured up from the bottom of the face. Higher is flagged as too high. Default 90%." };
            yield return new SettingDef { Key = SideKey, Group = "Proofs", Label = "Layout: smallest side margin", Unit = "in", Default = 1.5, Min = 0, Max = 24,
                Help = "Lettering and art closer than this to the left or right edge of a face are flagged. Default 1.5 in." };
            yield return new SettingDef { Key = TopKey, Group = "Proofs", Label = "Layout: smallest top and bottom margin", Unit = "in", Default = 1, Min = 0, Max = 24,
                Help = "Lettering and art closer than this to the top or bottom of a face are flagged. Default 1 in." };
            yield return new SettingDef { Key = CenterKey, Group = "Proofs", Label = "Layout: off center by more than", Unit = "in", Default = 0.75, Min = 0, Max = 24,
                Help = "The lettering and art as a block may sit this far left or right of the face's middle. Default 0.75 in." };
            yield return new SettingDef { Key = BalanceKey, Group = "Proofs", Label = "Layout: left and right differ by more than", Unit = "%", Default = 35, Min = 0, Max = 100,
                Help = "How much more of the left half than the right half (or the other way) may be covered before the layout is flagged as lopsided. Default 35%." };
        }

        // ------------------------------------------------------------------ the tool

        internal static IEnumerable<ToolDef> Tools()
        {
            yield return new ToolDef
            {
                Id = "arrange.layout-check", Group = "Arrange", Section = "Check", Caption = "Check layout",
                Tip = "Measures each face: how much is lettering, ornament and open polished face, the family name's size and height, the margins and the balance. Flags crowded, too high or too low and lopsided layouts. The drawing is not changed.",
                Run = Run
            };
        }

        internal static void Run(ToolArgs a)
        {
            const string title = "Check layout";
            var doc = ToolKit.Doc;
            ShapeRange sel = null;
            try { sel = doc.SelectionRange; } catch { }
            bool page = sel == null || sel.Count == 0;
            if (page && !ToolDialogs.Confirm(title, "Nothing is selected. Check every piece on this page?", "Check the page", "Cancel")) return;
            string orderId = null;
            try { orderId = Proofs.ProofInfoBar.OrderOfDocument(doc); } catch { }
            var reports = ToolKit.Look(d =>
            {
                var top = page ? PageTop(d.ActivePage) : Top(sel);
                return Check(top, FamilyNameOf(orderId), d);
            });
            Log.Write("tools: arrange.layout-check " + reports.Count + " faces, " + reports.Sum(r => r.Problems.Count) + " flags");
            if (reports.Count == 0)
            {
                ToolDialogs.Info(title, (page ? "There is no granite piece with lettering or art on this page." : "The selection has no granite piece with lettering or art on it.")
                    + " Select the stone and its lettering, then check again.");
                return;
            }
            var parts = new List<string>();
            foreach (var r in reports)
            {
                var block = r.Summary();
                block += r.Problems.Count == 0 ? "\nLooks balanced." : "\n" + string.Join("\n", r.Problems.Select(p => "• " + p));
                parts.Add(block);
            }
            parts.Add("The ranges are on the Settings page under Proofs.");
            ToolDialogs.Info(title, string.Join("\n\n", parts));
        }

        /// <summary>The top-level shapes of a selection (shapes inside a group that was entered count as their own).</summary>
        internal static List<Shape> Top(ShapeRange r)
        {
            var list = new List<Shape>();
            if (r == null) return list;
            foreach (Shape s in r) list.Add(s);
            return list;
        }

        /// <summary>The top-level shapes on the page's visible, printing layers.</summary>
        internal static List<Shape> PageTop(Page page)
        {
            var list = new List<Shape>();
            if (page == null) return list;
            foreach (Layer l in page.Layers)
            {
                try
                {
                    if (l.IsSpecialLayer || !l.Visible || !l.Printable || l.Master) continue;
                    foreach (Shape s in l.Shapes) list.Add(s);
                }
                catch { }
            }
            return list;
        }

        /// <summary>The family name of an order the docker has read, or null.</summary>
        internal static string FamilyNameOf(string orderId)
        {
            try { return string.IsNullOrWhiteSpace(orderId) ? null : Proofs.ProofInfoBar.Known(orderId)?.FamilyLastName; }
            catch { return null; }
        }

        // ------------------------------------------------------------------ measuring

        private sealed class Part
        {
            public PieceBox Box;
            public bool Lettering;
        }

        /// <summary>
        /// Checks every face among these top-level shapes that has lettering or art on it (inches: call inside
        /// ToolKit.Look, or with the document in inches). <paramref name="familyName"/>: the order's family name when
        /// known (else the largest lettering counts as the family name). Never throws.
        /// </summary>
        public static List<FaceReport> Check(IEnumerable<Shape> top, string familyName = null, Document doc = null)
        {
            var reports = new List<FaceReport>();
            try
            {
                var survey = PieceSurvey.Read(top, doc);
                foreach (var p in survey.Pieces)
                {
                    try
                    {
                        var r = Face(p, familyName);
                        if (r != null) reports.Add(r);
                    }
                    catch (Exception ex) { Log.Write("layout check: a face was not measured: " + ex.Message); }
                }
            }
            catch (Exception ex) { Log.Write("layout check failed: " + ex.Message); }
            return reports;
        }

        private static FaceReport Face(SurveyPiece p, string familyName)
        {
            var face = p.Box;
            if (face.W <= 0.1 || face.H <= 0.1) return null;
            var parts = new List<Part>();
            var texts = new List<(Shape S, PieceBox Box)>();
            foreach (var rider in p.Riders) Collect(rider, parts, texts);
            if (parts.Count == 0) return null;

            var r = new FaceReport { Name = p.Name, Width = face.W, Height = face.H };

            // coverage on a grid, only inside the face's outline
            int inside = 0, letter = 0, orn = 0, left = 0, right = 0;
            double dx = face.W / Grid, dy = face.H / Grid;
            for (int i = 0; i < Grid; i++)
            {
                double x = face.L + (i + 0.5) * dx;
                for (int j = 0; j < Grid; j++)
                {
                    double y = face.B + (j + 0.5) * dy;
                    if (!Inside(p.Shape, x, y)) continue;
                    inside++;
                    bool isL = false, isO = false;
                    foreach (var part in parts)
                    {
                        var b = part.Box;
                        if (x < b.L || x > b.R || y < b.B || y > b.T) continue;
                        if (part.Lettering) isL = true; else isO = true;
                        if (isL) break;
                    }
                    if (isL) letter++; else if (isO) orn++;
                    if (isL || isO) { if (x < face.CX) left++; else right++; }
                }
            }
            if (inside == 0) return null;
            r.LetteringPct = 100.0 * letter / inside;
            r.OrnamentPct = 100.0 * orn / inside;
            r.OpenPct = Math.Max(0, 100 - r.LetteringPct - r.OrnamentPct);
            r.Imbalance = left + right == 0 ? 0 : 100.0 * Math.Abs(left - right) / Math.Max(left, right);

            // the block of lettering and art
            double cL = parts.Min(x => x.Box.L), cR = parts.Max(x => x.Box.R), cB = parts.Min(x => x.Box.B), cT = parts.Max(x => x.Box.T);
            r.MarginLeft = cL - face.L; r.MarginRight = face.R - cR; r.MarginTop = face.T - cT; r.MarginBottom = cB - face.B;
            r.OffCenter = (cL + cR) / 2 - face.CX;

            // the family name
            var fam = FindFamily(texts, familyName);
            if (fam != null)
            {
                r.FamilyName = fam.Value.Text;
                r.FamilyHeight = fam.Value.LetterH;
                r.FamilyPct = 100.0 * fam.Value.LetterH / face.H;
                r.FamilyAt = 100.0 * (fam.Value.Box.CY - face.B) / face.H;
            }

            // flags
            double maxFill = N(MaxFillKey, 60), minFill = N(MinFillKey, 10);
            double covered = r.LetteringPct + r.OrnamentPct;
            if (covered > maxFill)
                r.Problems.Add("Crowded: " + FaceReport.Pct(covered) + " of the face is covered (more than " + FaceReport.Pct(maxFill) + "). Smaller lettering or less ornament leaves more open polished face.");
            else if (minFill > 0 && r.LetteringPct > 0 && covered < minFill)
                r.Problems.Add("Sparse: only " + FaceReport.Pct(covered) + " of the face is covered (less than " + FaceReport.Pct(minFill) + "). Larger lettering or an ornament would fill it.");
            if (fam != null)
            {
                double nMin = N(NameMinKey, 6), nMax = N(NameMaxKey, 25), low = N(NameLowKey, 50), high = N(NameHighKey, 90);
                var label = "Family name \"" + Short(r.FamilyName) + "\"";
                if (r.FamilyPct < nMin) r.Problems.Add(label + " is small: " + FaceReport.In(r.FamilyHeight) + " letters, " + FaceReport.Pct(r.FamilyPct) + " of the face height (at least " + FaceReport.Pct(nMin) + ").");
                else if (r.FamilyPct > nMax) r.Problems.Add(label + " is large: " + FaceReport.In(r.FamilyHeight) + " letters, " + FaceReport.Pct(r.FamilyPct) + " of the face height (at most " + FaceReport.Pct(nMax) + ").");
                if (r.FamilyAt < low) r.Problems.Add(label + " sits low: its middle is at " + FaceReport.Pct(r.FamilyAt) + " of the height (at least " + FaceReport.Pct(low) + ").");
                else if (r.FamilyAt > high) r.Problems.Add(label + " sits high: its middle is at " + FaceReport.Pct(r.FamilyAt) + " of the height (at most " + FaceReport.Pct(high) + ").");
            }
            double side = N(SideKey, 1.5), topMin = N(TopKey, 1);
            if (r.MarginLeft < side || r.MarginRight < side)
                r.Problems.Add("Tight at the " + (r.MarginLeft < r.MarginRight ? "left" : "right") + " edge: " + FaceReport.In(Math.Min(r.MarginLeft, r.MarginRight)) + " of margin (at least " + FaceReport.In(side) + ").");
            if (r.MarginTop < topMin)
                r.Problems.Add("Too high: the lettering or art comes within " + FaceReport.In(Math.Max(0, r.MarginTop)) + " of the top (at least " + FaceReport.In(topMin) + ").");
            else
            {
                // a shaped top (serpentine, arch, oval): each piece of lettering's top corners, and the top middle of
                // each ornament, raised by the top margin, must still be on the stone
                string hit = null;
                foreach (var part in parts)
                {
                    var b = part.Box;
                    double y = Math.Min(b.T + topMin, face.T);
                    if (part.Lettering)
                    {
                        if (!Inside(p.Shape, b.L, y)) { hit = b.CX < face.CX ? "left" : b.L < face.CX ? "middle" : "right"; break; }
                        if (!Inside(p.Shape, b.R, y)) { hit = b.CX > face.CX ? "right" : b.R > face.CX ? "middle" : "left"; break; }
                    }
                    else if (!Inside(p.Shape, b.CX, y)) { hit = Math.Abs(b.CX - face.CX) < face.W * 0.1 ? "middle" : b.CX < face.CX ? "left" : "right"; break; }
                }
                if (hit != null)
                    r.Problems.Add("Too high: the lettering or art at the " + hit + " comes closer than " + FaceReport.In(topMin) + " to the shaped top.");
            }
            if (r.MarginBottom < topMin)
                r.Problems.Add("Too low: the lettering or art comes within " + FaceReport.In(Math.Max(0, r.MarginBottom)) + " of the bottom (at least " + FaceReport.In(topMin) + ").");
            double off = N(CenterKey, 0.75), bal = N(BalanceKey, 35);
            if (Math.Abs(r.OffCenter) > off)
                r.Problems.Add("Off center: the lettering and art sit " + FaceReport.In(Math.Abs(r.OffCenter)) + " to the " + (r.OffCenter > 0 ? "right" : "left") + " of the middle (at most " + FaceReport.In(off) + ").");
            else if (bal > 0 && r.Imbalance > bal)
                r.Problems.Add("Lopsided: the " + (left > right ? "left" : "right") + " half carries " + FaceReport.Pct(r.Imbalance) + " more than the other (at most " + FaceReport.Pct(bal) + "). Fine if it is meant that way.");
            return r;
        }

        private static string Short(string s) => s == null ? "" : s.Length > 24 ? s.Substring(0, 24) + "…" : s;

        /// <summary>A rider's parts: text (and panels, outline letters) as lettering, the rest as ornament. Granite insets are the face, not art.</summary>
        private static void Collect(Shape s, List<Part> parts, List<(Shape, PieceBox)> texts, int depth = 0)
        {
            if (depth > 20) return;
            try
            {
                if (PieceSurvey.Omitted(s)) return;   // notes, labels and marks left off the plot are not on the stone
                if (depth == 0 && s.Type != cdrShapeType.cdrGroupShape && s.Type != cdrShapeType.cdrTextShape
                    && (ToolKit.GetTag(s, FillsGranite.TagName) != null || ShapesBuilder.Read(s) != null)) return;   // a polished inset or the base margin: part of the stone
                var box = BoxOf(s);
                if (box.W <= 0 && box.H <= 0) return;
                var t = s.Type;
                if (t == cdrShapeType.cdrTextShape)
                {
                    parts.Add(new Part { Box = box, Lettering = true });
                    texts.Add((s, box));
                    return;
                }
                if (ToolKit.GetTag(s, PanelsBuilder.Tag) != null || ToolKit.GetTag(s, EngravingTypes.PartTag) != null)
                {
                    parts.Add(new Part { Box = box, Lettering = true });
                    if (t == cdrShapeType.cdrGroupShape) foreach (Shape c in s.Shapes) CollectTexts(c, texts, depth + 1);
                    return;
                }
                if (t == cdrShapeType.cdrGroupShape)
                {
                    bool anyText = false;
                    foreach (Shape c in s.Shapes) { if (HasText(c, depth + 1)) { anyText = true; break; } }
                    if (anyText) { foreach (Shape c in s.Shapes) Collect(c, parts, texts, depth + 1); return; }
                }
                parts.Add(new Part { Box = box, Lettering = false });
            }
            catch { }
        }

        private static void CollectTexts(Shape s, List<(Shape, PieceBox)> texts, int depth)
        {
            if (depth > 20) return;
            try
            {
                if (PieceSurvey.Omitted(s)) return;
                if (s.Type == cdrShapeType.cdrTextShape) texts.Add((s, BoxOf(s)));
                else if (s.Type == cdrShapeType.cdrGroupShape) foreach (Shape c in s.Shapes) CollectTexts(c, texts, depth + 1);
            }
            catch { }
        }

        private static bool HasText(Shape s, int depth)
        {
            if (depth > 20) return false;
            try
            {
                if (s.Type == cdrShapeType.cdrTextShape) return true;
                if (s.Type == cdrShapeType.cdrGroupShape) foreach (Shape c in s.Shapes) if (HasText(c, depth + 1)) return true;
            }
            catch { }
            return false;
        }

        private static PieceBox BoxOf(Shape s)
        {
            double x, y, w, h;
            s.GetBoundingBox(out x, out y, out w, out h);
            return PieceBox.FromXYWH(x, y, w, h);
        }

        private static bool Inside(Shape face, double x, double y)
        {
            try { return face.IsOnShape(x, y, 0) != cdrPositionOfPointOverShape.cdrOutsideShape; }
            catch { return true; }   // a shape CorelDRAW cannot test: its box counts
        }

        /// <summary>
        /// The family name on this face. When the order's family name is known: a one-line text that spells exactly
        /// that name, else a one-line text with the name as a whole word, else one that contains it, else a block of
        /// several lines that contains it (the tallest in each rank); none of these on this face: null (the name is on
        /// another piece). Only when the order's name is unknown: the tallest one-line lettering of 3 letters or more.
        /// </summary>
        private static (string Text, double LetterH, PieceBox Box)? FindFamily(List<(Shape S, PieceBox Box)> texts, string familyName)
        {
            string Letters(string v) => new string((v ?? "").Where(char.IsLetter).ToArray()).ToUpperInvariant();
            var want = Letters(familyName);
            bool known = want.Length >= 2;
            (string Text, double LetterH, PieceBox Box)? best = null;
            int bestRank = int.MaxValue;
            foreach (var (s, box) in texts)
            {
                string text = null; int lines = 1;
                try { text = s.Text.Story.Text; } catch { }
                try { lines = Math.Max(1, s.Text.Story.Lines.Count); } catch { }
                text = Regex.Replace(text ?? "", @"\s+", " ").Trim();
                var letters = Letters(text);
                if (letters.Length < 2) continue;
                double h = box.H / lines;
                int rank;
                if (known)
                {
                    if (!letters.Contains(want)) continue;
                    bool word = Regex.Split(text.ToUpperInvariant(), @"[^\p{L}]+").Contains(want);
                    rank = lines > 1 ? 3 : letters == want ? 0 : word ? 1 : 2;
                }
                else
                {
                    if (lines > 1 || letters.Length < 3) continue;
                    rank = 0;
                }
                if (rank < bestRank || (rank == bestRank && h > best.Value.LetterH)) { best = (text, h, box); bestRank = rank; }
            }
            return best;
        }
    }
}
