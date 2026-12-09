using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Models;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel.Proofs
{
    public static partial class ProofInfoBar
    {
        // ------------------------------------------------------------ drawing

        private sealed class Ln
        {
            public string Text;
            public double Scale = 1;
            public bool Bold;
            public int[] Rgb = Ink;
            public double GapBefore;          // in line heights
            public bool Signature;            // a line to sign on, with Text as its label under it
            public List<string> SignRow;      // lines to sign side by side across the width, labels under them
            public TableBlock Table;          // the granite table (laid out by Wrap for the column's width)
            public int MaxLines;              // 0: no limit
        }

        /// <summary>The granite table, laid out for a width: three columns, a navy header row, one row per piece.</summary>
        private sealed class TableBlock
        {
            public List<GraniteRow> Rows = new List<GraniteRow>();
            public double[] ColW = new double[3];
            public double PadX, PadY, HeaderH;
            public readonly List<List<Ln>[]> Cells = new List<List<Ln>[]>();
            public readonly List<double> RowH = new List<double>();
            public double Width => ColW.Sum();
            public double Height => HeaderH + RowH.Sum();
        }

        /// <summary>The approval block as the shop set it (<see cref="ProofInfoBarSettings"/>).</summary>
        private sealed class Approval
        {
            public string Heading, Sentence, Footer;
            public List<string> Lines = new List<string>();
            public bool AlongBottom;

            public static Approval Read()
            {
                try
                {
                    return new Approval
                    {
                        Heading = ProofInfoBarSettings.Heading, Sentence = ProofInfoBarSettings.Sentence, Footer = ProofInfoBarSettings.Footer,
                        Lines = ProofInfoBarSettings.Lines, AlongBottom = ProofInfoBarSettings.IsAlongBottom
                    };
                }
                catch (Exception ex)
                {
                    Log.Write("proof info: approval settings not read, the usual ones are used: " + ex.Message);
                    return new Approval
                    {
                        Heading = ProofInfoBarSettings.StartHeading, Sentence = ProofInfoBarSettings.StartSentence, Footer = ProofInfoBarSettings.StartFooter,
                        Lines = ProofInfoBarSettings.SplitLines(ProofInfoBarSettings.StartLines)
                    };
                }
            }
        }

        // table: header words, colors and text sizes (the owner's picture, 2026-12-06)
        private static readonly string[] TableHeads = { "COLOR", "SIZE (IN) · ITEM", "FINISHING & SERVICES" };
        private static readonly double[] TableCols = { 0.26, 0.30, 0.44 };
        private static readonly int[] White = { 255, 255, 255 };
        private static readonly int[] TableBlue = { 234, 242, 251 };      // #EAF2FB, every other row
        private const double TableScale = 0.85, HeadScale = 0.72;

        private static string _font;

        /// <summary>Geist when installed, else Arial.</summary>
        private static string Font()
        {
            if (_font != null) return _font;
            _font = "Arial";
            try
            {
                foreach (var f in System.Windows.Media.Fonts.SystemFontFamilies)
                    if (string.Equals(f.Source, "Geist", StringComparison.OrdinalIgnoreCase)) { _font = "Geist"; break; }
            }
            catch { }
            return _font;
        }

        /// <summary>
        /// Draws the frame and info bar around <paramref name="art"/> on a "DeepCarve proof info" layer of the art's page
        /// and returns the bar as one group (tagged). Expects the document in inches and an undo step open. Wide artwork
        /// gets the bar under it: the order, the granite table and the approval block in three columns, or with the
        /// approval "Along the bottom" the order and the table above a full-width approval strip. Tall artwork (vases,
        /// narrow tablets) gets one column at its right side either way.
        /// </summary>
        internal static Shape Draw(Application app, Document doc, ShapeRange art, ProofInfo info)
        {
            double ax = 0, ay = 0, aw = 0, ah = 0;
            art.GetBoundingBox(out ax, out ay, out aw, out ah);
            Page page = null;
            try { page = art[1].Page; } catch { }
            page = page ?? doc.ActivePage;

            double longSide = Math.Max(aw, ah);
            double m = Math.Max(0.25, longSide * 0.04);                         // space between artwork and frame
            double frameW = aw + 2 * m, frameH = ah + 2 * m;
            double pt = Math.Max(7, Math.Min(160, Math.Max(frameW, frameH) * 0.75));   // ~9 pt when the proof fills a letter page
            double em = pt / 72.0;
            double lineH = em * 1.35;
            double pad = em * 1.2;
            double charW = em * 0.52;

            double L = ax - m, R = ax + aw + m, T = ay + ah + m, artBottom = ay - m;
            bool side = frameW < frameH * 0.8;
            var approval = Approval.Read();

            var layer = BarLayer(page);
            var shapes = new List<Shape>();
            try { return DrawParts(app, layer, shapes, info, approval, side, L, R, T, artBottom, frameH, em, lineH, pad, charW); }
            catch
            {
                // nothing half-drawn is left behind
                foreach (var s in shapes) { try { s?.Delete(); } catch { } }
                try { if (layer.Shapes.Count == 0) layer.Delete(); } catch { }
                throw;
            }
        }

        private static Shape DrawParts(Application app, Layer layer, List<Shape> shapes, ProofInfo info, Approval a, bool side,
                                       double L, double R, double T, double artBottom, double frameH,
                                       double em, double lineH, double pad, double charW)
        {
            double barL, barR, barT, barB;
            var version = "DeepCarve for CorelDRAW" + (string.IsNullOrEmpty(info.AddOnVersion) ? "" : " " + info.AddOnVersion);
            if (!side && !a.AlongBottom)
            {
                // three columns: the order | the granite table | notes and approval (with its footer sentence)
                double inner = (R - L) - 2 * pad - 2 * pad;                  // three columns, two gaps
                double[] widths = { inner * 0.25, inner * 0.47, inner * 0.28 };
                var c3 = NotesLines(info);
                var ap = ApprovalLines(a, false);
                if (c3.Count > 0 && ap.Count > 0) ap[0].GapBefore = Math.Max(ap[0].GapBefore, 0.35);
                c3.AddRange(ap);
                var foot = FooterLine(a);
                if (foot != null) { foot.GapBefore = c3.Count > 0 ? 0.5 : 0; c3.Add(foot); }
                var cols = new[] { Wrap(OrderColumn(info), widths[0], charW, lineH), Wrap(TableColumn(info), widths[1], charW, lineH), Wrap(c3, widths[2], charW, lineH) };
                double contentH = cols.Max(c => Height(c, lineH));
                barT = artBottom; barL = L; barR = R;
                barB = barT - (pad + contentH + lineH * 1.2 + pad * 0.6);
                shapes.Add(Rect(layer, barL, barB, barR, barT, Paper, null, 0));
                double x = L + pad;
                for (int i = 0; i < 3; i++)
                {
                    Render(layer, cols[i], x, barT - pad, widths[i], em, lineH, shapes);
                    x += widths[i] + pad;
                    if (i < 2) shapes.Add(Line(layer, x - pad / 2, barT - pad * 0.6, x - pad / 2, barB + lineH * 1.4, Rule, em * 0.04));
                }
                shapes.Add(Line(layer, L, artBottom, R, artBottom, Navy, em * 0.06));
            }
            else if (!side)
            {
                // the approval along the bottom: the order (and notes) | the granite table, then a full-width strip with the
                // heading and sentence at the left and the lines to sign side by side, then the footer sentence
                double inner = (R - L) - 2 * pad - pad;                      // two columns, one gap
                double[] widths = { inner * 0.30, inner * 0.70 };
                var c1 = OrderColumn(info);
                var notes = NotesLines(info);
                if (notes.Count > 0) { notes[0].GapBefore = Math.Max(notes[0].GapBefore, 0.6); c1.AddRange(notes); }
                var cols = new[] { Wrap(c1, widths[0], charW, lineH), Wrap(TableColumn(info), widths[1], charW, lineH) };
                double topH = cols.Max(c => Height(c, lineH));

                double full = (R - L) - 2 * pad;
                var words = ApprovalLines(a, true).Where(l => l.SignRow == null).ToList();
                bool signs = a.Lines.Count > 0;
                double wl = words.Count == 0 ? 0 : signs ? full * 0.36 : full;
                double wr = !signs ? 0 : words.Count == 0 ? full : full - wl - pad;
                var left = Wrap(words, Math.Max(wl, charW * 8), charW, lineH);
                var signRow = signs ? new List<Ln> { new Ln { SignRow = a.Lines, Scale = 0.8 } } : new List<Ln>();
                bool strip = left.Count > 0 || signRow.Count > 0;
                double stripH = Math.Max(Height(left, lineH), Height(signRow, lineH));

                // footer sentence at the bottom left, the version at the bottom right
                double versionW = charW * 0.75 * version.Length + pad;
                var footLn = FooterLine(a);
                var foot = footLn == null ? new List<Ln>() : Wrap(new List<Ln> { footLn }, Math.Max(charW * 8, full - versionW), charW, lineH);
                double footH = Math.Max(lineH * 1.2, Height(foot, lineH) + lineH * 0.3);

                barT = artBottom; barL = L; barR = R;
                barB = barT - (pad + topH + (strip ? pad * 0.8 + stripH : 0) + footH + pad * 0.6);
                shapes.Add(Rect(layer, barL, barB, barR, barT, Paper, null, 0));
                Render(layer, cols[0], L + pad, barT - pad, widths[0], em, lineH, shapes);
                double x2 = L + pad + widths[0] + pad;
                Render(layer, cols[1], x2, barT - pad, widths[1], em, lineH, shapes);
                shapes.Add(Line(layer, x2 - pad / 2, barT - pad * 0.6, x2 - pad / 2, barT - pad - topH, Rule, em * 0.04));
                if (strip)
                {
                    double y0 = barT - pad - topH - pad * 0.4;
                    shapes.Add(Line(layer, L + pad, y0, R - pad, y0, Rule, em * 0.04));
                    if (left.Count > 0) Render(layer, left, L + pad, y0 - pad * 0.4, wl, em, lineH, shapes);
                    if (signRow.Count > 0) Render(layer, signRow, R - pad - wr, y0 - pad * 0.4, wr, em, lineH, shapes);
                }
                if (foot.Count > 0) Render(layer, foot, L + pad, barB + pad * 0.5 + Height(foot, lineH) - lineH * 0.15, full - versionW, em, lineH, shapes);
                shapes.Add(Line(layer, L, artBottom, R, artBottom, Navy, em * 0.06));
            }
            else
            {
                // one column at the right: order, table, notes, approval, footer sentence
                double barWidth = Math.Max(frameH * 0.5, em * 22);
                double w = barWidth - 2 * pad;
                var parts = OrderColumn(info).Concat(Gap(TableColumn(info))).Concat(Gap(NotesLines(info))).Concat(Gap(ApprovalLines(a, false))).ToList();
                var foot = FooterLine(a);
                if (foot != null) { foot.GapBefore = 0.5; parts.Add(foot); }
                var all = Wrap(parts, w, charW, lineH);
                double contentH = Height(all, lineH);
                barL = R; barR = R + barWidth; barT = T;
                barB = Math.Min(artBottom, barT - (pad + contentH + lineH * 1.2 + pad * 0.6));
                artBottom = Math.Min(artBottom, barB);                          // the frame reaches as low as the bar
                shapes.Add(Rect(layer, barL, barB, barR, barT, Paper, null, 0));
                Render(layer, all, barL + pad, barT - pad, w, em, lineH, shapes);
                shapes.Add(Line(layer, R, T, R, artBottom, Navy, em * 0.06));
                R = barR;
            }

            // the add-on and its version, bottom right
            var ft = Text(layer, version, 0, 0, em * 0.75, false, Muted);
            if (ft != null)
            {
                try { ft.RightX = R - pad; ft.BottomY = barB + pad * 0.5; } catch { }
                shapes.Add(ft);
            }

            // the frame around everything
            double frameBottom = side ? Math.Min(artBottom, barB) : barB;
            shapes.Add(Rect(layer, L, frameBottom, R, T, null, Navy, em * 0.08));

            var range = app.CreateShapeRange();
            foreach (var s in shapes.Where(s => s != null))
            {
                try { ToolKit.SetTag(s, Tag, "part"); } catch { }
                try { ToolKit.SetTag(s, PlotDraw.Tag, "omit"); } catch { }      // never copied onto a plot page
                range.Add(s);
            }
            Shape group = range.Count > 1 ? range.Group() : range.Count == 1 ? range[1] : null;
            if (group != null)
            {
                ToolKit.SetTag(group, Tag, "bar");
                try { ToolKit.SetTag(group, PlotDraw.Tag, "omit"); } catch { }
                try { group.Name = "Proof info bar"; } catch { }
            }
            return group;
        }

        private static List<Ln> Gap(List<Ln> col)
        {
            if (col.Count > 0) col[0].GapBefore = Math.Max(col[0].GapBefore, 0.8);
            return col;
        }

        private static List<Ln> OrderColumn(ProofInfo i)
        {
            var c = new List<Ln>
            {
                new Ln { Text = "Order " + (i.OrderId ?? "—"), Scale = 1.5, Bold = true, Rgb = Navy }
            };
            if (i.FamilyName != null) c.Add(new Ln { Text = i.FamilyName, Scale = 1.15, Bold = true });
            if (i.Organization != null) c.Add(new Ln { Text = i.Organization });
            var rev = i.Revision < 0 ? "" : "  ·  " + (i.Revision == 0 ? "first design" : "revision " + i.Revision);
            c.Add(new Ln { Text = "Proof v" + i.Version + rev + "  ·  " + i.Date.ToString("MMM d, yyyy", CultureInfo.InvariantCulture), GapBefore = 0.3 });
            if (i.Designer != null) c.Add(new Ln { Text = "Designer: " + i.Designer, Rgb = Muted });
            return c;
        }

        /// <summary>The granite table, then the overall rise and the letters per piece.</summary>
        private static List<Ln> TableColumn(ProofInfo i)
        {
            var c = new List<Ln>();
            var rows = i.Table ?? new List<GraniteRow>();
            if (rows.Count > 0) c.Add(new Ln { Table = new TableBlock { Rows = rows } });
            else
            {
                c.Add(new Ln { Text = "Order details not loaded", Rgb = Muted });
                // what is marked in the artwork still shows, as plain lines under that
                foreach (var e in (i.Engraving ?? new List<string>()).Select(Pretty).Where(x => x != null).Take(12))
                    c.Add(new Ln { Text = e, Scale = TableScale });
            }
            if (i.RiseInches != null)
                c.Add(new Ln { Text = "Overall rise  " + Inches(i.RiseInches.Value) + " in" + (i.Rise != null ? "  (" + i.Rise + ")" : ""), Scale = 0.9, Bold = true, GapBefore = 0.35 });
            if (i.Letters.Count > 0)
            {
                c.Add(new Ln { Text = "LETTERS", Scale = 0.8, Bold = true, Rgb = Muted, GapBefore = 0.35 });
                foreach (var l in i.Letters) c.Add(new Ln { Text = l });
            }
            return c;
        }

        private static List<Ln> NotesLines(ProofInfo i)
        {
            var c = new List<Ln>();
            if (i.Notes == null) return c;
            c.Add(new Ln { Text = "NOTES", Scale = 0.8, Bold = true, Rgb = Muted });
            c.Add(new Ln { Text = i.Notes, MaxLines = 12 });
            return c;
        }

        /// <summary>The heading, the sentence and the lines to sign, one under the other or (<paramref name="sideBySide"/>) in one row.</summary>
        private static List<Ln> ApprovalLines(Approval a, bool sideBySide)
        {
            var c = new List<Ln>();
            if (a.Heading != null) c.Add(new Ln { Text = a.Heading, Scale = 0.8, Bold = true, Rgb = Navy });
            if (a.Sentence != null) c.Add(new Ln { Text = a.Sentence, Scale = 0.85, Rgb = Muted });
            if (a.Lines.Count == 0) return c;
            if (sideBySide) c.Add(new Ln { SignRow = a.Lines, Scale = 0.8 });
            else foreach (var l in a.Lines) c.Add(new Ln { Text = l, Signature = true, Scale = 0.8 });
            return c;
        }

        /// <summary>The small sentence under the approval block, or null.</summary>
        private static Ln FooterLine(Approval a) => a.Footer == null ? null : new Ln { Text = a.Footer, Scale = 0.75, Rgb = Muted };

        /// <summary>Breaks long lines (and their own line breaks) to fit the column; a line with a limit (the notes) is cut
        /// short; the granite table is laid out for the width.</summary>
        private static List<Ln> Wrap(List<Ln> lines, double width, double charW, double lineH)
        {
            var output = new List<Ln>();
            foreach (var l in lines)
            {
                if (l.Table != null) { output.Add(new Ln { Table = LayoutTable(l.Table.Rows, width, charW, lineH), GapBefore = l.GapBefore }); continue; }
                if (l.Signature || l.SignRow != null) { output.Add(l); continue; }
                int max = Math.Max(8, (int)Math.Floor(width / (charW * l.Scale * (l.Bold ? 1.08 : 1))));
                var pieces = (l.Text ?? "").Replace("\r\n", "\n").Split('\n').SelectMany(para => WrapWords(para, max)).ToList();
                bool cut = l.MaxLines > 0 && pieces.Count > l.MaxLines;
                if (cut) pieces = pieces.Take(l.MaxLines).ToList();
                for (int i = 0; i < pieces.Count; i++)
                    output.Add(new Ln { Text = pieces[i], Scale = l.Scale, Bold = l.Bold, Rgb = l.Rgb, GapBefore = i == 0 ? l.GapBefore : 0 });
                if (cut) output.Add(new Ln { Text = "(more in the order's notes)", Scale = 0.8, Rgb = Muted });
            }
            return output;
        }

        /// <summary>The table's columns (26 / 30 / 44 % of the width), each cell's lines wrapped, and each row's height
        /// (its tallest cell plus padding).</summary>
        private static TableBlock LayoutTable(List<GraniteRow> rows, double width, double charW, double lineH)
        {
            double em = lineH / 1.35;
            var t = new TableBlock { Rows = rows ?? new List<GraniteRow>(), PadX = em * 0.45, PadY = em * 0.35 };
            t.ColW[0] = width * TableCols[0];
            t.ColW[1] = width * TableCols[1];
            t.ColW[2] = width - t.ColW[0] - t.ColW[1];
            t.HeaderH = lineH * HeadScale + 2 * t.PadY;
            foreach (var r in t.Rows)
            {
                var color = new List<Ln>();
                if (r.Color != null) color.Add(new Ln { Text = r.Color, Scale = TableScale });
                var size = new List<Ln>();
                if (r.Size != null) size.Add(new Ln { Text = r.Size, Scale = TableScale });
                if (r.Item != null) size.Add(new Ln { Text = r.Item, Scale = TableScale, Bold = true });
                var cells = new[] { color, size, new List<Ln>() };
                for (int i = 0; i < 2; i++) cells[i] = Wrap(cells[i], Math.Max(charW * 4, t.ColW[i] - 2 * t.PadX), charW, lineH);
                cells[2] = FinishCell(r.Finishing, Math.Max(charW * 4, t.ColW[2] - 2 * t.PadX), charW, lineH);
                t.Cells.Add(cells);
                t.RowH.Add(Math.Max(lineH * TableScale, cells.Max(c => Height(c, lineH))) + 2 * t.PadY);
            }
            return t;
        }

        /// <summary>A row's finishes and services wrapped for the cell, at most <see cref="FinishMaxLines"/> lines: past that,
        /// the entries that fit in one line less, then "+ 3 more (see order)". The row keeps the whole list.</summary>
        private static List<Ln> FinishCell(List<string> finishing, double width, double charW, double lineH)
        {
            var each = (finishing ?? new List<string>()).Select(f => Wrap(new List<Ln> { new Ln { Text = f, Scale = TableScale } }, width, charW, lineH)).ToList();
            var all = each.SelectMany(x => x).ToList();
            if (all.Count <= FinishMaxLines) return all;
            var cell = new List<Ln>();
            int shown = 0;
            foreach (var e in each)
            {
                if (cell.Count + e.Count > FinishMaxLines - 1) break;
                cell.AddRange(e);
                shown++;
            }
            cell.Add(new Ln { Text = "+ " + (each.Count - shown) + " more (see order)", Scale = TableScale * 0.9, Rgb = Muted });
            return cell;
        }

        private const int FinishMaxLines = 8;

        private static IEnumerable<string> WrapWords(string text, int max)
        {
            var words = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) { yield return ""; yield break; }
            var line = "";
            foreach (var w0 in words)
            {
                var w = w0;
                // a long word is cut to fit, never a size ("24 1/2 × 8 × 24", held together by no-break spaces): FitWidth shrinks that
                while (w.Length > max && w.IndexOf('\u00A0') < 0) { if (line.Length > 0) { yield return line; line = ""; } yield return w.Substring(0, max); w = w.Substring(max); }
                if (line.Length == 0) line = w;
                else if (line.Length + 1 + w.Length <= max) line += " " + w;
                else { yield return line; line = w; }
            }
            if (line.Length > 0) yield return line;
        }

        private static double Height(List<Ln> lines, double lineH)
        {
            double h = 0;
            foreach (var l in lines)
            {
                h += l.GapBefore * lineH;
                if (l.Table != null) h += l.Table.Height;
                else if (l.Signature || l.SignRow != null) h += lineH * 2.4;
                else h += lineH * l.Scale;
            }
            return h;
        }

        private static void Render(Layer layer, List<Ln> lines, double left, double top, double width, double em, double lineH, List<Shape> shapes)
        {
            double y = top;
            foreach (var l in lines)
            {
                y -= l.GapBefore * lineH;
                if (l.Table != null)
                {
                    RenderTable(layer, l.Table, left, y, em, lineH, shapes);
                    y -= l.Table.Height;
                    continue;
                }
                if (l.Signature)
                {
                    y -= lineH * 1.5;                                          // room to sign
                    shapes.Add(Line(layer, left, y, left + width * 0.92, y, Ink, em * 0.05));
                    var label = Text(layer, l.Text, left, y - lineH * 0.75, em * l.Scale, false, Muted);
                    if (label != null) shapes.Add(label);
                    y -= lineH * 0.9;
                    continue;
                }
                if (l.SignRow != null)
                {
                    // the lines to sign side by side, an even share of the width each
                    y -= lineH * 1.5;
                    int n = Math.Max(1, l.SignRow.Count);
                    double gap = em * 1.2, slot = (width - gap * (n - 1)) / n;
                    for (int i = 0; i < l.SignRow.Count; i++)
                    {
                        double x = left + i * (slot + gap);
                        shapes.Add(Line(layer, x, y, x + slot, y, Ink, em * 0.05));
                        var label = Text(layer, l.SignRow[i], x, y - lineH * 0.75, em * l.Scale, false, Muted);
                        if (label != null) { FitWidth(label, slot); shapes.Add(label); }
                    }
                    y -= lineH * 0.9;
                    continue;
                }
                double h = lineH * l.Scale;
                var t = Text(layer, l.Text, left, y - h * 0.78, em * l.Scale, l.Bold, l.Rgb);
                if (t != null)
                {
                    FitWidth(t, width);
                    shapes.Add(t);
                }
                y -= h;
            }
        }

        /// <summary>Draws the granite table with its top left corner at (<paramref name="left"/>, <paramref name="top"/>):
        /// the navy header row with white headings, then the rows, white and light blue in turn, and a thin rule under it.</summary>
        private static void RenderTable(Layer layer, TableBlock t, double left, double top, double em, double lineH, List<Shape> shapes)
        {
            double w = t.Width;
            shapes.Add(Rect(layer, left, top - t.HeaderH, left + w, top, Navy, null, 0));
            double x = left;
            for (int i = 0; i < 3; i++)
            {
                var head = Text(layer, TableHeads[i], x + t.PadX, top - t.PadY - lineH * HeadScale * 0.78, em * HeadScale, true, White);
                if (head != null) { FitWidth(head, t.ColW[i] - 2 * t.PadX); shapes.Add(head); }
                x += t.ColW[i];
            }
            double y = top - t.HeaderH;
            for (int r = 0; r < t.Cells.Count; r++)
            {
                double rh = t.RowH[r];
                shapes.Add(Rect(layer, left, y - rh, left + w, y, r % 2 == 0 ? White : TableBlue, null, 0));
                x = left;
                for (int i = 0; i < 3; i++)
                {
                    Render(layer, t.Cells[r][i], x + t.PadX, y - t.PadY, t.ColW[i] - 2 * t.PadX, em, lineH, shapes);
                    x += t.ColW[i];
                }
                y -= rh;
            }
            shapes.Add(Line(layer, left, y, left + w, y, Rule, em * 0.04));
        }

        /// <summary>Shrinks a text that is wider than <paramref name="width"/> to fit (never wider than its column).</summary>
        private static void FitWidth(Shape t, double width)
        {
            try { if (width > 0 && t.SizeWidth > width && t.SizeWidth > 0) { double f = width / t.SizeWidth; t.StretchEx(t.LeftX, t.BottomY, f, f, true); } } catch { }
        }

        private static Layer BarLayer(Page page)
        {
            Layer l = null;
            try { l = page.Layers.Find(LayerName); } catch { }
            if (l == null) l = page.CreateLayer(LayerName);
            try { l.Visible = true; l.Editable = true; l.Printable = true; } catch { }
            return l;
        }

        private static Color Rgb(int[] c)
        {
            var col = new Color();
            col.RGBAssign(c[0], c[1], c[2]);
            return col;
        }

        private static Shape Text(Layer layer, string text, double left, double baseline, double emInches, bool bold, int[] rgb)
        {
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                var t = layer.CreateArtisticText(left, baseline, text, Font: Font(), Size: (float)(emInches * 72.0),
                    Bold: bold ? cdrTriState.cdrTrue : cdrTriState.cdrFalse, Alignment: cdrAlignment.cdrLeftAlignment);
                t.Fill.ApplyUniformFill(Rgb(rgb));
                try { t.Outline.SetNoOutline(); } catch { }
                return t;
            }
            catch (Exception ex) { Log.Write("proof info: a line was not written: " + ex.Message); return null; }
        }

        private static Shape Rect(Layer layer, double l, double b, double r, double t, int[] fill, int[] outline, double width)
        {
            var s = layer.CreateRectangle2(l, b, r - l, t - b);
            if (fill != null) s.Fill.ApplyUniformFill(Rgb(fill)); else s.Fill.ApplyNoFill();
            if (outline != null) s.Outline.SetProperties(width, Color: Rgb(outline));
            else s.Outline.SetNoOutline();
            return s;
        }

        private static Shape Line(Layer layer, double x1, double y1, double x2, double y2, int[] rgb, double width)
        {
            var s = layer.CreateLineSegment(x1, y1, x2, y2);
            s.Outline.SetProperties(width, Color: Rgb(rgb));
            return s;
        }
    }
}
