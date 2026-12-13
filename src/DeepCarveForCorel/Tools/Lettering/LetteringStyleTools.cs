using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Lettering styles (owner answer 6, round 11, 2026-12-08; replaces the "lettering outward contour" item): the owner
    /// builds a sample in CorelDRAW (letters with granite in them, an outline around them, a bevel), Save lettering style
    /// reads it into a named style (LetterStyle, one JSON file in Documents\DeepCarve\Lettering styles), and Apply lettering
    /// style puts it on other lettering in one undo step. After the outlines are made the letters are checked: when
    /// neighboring letters ran together in the outline, the user picks Space the letters out and remake (more character
    /// spacing, up to 4 tries) or Leave it as is. Check for merged letters does the check on its own.
    ///
    /// What Apply makes, for each lettering: one group tagged DeepCarveLetteringStyle = the style's name, holding the
    /// lettering itself (still text when it was text: never converted, so its words, role tag and Letter count stay) and
    /// the outline layers made from its shape (tagged DeepCarveStylePart = "layer" or "shadow"). Running Apply again on
    /// the group takes the old layers off first. The outline shape of live text is read from a temporary copy in curves
    /// (made and removed inside the undo step), as Steeled outline does.
    /// </summary>
    internal static class LetteringStyleTools
    {
        private const string G = "Lettering";
        private const string Sec = "Styles";
        internal const string SaveId = "lettering.style-save";
        internal const string ApplyId = "lettering.style-apply";
        internal const string CheckId = "lettering.style-merge";
        /// <summary>On a group Apply lettering style made: the style's name.</summary>
        internal const string GroupTag = "DeepCarveLetteringStyle";
        /// <summary>On the shapes Apply added to a group: "layer" (an outline layer) or "shadow".</summary>
        internal const string PartTag = "DeepCarveStylePart";
        /// <summary>This PC's last applied style (asked first next time).</summary>
        private const string LastKey = "lettering.style-last";

        private const string SaveTitle = "Save lettering style", ApplyTitle = "Apply lettering style", CheckTitle = "Check for merged letters";

        internal static IEnumerable<ToolDef> Tools()
        {
            yield return new ToolDef
            {
                Id = SaveId, Group = G, Section = Sec, Caption = "Save lettering style", Run = a => Save(),
                Tip = "Select a sample you built (letters with their fill, an outline around them, a bevel) and save its look as a named lettering style. " +
                      "It says what it could not read."
            };
            yield return new ToolDef
            {
                Id = ApplyId, Group = G, Section = Sec, Caption = "Apply lettering style", Run = Apply,
                Tip = "Puts a saved lettering style on the selected lettering: the fill in the letters, the outlines around them and the bevel, as one Ctrl+Z. " +
                      "Then it checks that no letters ran together."
            };
            yield return new ToolDef
            {
                Id = CheckId, Group = G, Section = Sec, Caption = "Check for merged letters", Run = a => Check(),
                Tip = "Checks the selected lettering and its outline: did neighboring letters run together? For a lettering style it can space the letters out and remake it."
            };
            yield return new ToolDef
            {
                Id = "lettering.styles", Group = G, Section = Sec, Caption = "Lettering styles", Panel = "lettering",
                Tip = "The list of saved lettering styles on the Lettering tab: apply, rename or delete one."
            };
        }

        internal static IEnumerable<SettingDef> Settings() { yield break; }

        // ------------------------------------------------------------ the list (Lettering tab)

        internal static object List()
        {
            var styles = LetteringStyleStore.List(LetteringStyleStore.Folder(), out var bad);
            return new
            {
                styles = styles.Select(s => new
                {
                    name = s.Name,
                    about = string.Join("\n", LetteringStyleStore.Describe(s)) + (s.NotRead.Count > 0 ? "\nNot kept: " + s.NotRead.Count : ""),
                    saved = s.Saved
                }).ToList(),
                bad,
                last = ToolSettings.Text(LastKey, "")
            };
        }

        internal static object Rename(string from, string to)
        {
            try { LetteringStyleStore.Rename(LetteringStyleStore.Folder(), from, to); }
            catch (LetteringStyleStore.NameTaken ex) { throw new ToolStop(ex.Message + " Pick another name."); }
            catch (FormatException ex) { Log.Write("lettering styles: rename of " + from + " refused: " + ex.Message); throw new ToolStop("The style file of " + LetteringStyleStore.CleanName(from) + " is damaged and cannot be renamed. Save the style again from a sample."); }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException) { throw FileStop("renamed", ex); }
            Log.Write("lettering styles: renamed " + from + " to " + to);
            return List();
        }

        /// <summary>Asks first; the file goes to the Deleted folder (null when the user said no).</summary>
        internal static object Delete(string name)
        {
            var clean = LetteringStyleStore.CleanName(name) ?? throw new ToolStop("Pick a style first.");
            if (!ToolDialogs.Confirm("Delete lettering style", "Delete the lettering style " + clean + "? Its file is moved to the Deleted folder in Lettering styles, so it can be put back.", "Delete", "Cancel"))
                return null;
            try { LetteringStyleStore.Delete(LetteringStyleStore.Folder(), clean); }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException) { throw FileStop("deleted", ex); }
            Log.Write("lettering styles: deleted " + clean);
            return List();
        }

        /// <summary>A style file could not be written: plain words for the user, Windows' own words in the log only.</summary>
        private static ToolStop FileStop(string what, Exception ex)
        {
            Log.Write("lettering styles: not " + what + ": " + ex.Message);
            return new ToolStop("The style could not be " + what + ". Close the style file if it is open somewhere, then try again.");
        }

        // ------------------------------------------------------------ Save lettering style

        /// <summary>Reads the selected sample, asks the name, saves. Returns the saved name, or null when cancelled.</summary>
        internal static string Save()
        {
            var sel = ToolKit.Selection(1, "Select the sample lettering first: the letters with their fill, the outline around them and the bevel.");
            var style = ToolKit.Look(d => Read(sel));
            var folder = LetteringStyleStore.Folder();
            // round 11 review: CorelDRAW's own Bevel effect cannot be read; the user says whether the style gets the shop's
            // Chisel bevel in its place or no bevel (nothing is put in quietly)
            bool askBevel = LetteringStyleStore.HasUnreadableBevel(style);
            var readBevel = style.Bevel;
            if (askBevel) style.Bevel = null;                         // not listed as read
            var about = LetteringStyleStore.Describe(style);
            if (askBevel) style.Bevel = readBevel;
            var fields = new List<FormField> { new FormField { Key = "name", Label = "Style name", Kind = "text", Value = ToolSettings.Text(LastKey + "-saved", "") } };
            if (askBevel)
                fields.Add(new FormField { Key = "bevel", Label = "CorelDRAW Bevel effect", Kind = "choice", Options = LetteringStyleStore.BevelChoices, Value = 0 });
            var r = ToolDialogs.Form(SaveTitle, "Read from " + style.Sample + ":\n" + string.Join("\n", about.Select(l => "• " + l)) +
                (style.NotRead.Count > 0 ? "\n\nNot kept: " + style.NotRead.Count + " (listed after saving)." : ""),
                fields.ToArray());
            if (r == null) return null;
            style.Name = LetteringStyleStore.CleanName((string)r["name"]) ?? throw new ToolStop("Type a name for the style.");
            if (askBevel) LetteringStyleStore.ChooseBevel(style, r.TryGetValue("bevel", out var bv) && bv is int bi ? bi : 0);
            bool replace = false;
            if (LetteringStyleStore.Exists(folder, style.Name))
            {
                if (!ToolDialogs.Confirm(SaveTitle, "A style named " + style.Name + " is already saved. Replace it? The old one is moved to the Deleted folder in Lettering styles.", "Replace", "Cancel"))
                    return null;
                replace = true;
            }
            style.Saved = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            string file;
            try { file = LetteringStyleStore.Save(folder, style, replace); }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException) { throw FileStop("saved", ex); }
            ToolSettings.RememberText(LastKey + "-saved", style.Name);
            Log.Write("lettering styles: saved " + style.Name + " (" + style.Layers.Count + " layers, bevel " + (style.Bevel != null) + ", not read " + style.NotRead.Count + ")");
            var msg = "Saved " + style.Name + ".";
            if (style.NotRead.Count > 0) msg += "\n\nNot kept from the sample:\n" + string.Join("\n", style.NotRead.Select(n => "• " + n));
            msg += "\n\n" + file;
            ToolDialogs.Info(SaveTitle, msg);
            return style.Name;
        }

        /// <summary>A sample read into a style (no name yet). Runs inside ToolKit.Look (inches); never changes the drawing.</summary>
        internal static LetterStyle Read(ShapeRange sel)
        {
            var st = new LetterStyle();
            var notes = st.NotRead;
            var tops = TextGeometry.Each(sel).Where(s => !StonePage.Skip(s)).ToList();
            if (tops.Count == 0) throw new ToolStop("Select the sample lettering first (the proof info bar and lot numbers are not lettering).");

            // the parts: visible shapes (groups opened), not the effect groups CorelDRAW keeps for contours, bevels and shadows
            var parts = new List<Shape>();
            bool bevelGroup = false;
            foreach (var t in tops)
                foreach (var s in ToolKit.Leaves(t))
                {
                    cdrShapeType type;
                    try { type = s.Type; } catch { continue; }
                    if (type == cdrShapeType.cdrBevelGroupShape || type == cdrShapeType.cdrCustomEffectGroupShape) { bevelGroup = true; continue; }
                    if (type == cdrShapeType.cdrContourGroupShape || type == cdrShapeType.cdrExtrudeGroupShape || type == cdrShapeType.cdrDropShadowGroupShape
                        || type == cdrShapeType.cdrBlendGroupShape || type == cdrShapeType.cdrGuidelineShape) continue;
                    if (type == cdrShapeType.cdrBitmapShape) { notes.Add("A picture in the sample was left out."); continue; }
                    bool visible = true;
                    try { visible = s.Visible; } catch { }
                    if (!visible || StonePage.Skip(s)) continue;
                    if (ToolKit.GetTag(s, Pieces.PieceTag) == "1" || ToolKit.GetTag(s, PanelsBuilder.Tag) != null) { notes.Add("A granite piece or panel in the selection was left out (select only the sample lettering)."); continue; }
                    parts.Add(s);
                }

            var face = FaceIn(parts, out var why);
            if (face == null) throw new ToolStop("No lettering was found in the selection. Select the sample: text, or letters in curves, with their outline.");
            if (why != null) notes.Add(why);
            st.Sample = SampleWords(face);
            st.Fill = ReadFill(face, notes, "the letters");
            st.Pen = ReadPen(face);
            var fb = LinesGeometry.BoxOf(face);

            // shapes around the letters (an outline behind them) or inside them (on top), told apart by their sizes
            int away = 0, odd = 0, textCopies = 0, otherTexts = 0;
            bool shapeLayers = false;
            foreach (var s in parts)
            {
                if (ReferenceEquals(s, face)) continue;
                if (ToolKit.IsText(s))
                {
                    // a copy of the words with a thick outline pen behind the letters: an outline (half the pen outside)
                    var copy = TextCopyLayer(s, face, fb);
                    if (copy != null) { st.Layers.Add(copy); textCopies++; }
                    else otherTexts++;
                    continue;
                }
                LinesBox b;
                try { b = LinesGeometry.BoxOf(s); } catch { continue; }
                if (!b.Meets(fb)) { away++; continue; }
                double dl = fb.L - b.L, dr = b.R - fb.R, db = fb.B - b.B, dt = b.T - fb.T;
                double avg = (dl + dr + db + dt) / 4, spread = new[] { dl, dr, db, dt }.Max() - new[] { dl, dr, db, dt }.Min();
                double big = Math.Max(Math.Max(dr, db), 0.0001);
                // a shadow: even with the letters at the left and top, reaching past them down and right (an even outline
                // reaches the same on every side, so it is never read as one)
                if (Math.Abs(dl) <= 0.01 + 0.1 * big && Math.Abs(dt) <= 0.01 + 0.1 * big && dr > 0.005 && db > 0.005 && Math.Abs(dr - db) <= 0.25 * big
                    && Math.Min(dr, db) > 3 * Math.Max(Math.Abs(dl), Math.Abs(dt)))
                {
                    st.Shadow = new StyleShadow { Depth = Math.Round((dr + db) / 2, 4), Fill = ReadFill(s, notes, "the shadow") };
                    continue;
                }
                if (Math.Abs(avg) < 0.002) { notes.Add("A copy the same size as the letters was left out."); continue; }
                if (spread > Math.Max(0.01, 0.2 * Math.Abs(avg))) { odd++; continue; }
                st.Layers.Add(new StyleLayer
                {
                    Offset = Math.Round(avg, 4), Corners = "Round", Fill = ReadFill(s, notes, "an outline"), Pen = ReadPen(s),
                    From = avg > 0 ? "shape behind" : "shape on top"
                });
                shapeLayers = true;
            }
            if (away > 0) notes.Add(ToolKit.Count(away, "shape") + " away from the letters " + (away == 1 ? "was" : "were") + " left out.");
            if (textCopies > 0) notes.Add(ToolKit.Count(textCopies, "copy", "copies") + " of the words with a thick outline pen " + (textCopies == 1 ? "was" : "were") + " read as an outline (half the pen width outside the letters, in the pen's color).");
            if (otherTexts > 0) notes.Add(ToolKit.Count(otherTexts, "other text") + " in the sample " + (otherTexts == 1 ? "was" : "were") + " left out: only one lettering is read, and a copy of it is only read as an outline when it has a thicker outline pen than the letters.");
            if (odd > 0) notes.Add(ToolKit.Count(odd, "shape") + " over the letters " + (odd == 1 ? "is" : "are") + " not an even outline (wider on one side) and " + (odd == 1 ? "was" : "were") + " left out.");
            if (shapeLayers) notes.Add("Corner shapes of outlines drawn as shapes cannot be read; they are made round. A CorelDRAW contour keeps its own corners.");

            ReadEffects(face, st, notes);
            if (bevelGroup && st.Bevel == null)
            {
                // a marker only: Save asks whether to leave it out or use the shop's Chisel bevel (round 11 review)
                st.Bevel = new StyleBevel { From = LetteringStyleStore.UnreadableBevel };
                notes.Add(LetteringStyleStore.BevelNotRead);
            }
            st.Layers = st.Layers.Where(l => Math.Abs(l.Offset) <= LetteringStyleStore.MaxOffset).OrderByDescending(l => l.Offset).Take(LetteringStyleStore.MaxLayers).ToList();
            return st;
        }

        /// <summary>The lettering of a sample: a visible text (the first), else the add-on's outline band, Monu-Cad letters,
        /// else the curves with the most outlines (letters have many).</summary>
        private static Shape FaceIn(List<Shape> parts, out string why)
        {
            why = null;
            // the text with the thinnest outline pen: a copy of the words with a thick pen behind it is its outline
            var texts = parts.Where(ToolKit.IsText).OrderBy(PenWidth).ToList();
            if (texts.Count > 0)
            {
                if (texts.Count > 1) why = "The style was read from " + LetteringCheck.Quote(TextGeometry.Words(texts[0])) + ".";
                return texts[0];
            }
            var band = parts.FirstOrDefault(s => EngravingTypes.PartOf(s) == "band");
            if (band != null) return band;
            var words = parts.FirstOrDefault(s => MonuCadWords.Of(s) != null);
            if (words != null) return words;
            Shape best = null;
            int most = 0;
            foreach (var s in parts)
            {
                int n = 0;
                try { n = s.Type == cdrShapeType.cdrCurveShape ? s.Curve.SubPaths.Count : 0; } catch { }
                if (n > most) { most = n; best = s; }
            }
            if (best != null) why = "No text in the sample: the letters in curves were read as the lettering.";
            return best;
        }

        private static double PenWidth(Shape s)
        {
            try { var o = s.Outline; return o.Type == cdrOutlineType.cdrNoOutline ? 0 : Math.Max(0, o.Width); } catch { return 0; }
        }

        /// <summary>A text with the same words as the lettering, about the same box, and a thicker outline pen (the usual
        /// way of drawing an outline in CorelDRAW: a copy behind with a thick pen): an outline layer reaching half the pen
        /// width outside the letters, filled with the pen's color, corners from its line join. Null when it is not one.</summary>
        private static StyleLayer TextCopyLayer(Shape s, Shape face, LinesBox fb)
        {
            try
            {
                if (!ToolKit.IsText(face) || !string.Equals(TextGeometry.Words(s), TextGeometry.Words(face), StringComparison.Ordinal)) return null;
                var pen = ReadPen(s);
                if (pen == null || pen.Width <= PenWidth(face) + 0.001) return null;
                var b = LinesGeometry.BoxOf(s);
                double tol = pen.Width + 0.02;
                if (Math.Abs(b.L - fb.L) > tol || Math.Abs(b.R - fb.R) > tol || Math.Abs(b.B - fb.B) > tol || Math.Abs(b.T - fb.T) > tol) return null;
                double off = Math.Round(pen.Width / 2, 4);
                if (!(off > 0) || off > LetteringStyleStore.MaxOffset) return null;
                return new StyleLayer
                {
                    Offset = off, Corners = pen.Corners,
                    Fill = new StyleFill { Kind = "color", Color = pen.Color ?? StyleColor.Cmyk(0, 0, 0, 100) },
                    From = "copy of the words with a thick pen"
                };
            }
            catch (Exception ex) { Log.Write("lettering styles: text copy not read: " + ex.Message); return null; }
        }

        private static string SampleWords(Shape face)
        {
            if (ToolKit.IsText(face))
            {
                try
                {
                    var story = face.Text.Story;
                    return LetteringCheck.Quote(TextGeometry.Words(face)) + " (" + story.Font + ", " + ToolDialogs.Num(Math.Round(story.Size, 1)) + " pt)";
                }
                catch { return LetteringCheck.Quote(TextGeometry.Words(face)); }
            }
            return "letters in curves";
        }

        /// <summary>A shape's fill as a style fill: a library granite, a finish shade, a plain color or no fill. Other fills
        /// are kept as "left as it is" and said in <paramref name="notes"/>.</summary>
        private static StyleFill ReadFill(Shape s, List<string> notes, string what)
        {
            try
            {
                var tag = FillsGranite.ReadTag(s);
                if (FillsGranite.Shows(s, out var g, out var shown))
                {
                    var fin = tag?.FinishValue is GraniteFinish tf && FillsFinish.Fits(tf, FillsGranite.PatternFile(s)) ? tf : shown;
                    return new StyleFill { Kind = "granite", Granite = g.Key, GraniteName = g.Name, Finish = fin.ToString() };
                }
                int k = FillsGranite.ShapeK(s);
                if (FillsFinish.FromK(k) is GraniteFinish f)
                {
                    var sf = new StyleFill { Kind = "finish", Finish = f.ToString() };
                    if (FillsGranite.IsGranite(tag)) { sf.Granite = tag.Key; sf.GraniteName = tag.Name; }
                    return sf;
                }
                var type = s.Fill.Type;
                if (type == cdrFillType.cdrNoFill) return new StyleFill { Kind = "none" };
                if (type == cdrFillType.cdrUniformFill)
                {
                    var c = ColorText(s.Fill.UniformColor);
                    if (c != null) return new StyleFill { Kind = "color", Color = c };
                }
                notes.Add("The fill of " + what + " (" + FillWord(type) + ") is not a granite from the library, a finish shade or a plain color; Apply leaves that fill as it is.");
            }
            catch (Exception ex)
            {
                Log.Write("lettering styles: fill not read: " + ex.Message);
                notes.Add("The fill of " + what + " could not be read; Apply leaves that fill as it is.");
            }
            return new StyleFill { Kind = "keep" };
        }

        private static string FillWord(cdrFillType t)
        {
            switch (t)
            {
                case cdrFillType.cdrFountainFill: return "a fountain fill";
                case cdrFillType.cdrTextureFill: return "a texture fill";
                case cdrFillType.cdrPatternFill: return "a picture or pattern fill";
                case cdrFillType.cdrPostscriptFill: return "a PostScript fill";
                case cdrFillType.cdrHatchFill: return "a hatch fill";
                case cdrFillType.cdrUniformFill: return "a color that cannot be read";
                default: return "another fill";
            }
        }

        private static StylePen ReadPen(Shape s)
        {
            try
            {
                var o = s.Outline;
                if (o.Type == cdrOutlineType.cdrNoOutline || !(o.Width > 0.0001)) return null;
                var join = o.LineJoin;
                return new StylePen
                {
                    Width = Math.Round(o.Width, 4), Color = ColorText(o.Color) ?? StyleColor.Cmyk(0, 0, 0, 100), BehindFill = o.BehindFill,
                    Corners = join == cdrOutlineLineJoin.cdrOutlineRoundLineJoin ? "Round" : join == cdrOutlineLineJoin.cdrOutlineBevelLineJoin ? "Bevel" : "Square"
                };
            }
            catch { return null; }
        }

        /// <summary>CorelDRAW effects on the lettering: a contour (its steps become outline layers), an extrude bevel, a
        /// drop shadow or another effect (said, not kept).</summary>
        private static void ReadEffects(Shape face, LetterStyle st, List<string> notes)
        {
            var effects = new List<Effect>();
            try { foreach (Effect e in face.Effects) effects.Add(e); } catch { }
            foreach (var e in effects)
            {
                cdrEffectType type;
                try { type = e.Type; } catch { continue; }
                try
                {
                    switch (type)
                    {
                        case cdrEffectType.cdrContour:
                        {
                            var c = e.Contour;
                            int steps = Math.Max(1, Math.Min(LetteringStyleStore.MaxLayers, c.Steps));
                            double off = c.Offset;
                            var dir = c.Direction;
                            if (dir == cdrContourDirection.cdrContourToCenter) { notes.Add("A contour to the center cannot be kept; only outside and inside contours."); break; }
                            var corners = c.CornerType == cdrContourCornerType.cdrContourCornerRound || c.CornerType == cdrContourCornerType.cdrContourCornerMiteredRound ? "Round"
                                        : c.CornerType == cdrContourCornerType.cdrContourCornerBevel || c.CornerType == cdrContourCornerType.cdrContourCornerOffsetBevel ? "Bevel" : "Square";
                            var fill = ColorFill(c.FillColor);
                            for (int i = 1; i <= steps; i++)
                                st.Layers.Add(new StyleLayer
                                {
                                    Offset = Math.Round((dir == cdrContourDirection.cdrContourOutside ? 1 : -1) * off * i, 4), Corners = corners, Fill = fill, From = "CorelDRAW contour"
                                });
                            if (steps > 1) notes.Add("The contour has " + steps + " steps; CorelDRAW blends their colors, the style gives every step the contour's last color.");
                            break;
                        }
                        case cdrEffectType.cdrExtrude:
                        {
                            var x = e.Extrude;
                            if (!x.UseBevel) { notes.Add("An extrude without a bevel (3D depth) is not kept."); break; }
                            st.Bevel = new StyleBevel
                            {
                                Depth = Math.Round(x.BevelDepth, 4), Angle = Math.Round(x.BevelAngle, 2), Shading = ColorText(x.ShadingColor),
                                From = x.ShowBevelOnly ? "chisel bevel" : "CorelDRAW extrude"
                            };
                            // the first light (CorelDRAW's lights are indexed 1 to 3)
                            try { if (x.get_LightPresent(1)) { st.Bevel.Light = x.get_LightPosition(1).ToString(); st.Bevel.LightIntensity = x.get_LightIntensity(1); } } catch { }
                            if (!x.ShowBevelOnly) notes.Add("The extrude's depth is not kept, only its bevel.");
                            break;
                        }
                        case cdrEffectType.cdrDropShadow:
                            notes.Add("A CorelDRAW drop shadow is not kept (Apply cannot make one). A solid shadow drawn as a shape behind the letters is kept.");
                            break;
                        case cdrEffectType.cdrCustomEffect:
                        {
                            string id = null;
                            try { id = e.Custom.EffectID; } catch { }
                            if ((id ?? "").IndexOf("bevel", StringComparison.OrdinalIgnoreCase) >= 0 && st.Bevel == null)
                            {
                                st.Bevel = new StyleBevel { From = LetteringStyleStore.UnreadableBevel };   // Save asks (round 11 review)
                                notes.Add(LetteringStyleStore.BevelNotRead);
                            }
                            else notes.Add("A CorelDRAW effect (" + (id ?? "custom") + ") is not kept.");
                            break;
                        }
                        case cdrEffectType.cdrTextOnPath:
                        case cdrEffectType.cdrControlPath:
                            break;   // text on a path: how the words sit, not the look
                        default:
                            notes.Add("A CorelDRAW " + type.ToString().Replace("cdr", "").ToLowerInvariant() + " effect is not kept.");
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("lettering styles: effect not read: " + ex.Message);
                    notes.Add("A CorelDRAW " + type.ToString().Replace("cdr", "").ToLowerInvariant() + " effect could not be read.");
                }
            }
        }

        private static StyleFill ColorFill(Color c)
        {
            int k = ToolKit.GrayK(c);
            if (FillsFinish.FromK(k) is GraniteFinish f) return new StyleFill { Kind = "finish", Finish = f.ToString() };
            var t = ColorText(c);
            return t != null ? new StyleFill { Kind = "color", Color = t } : new StyleFill { Kind = "color", Color = StyleColor.Cmyk(0, 0, 0, 100) };
        }

        /// <summary>A color as text ("CMYK c,m,y,k" or "RGB r,g,b"); other color models are read as RGB. Null when unreadable.</summary>
        internal static string ColorText(Color c)
        {
            try
            {
                if (c == null) return null;
                if (c.Type == cdrColorType.cdrColorCMYK) return StyleColor.Cmyk(c.CMYKCyan, c.CMYKMagenta, c.CMYKYellow, c.CMYKBlack);
                if (c.Type == cdrColorType.cdrColorRGB) return StyleColor.Rgb(c.RGBRed, c.RGBGreen, c.RGBBlue);
                if (c.Type == cdrColorType.cdrColorGray) return StyleColor.Cmyk(0, 0, 0, 100 - (int)Math.Round(c.Gray * 100.0 / 255.0));
                if (c.Type == cdrColorType.cdrColorBlackAndWhite) return StyleColor.Cmyk(0, 0, 0, c.BW ? 0 : 100);
                var copy = c.GetCopy();
                copy.ConvertToRGB();
                return StyleColor.Rgb(copy.RGBRed, copy.RGBGreen, copy.RGBBlue);
            }
            catch { return null; }
        }

        internal static Color ColorFrom(string text)
        {
            if (!StyleColor.Parse(text, out bool cmyk, out var v)) return null;
            var c = new Color();
            if (cmyk) c.CMYKAssign(v[0], v[1], v[2], v[3]);
            else c.RGBAssign(v[0], v[1], v[2]);
            return c;
        }

        // ------------------------------------------------------------ Apply lettering style

        /// <summary>The toolbar entry: asks which style (Values["name"] skips the question), then applies it.</summary>
        private static void Apply(ToolArgs a)
        {
            string name = null;
            if (a?.Values != null && a.Values.TryGetValue("name", out var v)) name = v as string;
            if (string.IsNullOrWhiteSpace(name))
            {
                var styles = LetteringStyleStore.List(LetteringStyleStore.Folder(), out _);
                if (styles.Count == 0) throw new ToolStop("No lettering styles are saved yet. Build a sample in CorelDRAW, select it and use Save lettering style.");
                ToolKit.Selection(1, "Select the lettering first (text or letters in curves).");
                var last = ToolSettings.Text(LastKey, "");
                int at = Math.Max(0, styles.FindIndex(s => s.Name.Equals(last, StringComparison.OrdinalIgnoreCase)));
                var r = ToolDialogs.Form(ApplyTitle, "Which lettering style goes on the selected lettering?",
                    new FormField { Key = "style", Label = "Lettering style", Kind = "choice", Options = styles.Select(s => s.Name).ToArray(), Value = at });
                if (r == null) return;
                name = styles[Math.Max(0, Math.Min(styles.Count - 1, (int)r["style"]))].Name;
            }
            ApplyNamed(name);
        }

        /// <summary>One lettering after Apply: its group, the lettering in it, and the merge check.</summary>
        private sealed class Built
        {
            public Shape Group, Face;
            /// <summary>The outlines Apply made (to take off again when they could not be grouped).</summary>
            public List<Shape> Parts = new List<Shape>();
            public LetterMerge.Result Merge;
            public string Words;
        }

        /// <summary>Applies a saved style to the selection (one undo step), then the merge check. Returns a short note.</summary>
        internal static string ApplyNamed(string name)
        {
            var style = LetteringStyleStore.Load(LetteringStyleStore.Folder(), name)
                        ?? throw new ToolStop("There is no lettering style named " + LetteringStyleStore.CleanName(name) + ".");
            var sel = ToolKit.Selection(1, "Select the lettering first (text or letters in curves).");
            var targets = Targets(sel, out int skipped);
            if (targets.Count == 0) throw new ToolStop(skipped > 0 ? "Only granite pieces or panels are selected. Select the lettering itself." : "Select the lettering first (text or letters in curves).");
            ToolSettings.RememberText(LastKey, style.Name);
            var built = new List<Built>();
            var notes = new HashSet<string>();
            int locked = 0, failed = 0, stripped = 0;
            ToolKit.Run(ApplyTitle + " " + style.Name, d =>
            {
                foreach (var t in targets)
                {
                    if (ToolKit.IsLocked(t) || LetteringPresets.LayerLocked(t)) { locked++; continue; }
                    bool styled = IsStyleGroup(t);   // FaceOf takes its old outlines off first
                    var face = FaceOf(t);
                    var b = face == null ? null : Build(face, style, notes);
                    if (b == null) { if (styled && face != null) stripped++; else failed++; continue; }
                    built.Add(b);
                }
            });
            LetteringPresets.Select(built.Select(b => b.Group));
            Log.Write("lettering styles: applied " + style.Name + " to " + built.Count + ", locked " + locked + ", failed " + failed);
            // round 11 review: a styled lettering whose old outlines were taken off but that could not take the new ones is
            // said plainly, with the way back (the whole Apply is one undo step)
            var lostWords = stripped > 0
                ? ToolKit.Count(stripped, "styled lettering block") + " lost " + (stripped == 1 ? "its" : "their") + " old outline and could not take the new one (no letter shapes to outline). Edit > Undo (Ctrl+Z) puts the old outline back."
                : null;
            if (built.Count == 0) throw new ToolStop(lostWords ?? "Nothing in the selection could take the style. Select text or letters in curves that are not locked.");
            var lines = new List<string>(notes);
            if (locked > 0) lines.Add(ToolKit.Count(locked, "locked lettering") + " left as " + (locked == 1 ? "it was." : "they were."));
            if (failed > 0) lines.Add(ToolKit.Count(failed, "object") + " had no letter shapes to outline and " + (failed == 1 ? "was" : "were") + " left without the outline.");
            if (lostWords != null) lines.Add(lostWords);
            if (skipped > 0) lines.Add(ToolKit.Count(skipped, "shape") + " in the selection " + (skipped == 1 ? "is" : "are") + " not lettering and " + (skipped == 1 ? "was" : "were") + " left as " + (skipped == 1 ? "it was." : "they were."));
            if (lines.Count > 0) ToolDialogs.Info(ApplyTitle, string.Join("\n\n", lines));
            AfterMergeCheck(built, style, ApplyTitle);
            return style.Name + " is on " + ToolKit.Count(built.Count, "lettering block") + ".";
        }

        /// <summary>The lettering to style: a styled group whole (it is rebuilt), else the lettering the presets would take.</summary>
        private static List<Shape> Targets(ShapeRange sel, out int skipped)
        {
            skipped = 0;
            var list = new List<Shape>();
            foreach (var top in LetteringPresets.TopLevel(sel))
            {
                if (IsStyleGroup(top)) { list.Add(top); continue; }
                var inside = StyleGroupsIn(top);
                if (inside.Count > 0) { list.AddRange(inside); continue; }
                var range = ToolKit.App.CreateShapeRange();
                range.Add(top);
                list.AddRange(LetteringPresets.Lettering(range, out int left));
                skipped += left;
            }
            return list;
        }

        internal static bool IsStyleGroup(Shape s) => ToolKit.IsGroup(s) && ToolKit.GetTag(s, GroupTag) != null;

        private static List<Shape> StyleGroupsIn(Shape s)
        {
            var list = new List<Shape>();
            if (!ToolKit.IsGroup(s)) return list;
            var kids = new List<Shape>();
            try { foreach (Shape c in s.Shapes) kids.Add(c); } catch { }
            foreach (var c in kids)
            {
                if (IsStyleGroup(c)) list.Add(c);
                else list.AddRange(StyleGroupsIn(c));
            }
            return list;
        }

        /// <summary>
        /// The lettering itself, ready for a style: a styled group loses its old layers and is ungrouped; an outline letter
        /// of the presets is taken apart (its words come back); anything else is itself. Inside ToolKit.Run.
        /// </summary>
        private static Shape FaceOf(Shape t)
        {
            if (IsStyleGroup(t))
            {
                var kids = new List<Shape>();
                try { foreach (Shape c in t.Shapes) kids.Add(c); } catch { }
                // the lettering first: when none is left in the group, its outlines are left as they are
                var face = kids.FirstOrDefault(c => ToolKit.GetTag(c, PartTag) == null && !IsEffectGroup(c));
                if (face == null) return null;
                foreach (var c in kids.Where(c => ToolKit.GetTag(c, PartTag) != null)) { try { c.Delete(); } catch { } }
                ClearEffects(face);
                try { t.Ungroup(); } catch (Exception ex) { Log.Write("lettering styles: style group not ungrouped: " + ex.Message); }
                return face;
            }
            if (LetteringPresets.HasLetters(t))
            {
                var letters = EngravingOutline.Unwrap(t);
                if (letters != null) ToolKit.SetTag(letters, LetteringPresets.StyleTag, null);
                return letters;
            }
            return t;
        }

        private static bool IsEffectGroup(Shape s)
        {
            try
            {
                var t = s.Type;
                return t == cdrShapeType.cdrExtrudeGroupShape || t == cdrShapeType.cdrContourGroupShape || t == cdrShapeType.cdrBevelGroupShape
                    || t == cdrShapeType.cdrDropShadowGroupShape || t == cdrShapeType.cdrCustomEffectGroupShape;
            }
            catch { return false; }
        }

        /// <summary>Takes CorelDRAW contour and extrude effects off the lettering (the style gives its own look).</summary>
        private static void ClearEffects(Shape face)
        {
            foreach (var leaf in ToolKit.Leaves(face).ToList())
            {
                var list = new List<Effect>();
                try { foreach (Effect e in leaf.Effects) list.Add(e); } catch { }
                foreach (var e in list)
                {
                    try
                    {
                        var t = e.Type;
                        if (t == cdrEffectType.cdrExtrude || t == cdrEffectType.cdrContour) e.Clear();
                    }
                    catch (Exception ex) { Log.Write("lettering styles: old effect not taken off: " + ex.Message); }
                }
            }
        }

        /// <summary>
        /// Puts the style on one lettering: fill and pen on the letters, the outline layers from its shape (outward ones
        /// behind it, the largest at the back; inward ones on top, the smallest at the top), the shadow behind all, then
        /// one group and the bevel. Null when the lettering has no shape to outline. Inside ToolKit.Run.
        /// </summary>
        private static Built Build(Shape face, LetterStyle st, HashSet<string> notes)
        {
            try { if (!face.Visible) face.Visible = true; } catch { }
            ClearEffects(face);
            foreach (var leaf in ToolKit.Leaves(face).ToList()) { PutFill(leaf, st.Fill, notes); PutPen(leaf, st.Pen); }
            var c = EngravingOutline.Silhouette(face);
            if (!HasArea(c)) return null;
            Layer layer;
            try { layer = face.Layer; } catch { return null; }

            var made = new List<Shape>();
            Shape back = null;
            Curve outermost = null;
            foreach (var l in st.Layers.Where(l => l.Offset > 0).OrderByDescending(l => l.Offset))
            {
                Curve lc;
                try { lc = c.Contour(l.Offset, cdrContourDirection.cdrContourOutside, cdrContourEndCapType.cdrContourRoundCap, LinesGeometry.ContourCorner(l.Corners)).WeldWith(c); }
                catch (Exception ex) { Log.Write("lettering styles: outline layer not made: " + ex.Message); notes.Add("An outline could not be made around some lettering (CorelDRAW refused the contour)."); continue; }
                var s = layer.CreateCurve(lc);
                PutFill(s, l.Fill, notes);
                PutPen(s, l.Pen);
                s.OrderBackOf(face);
                ToolKit.SetTag(s, PartTag, "layer");
                try { s.Name = "Lettering style outline"; } catch { }
                made.Add(s);
                if (back == null) { back = s; outermost = lc; }
            }
            foreach (var l in st.Layers.Where(l => l.Offset < 0).OrderBy(l => l.Offset))
            {
                Curve lc = null;
                try { lc = c.Contour(-l.Offset, cdrContourDirection.cdrContourInside, cdrContourEndCapType.cdrContourRoundCap, LinesGeometry.ContourCorner(l.Corners)); }
                catch (Exception ex) { Log.Write("lettering styles: inside layer not made: " + ex.Message); }
                if (!HasArea(lc)) { notes.Add("Some letters are too thin for the style's inside layer; it was left off them."); continue; }
                var s = layer.CreateCurve(lc);
                PutFill(s, l.Fill, notes);
                PutPen(s, l.Pen);
                s.OrderFrontOf(face);
                ToolKit.SetTag(s, PartTag, "layer");
                try { s.Name = "Lettering style inside"; } catch { }
                made.Add(s);
            }
            if (st.Shadow != null)
            {
                var basis = outermost ?? c;
                var sweep = basis.GetCopy();
                int steps = Math.Max(1, (int)Math.Ceiling(st.Shadow.Depth / 0.004));
                try
                {
                    for (int i = 1; i <= steps; i++)
                    {
                        double o = st.Shadow.Depth * i / steps;
                        var moved = basis.GetCopy();
                        foreach (SubPath p in moved.SubPaths) p.Move(o, -o);
                        sweep = sweep.WeldWith(moved);
                    }
                    var s = layer.CreateCurve(sweep);
                    PutFill(s, st.Shadow.Fill, notes);
                    PutPen(s, null);
                    s.OrderBackOf(back ?? face);
                    ToolKit.SetTag(s, PartTag, "shadow");
                    try { s.Name = "Lettering style shadow"; } catch { }
                    made.Add(s);
                }
                catch (Exception ex) { Log.Write("lettering styles: shadow not made: " + ex.Message); notes.Add("The shadow could not be made on some lettering."); }
            }

            Shape group = null;
            try
            {
                var range = ToolKit.App.CreateShapeRange();
                range.Add(face);
                foreach (var s in made) range.Add(s);
                group = range.Group();
                ToolKit.SetTag(group, GroupTag, st.Name);
                try { group.Name = "Lettering style: " + st.Name; } catch { }
            }
            catch (Exception ex) { Log.Write("lettering styles: not grouped: " + ex.Message); notes.Add("Some lettering and its outlines could not be grouped; they are left side by side."); }

            // a style saved before the round 11 review with CorelDRAW's Bevel effect marked but never chosen: no bevel made
            if (LetteringStyleStore.HasUnreadableBevel(st))
                notes.Add("This style's bevel came from CorelDRAW's Bevel effect, which the add-on cannot read, so no bevel was made. Save the style again to choose.");
            else if (st.Bevel != null)
            {
                int failed = 0;
                foreach (var leaf in ToolKit.Leaves(face).ToList()) if (!Bevel(leaf, st.Bevel)) failed++;
                if (failed > 0) notes.Add("Some letters could not take the chisel bevel; they are left flat.");
            }
            var b = new Built { Group = group ?? face, Face = face, Parts = made, Words = ToolKit.IsText(face) ? TextGeometry.Words(face) : null };
            b.Merge = outermost == null ? new LetterMerge.Result() : LetterMerge.Find(Polys(c), Polys(outermost));
            return b;
        }

        private static bool HasArea(Curve c)
        {
            try
            {
                if (c == null || c.SubPaths.Count == 0) return false;
                double x, y, w, h;
                return c.GetBoundingBox(out x, out y, out w, out h) && w > 1e-4 && h > 1e-4;
            }
            catch { return false; }
        }

        /// <summary>A style fill on one shape (granite and finish fills keep the granite tag, as the finish picker does).</summary>
        private static void PutFill(Shape s, StyleFill f, HashSet<string> notes)
        {
            if (f == null || f.Kind == "keep") return;
            try
            {
                if (!s.CanHaveFill) return;
                if (f.Kind == "none") { s.Fill.ApplyNoFill(); return; }
                if (f.Kind == "color") { var col = ColorFrom(f.Color); if (col != null) s.Fill.ApplyUniformFill(col); return; }
                var fin = FillsFinish.Parse(f.Finish) ?? GraniteFinish.Polish;
                int k = FillsFinish.K(fin);
                if (FillsGranite.MixedRuns(s) != null) s.Fill.ApplyUniformFill(ToolKit.Shade(k));
                if (f.Kind == "granite")
                {
                    var g = FillsLibrary.Find(f.Granite) ?? FillsLibrary.FindByName(f.GraniteName);
                    var tag = new GraniteTag { Key = g?.Key, Name = g?.Name, Finish = fin.ToString(), K = k };
                    if (g != null && FillsGranite.Put(s, g, fin, tag, null)) { FillsGranite.WriteTag(s, tag); return; }
                    notes.Add("The granite " + (f.GraniteName ?? f.Granite) + " has no " + FillsFinish.Words(fin) + " picture on this PC; the " + FillsFinish.Words(fin) + " shade was used.");
                }
                s.Fill.ApplyUniformFill(ToolKit.Shade(k));
                // a plain black or white with no granite (a black outline band) gets no granite tag, as Steeled outline's band
                if (FillsFinish.IsPlain(fin) && f.Granite == null && f.GraniteName == null) return;
                var g2 = f.Granite != null || f.GraniteName != null ? FillsLibrary.Find(f.Granite) ?? FillsLibrary.FindByName(f.GraniteName) : null;
                FillsGranite.WriteTag(s, new GraniteTag { Key = g2?.Key ?? f.Granite, Name = g2?.Name ?? f.GraniteName, Finish = fin.ToString(), K = k });
            }
            catch (Exception ex) { Log.Write("lettering styles: fill not put on: " + ex.Message); notes.Add("Some parts kept their old fill (CorelDRAW would not change it)."); }
        }

        private static void PutPen(Shape s, StylePen p)
        {
            try
            {
                if (!s.CanHaveOutline) return;
                if (p == null) { s.Outline.SetNoOutline(); return; }
                var o = s.Outline;
                o.Width = p.Width;
                var col = ColorFrom(p.Color);
                if (col != null) o.Color = col;
                o.BehindFill = p.BehindFill;
                o.LineJoin = p.Corners == "Round" ? cdrOutlineLineJoin.cdrOutlineRoundLineJoin : p.Corners == "Bevel" ? cdrOutlineLineJoin.cdrOutlineBevelLineJoin : cdrOutlineLineJoin.cdrOutlineMiterLineJoin;
            }
            catch (Exception ex) { Log.Write("lettering styles: pen not set: " + ex.Message); }
        }

        /// <summary>The chisel bevel with the style's depth, angle and light (a bevel-only extrude, as Chisel bevel makes it).</summary>
        private static bool Bevel(Shape s, StyleBevel b)
        {
            bool opt = false;
            try { opt = ToolKit.App.Optimization; ToolKit.App.Optimization = false; } catch { }
            try
            {
                if (!s.CanHaveFill) return true;
                var black = ToolKit.Gray(100);
                var shading = ColorFrom(b.Shading) ?? ToolKit.Gray(40);
                var effect = s.CreateExtrude(cdrExtrudeType.cdrExtrudeSmallBack, cdrExtrudeVPType.cdrVPLockedToShape, s.CenterX, s.CenterY,
                    1, cdrExtrudeShading.cdrExtrudeObjectFill, black, black, b.Depth, b.Angle, shading, true);
                var light = cdrExtrudeLightPosition.cdrLightFrontTopLeft;
                if (!string.IsNullOrEmpty(b.Light) && Enum.TryParse(b.Light, out cdrExtrudeLightPosition lp)) light = lp;
                try { effect.Extrude.SetLight(1, light, b.LightIntensity <= 0 ? 100 : b.LightIntensity); } catch { }
                return true;
            }
            catch (Exception ex) { Log.Write("lettering styles: bevel failed: " + ex.Message); return false; }
            finally { try { ToolKit.App.Optimization = opt; } catch { } }
        }

        // ------------------------------------------------------------ the merge check

        /// <summary>Each closed outline of a curve as points (16 per node, at least 48 and at most 800 along each, so an
        /// outline running around a long word keeps the notches between its letters; at most 1500 outlines).</summary>
        private static List<LetterMerge.Poly> Polys(Curve c)
        {
            var list = new List<LetterMerge.Poly>();
            if (c == null) return list;
            try
            {
                int count = 0;
                foreach (SubPath sp in c.SubPaths)
                {
                    if (++count > 1500) break;
                    try { if (!sp.Closed) continue; } catch { continue; }
                    int nodes = 0;
                    try { nodes = sp.Nodes.Count; } catch { }
                    int n = Math.Max(48, Math.Min(800, 16 * nodes));
                    var xs = new List<double>(n); var ys = new List<double>(n);
                    for (int i = 0; i < n; i++)
                    {
                        double x = 0, y = 0;
                        try { sp.GetPointPositionAt(out x, out y, (double)i / n, cdrSegmentOffsetType.cdrRelativeSegmentOffset); }
                        catch { continue; }
                        xs.Add(x); ys.Add(y);
                    }
                    if (xs.Count >= 3) list.Add(new LetterMerge.Poly(xs, ys));
                }
            }
            catch (Exception ex) { Log.Write("lettering styles: outlines not read for the merge check: " + ex.Message); }
            return list;
        }

        /// <summary>After Apply (or the check): letters that ran together are said, and for styled text the user picks
        /// Space the letters out and remake, or Leave it as is.</summary>
        private static void AfterMergeCheck(List<Built> built, LetterStyle st, string title, string whyNotRemade = null)
        {
            var merged = built.Where(b => b.Merge != null && b.Merge.Places > 0).ToList();
            int lines = built.Sum(b => b.Merge?.LinePlaces ?? 0);
            string lineNote = lines > 0 ? "\n\nLines ran together in " + ToolKit.Count(lines, "place") + ": more line spacing fixes that, not letter spacing." : "";
            if (merged.Count == 0) { if (lines > 0) ToolDialogs.Info(title, lineNote.Trim()); return; }
            int places = merged.Sum(b => b.Merge.Places);
            var words = merged.Select(b => b.Words).Where(w => !string.IsNullOrWhiteSpace(w)).Select(LetteringCheck.Quote).Distinct().Take(4).ToList();
            var msg = "Letters ran together in the outline in " + ToolKit.Count(places, "place") + (words.Count > 0 ? " (" + string.Join(", ", words) + ")" : "") + "." + lineNote;
            bool canSpace = st != null && merged.Any(b => ToolKit.IsText(b.Face));
            if (!canSpace)
            {
                ToolDialogs.Info(title, msg + (st == null ? (whyNotRemade != null ? "\n\n" + whyNotRemade : "") : "\n\nOnly lettering that is still text can be spaced out by the add-on. Space the letters by hand, or use a thinner outline."));
                return;
            }
            if (ToolDialogs.Choose(title, msg + "\n\nSpace the letters out and remake the style, or leave it as is?", "Space the letters out and remake", "Leave it as is") != 0) return;
            SpaceOut(merged, st);
        }

        /// <summary>Adds character spacing a step at a time and remakes the style, until no letters run together (at most
        /// 4 tries each). One undo step for all of it.</summary>
        private static void SpaceOut(List<Built> merged, LetterStyle st)
        {
            const string title = "Space the letters out";
            int fixedN = 0, still = 0, curves = 0;
            var done = new List<Shape>();
            var notes = new HashSet<string>();
            ToolKit.Run(title, d =>
            {
                foreach (var b in merged)
                {
                    if (!ToolKit.IsText(b.Face)) { curves++; done.Add(b.Group); continue; }
                    var group = b.Group;
                    var parts = b.Parts;
                    double step = 10;
                    try { step = LetterMerge.SpacingStep(st.Reach, b.Face.Text.Story.Size); } catch { }
                    bool ok = false;
                    for (int i = 1; i <= LetterMerge.MaxTries; i++)
                    {
                        Shape face;
                        if (IsStyleGroup(group)) face = FaceOf(group);
                        else
                        {
                            // not grouped last time: its outlines are loose, take them off before remaking
                            foreach (var p in parts ?? new List<Shape>()) { try { p.Delete(); } catch { } }
                            face = b.Face;
                        }
                        if (face == null) break;
                        try
                        {
                            var story = face.Text.Story;
                            story.CharSpacing = (float)Math.Min(LetterMerge.MaxSpacing, story.CharSpacing + step);
                        }
                        catch (Exception ex) { Log.Write("lettering styles: spacing not changed: " + ex.Message); }
                        var nb = Build(face, st, notes);
                        if (nb == null) break;
                        group = nb.Group;
                        parts = nb.Parts;
                        if (nb.Merge.Places == 0) { ok = true; break; }
                    }
                    if (ok) fixedN++; else still++;
                    done.Add(group);
                }
            });
            LetteringPresets.Select(done);
            Log.Write("lettering styles: spaced out " + fixedN + ", still merged " + still + ", curves " + curves);
            var lines = new List<string>();
            if (fixedN > 0) lines.Add("Spaced out and remade: " + ToolKit.Count(fixedN, "lettering block") + ". Ctrl+Z puts the old spacing back.");
            if (still > 0) lines.Add(ToolKit.Count(still, "lettering block") + " still " + (still == 1 ? "has" : "have") + " letters running together after " + LetterMerge.MaxTries + " tries: space them by hand, or use a thinner outline.");
            if (curves > 0) lines.Add(ToolKit.Count(curves, "lettering block") + " in curves " + (curves == 1 ? "was" : "were") + " left as " + (curves == 1 ? "it was" : "they were") + ": only text can be spaced out.");
            lines.AddRange(notes);
            ToolDialogs.Info(title, string.Join("\n\n", lines));
        }

        /// <summary>
        /// Check for merged letters on its own: a styled group is checked with its outermost outline; other lettering with
        /// the largest shape around it, a CorelDRAW contour on it, or its outline pen. The outline shape of text is read
        /// from a temporary copy, so the check runs as one (empty) undo step.
        /// </summary>
        internal static string Check()
        {
            var sel = ToolKit.Selection(1, "Select the lettering with its outline first.");
            var built = new List<Built>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int noOutline = 0;
            // round 11 review: the check only reads (its temporary copies are deleted), so a saved drawing stays marked as
            // saved afterwards, as Make ceramic files does
            bool wasDirty = true;
            try { wasDirty = ToolKit.Look(d => d.Dirty); } catch { wasDirty = true; }
            try
            {
            ToolKit.Run(CheckTitle, d =>
            {
                var tops = LetteringPresets.TopLevel(sel);
                var groups = tops.Where(IsStyleGroup).Concat(tops.Where(t => !IsStyleGroup(t)).SelectMany(StyleGroupsIn)).ToList();
                foreach (var g in groups)
                {
                    var b = CheckGroup(g);
                    if (b == null) { noOutline++; continue; }
                    built.Add(b);
                    names.Add(LetteringStyleStore.CleanName(ToolKit.GetTag(g, GroupTag)) ?? "");
                }
                var rest = tops.Where(t => !IsStyleGroup(t) && StyleGroupsIn(t).Count == 0).ToList();
                if (rest.Count > 0)
                {
                    var loose = CheckLoose(rest, out int bare);
                    built.AddRange(loose);
                    noOutline += bare;
                }
            });
            }
            finally
            {
                if (!wasDirty) { try { ToolKit.Look(d => { d.Dirty = false; return 0; }); } catch { } }
            }
            if (built.Count == 0)
                throw new ToolStop("No outline was found around the selected lettering. Select lettering with its outline: a lettering style, a CorelDRAW contour, or an outline shape behind it.");
            int places = built.Sum(b => b.Merge.Places), lines = built.Sum(b => b.Merge.LinePlaces);
            Log.Write("lettering styles: merge check on " + built.Count + ", places " + places + ", lines " + lines);
            if (places == 0 && lines == 0)
            {
                ToolDialogs.Info(CheckTitle, "No letters ran together: " + ToolKit.Count(built.Sum(b => b.Merge.Letters), "letter") + " checked." +
                    (noOutline > 0 ? "\n\n" + ToolKit.Count(noOutline, "lettering block") + " had no outline to check." : ""));
                return "No letters ran together.";
            }
            // only styled groups of one saved style can be remade; loose lettering is only reported
            LetterStyle styled = null;
            string why = null;
            if (built.Any(b => !IsStyleGroup(b.Group)))
                why = "Only a lettering style made by Apply lettering style can be spaced out and remade; the other lettering is only checked.";
            else if (names.Count > 1)
                why = "The selected lettering has different lettering styles. Select the lettering of one style to space it out and remake it.";
            else if (names.Count == 1)
            {
                var name = names.First();
                try { styled = LetteringStyleStore.Load(LetteringStyleStore.Folder(), name); }
                catch (Exception ex) { Log.Write("lettering styles: " + name + " not read for the merge check: " + ex.Message); }
                if (styled == null) why = "The lettering style " + (name.Length > 0 ? name + " " : "") + "is no longer saved (renamed or deleted), so it cannot be remade. Apply a saved style again to remake it.";
            }
            AfterMergeCheck(built, styled, CheckTitle, why);
            return "Letters ran together in " + ToolKit.Count(places + lines, "place") + ".";
        }

        private static Built CheckGroup(Shape g)
        {
            var kids = new List<Shape>();
            try { foreach (Shape c in g.Shapes) kids.Add(c); } catch { }
            var face = kids.FirstOrDefault(c => ToolKit.GetTag(c, PartTag) == null && !IsEffectGroup(c));
            if (face == null) return null;
            var fb = LinesGeometry.BoxOf(face);
            Shape outer = null;
            double area = fb.Area;
            foreach (var c in kids.Where(c => ToolKit.GetTag(c, PartTag) == "layer"))
            {
                var b = LinesGeometry.BoxOf(c);
                if (b.Area > area + 1e-9) { area = b.Area; outer = c; }
            }
            if (outer == null) return null;
            var letters = EngravingOutline.Silhouette(face);
            Curve band = null;
            try { band = outer.Curve.GetCopy(); } catch { }
            if (!HasArea(letters) || !HasArea(band)) return null;
            return new Built { Group = g, Face = face, Words = ToolKit.IsText(face) ? TextGeometry.Words(face) : null, Merge = LetterMerge.Find(Polys(letters), Polys(band)) };
        }

        /// <summary>
        /// The check on lettering that is not a lettering style: each text (a copy of its words with a thicker pen is its
        /// outline, not another lettering), or the letters in curves when there is no text, is checked on its own with its
        /// outline: the largest shape around it that reaches no more than 2 in past it on every side (granite pieces and
        /// panels are never the outline), else a copy of its words with a thick pen, a CorelDRAW contour on it, or its own
        /// outline pen. <paramref name="bare"/>: lettering with no outline found.
        /// </summary>
        private static List<Built> CheckLoose(List<Shape> tops, out int bare)
        {
            bare = 0;
            var list = new List<Built>();
            var parts = tops.SelectMany(ToolKit.Leaves).Where(s =>
            {
                bool v = true;
                try { v = s.Visible; } catch { }
                return v && !IsEffectGroup(s) && !StonePage.Skip(s)
                    && ToolKit.GetTag(s, Pieces.PieceTag) != "1" && ToolKit.GetTag(s, PanelsBuilder.Tag) == null;
            }).ToList();

            // the lettering: every text that is not a thick-pen copy of a thinner one; else the letters in curves
            var faces = new List<Shape>();
            var copies = new Dictionary<Shape, List<StyleLayer>>();
            foreach (var t in parts.Where(ToolKit.IsText).OrderBy(PenWidth))
            {
                StyleLayer asCopy = null;
                Shape of = null;
                foreach (var f in faces)
                {
                    try { asCopy = TextCopyLayer(t, f, LinesGeometry.BoxOf(f)); } catch { asCopy = null; }
                    if (asCopy != null) { of = f; break; }
                }
                if (of != null) copies[of].Add(asCopy);
                else { faces.Add(t); copies[t] = new List<StyleLayer>(); }
            }
            if (faces.Count == 0)
            {
                var one = FaceIn(parts, out _);
                if (one == null) return list;
                faces.Add(one);
                copies[one] = new List<StyleLayer>();
            }

            foreach (var face in faces)
            {
                var b = CheckOne(face, parts, copies[face]);
                if (b == null) bare++; else list.Add(b);
            }
            return list;
        }

        private static Built CheckOne(Shape face, List<Shape> parts, List<StyleLayer> copies)
        {
            var letters = EngravingOutline.Silhouette(face);
            if (!HasArea(letters)) return null;
            LinesBox fb;
            try { fb = LinesGeometry.BoxOf(face); } catch { return null; }
            Curve band = null;
            // the largest shape around the letters, close to them (never the stone or a panel)
            Shape around = null;
            double area = fb.Area, most = LetteringStyleStore.MaxOffset + 0.001;
            foreach (var s in parts)
            {
                if (ReferenceEquals(s, face) || ToolKit.IsText(s)) continue;
                LinesBox b;
                try { b = LinesGeometry.BoxOf(s); } catch { continue; }
                if (!b.Holds(fb, 0.001)) continue;
                if (fb.L - b.L > most || b.R - fb.R > most || fb.B - b.B > most || b.T - fb.T > most) continue;
                if (b.Area > area + 1e-9) { area = b.Area; around = s; }
            }
            if (around != null) { try { band = around.DisplayCurve?.GetCopy(); } catch { } }
            // a copy of the words with a thick pen behind them: its reach outside the letters
            if (band == null && copies.Count > 0)
            {
                var widest = copies.OrderByDescending(c => c.Offset).First();
                try { band = letters.Contour(widest.Offset, cdrContourDirection.cdrContourOutside, cdrContourEndCapType.cdrContourRoundCap, LinesGeometry.ContourCorner(widest.Corners)).WeldWith(letters); }
                catch (Exception ex) { Log.Write("lettering styles: text copy not read for the merge check: " + ex.Message); }
            }
            // a CorelDRAW contour on the letters: its largest step
            if (band == null)
            {
                try
                {
                    foreach (Effect e in face.Effects)
                    {
                        if (e.Type != cdrEffectType.cdrContour || e.Contour.Direction != cdrContourDirection.cdrContourOutside) continue;
                        Shape best = null; double ba = 0;
                        foreach (var s in ToolKit.Leaves(e.Contour.ContourGroup))
                        {
                            var b = LinesGeometry.BoxOf(s);
                            if (b.Area > ba) { ba = b.Area; best = s; }
                        }
                        band = best?.DisplayCurve?.GetCopy();
                        if (band != null) break;
                    }
                }
                catch (Exception ex) { Log.Write("lettering styles: contour not read for the merge check: " + ex.Message); }
            }
            // the letters' own outline pen: half its width outside the letters (all of it when behind the fill: the same reach)
            if (band == null)
            {
                try
                {
                    var o = face.Outline;
                    if (o.Type != cdrOutlineType.cdrNoOutline && o.Width > 0.0001)
                        band = letters.Contour(o.Width / 2, cdrContourDirection.cdrContourOutside, cdrContourEndCapType.cdrContourRoundCap, cdrContourCornerType.cdrContourCornerRound).WeldWith(letters);
                }
                catch (Exception ex) { Log.Write("lettering styles: pen not read for the merge check: " + ex.Message); }
            }
            if (!HasArea(band)) return null;
            return new Built { Group = face, Face = face, Words = ToolKit.IsText(face) ? TextGeometry.Words(face) : null, Merge = LetterMerge.Find(Polys(letters), Polys(band)) };
        }
    }
}
