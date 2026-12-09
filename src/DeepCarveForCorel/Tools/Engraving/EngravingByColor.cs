using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// "Engraving by fill color" (DeepCarve Settings > Engraving): the shop's table of { color, engraving type }, so a
    /// shape's cut type follows its fill. Example rows: Lettering (cut) black = V sunk, Blue paint = Skin cut.
    /// One shop-wide setting (key <see cref="Key"/>, a registered SettingDef of kind "colorRules", shared through the shop
    /// folder like every other setting). A row's color is one of:
    ///   { kind: "finish", k: 0..100, name }      a shop finish (Lettering (cut) black, the Polished shade, the Steeled shade ...: kept as the finish key):
    ///                                            matches its finish shade (gray or blue: k is the finish key,
    ///                                            ToolKit.GrayK), or a shape whose granite/finish tag
    ///                                            remembers that finish (the same letters in color mode)
    ///   { kind: "paint", name, hex }             one of the Paint colors (FillsPaints.All, leaf too): matches the paint's
    ///                                            exact color (a leaf by its gradient)
    ///   { kind: "cmyk", c, m, y, k }             any CMYK color (within 1 of each value; other color models are converted)
    ///   { kind: "rgb", hex }                     any color as #RRGGBB (within 3 of each channel after converting to RGB)
    /// The first row that matches wins.
    ///
    /// HOW A COLOR-RULE TYPE IS TOLD APART FROM ONE THE USER SET
    /// A cut type the user (or a tool acting for the user: Set engraving type, outline letters, lettering presets) puts on
    /// a shape is the tag "DeepCarveEngrave" alone. When DeepCarve writes a type because of this table it writes the same
    /// tag AND the marker tag <see cref="ByTag"/> = "color". So:
    ///   - DeepCarveEngrave without the marker  = set by the user: always kept; the color rule never changes it.
    ///   - DeepCarveEngrave with the marker     = from the color rule: read again from the shape's fill every time
    ///                                            (<see cref="EngravingTypes.Of"/>), so a recolor or a changed table is
    ///                                            followed, and taken off when no row matches any more.
    ///   - no DeepCarveEngrave                  = the readers that need a cut type (lettering check, proof info bar,
    ///                                            Show engraving types, letter count) still use the color rule
    ///                                            (<see cref="EngravingTypes.Tagged"/>, LetteringPlace.CutOf), live.
    /// <see cref="EngravingTypes.Set"/> always takes the marker off: anything set through it counts as set by the user.
    /// A cut type set by the user on a group also wins over the color of the letters inside it.
    /// </summary>
    public static class EngravingByColor
    {
        public const string Key = "engraving.by-color";
        /// <summary>On a shape whose DeepCarveEngrave tag was written by this table: "color".</summary>
        public const string ByTag = "DeepCarveEngraveBy";
        private const string ByColor = "color";
        private const int MaxRows = 60;

        /// <summary>One row of the table.</summary>
        public sealed class Rule
        {
            public string Kind;      // finish, paint, cmyk, rgb
            public int K = -1, C, M, Y;
            public string Name, Hex, Type;
        }

        /// <summary>The shop finishes a row can pick, in the order the settings page lists them (names and keys from
        /// <see cref="FillsFinish"/>, the colors from <see cref="FinishShades"/>: one table each, nothing copied here).</summary>
        internal static readonly GraniteFinish[] FinishOrder =
        {
            GraniteFinish.Lettering, GraniteFinish.Polish, GraniteFinish.Frost, GraniteFinish.Dusted, GraniteFinish.Rough, GraniteFinish.Pitched, GraniteFinish.Starburst, GraniteFinish.White
        };

        /// <summary>(Name, finish key) of each finish a row can pick, in <see cref="FinishOrder"/>.</summary>
        internal static IEnumerable<(string Name, int K)> FinishGrays => FinishOrder.Select(f => (FillsFinish.Label(f), FillsFinish.K(f)));

        /// <summary>A finish row's color in words: "Polished shade", "Lettering (cut) black", "White".</summary>
        internal static string FinishColorWords(int k)
        {
            // one naming for every finish (FillsFinish.ShadeWords), so the table and the docker say the same
            return FillsFinish.FromK(k) is GraniteFinish g ? FillsFinish.ShadeWords(g) : null;
        }

        // ------------------------------------------------------------ the catalog (ToolCatalog.Load)

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = Key, Group = "Lettering", Section = "engraving", Kind = "colorRules", Unit = "", Default = 0, Min = 0, Max = 0,
                Label = "Engraving by fill color",
                Help = "Each row gives shapes of one fill color an engraving type, for example Lettering (cut) black = V sunk. " +
                       "DeepCarve uses it when it fills or paints shapes and when it checks lettering. A type set by hand with Set engraving type always wins."
            };
        }

        internal static IEnumerable<ToolDef> Tools()
        {
            yield return new ToolDef
            {
                Id = "lettering.engrave-by-color", Group = "Lettering", Section = "Engraving", Caption = "Engraving by fill color",
                Tip = "Gives the selection (or the whole page when nothing is selected) the engraving types of the shop's color table " +
                      "(DeepCarve Settings > Engraving). Types set by hand are kept.",
                Keys = "Hold Ctrl for the whole page.",
                Run = a => ToolDialogs.Info("Engraving by fill color", ApplyNow(a.Ctrl))
            };
        }

        // ------------------------------------------------------------ the table

        private static List<Rule> _cache;
        private static string _cacheRaw;
        private static DateTime _cacheAt;

        /// <summary>The rows (cached for a moment: the readers ask once per shape).</summary>
        public static List<Rule> Rules
        {
            get
            {
                if (_cache != null && (DateTime.UtcNow - _cacheAt).TotalSeconds < 2) return _cache;
                JToken raw = null;
                try { raw = ToolSettings.Get<JToken>(Key); } catch { }
                var text = raw == null ? "" : raw.ToString(Newtonsoft.Json.Formatting.None);
                if (_cache == null || text != _cacheRaw)
                {
                    _cache = Parse(raw as JArray, out _);
                    _cacheRaw = text;
                }
                _cacheAt = DateTime.UtcNow;
                return _cache;
            }
        }

        private static void Forget() { _cache = null; _cacheRaw = null; }

        /// <summary>The rows as the settings page gets them: [{ color: {...}, label, swatch, type }].</summary>
        public static JArray RulesJson() => new JArray(Rules.Select(ToJson));

        private static JObject ToJson(Rule r)
        {
            var color = new JObject { ["kind"] = r.Kind };
            switch (r.Kind)
            {
                case "finish": color["k"] = r.K; color["name"] = r.Name; break;
                case "paint": color["name"] = r.Name; color["hex"] = r.Hex; break;
                case "cmyk": color["c"] = r.C; color["m"] = r.M; color["y"] = r.Y; color["k"] = r.K; break;
                default: color["hex"] = r.Hex; break;
            }
            return new JObject { ["color"] = color, ["label"] = Label(r), ["swatch"] = Swatch(r), ["type"] = r.Type };
        }

        /// <summary>The color in plain words: "Lettering (cut) black", "Polished shade", "Blue (paint)", "C0 M60 Y100 K0", "#1386C5".</summary>
        public static string Label(Rule r)
        {
            switch (r.Kind)
            {
                case "finish": return FinishColorWords(r.K) ?? ((string.IsNullOrEmpty(r.Name) ? "Gray" : r.Name) + " K" + r.K);
                case "paint": return r.Name + (r.Name.EndsWith(" leaf", StringComparison.OrdinalIgnoreCase) ? "" : " (paint)");
                case "cmyk": return "C" + r.C + " M" + r.M + " Y" + r.Y + " K" + r.K;
                default: return r.Hex;
            }
        }

        private static string FinishName(int k) => FinishGrays.Where(f => f.K == k).Select(f => f.Name).FirstOrDefault();

        /// <summary>A screen color for the swatch (#RRGGBB).</summary>
        private static string Swatch(Rule r)
        {
            switch (r.Kind)
            {
                case "finish": return FinishShades.HexOf(r.K).ToUpperInvariant();   // the shade in use (blue or gray)
                case "paint": return r.Hex ?? "#888888";
                case "cmyk":
                {
                    double k = r.K / 100.0;
                    int R = (int)Math.Round(255 * (1 - r.C / 100.0) * (1 - k)), G = (int)Math.Round(255 * (1 - r.M / 100.0) * (1 - k)), B = (int)Math.Round(255 * (1 - r.Y / 100.0) * (1 - k));
                    return "#" + R.ToString("X2") + G.ToString("X2") + B.ToString("X2");
                }
                default: return r.Hex;
            }
        }

        /// <summary>Reads the table; <paramref name="error"/> says what is wrong with a row (the row is left out).</summary>
        internal static List<Rule> Parse(JArray rows, out string error)
        {
            error = null;
            var list = new List<Rule>();
            if (rows == null) return list;
            int n = 0;
            foreach (var row in rows.OfType<JObject>())
            {
                n++;
                var r = ParseRow(row, out var why);
                if (r == null) { if (error == null) error = "Row " + n + ": " + why; continue; }
                list.Add(r);
            }
            return list;
        }

        private static Rule ParseRow(JObject row, out string why)
        {
            why = null;
            var type = EngravingTypes.Clean((string)row["type"]);
            if (type.Length == 0) { why = "choose an engraving type."; return null; }
            if (type.Length > 60) { why = "the engraving type is too long."; return null; }
            var c = row["color"] as JObject;
            if (c == null) { why = "choose a color."; return null; }
            var kind = ((string)c["kind"] ?? "").Trim().ToLowerInvariant();
            var r = new Rule { Kind = kind, Type = EngravingTypes.Canonical(type) };
            switch (kind)
            {
                case "finish":
                {
                    int k = Int(c["k"], -1);
                    if (k < 0 || k > 100) { why = "choose one of the finishes."; return null; }
                    r.K = k; r.Name = EngravingTypes.Clean((string)c["name"]);
                    if (r.Name.Length == 0) r.Name = FinishName(k) ?? "Gray";
                    return r;
                }
                case "paint":
                {
                    var p = FillsPaints.Find((string)c["name"]);
                    if (p == null) { why = "\"" + (string)c["name"] + "\" is not one of the paint colors."; return null; }
                    r.Name = p.Name; r.Hex = p.Hex;
                    return r;
                }
                case "cmyk":
                {
                    int C = Int(c["c"], -1), M = Int(c["m"], -1), Y = Int(c["y"], -1), K = Int(c["k"], -1);
                    if (new[] { C, M, Y, K }.Any(v => v < 0 || v > 100)) { why = "C, M, Y and K must each be from 0 to 100."; return null; }
                    r.C = C; r.M = M; r.Y = Y; r.K = K;
                    return r;
                }
                case "rgb":
                case "hex":
                {
                    var hex = NormHex((string)c["hex"]);
                    if (hex == null) { why = "type the color as #RRGGBB, for example #1386C5."; return null; }
                    r.Kind = "rgb"; r.Hex = hex;
                    return r;
                }
            }
            why = "choose a color.";
            return null;
        }

        /// <summary>Saves the table (toolSettings.set). A wrong row stops the save with a plain message.</summary>
        internal static JArray Save(JToken value)
        {
            var rows = value as JArray;
            if (value != null && value.Type == JTokenType.String)
            {
                try { rows = JArray.Parse((string)value); } catch { throw new ToolStop("Engraving by fill color could not be read."); }
            }
            if (rows == null) rows = new JArray();
            if (rows.Count > MaxRows) throw new ToolStop("Keep the color table to " + MaxRows + " rows or fewer.");
            var list = Parse(rows, out var error);
            if (error != null) throw new ToolStop("Engraving by fill color, " + error);
            // the same color twice: the first row would always win, so say so
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in list)
                if (!seen.Add(Same(r))) throw new ToolStop("Engraving by fill color: " + Label(r) + " is listed twice. Keep one row per color.");
            var json = new JArray(list.Select(r => { var o = ToJson(r); o.Remove("label"); o.Remove("swatch"); return o; }));
            ToolSettings.Put(Key, list.Count == 0 ? null : json);
            Forget();
            Log.Write("tools: engraving by fill color saved, " + list.Count + " rows");
            return RulesJson();
        }

        internal static void Reset() { ToolSettings.Put(Key, null); Forget(); }

        private static string Same(Rule r)
        {
            switch (r.Kind)
            {
                case "finish": return "k" + r.K;
                case "paint": return "p" + r.Name;
                case "cmyk": return r.C == 0 && r.M == 0 && r.Y == 0 ? "k" + r.K : "c" + r.C + "," + r.M + "," + r.Y + "," + r.K;
                default: return "h" + r.Hex;
            }
        }

        /// <summary>What the settings page needs to fill a row: the engraving types, the paint colors and the finish grays.</summary>
        internal static object Meta()
        {
            List<string> types;
            try { types = EngravingTypes.All; } catch { types = EngravingTypes.BuiltIn.ToList(); }
            return new
            {
                types,
                paints = FillsPaints.All.Select(p => new { name = p.Name, hex = p.Hex, kind = p.Kind, leaf = p.IsLeaf }).ToList(),
                // name + finish key (what a saved row keeps), and the shade in use: hex for the swatch, label "Polished shade", cmyk
                finishes = FinishGrays.Select(f => new { name = f.Name, k = f.K, hex = FinishShades.HexOf(f.K), label = FinishColorWords(f.K), cmyk = FinishShades.Of(f.K)?.Cmyk ?? ("K" + f.K) }).ToList(),
                shades = FinishShades.UseBlue ? FinishShades.Blue : FinishShades.Gray
            };
        }

        // ------------------------------------------------------------ matching a shape

        /// <summary>The engraving type the table gives this shape's fill (not a group), or null.</summary>
        public static string TypeFor(Shape s) => TypeFor(s, out _);

        /// <summary>As <see cref="TypeFor(Shape)"/>; <paramref name="known"/> false when the table or the fill could not be read.</summary>
        public static string TypeFor(Shape s, out bool known)
        {
            known = true;
            List<Rule> rules;
            try { rules = Rules; } catch { known = false; return null; }
            if (rules.Count == 0 || s == null) return null;
            try
            {
                if (s.Type == cdrShapeType.cdrGroupShape) return null;
                Fill fill = null;
                try { if (s.CanHaveFill) fill = s.Fill; } catch { }
                if (fill == null) return null;
                var ft = fill.Type;
                int gray = ToolKit.GrayK(s);
                string hit = null;
                foreach (var r in rules)
                    if (Matches(r, s, fill, ft, gray)) { hit = r.Type; break; }
                // the exclusions (several tag reads, and the page's pieces) only for a shape whose color matched a row:
                // most shapes of a big drawing stop above
                if (hit == null || Excluded(s) || IsStonePiece(s)) return null;
                return hit;
            }
            catch { known = false; return null; }
        }

        private static bool Matches(Rule r, Shape s, Fill fill, cdrFillType ft, int gray)
        {
            switch (r.Kind)
            {
                case "finish":
                    if (gray >= 0) return gray == r.K;
                    // a shape that shows granite: the finish its granite (or finish swatch) tag remembers
                    try
                    {
                        var tag = FillsGranite.ReadTag(s);
                        if (tag?.FinishValue is GraniteFinish f) return FillsFinish.K(f) == r.K;
                    }
                    catch { }
                    return false;
                case "paint":
                    try { var p = FillsPaints.ExactColor(fill); return p != null && p.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase); }
                    catch { return false; }
                case "cmyk":
                {
                    if (ft != cdrFillType.cdrUniformFill) return false;
                    if (r.C == 0 && r.M == 0 && r.Y == 0 && gray >= 0) return Math.Abs(gray - r.K) <= 1;
                    var c = fill.UniformColor;
                    if (c.Type != cdrColorType.cdrColorCMYK) { c = c.GetCopy(); c.ConvertToCMYK(); }
                    int tol = fill.UniformColor.Type == cdrColorType.cdrColorCMYK ? 1 : 2;
                    return Math.Abs(c.CMYKCyan - r.C) <= tol && Math.Abs(c.CMYKMagenta - r.M) <= tol &&
                           Math.Abs(c.CMYKYellow - r.Y) <= tol && Math.Abs(c.CMYKBlack - r.K) <= tol;
                }
                default:
                {
                    if (ft != cdrFillType.cdrUniformFill) return false;
                    var want = FillsPaints.Bytes(r.Hex);
                    // a neutral gray row (#B3B3B3 for Polished...) matches a finish by its key, as the K-only cmyk rows do:
                    // so the blue shades (since 2026-12-06) keep their cut type in a shop with such a row
                    if (want[0] == want[1] && want[1] == want[2] && gray >= 0 &&
                        Math.Abs(gray - FinishShades.KeyOfRgb(want[0], want[1], want[2])) <= 1) return true;
                    var c = fill.UniformColor;
                    if (c.Type != cdrColorType.cdrColorRGB) { c = c.GetCopy(); c.ConvertToRGB(); }
                    return Math.Abs(c.RGBRed - want[0]) <= 3 && Math.Abs(c.RGBGreen - want[1]) <= 3 && Math.Abs(c.RGBBlue - want[2]) <= 3;
                }
            }
        }

        /// <summary>Shapes the table never applies to: granite pieces and stone shapes, panels the Panels tools built, joint
        /// lines, the proof info bar, lot numbers, the parts of an outline letter, and shapes left off the plot.</summary>
        internal static bool Excluded(Shape s)
        {
            try
            {
                var piece = ToolKit.GetTag(s, Pieces.PieceTag);
                if (piece != null && piece != "0") return true;
                if (ToolKit.GetTag(s, ShapesBuilder.Tag) != null) return true;
                if (ToolKit.GetTag(s, EngravingTypes.PartTag) != null) return true;
                if (ToolKit.GetTag(s, "DeepCarveLotNumber") != null) return true;
                if (ToolKit.GetTag(s, PlotDraw.Tag) == "omit") return true;
                if (PanelsModel.IsPiece(s)) return true;
                if (Pieces.IsJoint(s)) return true;
                if (Proofs.ProofInfoBar.IsInfoBar(s)) return true;
                return false;
            }
            catch { return true; }
        }

        // ------------------------------------------------------------ granite pieces

        private static HashSet<int> _pieces;
        private static string _piecesKey;
        private static DateTime _piecesAt;

        /// <summary>True for a granite piece of the page (a die, base, vase... also one not marked by hand or built by the
        /// stone shape builder, found the way the Pieces tools find them: a granite shape not riding on a larger piece).
        /// A die given Polished must never become "Skin cut" because Polished K30 has a row. The page's pieces are worked
        /// out once and kept for two seconds (a reader asks once per shape).</summary>
        private static bool IsStonePiece(Shape s)
        {
            try
            {
                if (s.ParentGroup != null) return false;                         // pieces are top-level shapes
                if (s.Type == cdrShapeType.cdrTextShape) return false;
                var page = s.Page;
                if (page == null) return false;
                Document doc = null;
                try { doc = page.Parent.Parent; } catch { }
                if (doc == null) return false;
                var key = doc.Index + "|" + page.Index;
                if (_pieces == null || key != _piecesKey || (DateTime.UtcNow - _piecesAt).TotalSeconds >= 2)
                {
                    _pieces = Pieces.PieceIds(doc, page);
                    _piecesKey = key;
                    _piecesAt = DateTime.UtcNow;
                }
                return _pieces.Contains(s.StaticID);
            }
            catch { return false; }
        }

        // ------------------------------------------------------------ the marker

        /// <summary>True when the shape's DeepCarveEngrave tag was written by the color table (not set by the user).</summary>
        public static bool IsAuto(Shape s) => ToolKit.GetTag(s, ByTag) == ByColor;

        /// <summary>True when the shape, or a group around it, has a cut type the user set (no color marker).</summary>
        internal static bool UserTypedHereOrAbove(Shape s)
        {
            var at = s;
            for (int depth = 0; at != null && depth < 20; depth++)
            {
                var t = ToolKit.GetTag(at, EngravingTypes.Tag);
                if (!string.IsNullOrWhiteSpace(t) && !IsAuto(at)) return true;
                try { at = at.ParentGroup; } catch { at = null; }
            }
            return false;
        }

        /// <summary>
        /// Writes the table's type on these shapes (every part of a group, inside the caller's undo step): the tag
        /// DeepCarveEngrave with the marker. Parts with a type the user set (or inside a group the user typed) are left
        /// alone; a part the table typed before that no longer matches a row loses the type. Returns the parts typed.
        /// Called by the finish picker, the Paint tool and the lettering tools after they fill shapes. Never throws.
        /// </summary>
        public static int Apply(IEnumerable<Shape> shapes)
        {
            int n = 0;
            try
            {
                if (shapes == null) return 0;
                _pieces = null;                               // the caller may just have made a granite piece: read the pieces again
                var rules = Rules;
                foreach (var s in shapes.ToList())
                {
                    if (s == null) continue;
                    if (rules.Count == 0) { ClearAuto(s); continue; }
                    if (UserTypedHereOrAbove(s)) continue;
                    n += ApplyOne(s);
                }
            }
            catch (Exception ex) { Log.Write("tools: engraving by fill color not applied: " + ex.Message); }
            return n;
        }

        private static int ApplyOne(Shape s)
        {
            bool group = false;
            try { group = s.Type == cdrShapeType.cdrGroupShape; } catch { }
            if (group)
            {
                var own = ToolKit.GetTag(s, EngravingTypes.Tag);
                if (!string.IsNullOrWhiteSpace(own) && !IsAuto(s)) return 0;      // the user typed the group: it wins
                int n = 0;
                var kids = new List<Shape>();
                try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { }
                foreach (var c in kids) n += ApplyOne(c);
                return n;
            }
            var tag = ToolKit.GetTag(s, EngravingTypes.Tag);
            bool auto = IsAuto(s);
            if (!string.IsNullOrWhiteSpace(tag) && !auto) return 0;              // set by the user: kept
            var type = TypeFor(s, out bool known);
            if (!known) return 0;
            try
            {
                if (type == null) { if (auto) { ToolKit.SetTag(s, EngravingTypes.Tag, null); ToolKit.SetTag(s, ByTag, null); } return 0; }
                ToolKit.SetTag(s, EngravingTypes.Tag, type);
                ToolKit.SetTag(s, ByTag, ByColor);
                return 1;
            }
            catch { return 0; }
        }

        private static void ClearAuto(Shape s)
        {
            try
            {
                if (IsAuto(s)) { ToolKit.SetTag(s, EngravingTypes.Tag, null); ToolKit.SetTag(s, ByTag, null); }
                bool group = false;
                try { group = s.Type == cdrShapeType.cdrGroupShape; } catch { }
                if (!group) return;
                foreach (Shape c in s.Shapes) ClearAuto(c);
            }
            catch { }
        }

        /// <summary>The "Engraving by fill color" tool and the settings page's buttons: the selection, else (or with
        /// <paramref name="wholePage"/>) every shape on the active page. Returns the note to show.</summary>
        public static string ApplyNow(bool wholePage)
        {
            if (Rules.Count == 0)
                throw new ToolStop("The color table is empty. Add rows in DeepCarve Settings > Engraving > Engraving by fill color.");
            var doc = ToolKit.Doc;
            var shapes = new List<Shape>();
            ShapeRange sel = null;
            try { sel = doc.SelectionRange; } catch { }
            bool useSel = !wholePage && sel != null && sel.Count > 0;
            if (useSel) foreach (Shape s in sel) shapes.Add(s);
            else
            {
                try
                {
                    foreach (Layer l in doc.ActivePage.Layers)
                    {
                        bool skip = false;
                        try { skip = l.IsSpecialLayer || l.Master || !l.Editable; } catch { }
                        if (skip) continue;
                        foreach (Shape s in l.Shapes) shapes.Add(s);
                    }
                }
                catch (Exception ex) { Log.Write("tools: page not read for engraving by color: " + ex.Message); }
            }
            if (shapes.Count == 0) throw new ToolStop(useSel ? "Select the lettering first." : "This page is empty.");
            int typed = ToolKit.Run("Engraving by fill color", d => Apply(shapes));
            var where = useSel ? "the selection" : "this page";
            Log.Write("tools: engraving by fill color on " + where + ", " + typed + " parts typed");
            if (typed == 0)
                return "Nothing in " + where + " matches a row of the color table, or every match already has a type set by hand (kept).";
            return typed + (typed == 1 ? " part" : " parts") + " of " + where + " now have the engraving type of their fill color. Types set by hand were kept.";
        }

        // ------------------------------------------------------------ small helpers

        private static int Int(JToken t, int fallback)
        {
            if (t == null || t.Type == JTokenType.Null) return fallback;
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) return (int)Math.Round((double)t);
            return double.TryParse(((string)t ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? (int)Math.Round(d) : fallback;
        }

        private static string NormHex(string hex)
        {
            var h = (hex ?? "").Trim().TrimStart('#');
            if (h.Length == 3) h = string.Concat(h.Select(ch => new string(ch, 2)));
            if (h.Length != 6 || !int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) return null;
            return "#" + h.ToUpperInvariant();
        }
    }
}
