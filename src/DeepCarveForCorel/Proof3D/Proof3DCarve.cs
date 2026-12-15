using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// The face designs carved into the stone in the 3D views and the AR files (owner, 2026-12-09: "can we also sink the text
    /// into or the panels (based on the type) into the model to make the text look more real?"). With each face design's
    /// picture (Proof3DArt.Capture) a MASK of the same size is made in the same temporary copy: every shape of the design is
    /// given one gray that names its cut class (gray = id * <see cref="Step"/>, no anti-aliasing), the top shape winning as in
    /// the drawing (a polish letter over its sunk panel). The page (ui\proof3d\p3-carve.js) makes the cut's height, normal and
    /// occlusion from it; the stone's mesh is never changed.
    /// The class of a shape (<see cref="Classify"/>, pure) comes from its tags: DeepCarveEngrave (old names read as the new,
    /// Sandblast sunk is V sunk), DeepCarveLook, the Panels pieces (DeepCarvePanel, DeepCarvePanelBuild, DeepCarvePanelRing),
    /// DeepCarvePaint and the emblem line paints (leaf is metal), DeepCarveFinish, then the shop gray it is filled with.
    /// The depths are ONE table (<see cref="Defaults"/>), each a Settings value (Proofs > 3D carving) the shop can change;
    /// they are monument-shop guesses for the owner to confirm (logged once a session, docs\Proof3D.md).
    /// </summary>
    internal static class Proof3DCarve
    {
        /// <summary>The mask's gray step: class id n is gray n * 17 (n = 1..15; 0 = no design). p3-carve.js STEP.</summary>
        public const int Step = 17;
        public const int MaxId = 15;
        public const string OnKey = "proof3d.carve-on";
        public const string KeyPrefix = "proof3d.carve-";

        /// <summary>One cut class: its name, the page's profile (p3-carve.js PROFILES), its default depth (inches) and words.</summary>
        internal sealed class CutClass
        {
            public string Name, Profile, Label, Types;
            public double Depth;
            /// <summary>False for a class with no depth (frost, polish): not a setting.</summary>
            public bool Setting = true;
            public string Key => KeyPrefix + Name;
        }

        /// <summary>
        /// The depths (owner to confirm, 2026-12-09): lettering 1/8 in V (shallower where a stroke is narrow: V to the centre
        /// line), a skin cut 1/16 in, a panel's hard lines 1/32 in, a sunk panel 1/4 in with a flat floor, double sinkage two
        /// steps of 1/8 in, raised lettering 1/8 in out, shape carving 3/16 in, bas-relief 1/4 in and high relief 1/2 in;
        /// frost, dusted, etching and polish are the face itself (colour only).
        /// </summary>
        public static readonly CutClass[] Defaults =
        {
            new CutClass { Name = "vcut", Profile = "v", Depth = 0.125, Label = "V-cut lettering", Types = "V sunk, Sandblast sunk, V-tooled, painted or leafed letters, lettering with no type" },
            new CutClass { Name = "ucut", Profile = "u", Depth = 0.125, Label = "U-cut lettering", Types = "U sunk" },
            new CutClass { Name = "skin", Profile = "skin", Depth = 0.0625, Label = "Skin cut", Types = "Skin cut" },
            new CutClass { Name = "line", Profile = "line", Depth = 0.03125, Label = "Hard lines", Types = "panel lines, Double outline, cutting outlines" },
            new CutClass { Name = "sunkpanel", Profile = "floor", Depth = 0.25, Label = "Sunk panel", Types = "Sunk panel, Framed panel, a Panels sunk panel" },
            new CutClass { Name = "double", Profile = "double", Depth = 0.25, Label = "Double sinkage (both steps)", Types = "Double sinkage" },
            new CutClass { Name = "surface", Profile = "flat", Depth = 0, Label = "Frost, dusted and etching", Types = "Dusted (all), frost panels and bands, etchings, finish swatches, pictures", Setting = false },
            new CutClass { Name = "polish", Profile = "keep", Depth = 0, Label = "Polish left standing", Types = "Polish letter in panel, Polished inlaid, Polished edge, Polish outline letter", Setting = false },
            new CutClass { Name = "raisedR", Profile = "roundRaised", Depth = 0.125, Label = "Round raised", Types = "Round raised" },
            new CutClass { Name = "raisedS", Profile = "squareRaised", Depth = 0.125, Label = "Square raised", Types = "Square raised, Raised panel" },
            new CutClass { Name = "shape", Profile = "shape", Depth = 0.1875, Label = "Shape carving", Types = "Shape carving" },
            new CutClass { Name = "relief", Profile = "dome", Depth = 0.25, Label = "Bas-relief", Types = "Bas-relief" },
            new CutClass { Name = "highrelief", Profile = "dome", Depth = 0.5, Label = "High relief", Types = "High relief" },
        };

        public static CutClass ClassOf(string name) => Defaults.FirstOrDefault(c => c.Name == name);

        /// <summary>A depth within 0 and 1 in (pure: the setting's value given).</summary>
        internal static double Clamp(double v, double fallback) => double.IsNaN(v) || double.IsInfinity(v) ? fallback : Math.Max(0, Math.Min(1, v));

        /// <summary>The depth of a class now (its Settings value, else the default), within 0 and 1 in.</summary>
        public static double Depth(string name)
        {
            var c = ClassOf(name);
            if (c == null) return 0;
            if (!c.Setting) return c.Depth;
            try { return Clamp(ToolSettings.Number(c.Key, c.Depth), c.Depth); } catch { return c.Depth; }
        }

        /// <summary>True when the face designs are shown carved (Settings, default on); off: exactly the flat pictures of before.</summary>
        public static bool On
        {
            get { try { return ToolSettings.Number(OnKey, 1) >= 0.5; } catch { return true; } }
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef { Key = OnKey, Group = "Proofs", Section = "proofs", Label = "Show the engraving carved in 3D", Unit = "on/off", Default = 1, Min = 0, Max = 1,
                Help = "The 3D Proof, the Shape Builder's 3D view and Export 3D show lettering and panels cut into the stone by their engraving type. Off: the designs are flat pictures." };
            foreach (var c in Defaults.Where(c => c.Setting))
                yield return new SettingDef { Key = c.Key, Group = "Proofs", Section = "proofs", Label = "3D depth: " + c.Label, Unit = "in", Default = c.Depth, Min = 0, Max = 1,
                    Help = "How deep " + c.Types + " look in 3D" + (c.Profile == "roundRaised" || c.Profile == "squareRaised" || c.Profile == "dome" ? " (how far they stand out)" : "") + ". Default " + Inch(c.Depth) + " (to confirm)." };
        }

        private static string Inch(double v) => v.ToString("0.####", CultureInfo.InvariantCulture) + " in";

        private static bool _assumed;
        /// <summary>The depths used, said once a session in the log (owner to confirm).</summary>
        internal static void LogAssumptions()
        {
            if (_assumed) return;
            _assumed = true;
            Log.Write("3d carve: depths assumed (owner to confirm): " + AssumptionText());
        }

        /// <summary>
        /// The carving settings as words for the drawing's mark (review 2026-12-09: the 3D views keep their designs until the
        /// mark changes, so turning the carving off or changing a depth must change it). Call inside ToolKit.Look.
        /// </summary>
        internal static string SettingsMark() => SettingsMarkOf(On, Depth);

        /// <summary>The carving settings' words from the switch and the depths given (pure; Proof3DSelfTest).</summary>
        internal static string SettingsMarkOf(bool on, Func<string, double> depth) => on ? "carve " + AssumptionText(depth) : "carve off";

        internal static string AssumptionText(Func<string, double> depth = null)
            => string.Join(", ", Defaults.Select(c => c.Name + " " + (c.Setting ? Inch((depth ?? Depth)(c.Name)) : "face") + " (" + c.Profile + ")"));

        // ------------------------------------------------------------------ the class of a shape (pure)

        /// <summary>What is known of one shape of a design (its own tags and those of the groups round it).</summary>
        internal sealed class Facts
        {
            /// <summary>The engraving type (EngravingTypes.Of of the outermost typed group, else the shape's own).</summary>
            public string Engrave;
            /// <summary>DeepCarveLook (Bas-relief, Laser etching ...).</summary>
            public string Look;
            /// <summary>DeepCarvePanel: "panel", "ring", "outline" or "shadow".</summary>
            public string Panel;
            /// <summary>The Panels build Type (frost, single, single-frost, double, sunk).</summary>
            public string PanelType;
            /// <summary>A ring's gray K (DeepCarvePanelRing), -1 unknown.</summary>
            public int RingK = -1;
            /// <summary>The paint or leaf type (Lithichrome paint, Gold leaf ...).</summary>
            public string Paint;
            /// <summary>A finish swatch (DeepCarveFinish).</summary>
            public string Finish;
            /// <summary>The shop finish its fill shows (Lettering, Polish, Frost, Dusted ...), or null.</summary>
            public string FillFinish;
            public bool IsText, IsBitmap;
            /// <summary>Its fill is a leaf gradient (FillsPaints.ExactColor), e.g. put on by hand from the palette.</summary>
            public bool LeafFill;
        }

        /// <summary>A shape's cut class and whether it is metal (leaf); null: left off the mask (a sunk panel's drawn shadow).</summary>
        internal static (string Cls, bool Metal)? Classify(Facts f)
        {
            if (f == null) return ("surface", false);
            if (f.Panel == PanelsBuilder.Shadow) return null;
            // leaf shine (owner 2026-12-15): leaf by its paint tag, by its leaf gradient (put on by hand), or, with no paint
            // tag, by its engraving type (Gold leaf ...)
            bool metal = FaceVectorPure.IsLeafName(f.Paint) || f.LeafFill
                || (f.Paint == null && FaceVectorPure.IsLeafName(EngravingTypes.Current((f.Engrave ?? "").Trim())));
            string Cls()
            {
                var look = EngravingTypes.Current((f.Look ?? "").Trim());
                if (Eq(look, EngravingTypes.BasRelief)) return "relief";
                if (Eq(look, EngravingTypes.HighRelief)) return "highrelief";
                if (Eq(look, EngravingTypes.LaserEtching) || Eq(look, EngravingTypes.HandEtching) || Eq(look, EngravingTypes.ColorEtching)) return "surface";
                var t = EngravingTypes.Current((f.Engrave ?? "").Trim());
                switch (Known(t))
                {
                    case EngravingTypes.VSunk: case EngravingTypes.VTooled: return "vcut";
                    case EngravingTypes.USunk: return "ucut";
                    case EngravingTypes.SkinCut: return "skin";
                    case EngravingTypes.DoubleOutline: return "line";
                    case EngravingTypes.SunkPanel: case EngravingTypes.FramedPanel: return "sunkpanel";
                    case EngravingTypes.DoubleSinkage: return "double";
                    case EngravingTypes.RoundRaised: return "raisedR";
                    case EngravingTypes.SquareRaised: case EngravingTypes.RaisedPanel: return "raisedS";
                    case EngravingTypes.ShapeCarving: return "shape";
                    case EngravingTypes.BasRelief: return "relief";
                    case EngravingTypes.HighRelief: return "highrelief";
                    case EngravingTypes.PolishInPanel: case EngravingTypes.PolishedInlaid: case EngravingTypes.PolishedEdge: case EngravingTypes.PolishOutline: return "polish";
                    case EngravingTypes.Dusted: case EngravingTypes.DustedInlaid: case EngravingTypes.DustedEdge: case EngravingTypes.OutlineDusted:
                    case EngravingTypes.DustedInPolish: case EngravingTypes.DustedOutline: case EngravingTypes.ScreenPanel:
                    case EngravingTypes.LaserEtching: case EngravingTypes.HandEtching: case EngravingTypes.ColorEtching: return "surface";
                    case EngravingTypes.GoldLeaf: case EngravingTypes.SilverLeaf: case EngravingTypes.CopperLeaf: case EngravingTypes.LithichromePaint: return "vcut";
                }
                // the Panels pieces: a sunk panel's floor, the hard (dark) lines, the frost panel and bands
                if (f.Panel == "panel") return f.PanelType == "sunk" ? "sunkpanel" : "surface";
                if (f.Panel == "outline") return f.PanelType == "sunk" ? "sunkpanel" : "line";
                if (f.Panel == "ring") return f.RingK >= 90 || f.RingK < 0 ? "line" : "surface";
                if (!string.IsNullOrWhiteSpace(f.Finish)) return "surface";
                if (f.IsBitmap) return "surface";
                // no type: lettering is V-cut, a shape filled with the lettering gray is V-cut, a painted shape is a cut, the rest
                // (frost, polish, steeled ...) is the face
                if (f.IsText) return "vcut";
                if (Eq(f.FillFinish, "Lettering")) return "vcut";
                if (!string.IsNullOrWhiteSpace(f.Paint)) return "vcut";
                if (Eq(f.FillFinish, "Polish")) return "polish";
                return "surface";
            }
            return (Cls(), metal);
        }

        private static bool Eq(string a, string b) => string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);
        private static string Known(string t) => EngravingTypes.Known.FirstOrDefault(k => Eq(k, t)) ?? t;

        /// <summary>
        /// The ids of one face's classes, in the order first met (each class, and its leaf variant, one id; at most
        /// <see cref="MaxId"/>). Review 2026-12-09: room is always kept for every class not met yet (there are fewer classes
        /// than ids), so a class always gets an id of its own and never 0 (no design); only a leaf variant met when the ids
        /// are short shares its plain class's id. Pure.
        /// </summary>
        internal sealed class Ids
        {
            public readonly List<(string Cls, bool Metal)> List = new List<(string, bool)>();
            /// <summary>The borders of the face a band wrapped round the tablet carries on across ("left", "right", "top",
            /// "bottom"): the carving puts no wall there (docs\BandBuilder-Plan.md B5 step 9, 2026-12-14). Sorted, no repeats.</summary>
            public readonly List<string> Open = new List<string>();
            /// <summary>The open borders of the bands among <paramref name="recordTags"/> (each a band record, or null) added.</summary>
            public void AddOpen(IEnumerable<string> recordTags)
            {
                foreach (var o in Tools.BandRing.OpenSides(recordTags)) if (!Open.Contains(o)) Open.Add(o);
                Open.Sort(StringComparer.Ordinal);
            }
            public int Of(string cls, bool metal)
            {
                int i = List.IndexOf((cls, metal));
                if (i >= 0) return i + 1;
                int same = List.FindIndex(x => x.Cls == cls);
                // the classes not met yet (other than this one), each kept an id
                int unmet = Defaults.Count(d => d.Name != cls && !List.Any(x => x.Cls == d.Name));
                if (List.Count + 1 + unmet <= MaxId || (same < 0 && List.Count < MaxId)) { List.Add((cls, metal)); return List.Count; }
                if (same >= 0) return same + 1;
                // an unknown class with no room (never from Classify): the face, else the first class
                int surface = List.FindIndex(x => x.Cls == "surface");
                return surface >= 0 ? surface + 1 : 1;
            }
            /// <summary>The classes for the page: { id, cls, profile, depth, metal } (depth from the depth given, e.g. <see cref="Depth"/>).</summary>
            public List<object> ForPage(Func<string, double> depth)
                => List.Select((c, i) => (object)new { id = i + 1, cls = c.Cls, profile = ClassOf(c.Cls)?.Profile ?? "flat", depth = Math.Round(depth(c.Cls), 5), metal = c.Metal }).ToList();
        }

        /// <summary>The gray of a class id in the mask (pure).</summary>
        internal static int Gray(int id) => Math.Max(0, Math.Min(255, id * Step));

        /// <summary>The tags whose change must make a face's picture and mask again (Proof3DStone's face mark).</summary>
        internal static readonly string[] MarkTags =
        {
            EngravingTypes.Tag, EngravingTypes.LookTag, EngravingTypes.PaintTag, PanelsBuilder.Tag, PanelsOptions.BuildTag,
            PanelUnit.RingTag, FillsFinishes.Tag, EmblemColours.LinePaintTag,
            // shape carving (owner 2026-12-15): a new heatmap (its file name is in its tag) or form makes the face again
            ShapeCarvePure.MapTag, ShapeCarvePure.AreaTag, ShapeCarvePure.StageTag
        };

        // ------------------------------------------------------------------ CorelDRAW: the mask in the temporary copy

        /// <summary>
        /// What went wrong while one face's mask was made, each kind said once in the log (review 2026-12-09: a tag not read, a
        /// shape that took no colour or an effect not taken apart is never swallowed).
        /// </summary>
        internal sealed class Said
        {
            private readonly string _label;
            private readonly HashSet<string> _told = new HashSet<string>();
            public Said(string label) { _label = string.IsNullOrWhiteSpace(label) ? "face" : label; }
            public void Once(string what, Exception ex = null)
            {
                if (!_told.Add(what)) return;
                Log.Write("3d carve: the " + _label + " design: " + what + (ex != null ? " (" + ex.GetType().Name + ": " + ex.Message + ")" : ""));
            }
        }

        /// <summary>The groups CorelDRAW draws for an effect of a shape (shadow, contour, blend, extrusion, bevel ...): not a
        /// shape of the design of their own (pure).</summary>
        internal static bool IsEffectGroup(cdrShapeType t)
            => t == cdrShapeType.cdrDropShadowGroupShape || t == cdrShapeType.cdrBevelGroupShape || t == cdrShapeType.cdrContourGroupShape
               || t == cdrShapeType.cdrExtrudeGroupShape || t == cdrShapeType.cdrBlendGroupShape || t == cdrShapeType.cdrCustomEffectGroupShape
               || t == cdrShapeType.cdrArtisticMediaGroupShape;

        /// <summary>The facts of one shape, from it and the groups round it (outermost first). A tag that cannot be read is
        /// said once a face (<paramref name="said"/>) and left unknown.</summary>
        internal static Facts FactsOf(Shape leaf, List<Shape> chain, Said said)
        {
            var f = new Facts();
            void Fail(string what, Exception ex) => said?.Once(what, ex);
            try
            {
                // the outermost typed group wins (EngravingTypes.Tagged), then the shape's own type
                foreach (var g in chain)
                {
                    string t = null;
                    try { t = EngravingTypes.Of(g); } catch (Exception ex) { Fail("a group's engraving type was not read", ex); }
                    if (t != null) { f.Engrave = t; break; }
                }
                if (f.Engrave == null) { try { f.Engrave = EngravingTypes.Of(leaf); } catch (Exception ex) { Fail("a shape's engraving type was not read", ex); } }
                foreach (var g in chain.Concat(new[] { leaf })) { var l = EngravingTypes.LookOf(g); if (l != null) { f.Look = l; break; } }
                f.Panel = ToolKit.GetTag(leaf, PanelsBuilder.Tag);
                var build = ToolKit.GetTag(leaf, PanelsOptions.BuildTag);
                if (!string.IsNullOrWhiteSpace(build)) { try { f.PanelType = (string)JObject.Parse(build)["Type"]; } catch (Exception ex) { Fail("a panel's style was not read", ex); } }
                var ring = PanelRingSpec.Read(ToolKit.GetTag(leaf, PanelUnit.RingTag));
                if (ring != null) f.RingK = ring.K;
                foreach (var g in new[] { leaf }.Concat(Enumerable.Reverse(chain)))
                {
                    var p = EngravingTypes.PaintOf(g);
                    if (p != null) { f.Paint = p.Type; break; }
                }
                if (f.Paint == null) { try { f.Paint = EmblemColours.LinePaintOf(leaf)?.Type; } catch (Exception ex) { Fail("a line's paint was not read", ex); } }
                try { f.LeafFill = FillsPaints.ExactColor(leaf)?.IsLeaf == true; } catch (Exception ex) { Fail("a shape's leaf fill was not read", ex); }
                try { f.Finish = FillsFinishes.Of(leaf); } catch (Exception ex) { Fail("a finish swatch was not read", ex); }
                f.IsText = ToolKit.IsText(leaf);
                try { f.IsBitmap = leaf.Type == cdrShapeType.cdrBitmapShape; } catch (Exception ex) { Fail("a shape's type was not read", ex); }
                try { f.FillFinish = FillsGranite.FinishOf(leaf, FillsGranite.ReadTag(leaf))?.ToString(); } catch (Exception ex) { Fail("a fill's finish was not read", ex); }
            }
            catch (Exception ex) { Fail("a shape's tags were not read (it is taken as the face)", ex); }
            return f;
        }

        /// <summary>
        /// Every shape to recolour (no groups: their shapes; a PowerClip: its contents, then itself), with the groups round it.
        /// An effect's own group (a shadow, contour, blend ...) is not a shape of the design: it goes to <paramref name="effects"/>
        /// (Mask takes it apart or off first), never into the list.
        /// </summary>
        private static void Leaves(Shape s, List<Shape> chain, List<(Shape Leaf, List<Shape> Chain)> into, List<Shape> effects = null, int depth = 0)
        {
            if (depth > 40) return;
            cdrShapeType type = cdrShapeType.cdrNoShape;
            try { type = s.Type; } catch { }
            if (IsEffectGroup(type)) { effects?.Add(s); return; }
            if (type == cdrShapeType.cdrGroupShape)
            {
                var kids = new List<Shape>();
                try { foreach (Shape k in s.Shapes) kids.Add(k); } catch { }
                var inner = new List<Shape>(chain) { s };
                foreach (var k in kids) Leaves(k, inner, into, effects, depth + 1);
                return;
            }
            PowerClip clip = null;
            try { clip = s.PowerClip; } catch { }
            if (clip != null)
            {
                var inner = new List<Shape>(chain) { s };
                var kids = new List<Shape>();
                try { foreach (Shape k in clip.Shapes) kids.Add(k); } catch { }
                foreach (var k in kids) Leaves(k, inner, into, effects, depth + 1);
            }
            into.Add((s, chain));
        }

        /// <summary>The sunk panels' drawn shadows in the shapes given (left off the picture when carving: the real occlusion
        /// replaces them).</summary>
        internal static List<Shape> Shadows(ShapeRange all)
        {
            var list = new List<(Shape, List<Shape>)>();
            foreach (Shape s in all) Leaves(s, new List<Shape>(), list);
            return list.Select(x => x.Item1).Where(s => ToolKit.GetTag(s, PanelsBuilder.Tag) == PanelsBuilder.Shadow).ToList();
        }

        /// <summary>Deletes the sunk panels' drawn shadows; -> how many. One that cannot be deleted is said in the log.</summary>
        internal static int DropShadows(ShapeRange all, string label)
        {
            int n = 0;
            foreach (var s in Shadows(all))
            {
                try { s.Delete(); n++; }
                catch (Exception ex) { Log.Write("3d carve: the " + (label ?? "face") + " design: a sunk panel's drawn shadow was not taken off (" + ex.GetType().Name + ": " + ex.Message + ")"); }
            }
            return n;
        }

        /// <summary>
        /// The design's effects made plain for the mask (review 2026-12-09: a contour or blend group was one shape the mask could
        /// not colour, and a drop shadow kept its own colours, read as a wrong cut). A blend's or a contour's steps are separated
        /// into shapes of their own that take the class of the shape they belong to; a drop shadow, inner shadow, extrusion,
        /// bevel or lens is cleared (it is shading, not a cut). Only in the temporary copy, after its colour picture was saved.
        /// -> the separated steps' facts, by StaticID.
        /// </summary>
        private static Dictionary<int, Facts> Unfold(Document tmp, Said said)
        {
            var inherit = new Dictionary<int, Facts>();
            var leaves = new List<(Shape Leaf, List<Shape> Chain)>();
            foreach (Shape s in tmp.ActivePage.Shapes.All()) Leaves(s, new List<Shape>(), leaves);
            int separated = 0, cleared = 0;
            foreach (var (leaf, chain) in leaves)
            {
                var effects = new List<Effect>();
                try { foreach (Effect e in leaf.Effects) effects.Add(e); } catch { }
                if (effects.Count == 0) continue;
                Facts facts = null;
                foreach (var e in effects)
                {
                    cdrEffectType t;
                    try { t = e.Type; } catch { continue; }
                    try
                    {
                        switch (t)
                        {
                            case cdrEffectType.cdrBlend:
                            case cdrEffectType.cdrContour:
                                if (facts == null) facts = FactsOf(leaf, chain, said);
                                int own = -1;
                                try { own = leaf.StaticID; } catch { }
                                foreach (Shape p in e.Separate()) Inherit(p, own, facts, inherit);
                                separated++;
                                break;
                            case cdrEffectType.cdrDropShadow:
                            case cdrEffectType.cdrInnerShadow:
                            case cdrEffectType.cdrExtrude:
                            case cdrEffectType.cdrCustomEffect:
                            case cdrEffectType.cdrLens:
                                e.Clear(); cleared++;
                                break;
                        }
                    }
                    catch (Exception ex) { said.Once("an effect (" + t + ") was not taken apart for its carving", ex); }
                }
            }
            if (separated + cleared > 0) said.Once(separated + " blend(s) or contour(s) separated and " + cleared + " shadow(s), extrusion(s) or lens(es) cleared for its carving only");
            return inherit;
        }

        // the separated steps of an effect (in groups or not) take the facts of the shape the effect belonged to
        private static void Inherit(Shape p, int own, Facts facts, Dictionary<int, Facts> into, int depth = 0)
        {
            if (depth > 20 || p == null) return;
            int id;
            try { id = p.StaticID; } catch { return; }
            if (id == own) return;
            bool group = false;
            try { group = p.Type == cdrShapeType.cdrGroupShape; } catch { }
            if (group) { try { foreach (Shape k in p.Shapes) Inherit(k, own, facts, into, depth + 1); } catch { } }
            else into[id] = facts;
        }

        /// <summary>
        /// Makes the mask in the temporary copy <paramref name="tmp"/> (after its colour picture was saved): effects taken apart
        /// (<see cref="Unfold"/>), each shape given its class's gray (fill and outline; no transparency), a picture replaced by a
        /// rectangle of the face's class (inside the same PowerClip when it was in one), a shape that takes no colour turned to
        /// curves or else left off (said in the log), a frame with no fill or outline on the design's box (x, y, w, h) so the
        /// mask covers exactly the picture's box, then saved as a PNG of pw x ph with no anti-aliasing. -> the face's classes,
        /// or throws (the caller shows the design flat).
        /// </summary>
        internal static Ids Mask(Document tmp, double x, double y, double w, double h, string file, int pw, int ph, int ppi, string label, string faceKey = null)
        {
            // the marker is emptied whatever happens (a marker left while CorelDRAW lives would be read as a crash)
            try { return MaskIn(tmp, x, y, w, h, file, pw, ph, ppi, label, faceKey); }
            finally { Proof3DSteps.Clear(); }
        }

        /// <summary>
        /// The band records (DeepCarveSunkBand) on the face's shapes: a band's strip carries its record, with the borders a
        /// wrapped band carries on across (Ids.Open; docs\BandBuilder-Plan.md B5 step 9, 2026-12-14). A tag not read is said once.
        /// </summary>
        internal static List<string> BandRecords(IEnumerable<(Shape Leaf, List<Shape> Chain)> leaves, Said said)
        {
            var list = new List<string>();
            foreach (var (leaf, _) in leaves ?? Enumerable.Empty<(Shape, List<Shape>)>())
            {
                try { var t = ToolKit.GetTag(leaf, Tools.BandModel.Tag); if (!string.IsNullOrEmpty(t)) list.Add(t); }
                catch (Exception ex) { said?.Once("a band's settings were not read (its corners are carved closed)", ex); }
            }
            return list;
        }

        private static Ids MaskIn(Document tmp, double x, double y, double w, double h, string file, int pw, int ph, int ppi, string label, string faceKey)
        {
            var said = new Said(label);
            // crash review 2026-12-09: each CorelDRAW step leaves a crash marker (Proof3DSteps); CorelDRAW closing in one turns
            // the carving off on this PC at the next start
            var key = faceKey ?? label;
            var inherit = Proof3DSteps.Step("mask-unfold", key, () => Unfold(tmp, said));
            Proof3DSteps.Mark("mask-recolour", key);
            var leaves = new List<(Shape Leaf, List<Shape> Chain)>();
            var effects = new List<Shape>();
            foreach (Shape s in tmp.ActivePage.Shapes.All()) Leaves(s, new List<Shape>(), leaves, effects);
            // an effect's group still there (not taken apart): off the mask, never in its own colours
            foreach (var e in effects)
            {
                try { e.Delete(); }
                catch (Exception ex)
                {
                    try { e.Visible = false; said.Once("an effect's group was hidden in its carving (" + TypeName(e) + ")", ex); }
                    catch (Exception ex2) { said.Once("an effect's group stays in its carving in its own colours (" + TypeName(e) + ")", ex2); }
                }
            }
            // every class first (the tags are read before any colour changes: a type the color table gives follows the fill)
            var ids = new Ids();
            ids.AddOpen(BandRecords(leaves, said));
            var plan = new List<(Shape Leaf, List<Shape> Chain, int Id, bool Bitmap)>();
            foreach (var (leaf, chain) in leaves)
            {
                Facts facts = null;
                try { if (inherit.TryGetValue(leaf.StaticID, out var inh)) facts = inh; } catch { }
                facts = facts ?? FactsOf(leaf, chain, said);
                var c = Classify(facts);
                if (c == null) { try { leaf.Delete(); } catch (Exception ex) { said.Once("a drawn shadow was not taken off its carving", ex); } continue; }
                plan.Add((leaf, chain, ids.Of(c.Value.Cls, c.Value.Metal), facts.IsBitmap));
            }
            int left = 0;
            // review 2026-12-09: the marker says "mask-curves" from the first shape made into curves on (written once, not
            // twice per shape: each write goes through to the disk); both steps turn the carving off alike
            bool curvesMarked = false;
            foreach (var (leaf, chain, id, bitmap) in plan)
            {
                var col = Gray(id, out _);
                if (bitmap) { Picture(leaf, chain, Gray(ids.Of("surface", false), out _), said); continue; }
                var why = Recolour(leaf, col);
                if (why == null) continue;
                // a shape that takes no colour (an odd kind): as curves it does; else it is left off the carving (the face)
                string why2 = "not tried";
                if (!curvesMarked) { Proof3DSteps.Mark("mask-curves", key); curvesMarked = true; }
                try { leaf.ConvertToCurves(); why2 = Recolour(leaf, col); } catch (Exception ex) { why2 = ex.GetType().Name; }
                if (why2 == null) continue;
                left++;
                said.Once("a shape (" + TypeName(leaf) + ") took no class colour (" + why + "; as curves: " + why2 + "); left off its carving");
                try { leaf.Delete(); } catch (Exception ex) { said.Once("a shape that took no class colour was not taken off its carving", ex); }
            }
            Proof3DSteps.Clear();
            if (left > 0) Log.Write("3d carve: the " + label + " design has " + left + " shape(s) left off its carving (shown as the face)");
            // the frame: the mask's box is the picture's box
            Proof3DSteps.Step("mask-export", key, () =>
            {
                var frame = tmp.ActiveLayer.CreateRectangle2(x, y, w, h);
                frame.Fill.ApplyNoFill(); frame.Outline.SetNoOutline();
                tmp.ClearSelection();
                var all = tmp.ActivePage.Shapes.All();
                all.CreateSelection();
                var f = tmp.ExportBitmap(file, cdrFilter.cdrPNG, cdrExportRange.cdrSelection, cdrImageType.cdrRGBColorImage,
                    pw, ph, ppi, ppi, cdrAntiAliasingType.cdrNoAntiAliasing, false, true, false, false,
                    cdrCompressionType.cdrCompressionNone, null, null);
                try { f.Finish(); }
                finally { Proof3DArt.Release(f); Proof3DArt.Release(all); Proof3DArt.Release(frame); }
            });
            if (!File.Exists(file)) throw new InvalidOperationException("CorelDRAW wrote no mask");
            var got = Proof3DArt.PngSize(file);
            if (got == null || Math.Abs(got[0] - pw) > 2 || Math.Abs(got[1] - ph) > 2)
                throw new InvalidOperationException("the mask is " + (got == null ? "not a PNG" : got[0] + "x" + got[1]) + ", not " + pw + "x" + ph);
            return ids;
        }

        private static string TypeName(Shape s) { try { return s.Type.ToString(); } catch { return "?"; } }

        private static Color Gray(int id, out int g)
        {
            g = Gray(id);
            var col = new Color();
            col.RGBAssign(g, g, g);
            return col;
        }

        /// <summary>
        /// A picture in the mask: a rectangle of the face's class on its box, in the picture's place (review 2026-12-09: a picture
        /// inside a PowerClip is put in the same PowerClip, so its box outside the clip does not cover the cuts round it; if it
        /// cannot be, the rectangle is cut to the PowerClip's box). The picture itself is taken off.
        /// </summary>
        private static void Picture(Shape leaf, List<Shape> chain, Color surface, Said said)
        {
            try
            {
                leaf.GetBoundingBox(out var bx, out var by, out var bw, out var bh);
                Shape container = null;
                for (int i = chain.Count - 1; i >= 0 && container == null; i--)
                {
                    try { if (chain[i].PowerClip != null) container = chain[i]; } catch { }
                }
                Shape r;
                if (container == null)
                {
                    r = leaf.Layer.CreateRectangle2(bx, by, bw, bh);
                    r.Fill.ApplyUniformFill(surface); r.Outline.SetNoOutline();
                    try { r.OrderFrontOf(leaf); } catch { }
                }
                else
                {
                    r = container.Layer.CreateRectangle2(bx, by, bw, bh);
                    r.Fill.ApplyUniformFill(surface); r.Outline.SetNoOutline();
                    bool inClip = false;
                    try { r.AddToPowerClip(container, cdrTriState.cdrFalse); inClip = true; try { r.OrderFrontOf(leaf); } catch { } }
                    catch (Exception ex) { said.Once("a picture's place was not put in its PowerClip (cut to the PowerClip's box)", ex); }
                    if (!inClip)
                    {
                        container.GetBoundingBox(out var cx, out var cy, out var cw, out var ch);
                        double l = Math.Max(bx, cx), b = Math.Max(by, cy), rr = Math.Min(bx + bw, cx + cw), t = Math.Min(by + bh, cy + ch);
                        r.Delete();
                        if (rr > l && t > b)
                        {
                            r = container.Layer.CreateRectangle2(l, b, rr - l, t - b);
                            r.Fill.ApplyUniformFill(surface); r.Outline.SetNoOutline();
                            try { r.OrderFrontOf(container); } catch { }
                        }
                    }
                }
                leaf.Delete();
            }
            catch (Exception ex)
            {
                said.Once("a picture's place was not marked in its carving (left off)", ex);
                try { leaf.Delete(); } catch { }
            }
        }

        // one shape given one uniform gray (fill if it has one, outline if it has one), with no transparency
        // -> null when done, else why not (said by the caller)
        private static string Recolour(Shape s, Color col)
        {
            try
            {
                try { s.Transparency.ApplyNoTransparency(); } catch { }
                bool any = false;
                bool canFill = false;
                try { canFill = s.CanHaveFill; } catch { }
                if (canFill)
                {
                    cdrFillType ft = cdrFillType.cdrNoFill;
                    try { ft = s.Fill.Type; } catch { }
                    if (ft != cdrFillType.cdrNoFill) { s.Fill.ApplyUniformFill(col); any = true; }
                    if (ToolKit.IsText(s)) { s.Text.Story.Fill.ApplyUniformFill(col); any = true; }
                }
                bool canLine = false;
                try { canLine = s.CanHaveOutline; } catch { }
                if (canLine)
                {
                    double width = 0;
                    try { width = s.Outline.Type == cdrOutlineType.cdrNoOutline ? 0 : s.Outline.Width; } catch { }
                    if (width > 0) { s.Outline.SetProperties(Color: col); any = true; }
                }
                // a shape with neither (no fill, no outline) draws nothing: nothing to colour, and nothing in the mask
                return any || canFill || canLine ? null : "it has no fill or outline";
            }
            catch (Exception ex) { return ex.GetType().Name + ": " + ex.Message; }
        }
    }
}
