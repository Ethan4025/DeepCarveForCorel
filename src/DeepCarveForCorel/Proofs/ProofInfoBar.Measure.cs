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
        /// <summary>The pieces for the granite table (always), sizes per piece and the overall rise (setting on), and the
        /// letter counts (setting on), from the artwork (document units set to inches here).</summary>
        private static void Measure(ProofInfo info, List<Shape> art)
        {
            bool sizes = On(SizesKey, true), chars = On(CharsKey, false);
            if (art.Count == 0) return;
            Document doc = null;
            try { doc = art[0].Page.Parent.Parent; } catch { }
            if (doc == null) return;
            var unit = doc.Unit;
            try
            {
                doc.Unit = cdrUnit.cdrInch;
                var survey = PieceSurvey.Read(art, doc);
                if (survey.Pieces.Count == 0) return;
                bool many = survey.Pieces.Count > 1;
                var granites = survey.Pieces.Select(p => p.Granite).Where(g => g != null).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                var counter = chars ? Counter() : null;
                // no list numbers here (the order's pieces are numbered by item): the piece names tell them apart,
                // with "Vase 1", "Vase 2" only when two pieces share a name
                var parted = new List<Tuple<MeasuredPiece, string, string>>();     // (piece with the grid, part named, line)
                var dupes = survey.Pieces.GroupBy(p => p.Name ?? "", StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToDictionary(g => g.Key, g => 0, StringComparer.OrdinalIgnoreCase);
                foreach (var p in survey.Pieces)
                {
                    var label = p.Name ?? "Piece";
                    if (many && dupes.ContainsKey(p.Name ?? "")) label += " " + (++dupes[p.Name ?? ""]);
                    if (p.Granite != null && !info.Granites.Contains(p.Granite, StringComparer.OrdinalIgnoreCase)) info.Granites.Add(p.Granite);
                    // a Shape Builder piece carries its finish grid on its main part, several lines (read before any cleaning:
                    // the line breaks tell the item line, the faces, edges, corners and additions apart)
                    string raw = null;
                    try { raw = ToolKit.GetTag(p.Shape, DeepCarve.Corel.ShapeBuilder.SbDraw.FinishesTag); } catch { }
                    string fin = ProofInfoBarSettings.Clean(raw);
                    var mp = new MeasuredPiece { Label = label, Name = p.Name, Granite = ProofInfoBarSettings.Clean(p.Granite), W = p.Box.W, H = p.Box.H, T = p.Thickness };
                    if (raw != null) foreach (var f in Faces(raw)) parted.Add(Tuple.Create(mp, f.Key, f.Value));
                    var mine = new List<Shape> { p.Shape };
                    mine.AddRange(p.Riders);
                    mp.Engraving = EngravingOf(mine);
                    info.Measured.Add(mp);
                    if (sizes)
                    {
                        var line = label + "  " + PieceSurvey.Size(p);
                        if (granites > 1 && p.Granite != null) line += "  ·  " + p.Granite;
                        if (fin != null) line += "  ·  " + (fin.Length > 120 ? fin.Substring(0, 117).TrimEnd() + "…" : fin);
                        info.Sizes.Add(line);
                    }
                    if (counter != null)
                    {
                        int? c = null;
                        try { c = counter(p.Shape, p.Riders); } catch (Exception ex) { Log.Write("proof info: letters not counted: " + ex.Message); }
                        if (c != null && c > 0) info.Letters.Add(label + "  " + c + (c == 1 ? " letter" : " letters"));
                    }
                }
                // a grid line of a named part ("Base, Front: Polished") goes on the drawn piece of that name (the same
                // letters first, then one name holding the other); no such piece: the piece that carries the grid
                foreach (var g in parted)
                {
                    var on = g.Item1;
                    if (g.Item2 != null)
                        on = info.Measured.FirstOrDefault(m => Norm(m.Name).Length > 0 && Norm(m.Name) == Norm(g.Item2))
                             ?? info.Measured.Where(m => SamePiece(m.Name, g.Item2)).OrderBy(m => Math.Abs(Norm(m.Name).Length - Norm(g.Item2).Length)).FirstOrDefault()
                             ?? g.Item1;
                    if (!on.Faces.Any(x => Same(x, g.Item3))) on.Faces.Add(g.Item3);
                }
                if (sizes)
                {
                    var rise = survey.Rise;
                    if (rise != null) { info.Rise = PieceSurvey.FeetInches(rise.Value); info.RiseInches = rise.Value; }
                    int thick = survey.Pieces.Count(p => p.Thickness != null);
                    info.SizesLabel = thick == survey.Pieces.Count ? "Sizes · W × T × H" : thick == 0 ? "Sizes · W × H" : "Sizes · W × T × H (T where set)";
                }
            }
            finally { try { doc.Unit = unit; } catch { } }
        }

        /// <summary>The letter counter: <see cref="LetterCounter"/> (set by the lettering tools), else the lettering count itself.</summary>
        private static Func<Shape, IList<Shape>, int?> Counter() => LetterCounter ?? LetteringCount.ForPiece;

        private static string FeetInches(double inches) => PieceSurvey.FeetInches(inches);
    }
}
