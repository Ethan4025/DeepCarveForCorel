using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.ShapeBuilder;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Resize template (Library): the user types the new width and height of the main piece (the largest granite piece) and
    /// the whole template follows the rules of <see cref="TemplateScale"/> in one undo step (owner, 2026-12-09):
    /// other pieces take the new width but keep their height and stay touching; lettering and panels keep their size and
    /// only move; emblems keep their size when the stone gets smaller and grow with it when it gets larger; other art
    /// (borders, bands, lines) is stretched and the note says to check it. Stones from the Shape Builder are refused: their
    /// size is changed there. Open to everyone (it changes the drawing, not the shop library).
    /// </summary>
    internal static class LibraryResize
    {
        internal const string Title = "Resize template";
        internal const string NeedTemplate = "Select a placed template (any part of it), or the granite pieces of a stone, first.";
        internal const string FromShapeBuilder = "This stone came from the Shape Builder: change its size there.";

        /// <summary>What a shape on the template is, for the sizing rules.</summary>
        internal enum Role { Piece, Lettering, Panel, Emblem, Art }

        /// <summary>The template as it was read: every top shape with its role and box, and the main piece.</summary>
        internal sealed class Plan
        {
            public readonly List<(Shape Shape, Role Role, TemplateScale.Box Box)> Parts = new List<(Shape, Role, TemplateScale.Box)>();
            public int Main = -1;
            public TemplateScale.Box MainBox => Parts[Main].Box;
            public bool ShapeBuilder;
        }

        internal static void Run(ToolArgs a)
        {
            var plan = Gather();
            var m = plan.MainBox;
            if (LibraryTools.FromPage(a))
            {
                // the Library tab's width and height (round 3)
                double pw = LibraryTools.Number(a, "w") ?? 0, ph = LibraryTools.Number(a, "h") ?? 0;
                if (pw < 0.5 || pw > 400 || ph < 0.5 || ph > 400)
                    throw new ToolStop("Type a width and height from 0.5 to 400 in. The main piece is now " + Inches(m.W) + " x " + Inches(m.H) + ".");
                LibraryTools.Done(a, Title, Apply(plan, pw, ph));
                return;
            }
            var r = ToolDialogs.Form(Title,
                "The new size of the main piece (now " + Inches(m.W) + " x " + Inches(m.H) + "). Other pieces take the new width and keep " +
                "their height. Lettering and panels keep their size. Emblems keep their size on a smaller stone and grow on a larger one.",
                new FormField { Key = "w", Label = "Width", Kind = "length", Value = Math.Round(m.W, 3), Unit = "in", Min = 0.5, Max = 400 },
                new FormField { Key = "h", Label = "Height", Kind = "length", Value = Math.Round(m.H, 3), Unit = "in", Min = 0.5, Max = 400 });
            if (r == null) return;
            double w = Convert.ToDouble(r["w"], System.Globalization.CultureInfo.InvariantCulture);
            double h = Convert.ToDouble(r["h"], System.Globalization.CultureInfo.InvariantCulture);
            ToolDialogs.Info(Title, Apply(plan, w, h));
        }

        /// <summary>Resizes the template in the selection to a main piece of <paramref name="w"/> x <paramref name="h"/> and returns the note (the Library tab, round 3).</summary>
        internal static string Resize(double w, double h) => Apply(Gather(), w, h);

        // ------------------------------------------------------------------ reading the template (no changes)

        /// <summary>
        /// The template the selection belongs to: when a selected shape carries the library tag, every shape on the page
        /// with the same placing plus everything else whose middle lies on one of its pieces (lettering typed in later, an
        /// emblem placed on its own); otherwise the selected shapes and everything whose middle lies on a selected granite piece.
        /// Joint lines are left out (they are drawn again afterwards).
        /// </summary>
        internal static Plan Gather()
        {
            var sel = ToolKit.Selection(1, NeedTemplate);
            var plan = ToolKit.Look(d => Read(d, sel));
            if (plan.ShapeBuilder) throw new ToolStop(FromShapeBuilder);
            if (plan.Main < 0) throw new ToolStop(NeedTemplate);
            return plan;
        }

        private static Plan Read(Document d, ShapeRange sel)
        {
            var picked = FillsActions.List(sel);
            var page = d.ActivePage;
            var all = FillsGranite.PageShapes(page).Where(s => !Pieces.IsJoint(s)).ToList();
            var places = new HashSet<string>(picked.Select(PlaceOf).Where(p => p != null));
            List<Shape> tops;
            if (places.Count > 0)
            {
                tops = all.Where(s => places.Contains(PlaceOf(s) ?? "")).ToList();
                // also what the user added on the stone after placing it: the names and dates typed in, an emblem placed on
                // its own. Everything whose middle lies on one of the template's pieces comes along, except the pieces of
                // another stone and the parts of another placed template (review fix; owner, 2026-12-09)
                var boxes = tops.Where(IsPiece).Select(BoxOf).ToList();
                foreach (var s in all)
                {
                    if (tops.Contains(s) || IsPiece(s) || OtherTemplate(s, places)) continue;
                    var b = BoxOf(s);
                    if (boxes.Any(p => p.Holds(b.CX, b.CY))) tops.Add(s);
                }
            }
            else
            {
                tops = picked.Where(s => !Pieces.IsJoint(s)).ToList();
                var boxes = tops.Where(IsPiece).Select(BoxOf).ToList();
                foreach (var s in all)
                {
                    if (tops.Contains(s)) continue;
                    var b = BoxOf(s);
                    if (boxes.Any(p => p.Holds(b.CX, b.CY))) tops.Add(s);
                }
            }

            var plan = new Plan();
            double best = -1;
            foreach (var s in tops)
            {
                if (IsShapeBuilder(s)) plan.ShapeBuilder = true;
                var role = RoleOf(s);
                var box = BoxOf(s);
                if (box.W <= 1e-6 && box.H <= 1e-6) continue;
                plan.Parts.Add((s, role, box));
                if (role == Role.Piece && box.W * box.H > best) { best = box.W * box.H; plan.Main = plan.Parts.Count - 1; }
            }
            return plan;
        }

        private static string PlaceOf(Shape s) => LibraryPlacedTag.FromJson(ToolKit.GetTag(s, LibraryPlacedTag.TagName))?.Place;

        // a part of another placed monument template (an emblem placed on its own is not one: it rides on the stone)
        private static bool OtherTemplate(Shape s, HashSet<string> places)
        {
            var t = LibraryPlacedTag.FromJson(ToolKit.GetTag(s, LibraryPlacedTag.TagName));
            return t != null && t.Kind != LibraryItem.Emblem && !places.Contains(t.Place ?? "");
        }

        private static bool IsPiece(Shape s)
        {
            PieceKind? k = null;
            try { k = PieceKinds.KindOf(s); } catch { }
            return k == PieceKind.Marked || k == PieceKind.Builder || k == PieceKind.Granite;
        }

        private static bool IsShapeBuilder(Shape s)
        {
            PieceKind? k = null;
            try { k = PieceKinds.KindOf(s); } catch { }
            if (k == PieceKind.Builder) return true;
            return LibrarySave.Walk(s, 0).Any(x => ToolKit.GetTag(x, SbDraw.Tag) != null);
        }

        /// <summary>The sizing role of a top shape: a granite piece, lettering, a panel, an emblem, or other art.</summary>
        internal static Role RoleOf(Shape s)
        {
            if (IsPiece(s)) return Role.Piece;
            if (LibraryEmblems.IsEmblem(s)) return Role.Emblem;
            if (ToolKit.GetTag(s, PanelsBuilder.Tag) != null || ToolKit.GetTag(s, PanelUnit.IdTag) != null) return Role.Panel;
            if (IsLettering(s)) return Role.Lettering;
            return Role.Art;
        }

        private static readonly string[] LetterTags =
        {
            LetteringRoles.RoleTag, LetteringStyleTools.GroupTag, LetteringPresets.StyleTag, StonePage.LotTag,
            InscriptionPlace.OrderTag, MonuCadDraw.WordsTag
        };

        // text, a shape the lettering tools tagged, a Monu-Cad lettering block, or a group of text only
        private static bool IsLettering(Shape s)
        {
            if (ToolKit.IsText(s)) return true;
            if (LetterTags.Any(t => ToolKit.GetTag(s, t) != null)) return true;
            if (ToolKit.GetTag(s, MonuCadDraw.SourceTag) != null)
            {
                string name = null;
                try { name = s.Name; } catch { }
                if ((name ?? "").StartsWith("Lettering", StringComparison.OrdinalIgnoreCase)) return true;
            }
            if (!ToolKit.IsGroup(s)) return false;
            var leaves = LibrarySave.Walk(s, 0).Where(x => !ToolKit.IsGroup(x)).ToList();
            return leaves.Count > 0 && leaves.All(ToolKit.IsText);
        }

        private static TemplateScale.Box BoxOf(Shape s)
        {
            try
            {
                s.GetBoundingBox(out double x, out double y, out double w, out double h);
                return new TemplateScale.Box(x, y, w, h);
            }
            catch { return new TemplateScale.Box(); }
        }

        // ------------------------------------------------------------------ the change (one undo step)

        private static string Apply(Plan plan, double w, double h)
        {
            if (!(w > 0.01) || !(h > 0.01)) throw new ToolStop("Type a width and a height bigger than 0.");
            var oldMain = plan.MainBox;
            var newMain = TemplateScale.Main(oldMain, w, h);
            double sx = newMain.W / oldMain.W, sy = newMain.H / oldMain.H;
            double ef = TemplateScale.EmblemFactor(sx, sy);
            var pieces = plan.Parts.Where(p => p.Role == Role.Piece).ToList();
            // the new box of each piece first, so the shapes on them can follow their own piece
            var newBoxes = new Dictionary<Shape, TemplateScale.Box>();
            for (int i = 0; i < plan.Parts.Count; i++)
            {
                var p = plan.Parts[i];
                if (p.Role != Role.Piece) continue;
                newBoxes[p.Shape] = i == plan.Main ? newMain : TemplateScale.Piece(oldMain, newMain, p.Box);
            }

            var outside = new List<string>();
            int letters = 0, emblems = 0, art = 0, panels = 0;
            Pieces.RunQuiet(Title, d =>
            {
                var tops = plan.Parts.Select(p => p.Shape).ToList();
                var locked = FillsGranite.UnlockAll(tops);
                try
                {
                    foreach (var p in plan.Parts)
                    {
                        if (p.Role == Role.Piece)
                        {
                            var nb = newBoxes[p.Shape];
                            p.Shape.SetSizeEx(p.Box.CX, p.Box.CY, nb.W, nb.H);
                            p.Shape.Move(nb.CX - p.Box.CX, nb.CY - p.Box.CY);
                            continue;
                        }
                        // the piece it rides on (the smallest that holds its middle), else the main piece
                        var host = pieces.Where(q => q.Box.Holds(p.Box.CX, p.Box.CY)).OrderBy(q => q.Box.W * q.Box.H).Select(q => (Shape)q.Shape).FirstOrDefault();
                        var oldHost = host != null ? pieces.First(q => q.Shape == host).Box : oldMain;
                        var newHost = host != null ? newBoxes[host] : newMain;
                        var c = TemplateScale.Move(oldHost, newHost, p.Box.CX, p.Box.CY);
                        double nw = p.Box.W, nh = p.Box.H;
                        if (p.Role == Role.Emblem) { nw *= ef; nh *= ef; emblems++; }
                        else if (p.Role == Role.Art)
                        {
                            nw *= oldHost.W > 1e-9 ? newHost.W / oldHost.W : 1;
                            nh *= oldHost.H > 1e-9 ? newHost.H / oldHost.H : 1;
                            art++;
                        }
                        else if (p.Role == Role.Panel) panels++;
                        else letters++;
                        if (Math.Abs(nw - p.Box.W) > 1e-6 || Math.Abs(nh - p.Box.H) > 1e-6) p.Shape.SetSizeEx(p.Box.CX, p.Box.CY, nw, nh);
                        p.Shape.Move(c.X - p.Box.CX, c.Y - p.Box.CY);
                        if (p.Role == Role.Lettering && TemplateScale.SticksOut(newHost, TemplateScale.Box.Around(c.X, c.Y, nw, nh)))
                            outside.Add(Words(p.Shape));
                    }
                    // the granite picture fitted to each piece's new size (a gray, pending piece stays gray)
                    FillsGranite.Refill(pieces.Select(p => (Shape)p.Shape));
                }
                finally { FillsGranite.Relock(locked); }
                try { d.ClearSelection(); LinesGeometry.Range(tops).CreateSelection(); } catch { }
            });
            ToolKit.Redraw();
            Log.Write("library: resized template " + Inches(oldMain.W) + " x " + Inches(oldMain.H) + " to " + Inches(w) + " x " + Inches(h) + ", emblems x" + ef.ToString("0.###"));

            var note = "The main piece is now " + Inches(w) + " x " + Inches(h) + ".";
            if (pieces.Count > 1) note += " " + ToolKit.Count(pieces.Count - 1, "other piece") + " took the new width and kept " + (pieces.Count == 2 ? "its" : "their") + " height.";
            if (letters + panels > 0) note += " Lettering and panels kept their size and moved with the stone.";
            if (emblems > 0)
                note += ef > 1.0001
                    ? " " + ToolKit.Count(emblems, "emblem") + " grew with the stone (" + Math.Round(ef * 100) + "%)."
                    : " " + ToolKit.Count(emblems, "emblem") + " kept " + (emblems == 1 ? "its" : "their") + " size.";
            if (art > 0) note += "\n\nOther art (borders, bands, lines) was stretched with the stone. Check the borders and bands.";
            if (outside.Count > 0) note += "\n\nThis lettering no longer fits on its piece: " + string.Join("; ", outside.Take(6)) + (outside.Count > 6 ? "; ..." : "") + ". Move it or make it smaller.";
            return note;
        }

        private static string Words(Shape s)
        {
            string t = null;
            try { if (ToolKit.IsText(s)) t = s.Text.Story.Text; } catch { }
            if (string.IsNullOrWhiteSpace(t)) t = ToolKit.GetTag(s, MonuCadDraw.WordsTag);
            if (string.IsNullOrWhiteSpace(t)) { try { t = s.Name; } catch { } }
            t = (t ?? "lettering").Replace("\r", " ").Replace("\n", " ").Trim();
            return "\"" + MonuCadDraw.Cut(t, 30) + "\"";
        }

        internal static string Inches(double v) => Math.Round(v, 2).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " in";
    }
}
