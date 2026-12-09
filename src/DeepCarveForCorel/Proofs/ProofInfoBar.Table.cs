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
        // ------------------------------------------------------------ the granite table

        /// <summary>
        /// Builds <see cref="ProofInfo.Table"/>: one row per piece measured in the drawing, matched to the order's piece
        /// of the same type (one piece and one order item left over are taken to be the same piece), then a row for each
        /// order item no drawn piece matched. A row's finishing lists the Shape Builder finish grid's lines for the piece,
        /// the order item's finish (when no line names it already), the item's services and what is marked on the piece.
        /// Engraving marked in the artwork that is on no piece goes on the only row, or with more rows on a last
        /// "Whole order" row (no rows: listed under "Order details not loaded").
        /// </summary>
        private static void BuildTable(ProofInfo info, List<LineItem> items)
        {
            bool sizes = On(SizesKey, true);
            var free = new List<LineItem>(items ?? new List<LineItem>());
            var pieces = info.Measured ?? new List<MeasuredPiece>();
            var matched = new LineItem[pieces.Count];
            // first the same letters ("Base" with "Base", never with "Sub Base"), then one name holding the other, the
            // closest in length first
            for (int k = 0; k < pieces.Count; k++)
            {
                var name = Norm(pieces[k].Name);
                var it = name.Length == 0 ? null : free.FirstOrDefault(i => Norm(i.PieceType) == name);
                if (it != null) { matched[k] = it; free.Remove(it); }
            }
            for (int k = 0; k < pieces.Count; k++)
            {
                if (matched[k] != null) continue;
                var name = pieces[k].Name;
                var it = free.Where(i => SamePiece(i.PieceType, name)).OrderBy(i => Math.Abs(Norm(i.PieceType).Length - Norm(name).Length)).FirstOrDefault();
                if (it != null) { matched[k] = it; free.Remove(it); }
            }
            var alone = Enumerable.Range(0, pieces.Count).Where(k => matched[k] == null).ToList();
            if (alone.Count == 1 && free.Count == 1) { matched[alone[0]] = free[0]; free.Clear(); }

            // with one granite in the whole order, a piece without its own granite is that granite
            string onlyGranite = info.Granites.Count == 1 ? info.Granites[0] : null;
            var rows = new List<GraniteRow>();
            for (int k = 0; k < pieces.Count; k++)
            {
                var p = pieces[k];
                var it = matched[k];
                var row = new GraniteRow { Color = p.Granite ?? ProofInfoBarSettings.Clean(it?.Granite) ?? onlyGranite, Item = p.Label ?? ProofInfoBarSettings.Clean(it?.PieceType) ?? "Piece" };
                if (sizes) row.Size = InchSize(p.W, p.T ?? Positive(it?.ThicknessInches), p.H);
                else if (it != null) row.Size = InchSize(it.WidthInches, Positive(it.ThicknessInches), it.HeightInches);
                foreach (var f in p.Faces) AddFinish(row, f);
                // the order's plain finish ("Polish") only when no face or edge line names it already
                var itemFinish = ProofInfoBarSettings.Clean(it?.Finishing);
                if (itemFinish != null && !row.Finishing.Any(x => x.IndexOf(itemFinish, StringComparison.OrdinalIgnoreCase) >= 0 || Same(x, itemFinish)))
                    row.Finishing.Insert(0, Pretty(itemFinish));
                foreach (var s in it?.Services ?? new List<string>()) AddFinish(row, ProofInfoBarSettings.Clean(s));
                foreach (var e in p.Engraving) AddFinish(row, e);
                rows.Add(row);
            }
            foreach (var it in free.OrderBy(i => i.ItemNumber))
            {
                var row = new GraniteRow
                {
                    Color = ProofInfoBarSettings.Clean(it.Granite) ?? onlyGranite,
                    Size = InchSize(it.WidthInches, Positive(it.ThicknessInches), it.HeightInches),
                    Item = ProofInfoBarSettings.Clean(it.PieceType) ?? "Piece"
                };
                AddFinish(row, ProofInfoBarSettings.Clean(it.Finishing));
                foreach (var s in it.Services ?? new List<string>()) AddFinish(row, ProofInfoBarSettings.Clean(s));
                rows.Add(row);
            }

            // what is marked in the artwork but on no piece row yet (no rows at all: the bar says the order is not loaded
            // and lists the engraving under that, see TableColumn)
            var left = Leftover(info.Engraving, rows);
            if (left.Count > 0)
            {
                if (rows.Count == 1) foreach (var e in left) AddFinish(rows[0], e);
                else if (rows.Count > 1)
                {
                    var whole = new GraniteRow { Item = "Whole order", WholeOrder = true };
                    foreach (var e in left) AddFinish(whole, e);
                    rows.Add(whole);
                }
            }
            info.Table = rows;
        }

        /// <summary>
        /// The artwork's engraving lines no row lists yet. A line with colors ("Lithichrome paint: Blue, Gold") is compared
        /// by its type: only the colors no row lists for that type are kept ("Lithichrome paint – Gold"); none left: dropped.
        /// </summary>
        private static List<string> Leftover(IEnumerable<string> engraving, List<GraniteRow> rows)
        {
            string head(string s) => (Pretty(s) ?? "").Split(new[] { " – " }, 2, StringSplitOptions.None)[0];
            List<string> tail(string s)
            {
                var two = (Pretty(s) ?? "").Split(new[] { " – " }, 2, StringSplitOptions.None);
                return two.Length < 2 ? new List<string>() : two[1].Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            }
            var list = new List<string>();
            foreach (var e in engraving ?? Enumerable.Empty<string>())
            {
                var pe = Pretty(e);
                if (pe == null || rows.Any(r => r.Finishing.Any(f => Same(f, pe)))) continue;
                var colors = tail(pe);
                var same = rows.SelectMany(r => r.Finishing).Where(f => Same(head(f), head(pe))).ToList();
                if (same.Count == 0) { list.Add(pe); continue; }          // no row has this type
                if (colors.Count == 0) continue;                          // a plain type a row lists already
                var listed = same.SelectMany(tail).ToList();
                var rest = colors.Where(c => !listed.Any(x => Same(x, c))).ToList();
                if (rest.Count > 0) list.Add(head(pe) + " – " + string.Join(", ", rest));
            }
            return list;
        }

        /// <summary>Adds a finish or service line to a row once ("V-Sunk" and "V Sunk" are the same).</summary>
        private static void AddFinish(GraniteRow row, string line)
        {
            line = Pretty(line);
            if (line == null || row.Finishing.Any(f => Same(f, line))) return;
            row.Finishing.Add(line);
        }

        /// <summary>"Lithichrome paint – Blue, Gold" for "Lithichrome paint: Blue, Gold" (the table's dash), or null.</summary>
        private static string Pretty(string line)
        {
            line = ProofInfoBarSettings.Clean(line);
            if (line == null) return null;
            int at = line.IndexOf(": ", StringComparison.Ordinal);
            return at > 0 ? line.Substring(0, at) + " – " + line.Substring(at + 2) : line;
        }

        /// <summary>
        /// A Shape Builder piece's finish grid (the DeepCarveFinishes tag, several lines: "Tablet 24 × 8 × 24, Jet Black",
        /// "Front: Polished; Top: Rock Pitch", "Edges: Top Edge Serp Top, Polish", "Corners: ...", "Additions: ...") as
        /// table lines: "Polished (Front)", "Serp Top – Polish (Top)", each with the part it is on ("Die", "Base") when the
        /// piece has several parts (null: the piece itself). The first line (item, size and granite) is not a finish.
        /// </summary>
        internal static List<KeyValuePair<string, string>> Faces(string grid)
        {
            var list = new List<KeyValuePair<string, string>>();
            void add(string part, string line)
            {
                line = ProofInfoBarSettings.Clean(line);
                if (line == null || list.Any(x => Same(x.Value, line) && string.Equals(x.Key, part, StringComparison.OrdinalIgnoreCase))) return;
                list.Add(new KeyValuePair<string, string>(ProofInfoBarSettings.Clean(part), line));
            }
            var rows = (grid ?? "").Replace("\r", "").Split('\n');
            for (int r = 1; r < rows.Length; r++)                            // row 0: "Tablet 24 × 8 × 24, Jet Black"
            {
                var row = rows[r].Trim();
                if (row.Length == 0) continue;
                string kind = null;
                foreach (var k in new[] { "Edges:", "Corners:", "Additions:" })
                    if (row.StartsWith(k, StringComparison.OrdinalIgnoreCase)) { kind = k; row = row.Substring(k.Length).Trim(); break; }
                foreach (var entry0 in row.Split(';'))
                {
                    var entry = Billed(entry0.Trim());
                    if (entry.Length == 0) continue;
                    if (kind == "Additions:") { add(null, entry); continue; }
                    if (kind == "Edges:")
                    {
                        // "[Part, ]X Edge <shape> [size"], <finish>" -> "<shape> – <finish> (X)"
                        string part = null;
                        int edge = entry.IndexOf(" Edge ", StringComparison.Ordinal);
                        if (edge > 0)
                        {
                            var head = entry.Substring(0, edge);
                            int comma = head.IndexOf(", ", StringComparison.Ordinal);
                            if (comma > 0) { part = head.Substring(0, comma); entry = entry.Substring(comma + 2); edge -= comma + 2; }
                            var side = entry.Substring(0, edge).Trim();
                            var rest = entry.Substring(edge + 6).Trim();
                            int fin = rest.LastIndexOf(", ", StringComparison.Ordinal);
                            var shape = fin > 0 ? rest.Substring(0, fin).Trim() : rest;
                            var finish = fin > 0 ? rest.Substring(fin + 2).Trim() : null;
                            shape = System.Text.RegularExpressions.Regex.Replace(shape, @"\s+[\d./ ]+""$", "").Trim();   // the edge's size
                            add(part, (finish == null ? shape : shape + " – " + finish) + (side.Length > 0 ? " (" + side + ")" : ""));
                        }
                        else add(null, Dash(entry));
                        continue;
                    }
                    if (kind == "Corners:")
                    {
                        // "Top / Left End <shape> <size>, <finish>" -> "<shape> <size> – <finish> (Top / Left End)"
                        int end = entry.IndexOf(" End ", StringComparison.Ordinal);
                        if (end > 0)
                        {
                            var side = entry.Substring(0, end + 4).Trim();
                            add(null, Dash(entry.Substring(end + 5).Trim()) + " (" + side + ")");
                        }
                        else add(null, Dash(entry));
                        continue;
                    }
                    // faces: "[Part, ]Face: Finish" -> "Finish (Face)"
                    int at = entry.IndexOf(':');
                    if (at <= 0) { add(null, entry); continue; }
                    var face = entry.Substring(0, at).Trim();
                    var what = entry.Substring(at + 1).Trim();
                    string p = null;
                    int c = face.IndexOf(", ", StringComparison.Ordinal);
                    if (c > 0) { p = face.Substring(0, c).Trim(); face = face.Substring(c + 2).Trim(); }
                    add(p, what.Length == 0 ? face : face.Length == 0 ? what : what + " (" + face + ")");
                }
            }
            return list;
        }

        // "Polished (billed)" -> "Polished"
        private static string Billed(string s) => s.EndsWith(" (billed)", StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - 9).TrimEnd() : s;

        // "Serp, Polished" -> "Serp – Polished" (the last ", ")
        private static string Dash(string s)
        {
            int at = s.LastIndexOf(", ", StringComparison.Ordinal);
            return at > 0 ? s.Substring(0, at).Trim() + " – " + s.Substring(at + 2).Trim() : s;
        }

        /// <summary>The order's piece type and a drawn piece's name are the same piece: "Granite Vase" and "Vase 1", "Tablet" and "tablet".</summary>
        private static bool SamePiece(string type, string name)
        {
            string a = Norm(type), b = Norm(name);
            if (a.Length < 3 || b.Length < 3) return false;
            return a == b || a.Contains(b) || b.Contains(a);
        }

        // "Sub-base" -> "subbase": the letters only, lower case
        private static string Norm(string s) => new string((s ?? "").ToLowerInvariant().Where(char.IsLetter).ToArray());

        private static double? Positive(double? v) => v != null && v > 0 ? v : null;

        /// <summary>"24 × 8 × 24": width × thickness × height in inches (sizes not known are left out), or null. The spaces
        /// are no-break spaces, so the table never breaks a size across two lines (a size too wide is shrunk to fit).</summary>
        internal static string InchSize(double w, double? t, double h)
        {
            var parts = new List<string>();
            if (w > 0) parts.Add(Inches(w));
            if (t != null && t > 0) parts.Add(Inches(t.Value));
            if (h > 0) parts.Add(Inches(h));
            return parts.Count == 0 ? null : string.Join(Nbsp + "×" + Nbsp, parts);
        }

        private const string Nbsp = "\u00A0";

        /// <summary>"24", "24 1/2", "3/8": inches to the nearest 1/8 (a no-break space between the whole inches and the fraction).</summary>
        internal static string Inches(double inches)
        {
            long eighths = (long)Math.Round(Math.Abs(inches) * 8);
            long whole = eighths / 8;
            int num = (int)(eighths % 8), den = 8;
            if (num == 0) return whole.ToString(CultureInfo.InvariantCulture);
            while (num % 2 == 0) { num /= 2; den /= 2; }
            return (whole > 0 ? whole.ToString(CultureInfo.InvariantCulture) + Nbsp : "") + num + "/" + den;
        }

        // "V-Sunk", "v sunk" and "V Sunk" are the same words
        private static bool Same(string a, string b)
        {
            string n(string s) => new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
            return n(a).Length > 0 && n(a) == n(b);
        }

        /// <summary>"2'0" × 0'6" × 1'0"": width × thickness × height (sizes not known are left out), or null.</summary>
        internal static string Size(double w, double h, double t)
        {
            var parts = new[] { w, t, h }.Where(v => v > 0).Select(FeetInches).ToList();
            return parts.Count == 0 ? null : string.Join(" × ", parts);
        }
    }
}
