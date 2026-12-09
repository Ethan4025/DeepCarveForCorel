using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>One kind of granite piece: its name (what the proof, info bar and quote call it) and where it sits in a stack.</summary>
    public sealed class PieceRole
    {
        /// <summary>Short id, e.g. "tablet", "base1", "cap".</summary>
        public string Key;
        /// <summary>The words shown and written in the tag, e.g. "Tablet", "First base".</summary>
        public string Name;
        /// <summary>
        /// Stacking order from the ground up (sub-base 0, first base 1 ... tablet 5, cap 6). A piece only snaps onto a piece
        /// with a lower level. -1 = not stacked (a band or an insert sits in a piece, not on it).
        /// </summary>
        public int Level;
        /// <summary>A typical front-to-back thickness (in), offered when the piece has none yet.</summary>
        public double Thickness;
        /// <summary>Other words that mean this role (read from older tags, the stone shape builder and shape names).</summary>
        public string[] Aliases = new string[0];
        public override string ToString() => Name;
    }

    /// <summary>
    /// Named piece types (roles): tablet/die, screen, cap, first/second/third base, sub-base, plinth, pedestal, wings,
    /// post, vase, bench, ledger, slant, bevel, flat marker, band, insert (and column, canopy, buttress, bench leg and
    /// sundial dial for the new shape tools). A role is kept on the shape as the "DeepCarvePieceRole" tag (the role's
    /// name, plain text) and its thickness as "DeepCarveThickness" (inches, plain number), the same tags
    /// <see cref="PieceSurvey"/> reads for the proof info bar. Snapping (<see cref="Pieces"/>) uses <see cref="LevelOf"/>:
    /// a die sits on its base, a cap on a die, never the other way round.
    ///
    /// Entry points for other features: <see cref="Get"/> (the role of a shape, set by hand or worked out),
    /// <see cref="ThicknessOf"/>, <see cref="InsertGraniteOf"/>, <see cref="All"/>, <see cref="Set"/>.
    /// </summary>
    public static class PieceRoles
    {
        /// <summary>The role's name on a shape (plain text, e.g. "First base").</summary>
        public const string RoleTag = "DeepCarvePieceRole";
        /// <summary>Front-to-back thickness of a piece in inches (plain number).</summary>
        public const string ThicknessTag = "DeepCarveThickness";
        /// <summary>On an insert/inlay: JSON {"granite": "...", "gap": 0.06, "host": staticId}.</summary>
        public const string InsertTag = "DeepCarveInsert";

        /// <summary>Every role, in the order the "Set piece type" list shows them.</summary>
        public static readonly IReadOnlyList<PieceRole> All = new List<PieceRole>
        {
            R("tablet", "Tablet", 5, 6, "die", "tablet/die", "upright", "monolith"),
            R("screen", "Screen", 5, 6),
            R("cap", "Cap", 6, 8, "cap stone", "capstone"),
            R("base1", "First base", 1, 14, "base", "bottom base"),
            R("base2", "Second base", 2, 12),
            R("base3", "Third base", 3, 10),
            R("subbase", "Sub-base", 0, 16, "sub base", "subbase", "foundation"),
            R("plinth", "Plinth", 4, 10),
            R("pedestal", "Pedestal", 4, 10),
            R("wings", "Wings", 5, 6, "wing"),
            R("post", "Post", 5, 8),
            R("vase", "Vase", 5, 6, "vase left", "vase right", "urn"),
            R("bench", "Bench", 6, 16, "bench seat", "seat"),
            R("ledger", "Ledger", 5, 4),
            R("slant", "Slant", 5, 10, "slant marker"),
            R("bevel", "Bevel", 5, 10, "bevel marker"),
            R("flat", "Flat marker", 5, 4, "flush marker", "grass marker", "flat"),
            R("band", "Band", -1, 0, "nameplate band"),
            R("insert", "Insert", -1, 1, "inlay"),
            R("column", "Column", 5, 10, "pilaster"),
            R("canopy", "Canopy", 6, 12, "pediment", "entablature"),
            R("buttress", "Buttress", 5, 6),
            R("benchleg", "Bench leg", 5, 4, "leg"),
            R("dial", "Sundial dial", 7, 1, "dial", "sundial"),
        };

        private static PieceRole R(string key, string name, int level, double thick, params string[] aliases) =>
            new PieceRole { Key = key, Name = name, Level = level, Thickness = thick, Aliases = aliases };

        /// <summary>The role with this key, name or alias (any case), or null.</summary>
        public static PieceRole Find(string words)
        {
            if (string.IsNullOrWhiteSpace(words)) return null;
            var w = words.Trim();
            foreach (var r in All)
                if (r.Key.Equals(w, StringComparison.OrdinalIgnoreCase) || r.Name.Equals(w, StringComparison.OrdinalIgnoreCase)) return r;
            foreach (var r in All)
                if (r.Aliases.Any(a => a.Equals(w, StringComparison.OrdinalIgnoreCase))) return r;
            return null;
        }

        /// <summary>The role set on the shape by hand (the role tag, or "role" in a JSON piece tag), or null.</summary>
        public static PieceRole Tagged(Shape s)
        {
            if (s == null) return null;
            var r = Find(ToolKit.GetTag(s, RoleTag));
            if (r != null) return r;
            var mark = ToolKit.GetTag(s, Pieces.PieceTag);
            if (mark != null && mark.TrimStart().StartsWith("{"))
            {
                try { var o = JObject.Parse(mark); return Find((string)(o["role"] ?? o["name"] ?? o["type"])); } catch { }
            }
            return null;
        }

        /// <summary>
        /// The role of a shape: set by hand, else worked out from the stone shape builder's part ("Die" is a tablet,
        /// "Base" a first base, "Vase left" a vase) or from the shape's name. Null when it cannot be told.
        /// </summary>
        public static PieceRole Get(Shape s)
        {
            if (s == null) return null;
            var r = Tagged(s);
            if (r != null) return r;
            try
            {
                var built = ShapesBuilder.Read(s);
                if (built != null && !built.Preview)
                {
                    var part = built.Part ?? "";
                    if (part == ShapesPart.Die) return Find("tablet");
                    if (part == ShapesPart.BasePart || part == ShapesPart.Margin) return Find("base1");
                    if (part.StartsWith("Vase", StringComparison.OrdinalIgnoreCase)) return Find("vase");
                }
            }
            catch { }
            try { return Find(s.Name); } catch { return null; }
        }

        /// <summary>The stacking level of a shape's role, or -1 when it has none (snaps onto anything, as before).</summary>
        public static int LevelOf(Shape s)
        {
            try { return Get(s)?.Level ?? -1; } catch { return -1; }
        }

        /// <summary>The thickness kept on the shape (in), or null.</summary>
        public static double? ThicknessOf(Shape s)
        {
            var t = ToolKit.GetTag(s, ThicknessTag);
            if (t != null && double.TryParse(t.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 && v < 1000) return v;
            var mark = ToolKit.GetTag(s, Pieces.PieceTag);
            if (mark != null && mark.TrimStart().StartsWith("{"))
            {
                try
                {
                    var o = JObject.Parse(mark);
                    var n = o["thickness"] ?? o["thick"];
                    if (n != null && (n.Type == JTokenType.Float || n.Type == JTokenType.Integer) && (double)n > 0) return (double)n;
                }
                catch { }
            }
            return null;
        }

        /// <summary>The granite named for an insert/inlay (for the quote line), or null.</summary>
        public static string InsertGraniteOf(Shape s)
        {
            var t = ToolKit.GetTag(s, InsertTag);
            if (string.IsNullOrEmpty(t)) return null;
            try { var g = (string)JObject.Parse(t)["granite"]; return string.IsNullOrWhiteSpace(g) ? null : g.Trim(); } catch { return null; }
        }

        /// <summary>
        /// Gives a shape a role (null clears it) and a thickness (null or 0 leaves it as it is). A stacked role also marks the
        /// shape as a granite piece (piece tag "1"), so it snaps; a band or insert is left to ride on its stone.
        /// </summary>
        public static void Set(Shape s, PieceRole role, double? thickness)
        {
            if (role == null)
            {
                ToolKit.SetTag(s, RoleTag, null);
                return;
            }
            ToolKit.SetTag(s, RoleTag, role.Name);
            if (thickness.HasValue && thickness.Value > 0)
                ToolKit.SetTag(s, ThicknessTag, Math.Round(thickness.Value, 4).ToString("0.####", CultureInfo.InvariantCulture));
            var mark = ToolKit.GetTag(s, Pieces.PieceTag);
            if (role.Level >= 0 && mark != "1" && (mark == null || !mark.TrimStart().StartsWith("{"))) ToolKit.SetTag(s, Pieces.PieceTag, "1");
        }

        /// <summary>True when a piece of <paramref name="upper"/>'s level may sit on a piece of <paramref name="lower"/>'s
        /// level. Unknown levels (-1) allow it, as before roles existed.</summary>
        public static bool MaySitOn(int upper, int lower) => upper < 0 || lower < 0 || lower < upper;

        // ------------------------------------------------------------------ the tool

        /// <summary>
        /// False for shapes that are never a granite piece: text, joint lines, guidelines, shapes on the Setting notes layer,
        /// moldings, and anything a tool marked "not a piece" (piece tag "0": bands, band boxes, 3-D views, recess lines).
        /// </summary>
        internal static bool CanHaveRole(Shape s)
        {
            try
            {
                var t = s.Type;
                if (t == cdrShapeType.cdrTextShape || t == cdrShapeType.cdrGuidelineShape) return false;
                if (Pieces.IsJoint(s)) return false;
                if (ToolKit.GetTag(s, Pieces.PieceTag) == "0") return false;
                if (!string.IsNullOrEmpty(ToolKit.GetTag(s, ShapesMoldings.Tag))) return false;
                try { if (string.Equals(s.Layer?.Name, ShapesDraw.NotesLayerName, StringComparison.OrdinalIgnoreCase)) return false; } catch { }
                return true;
            }
            catch { return false; }
        }

        /// <summary>"Set piece type…": gives the selected shapes a role and a thickness. Ctrl clears the role.</summary>
        internal static void SetTool(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the granite piece first.");
            var shapes = new List<Shape>();
            bool sawText = false;
            foreach (Shape s in sel)
            {
                try
                {
                    if (s.Type == cdrShapeType.cdrTextShape) { sawText = true; continue; }
                    if (!CanHaveRole(s)) continue;
                    shapes.Add(s);
                }
                catch { }
            }
            if (shapes.Count == 0)
                throw new ToolStop(sawText ? "Select the granite piece, not lettering."
                    : "Select the granite piece first. Joint lines, guidelines, setting notes, bands, moldings and isometric views have no piece type.");

            if (a.Ctrl)
            {
                ToolKit.Run("Clear piece type", d => { foreach (var s in shapes) { try { Set(s, null, null); } catch { } } });
                return;
            }

            var now = Get(shapes[0]);
            var names = All.Select(r => r.Name).ToArray();
            int start = now == null ? 0 : Math.Max(0, Array.IndexOf(names, now.Name));
            // the thickness already set on the piece, or 0: the chosen type's typical thickness is used then
            double thick = ThicknessOf(shapes[0]) ?? 0;
            var form = ToolDialogs.Form("Set piece type", shapes.Count == 1 ? "What is this piece?" : "What are these " + shapes.Count + " pieces?",
                new FormField { Key = "role", Label = "Piece type", Kind = "choice", Options = names, Value = start,
                                Help = "A piece snaps onto the piece below it in this order: sub-base, bases, plinth, tablet, cap." },
                new FormField { Key = "thick", Label = "Thickness (front to back)", Kind = "length", Value = thick, Min = 0, Max = 240,
                                Help = "Used by the isometric view, the sizes on the proof and the quote. 0 keeps the thickness already set, or uses the typical thickness for the piece type." });
            if (form == null) return;
            var role = All[Math.Max(0, Math.Min(All.Count - 1, Convert.ToInt32(form["role"])))];
            double t = Convert.ToDouble(form["thick"], CultureInfo.InvariantCulture);
            int done = 0;
            ToolKit.Run("Set piece type", d =>
            {
                foreach (var s in shapes)
                {
                    try
                    {
                        double? use = t > 0 ? t : ThicknessOf(s).HasValue ? (double?)null : (role.Thickness > 0 ? role.Thickness : (double?)null);
                        Set(s, role, use); done++;
                    }
                    catch (Exception ex) { Log.Write("pieces: piece type not set: " + ex.Message); }
                }
            });
            if (done == 0) throw new ToolStop("The piece type could not be set. Is the shape on a locked layer?");
        }

        /// <summary>Checks the role list. Returns the failures (empty when all is well).</summary>
        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            Check(All.Select(r => r.Key).Distinct().Count() == All.Count, "role keys are unique");
            Check(All.Select(r => r.Name.ToLowerInvariant()).Distinct().Count() == All.Count, "role names are unique");
            Check(Find("die")?.Key == "tablet", "die means tablet");
            Check(Find("BASE")?.Key == "base1", "base means first base");
            Check(Find("Tablet")?.Level > Find("First base").Level, "a tablet sits above a base");
            Check(Find("Cap").Level > Find("Tablet").Level, "a cap sits on a tablet");
            Check(Find("Sub-base").Level < Find("First base").Level, "a sub-base is under the first base");
            Check(MaySitOn(Find("Tablet").Level, Find("Second base").Level), "a tablet may sit on a second base");
            Check(!MaySitOn(Find("First base").Level, Find("Tablet").Level), "a base never sits on a tablet");
            Check(MaySitOn(-1, 3) && MaySitOn(3, -1), "unknown levels never block snapping");
            Check(Find("nonsense") == null, "unknown words find nothing");
            // the finish shades' tables (blue and gray: order, lightness, recognition) ride along here, as the build check
            // runs this self-test (tools\check-build.ps1 has no FinishShades entry of its own)
            fails.AddRange(FinishShades.SelfTest().Select(x => "finish shades: " + x));
            return fails;
        }
    }
}
