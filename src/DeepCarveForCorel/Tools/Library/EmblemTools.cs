using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Emblems drop-down's catalog entries (ToolCatalog adds them as "emblems"): its own drop-down on the DeepCarve
    /// Tools toolbar and in the DeepCarve menu (owner Q1, 2026-12-08: not in the Library drop-down). Round 1 (2026-12-09)
    /// added Mark as emblem and Not an emblem; round 2 (2026-12-09) Compound emblems and Uncompound emblems (owner Q7
    /// names). Round 5 (2026-12-09) added the shop's emblem paint list setting (docs\Emblem-Editor-Plan.md, section 11).
    /// </summary>
    internal static class EmblemTools
    {
        internal const string G = "Emblems";
        internal const string MarkId = "emblems.mark";
        internal const string UnmarkId = "emblems.unmark";
        internal const string CompoundId = "emblems.compound";
        internal const string UncompoundId = "emblems.uncompound";

        internal static IEnumerable<ToolDef> Tools()
        {
            // owner Q7, 2026-12-08: "Mark as emblem" / "Not an emblem"; Ctrl takes the mark off, as Mark as granite piece does
            yield return new ToolDef
            {
                Id = MarkId, Group = G, Section = "Mark", Caption = "Mark as emblem",
                Tip = "Tells DeepCarve that each selected shape or group is one emblem, so emblems can be compounded together. " +
                      "The mark is a label saved in the drawing: nothing on the drawing changes. Panels built with the Panels tools count as emblems without a mark.",
                Keys = "Hold Ctrl to take the mark off.",
                Run = a => Run(!a.Ctrl)
            };
            yield return new ToolDef
            {
                Id = UnmarkId, Group = G, Section = "Mark", Caption = "Not an emblem",
                Tip = "Takes the emblem mark off the selected shapes. Nothing on the drawing changes.",
                Run = a => Run(false)
            };
            // owner Q7, 2026-12-08: "Compound emblems" / "Uncompound emblems" (round 2, 2026-12-09)
            yield return new ToolDef
            {
                Id = CompoundId, Group = G, Section = "Compound", Caption = EmblemCompound.CompoundTitle,
                Tip = "Puts two or more emblems that touch (a cross on a rose, an emblem on a panel) together as one piece that moves as one. " +
                      "Your own emblems are kept hidden inside the piece, untouched, so Uncompound emblems gives them back exactly. One Ctrl+Z.",
                Run = a => Compound()
            };
            yield return new ToolDef
            {
                Id = UncompoundId, Group = G, Section = "Compound", Caption = EmblemCompound.UncompoundTitle,
                Tip = "Takes a compounded piece apart: the emblems come back exactly as they were, each on its own layer and in its own place. " +
                      "Each emblem takes back its old paint; to keep the piece's paint, uncompound from the DeepCarve window. One Ctrl+Z.",
                Run = a => Uncompound(false)
            };
            // shape carving (owner, 2026-12-15: "take the picture of the emblem that will be shape carved and create a heatmap to
            // sink down the areas that will be shaped"; ShapeCarve, ShapeCarvePure)
            yield return new ToolDef
            {
                Id = CarveId, Group = G, Section = "Shape carving", Caption = ShapeCarve.Title,
                Tip = "Reads the selected black-and-white emblem and makes each white area inside its black lines a carve area (Radial to start), " +
                      "then the heatmap (dark is deep) and the blast stage outlines. The 3D Proof sinks the areas by the heatmap. One Ctrl+Z.",
                Run = a => ShapeCarve.Make()
            };
            foreach (var kind in ShapeCarvePure.Forms)
            {
                var k = kind;
                yield return new ToolDef
                {
                    Id = CarveId + "-" + k, Group = G, Section = "Shape carving", Sub = "Carve form", Caption = ShapeCarvePure.Words(k),
                    Tip = FormTip(k) + " Select carve areas first; the heatmap and blast stages are made again. One Ctrl+Z.",
                    Run = a => ShapeCarve.Pick(k)
                };
            }
            yield return new ToolDef
            {
                Id = CarveId + "-flip", Group = G, Section = "Shape carving", Sub = "Carve form", Caption = "Flip deep side",
                Tip = "Turns the selected carve areas' form round: Radial and Reverse radial swap, a slope's deep side goes to the other side, " +
                      "the other end of an area along its length is deep, ripples start the other way. One Ctrl+Z.",
                Run = a => ShapeCarve.Pick(null)
            };
            yield return new ToolDef
            {
                Id = CarveId + "-remake", Group = G, Section = "Shape carving", Caption = "Remake heatmap",
                Tip = "Makes the heatmap and blast stages again from the carve areas, after you moved their nodes or deleted one. " +
                      "With nothing selected, every shape carving on the page. One Ctrl+Z.",
                Run = a => ShapeCarve.Remake()
            };
            yield return new ToolDef
            {
                Id = CarveId + "-touched", Group = G, Section = "Shape carving", Caption = "Use touched-up heatmap",
                Tip = "Select the heatmap picture after touching it up (darker is deeper): it becomes the carving's heatmap for the 3D Proof, " +
                      "and the blast stages are made again from it. One Ctrl+Z.",
                Run = a => ShapeCarve.UseTouchedUp()
            };
        }

        internal const string CarveId = "emblems.carve";

        private static string FormTip(string k)
        {
            switch (k)
            {
                case ShapeCarvePure.Radial: return "Deepest in the middle of the area, rising round to the face at its black line.";
                case ShapeCarvePure.Reverse: return "Deepest at the area's black line, rising round to the face in its middle.";
                case ShapeCarvePure.Slope: return "Deep along one side of the area, rising evenly to the face at the other side (asks which way).";
                case ShapeCarvePure.Ripples: return "Deep, then shallow, then deep again across the area (asks which way and how many ripples).";
                default: return "Deep at one end of the area, following its shape (a stem, a ribbon) and rising to the face at the other end.";
            }
        }

        /// <summary>The shop's emblem paint list (plan 9.2; round 5, 2026-12-09): the paints the DeepCarve window's Emblem
        /// tab offers first, in order. "Show every paint" adds the rest of the paint list under them.</summary>
        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = EmblemColours.ShopKey, Group = G, Section = "colors", Kind = "text", Unit = "", DefaultText = EmblemColours.DefaultShop,
                Label = "Emblem paints",
                Help = "The paints the DeepCarve window offers first for emblems and panels, in this order, split by | (for example " +
                       EmblemColours.DefaultShop + "). Names not in the paint list are skipped."
            };
            foreach (var s in ShapeCarve.Settings()) yield return s;
        }

        /// <summary>Mark as emblem (<paramref name="on"/>) or Not an emblem: checks first (nothing changes when a shape is
        /// refused), then one undo step.</summary>
        internal static void Run(bool on)
        {
            var title = on ? "Mark as emblem" : "Not an emblem";
            var sel = ToolKit.Selection(1, on ? "Select the emblems to mark first." : "Select the emblems to take the mark off first.");
            var why = ToolKit.Look(d => Emblems.Refusal(sel, on));
            if (why != null) throw new ToolStop(why);
            Emblems.MarkResult res = null;
            ToolKit.Run(title, d => { res = Emblems.Mark(sel, on); });
            var msg = Words(res, on);
            if (msg != null) ToolDialogs.Info(title, msg);
        }

        /// <summary>Compound emblems from the toolbar: the left-out emblems are named afterwards (owner Q4, 2026-12-08).</summary>
        internal static void Compound()
        {
            var msg = EmblemCompound.Compound(out bool cancelled);
            if (msg != null && !cancelled) ToolDialogs.Info(EmblemCompound.CompoundTitle, msg);
        }

        /// <summary>Uncompound emblems. The toolbar always takes back each emblem's old paint (owner Q10-1, 2026-12-08: the
        /// default; the DeepCarve window also offers "Keep the compounded paint").</summary>
        internal static void Uncompound(bool keepPiecePaint)
        {
            var sel = ToolKit.Selection(1, "Select a compounded emblem piece (made with Compound emblems) first.");
            var msg = EmblemCompound.Uncompound(sel, keepPiecePaint, out bool cancelled);
            if (msg != null && !cancelled) ToolDialogs.Info(EmblemCompound.UncompoundTitle, msg);
        }

        /// <summary>The message after marking, or null when there is nothing to say beyond the plain result.</summary>
        internal static string Words(Emblems.MarkResult r, bool on)
        {
            if (r == null) return null;
            var lines = new List<string>();
            if (r.Changed > 0)
                lines.Add(on ? ToolKit.Count(r.Changed, "emblem") + " marked. Each marked shape or group counts as one emblem."
                             : "The emblem mark was taken off " + ToolKit.Count(r.Changed, "shape") + ".");
            if (r.Already > 0)
                lines.Add(on ? ToolKit.Count(r.Already, "shape was", "shapes were") + " already marked as emblems."
                             : ToolKit.Count(r.Already, "shape was", "shapes were") + " not marked as emblems.");
            if (r.Panels > 0)
                lines.Add(on ? "A panel built with the Panels tools counts as an emblem without a mark, so it was left as it is."
                             : "A panel built with the Panels tools always counts as an emblem, so it was left as it is.");
            if (r.Sets > 0)
                lines.Add("A compounded piece was left as it is. Use Uncompound emblems to take it apart.");
            return lines.Count == 0 ? null : string.Join("\n\n", lines);
        }
    }
}
