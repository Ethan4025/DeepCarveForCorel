using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>One granite piece on a page and the granite on it (for the proof info bar and the quote).</summary>
    public sealed class PieceGranite
    {
        /// <summary>The piece's name: its role tag, its part in the stone shape builder, its name in Object Manager, or where it sits (Base, Die, Top piece...).</summary>
        public string Piece;
        /// <summary>The granite on it (the one most of its parts carry), or null when it has none yet.</summary>
        public string Granite;
        /// <summary>Width and height in inches (the piece's box on the page).</summary>
        public double Width, Height;
        internal int Id;
        internal Shape Shape;
    }

    /// <summary>
    /// Different granite per piece: finds the granite pieces of a page the way Tools\Pieces does (stone shape builder parts,
    /// shapes marked as a piece, granite shapes that are not riding on a bigger piece), names them, and puts a granite on
    /// each one chosen ("Granite per piece…"). <see cref="OnPage"/> / <see cref="Lines"/> list them for the info bar.
    /// </summary>
    public static class FillsPerPiece
    {
        /// <summary>A piece role tag another tool may set ("Die", "Base"...); read first when naming a piece.</summary>
        public const string RoleTag = "DeepCarvePieceRole";
        private const int MaxPieces = 12;

        // ------------------------------------------------------------ reading the page

        /// <summary>
        /// The granite pieces of the page, from the top of the stone down, with the granite on each. Safe to call from
        /// anywhere (reads in inches, changes nothing, never throws: an empty list when something can't be read).
        /// </summary>
        public static List<PieceGranite> OnPage(Page page)
        {
            try
            {
                if (page == null) return new List<PieceGranite>();
                Document d = null;
                try { d = page.Parent?.Parent; } catch { }
                if (d == null) { try { d = ToolKit.App?.ActiveDocument; } catch { } }
                if (d == null) return new List<PieceGranite>();
                return InInches(d, () => Read(d, page));
            }
            catch (Exception ex) { Log.Write("tools: granite per piece not read: " + ex.Message); return new List<PieceGranite>(); }
        }

        /// <summary>One line per piece, e.g. "Die: Bahama Blue", "Base: Jet Black" ("no granite yet" when it has none).
        /// For the proof info bar's piece list.</summary>
        public static List<string> Lines(Page page) =>
            OnPage(page).Select(p => p.Piece + ": " + (p.Granite ?? "no granite yet")).ToList();

        /// <summary>True when the pieces of the page do not all have the same granite (the info bar then names it per piece).</summary>
        public static bool Mixed(Page page) =>
            OnPage(page).Select(p => p.Granite).Where(g => g != null).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1;

        /// <summary>The StaticIDs of the page's granite pieces.</summary>
        internal static List<int> PieceIds(Document d, Page page)
        {
            try { return InInches(d, () => Read(d, page)).Select(p => p.Id).ToList(); }
            catch (Exception ex) { Log.Write("tools: pieces not read: " + ex.Message); return new List<int>(); }
        }

        private static T InInches<T>(Document d, Func<T> read)
        {
            var unit = d.Unit;
            try { d.Unit = cdrUnit.cdrInch; return read(); }
            finally { try { d.Unit = unit; } catch { } }
        }

        private static List<PieceGranite> Read(Document d, Page page)
        {
            var items = new List<PieceItem>();
            var shapes = new Dictionary<int, Shape>();
            int z = 0;
            foreach (Layer l in page.Layers)
            {
                try
                {
                    // the same layers Tools\Pieces reads (master layers too; the joint lines' layer has no pieces)
                    if (l.IsSpecialLayer || !l.Visible || ShapesPreview.IsPreviewLayer(l) || (!l.Master && l.Name == Pieces.JointLayerName)) continue;
                }
                catch { continue; }
                foreach (Shape s in l.Shapes)
                {
                    z--;
                    try
                    {
                        if (s.Type == cdrShapeType.cdrGuidelineShape || Pieces.IsJoint(s) || Proofs.ProofInfoBar.IsInfoBar(s)) continue;
                        var kind = KindOf(s);
                        if (kind == null) continue;
                        int id = s.StaticID;
                        if (shapes.ContainsKey(id)) continue;
                        s.GetBoundingBox(out double x, out double y, out double w, out double h);
                        items.Add(new PieceItem(id, PieceBox.FromXYWH(x, y, w, h), kind.Value, z, PieceRoles.LevelOf(s)));
                        shapes[id] = s;
                    }
                    catch (Exception ex) { Log.Write("tools: granite per piece skipped a shape: " + ex.Message); }
                }
            }
            var ids = PiecesGeometry.Classify(items);
            var list = items.Where(i => ids.Contains(i.Id)).ToList();
            // from the bottom up (then left to right) to name them by where they sit; listed from the top down
            var up = list.OrderBy(i => Math.Round(i.Box.B, 3)).ThenBy(i => i.Box.L).ToList();
            var result = new List<PieceGranite>();
            for (int k = 0; k < up.Count; k++)
            {
                var it = up[k];
                var s = shapes[it.Id];
                result.Add(new PieceGranite
                {
                    Id = it.Id, Shape = s, Width = it.Box.W, Height = it.Box.H,
                    Piece = NameOf(s) ?? Place(k, up.Count),
                    Granite = GraniteOf(s)
                });
            }
            // the same name twice (two "Vase" parts): number them
            foreach (var g in result.GroupBy(r => r.Piece, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            {
                int n = 1;
                foreach (var r in g) r.Piece = r.Piece + " " + n++;
            }
            result.Reverse();
            return result;
        }

        // what a top-level shape is for pieces: the one rule (PieceKinds); null: a stone preview
        private static PieceKind? KindOf(Shape s) => PieceKinds.KindOf(s);

        private static string NameOf(Shape s)
        {
            string Tidy(string t) => string.IsNullOrWhiteSpace(t) ? null : CultureInfo.CurrentCulture.TextInfo.ToTitleCase(t.Trim().Replace('-', ' ').Replace('_', ' '));
            var role = Tidy(ToolKit.GetTag(s, RoleTag));
            if (role != null) return role;
            var part = Tidy(ShapesBuilder.Read(s)?.Part);
            if (part != null) return part;
            try { return Tidy(s.Name); } catch { return null; }
        }

        // by where it sits, counted from the bottom
        private static string Place(int fromBottom, int count)
        {
            if (count == 1) return "Piece";
            if (fromBottom == 0) return "Base";
            if (fromBottom == count - 1) return count == 2 ? "Die" : "Top piece";
            if (count == 3) return "Die";
            return "Piece " + (count - fromBottom);
        }

        /// <summary>The granite most parts of the piece carry (finish tags without a granite don't count), or null.</summary>
        private static string GraniteOf(Shape piece)
        {
            var names = new List<string>();
            foreach (var p in FillsGranite.Parts(new[] { piece }))
            {
                var t = FillsGranite.ReadTag(p);
                if (FillsGranite.IsGranite(t)) names.Add(t.Name ?? FillsLibrary.Find(t.Key)?.Name ?? t.Key);
            }
            return names.Where(n => !string.IsNullOrWhiteSpace(n)).GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
                        .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        }

        // ------------------------------------------------------------ the tool

        /// <summary>
        /// "Granite per piece…": lists the selected pieces (or, after asking, every piece on the page) with a granite choice
        /// for each, then puts the chosen granites on as one undo step. Only the piece's own granite grays change; lettering
        /// and art riding on it are left alone.
        /// </summary>
        internal static void Run(ToolArgs a)
        {
            var doc = ToolKit.Doc;
            var page = doc.ActivePage;
            var all = OnPage(page);
            if (all.Count == 0)
                throw new ToolStop("There are no granite pieces on this page. A piece is a part of a stone from the Shape Builder, a shape with granite on it, or a shape marked with Mark as granite piece.");
            var sel = ToolKit.Selection(0);
            List<PieceGranite> pieces;
            if (sel != null && sel.Count > 0)
            {
                var ids = new HashSet<int>();
                foreach (Shape s in sel) { try { ids.Add(s.StaticID); } catch { } }
                pieces = all.Where(p => ids.Contains(p.Id)).ToList();
                if (pieces.Count == 0) throw new ToolStop("None of the selected shapes is a granite piece. Select the pieces (die, base...) or nothing at all for every piece on the page.");
            }
            else
            {
                if (!ToolDialogs.Confirm("Granite per piece", "Nothing is selected. Choose a granite for each of the " + all.Count + " pieces on this page?", "All pieces", "Cancel")) return;
                pieces = all;
            }
            if (pieces.Count > MaxPieces) throw new ToolStop("That is " + pieces.Count + " pieces. Select up to " + MaxPieces + " pieces at a time.");

            var granites = FillsLibrary.All().OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
            if (granites.Count == 0) throw new ToolStop("No granites were found in the granite library. Check the library folder on the Settings page.");
            var names = granites.Select(g => g.Name + (g.Own ? " (shop)" : "")).ToArray();
            var fields = new List<FormField>();
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                var opts = new List<string> { "Keep as is" + (p.Granite != null ? " (" + p.Granite + ")" : "") };
                opts.AddRange(names);
                fields.Add(new FormField
                {
                    Key = "p" + i, Kind = "choice", Options = opts.ToArray(), Value = 0,
                    Label = p.Piece + "  (" + ToolDialogs.Num(Math.Round(p.Width, 2)) + " × " + ToolDialogs.Num(Math.Round(p.Height, 2)) + " in)"
                });
            }
            var r = ToolDialogs.Form("Granite per piece", "Pick the granite for each piece. The info bar lists the granite per piece.", fields.ToArray());
            if (r == null) return;
            var plan = new List<(PieceGranite P, Granite G)>();
            for (int i = 0; i < pieces.Count; i++)
            {
                int k = r.TryGetValue("p" + i, out var v) && v is int n ? n : 0;
                if (k > 0 && k <= granites.Count) plan.Add((pieces[i], granites[k - 1]));
            }
            if (plan.Count == 0) return;

            var lines = new List<string>();
            int locked = 0;
            bool problems = false;
            ToolKit.Run("Granite per piece", d =>
            {
                foreach (var (p, g) in plan)
                {
                    if (!FillsSpecial.Editable(p.Shape)) { locked++; problems = true; lines.Add(p.Piece + ": locked, left as it was."); continue; }
                    var res = FillsGranite.Apply(FillsGranite.Parts(new[] { p.Shape }), g);
                    problems |= res.Done == 0 || res.Missing.Count > 0 || res.Failed > 0;
                    if (res.Done > 0) lines.Add(p.Piece + ": " + g.Name + (res.Missing.Count > 0 ? " (" + res.MissingText() + ")" : ""));
                    else if (res.Missing.Count > 0) lines.Add(p.Piece + ": " + res.MissingText("left as they were"));
                    else lines.Add(p.Piece + ": no granite grays on it, left as it was.");
                }
                FillsGranite.MarkDoc(d);
            });
            Log.Write("tools: granite per piece, " + plan.Count + " pieces, " + locked + " locked");
            if (problems)
                ToolDialogs.Info("Granite per piece", string.Join("\n", lines));
        }
    }
}
