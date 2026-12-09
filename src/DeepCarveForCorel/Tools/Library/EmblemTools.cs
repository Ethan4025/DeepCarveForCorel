using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The Emblems drop-down's catalog entries (ToolCatalog adds them as "emblems"): its own drop-down on the DeepCarve
    /// Tools toolbar and in the DeepCarve menu (owner Q1, 2026-12-08: not in the Library drop-down). Round 1 (2026-12-09)
    /// has Mark as emblem and Not an emblem; Compound emblems and Uncompound emblems (owner Q7 names) come in round 2,
    /// and the shop's emblem paint list setting in round 5 (docs\Emblem-Editor-Plan.md, section 11).
    /// </summary>
    internal static class EmblemTools
    {
        internal const string G = "Emblems";
        internal const string MarkId = "emblems.mark";
        internal const string UnmarkId = "emblems.unmark";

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
        }

        /// <summary>No settings yet: the shop's emblem paint list ("emblems.paints") comes in round 5.</summary>
        internal static IEnumerable<SettingDef> Settings()
        {
            yield break;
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
