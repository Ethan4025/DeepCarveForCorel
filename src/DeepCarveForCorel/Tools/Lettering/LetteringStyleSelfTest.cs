using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The self-test of round 11, batch style: the lettering style files (LetteringStyleStore: names, JSON read back and
    /// tidied, save never replacing without being told, replace / rename / delete keeping the old file in Deleted), colors as
    /// text (StyleColor) and the merge check's geometry (LetterMerge). No CorelDRAW, no network; files only in a new temp
    /// folder that is deleted at the end (never Documents\DeepCarve). Run by tools\check-build.ps1.
    /// </summary>
    internal static class LetteringStyleSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            try { Colors(Check); } catch (Exception ex) { fails.Add("colors threw: " + ex.Message); }
            try { Files(Check); } catch (Exception ex) { fails.Add("style files threw: " + ex.Message); }
            try { Merge(Check); } catch (Exception ex) { fails.Add("merge check threw: " + ex.Message); }
            // owner, 2026-12-08: font names matched the way CorelDRAW and the registry write them (LetteringFonts.Compact)
            try { fails.AddRange(LetteringFonts.SelfTest17()); } catch (Exception ex) { fails.Add("font names threw: " + ex.Message); }
            // owner, 2026-12-09: names cut to 31 characters by Windows, and a font file's own names
            try { fails.AddRange(LetteringFonts.SelfTestCut()); } catch (Exception ex) { fails.Add("cut font names threw: " + ex.Message); }
            return fails;
        }

        private static void Colors(Action<bool, string> Check)
        {
            Check(StyleColor.Parse("CMYK 0,0,0,100", out bool cmyk, out var v) && cmyk && v.SequenceEqual(new[] { 0, 0, 0, 100 }), "CMYK read");
            Check(StyleColor.Parse(" rgb 255, 128,0 ", out cmyk, out v) && !cmyk && v.SequenceEqual(new[] { 255, 128, 0 }), "RGB read (case, spaces)");
            Check(!StyleColor.Parse("CMYK 0,0,101,0", out _, out _), "CMYK above 100 refused");
            Check(!StyleColor.Parse("RGB 1,2", out _, out _) && !StyleColor.Parse("LAB 1,2,3", out _, out _) && !StyleColor.Parse("", out _, out _) && !StyleColor.Parse(null, out _, out _), "bad colors refused");
            Check(StyleColor.Cmyk(1, 2, 3, 4) == "CMYK 1,2,3,4" && StyleColor.Rgb(5, 6, 7) == "RGB 5,6,7", "colors written");
        }

        private static LetterStyle Sample(string name) => new LetterStyle
        {
            Name = name, Saved = "2026-12-08 01:00", Sample = "\"SMITH\" (Test, 72 pt)",
            Fill = new StyleFill { Kind = "granite", Granite = "gt/BahamaBlue", GraniteName = "Bahama Blue", Finish = "Polish" },
            Pen = null,
            Layers = new List<StyleLayer>
            {
                new StyleLayer { Offset = 0.08, Corners = "Round", Fill = new StyleFill { Kind = "color", Color = "CMYK 0,0,0,100" }, From = "shape behind" },
                new StyleLayer { Offset = 0.04, Corners = "square", Fill = new StyleFill { Kind = "finish", Finish = "Frost" }, From = "CorelDRAW contour" },
                new StyleLayer { Offset = -0.02, Fill = new StyleFill { Kind = "finish", Finish = "Dusted" } },
            },
            Shadow = new StyleShadow { Depth = 0.05 },
            Bevel = new StyleBevel { Depth = 0.03, Angle = 45, Light = "cdrLightFrontTopLeft", LightIntensity = 90, From = "chisel bevel" },
            NotRead = new List<string> { "A CorelDRAW drop shadow is not kept." }
        };

        private static void Files(Action<bool, string> Check)
        {
            // names
            Check(LetteringStyleStore.CleanName("  Gold   leaf  outline ") == "Gold leaf outline", "name spaces tidied");
            Check(LetteringStyleStore.CleanName("a/b\\c:d*e?.f") == "a b c d e f", "name characters a file cannot hold");
            Check(LetteringStyleStore.CleanName("   ") == null && LetteringStyleStore.CleanName(null) == null, "empty name");
            Check(LetteringStyleStore.CleanName(new string('x', 80)).Length == LetteringStyleStore.MaxName, "long name cut");
            Check(LetteringStyleStore.CleanName("con") == "con_" && LetteringStyleStore.CleanName("COM1") == "COM1_" && LetteringStyleStore.CleanName("Console") == "Console", "names Windows keeps for devices");
            Check(LetteringStyleStore.Corners("bevel") == "Bevel" && LetteringStyleStore.Corners("SQUARE") == "Square" && LetteringStyleStore.Corners("odd") == "Round", "corner words");

            // read back and tidy
            var json = LetteringStyleStore.ToJson(Sample("Test style"));
            var back = LetteringStyleStore.Parse(json);
            Check(back.Name == "Test style" && back.Version == LetterStyle.CurrentVersion, "name and version read back");
            Check(back.Fill.Kind == "granite" && back.Fill.Granite == "gt/BahamaBlue" && back.Fill.Finish == "Polish", "granite fill read back");
            Check(back.Layers.Count == 3 && back.Layers[1].Corners == "Square" && back.Layers[2].Offset < 0, "layers read back (corners tidied)");
            Check(back.Shadow != null && Math.Abs(back.Shadow.Depth - 0.05) < 1e-9 && back.Shadow.Fill.Kind == "color", "shadow read back");
            Check(back.Bevel != null && back.Bevel.LightIntensity == 90 && back.Bevel.Light == "cdrLightFrontTopLeft", "bevel read back");
            Check(back.NotRead.Count == 1, "not-read list kept");
            Check(Math.Abs(back.Reach - 0.08) < 1e-9, "reach is the largest outward offset");
            Check(json.Contains("\"notRead\"") && json.Contains("\"layers\"") && !json.Contains("Reach"), "file words");
            var desc = LetteringStyleStore.Describe(back);
            Check(desc.Count == 6 && desc[0].StartsWith("Letters: Bahama Blue, Polished", StringComparison.Ordinal), "described in plain words (" + string.Join(" | ", desc) + ")");

            var messy = "{ \"name\": \"Messy\", \"fill\": { \"kind\": \"marble\" }, \"pen\": { \"width\": 5 }, " +
                        "\"layers\": [ { \"offset\": 0 }, { \"offset\": 3 }, { \"offset\": 0.1, \"fill\": { \"kind\": \"color\", \"color\": \"PINK\" } }, { \"offset\": -0.05, \"fill\": { \"kind\": \"finish\", \"finish\": \"Glitter\" } } ], " +
                        "\"shadow\": { \"depth\": -1 }, \"bevel\": { \"depth\": 0.03, \"angle\": 95 } }";
            var m = LetteringStyleStore.Parse(messy);
            Check(m.Fill.Kind == "keep", "unknown fill kind kept as it is");
            Check(m.Pen == null, "a pen wider than 1 in dropped");
            Check(m.Layers.Count == 2 && m.Layers[0].Fill.Kind == "keep" && m.Layers[1].Fill.Kind == "keep", "unusable layers dropped, bad colors and finishes kept as they are");
            Check(m.Shadow == null && m.Bevel == null && m.NotRead != null, "unusable shadow and bevel dropped");
            // round 11 review: CorelDRAW's Bevel effect is never turned into a bevel without the user's choice at Save
            LetterStyle Unread() { var u = new LetterStyle { Bevel = new StyleBevel { From = LetteringStyleStore.UnreadableBevel } }; u.NotRead.Add(LetteringStyleStore.BevelNotRead); return u; }
            var left = Unread();
            Check(LetteringStyleStore.HasUnreadableBevel(left), "a Bevel effect read from the sample is marked, not a bevel");
            LetteringStyleStore.ChooseBevel(left, 0);
            Check(left.Bevel == null && left.NotRead.Count == 1 && left.NotRead[0].Contains("has no bevel") && !LetteringStyleStore.HasUnreadableBevel(left), "Leave the bevel out: no bevel, said");
            var chisel = Unread();
            LetteringStyleStore.ChooseBevel(chisel, 1);
            Check(chisel.Bevel != null && chisel.Bevel.Depth == 0.03 && chisel.Bevel.Angle == 45 && chisel.Bevel.From == LetteringStyleStore.ChiselInPlace && chisel.NotRead.Count == 1
                  && chisel.NotRead[0].Contains("in its place"), "Use the shop's Chisel bevel: 0.03 in at 45 degrees, said");
            var readOk = new LetterStyle { Bevel = new StyleBevel { Depth = 0.05, Angle = 30, From = "chisel bevel" } };
            LetteringStyleStore.ChooseBevel(readOk, 0);
            Check(readOk.Bevel != null && readOk.Bevel.Depth == 0.05, "a bevel that was read is never changed by the choice");
            Check(Throws(() => LetteringStyleStore.Parse("{ \"name\": \"  \" }")), "no name refused");
            Check(Throws(() => LetteringStyleStore.Parse("{ \"name\": \"New\", \"version\": 99 }")), "newer file version refused");
            Check(Throws(() => LetteringStyleStore.Parse("not json")), "not JSON refused");
            var many = LetteringStyleStore.Parse("{ \"name\": \"Many\", \"layers\": [" + string.Join(",", Enumerable.Range(1, 12).Select(i => "{ \"offset\": " + (i / 100.0).ToString(System.Globalization.CultureInfo.InvariantCulture) + " }")) + "] }");
            Check(many.Layers.Count == LetteringStyleStore.MaxLayers, "at most 8 layers");

            // the folder: a new temp folder only
            var folder = Path.Combine(Path.GetTempPath(), "deepcarve-style-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var f1 = LetteringStyleStore.Save(folder, Sample("Gold outline"), false);
                Check(File.Exists(f1) && Path.GetFileName(f1) == "Gold outline.json", "saved as its name");
                Check(LetteringStyleStore.Exists(folder, "gold OUTLINE"), "found by name, any capitals");
                Check(Throws(() => LetteringStyleStore.Save(folder, Sample("Gold outline"), false), typeof(LetteringStyleStore.NameTaken)), "never replaced without being told");
                var changed = Sample("Gold outline"); changed.Layers.RemoveAt(0);
                LetteringStyleStore.Save(folder, changed, true);
                var del = Path.Combine(folder, LetteringStyleStore.DeletedFolder);
                Check(Directory.Exists(del) && Directory.GetFiles(del, "*.json").Length == 1, "replaced file kept in Deleted");
                Check(LetteringStyleStore.Load(folder, "Gold outline").Layers.Count == 2, "replaced style read");
                LetteringStyleStore.Save(folder, Sample("Black band"), false);
                File.WriteAllText(Path.Combine(folder, "Broken.json"), "{ nope");
                var list = LetteringStyleStore.List(folder, out var bad);
                Check(list.Select(s => s.Name).SequenceEqual(new[] { "Black band", "Gold outline" }), "listed by name (" + string.Join(", ", list.Select(s => s.Name)) + ")");
                Check(bad.Count == 1 && bad[0] == "Broken.json", "a broken file is named, not listed");
                Check(Throws(() => LetteringStyleStore.Rename(folder, "Black band", "gold outline"), typeof(LetteringStyleStore.NameTaken)), "rename onto another style refused");
                LetteringStyleStore.Rename(folder, "Black band", "Black Band 2");
                Check(!LetteringStyleStore.Exists(folder, "Black band") && LetteringStyleStore.Load(folder, "Black Band 2")?.Name == "Black Band 2", "renamed (file and name inside)");
                LetteringStyleStore.Rename(folder, "Black Band 2", "black band 2");
                Check(LetteringStyleStore.Load(folder, "black band 2") != null, "capitals-only rename");
                var moved = LetteringStyleStore.Delete(folder, "Gold outline");
                Check(!LetteringStyleStore.Exists(folder, "Gold outline") && File.Exists(moved) && Path.GetDirectoryName(moved) == del, "deleted style moved to Deleted");
                Check(Directory.GetFiles(del, "*.json").Length == 2, "the two old files both kept (numbered names)");
                Check(LetteringStyleStore.Load(folder, "Nothing here") == null, "a missing style loads as nothing");
                Check(!Directory.GetFiles(folder, "*.tmp").Any(), "no temp files left");
            }
            finally { try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { } }
        }

        private static bool Throws(Action a, Type type = null)
        {
            try { a(); return false; }
            catch (Exception ex) { return type == null || type.IsInstanceOfType(ex); }
        }

        // a ring (outer square with a square hole) as two outlines, like an O
        private static IEnumerable<LetterMerge.Poly> Ring(double l, double b, double r, double t, double wall)
        {
            yield return LetterMerge.Poly.Rect(l, b, r, t);
            yield return LetterMerge.Poly.Rect(l + wall, b + wall, r - wall, t - wall);
        }

        private static void Merge(Action<bool, string> Check)
        {
            var R = (Func<double, double, double, double, LetterMerge.Poly>)LetterMerge.Poly.Rect;
            Check(LetterMerge.Inside(R(0, 0, 1, 1), 0.5, 0.5) && !LetterMerge.Inside(R(0, 0, 1, 1), 1.5, 0.5), "point inside");

            // O (with its hole), i (stem and dot), and an L: four outlines, three letters
            var letters = Ring(0, 0, 1, 1, 0.2).Concat(new[] { R(1.2, 0, 1.4, 0.7), R(1.2, 0.85, 1.4, 1.0), R(1.6, 0, 2.4, 1) }).ToList();
            Check(LetterMerge.Outers(letters).Count == 4, "the hole of the O is not an island");
            var ids = LetterMerge.LetterIds(LetterMerge.Outers(letters));
            Check(ids.Distinct().Count() == 3 && ids[1] == ids[2], "the dot of the i belongs to its stem");

            // outlines kept apart: one outline island per letter
            var apart = new List<LetterMerge.Poly> { R(-0.05, -0.05, 1.05, 1.05), R(1.15, -0.05, 1.45, 1.05), R(1.55, -0.05, 2.45, 1.05) };
            var r0 = LetterMerge.Find(letters, apart);
            Check(r0.Places == 0 && r0.LinePlaces == 0 && r0.Letters == 3, "no merge when the outlines stay apart");

            // the i and the L ran together in the outline (one island around both)
            var merged = new List<LetterMerge.Poly> { R(-0.05, -0.05, 1.05, 1.05), R(1.15, -0.05, 2.45, 1.05) };
            var r1 = LetterMerge.Find(letters, merged);
            Check(r1.Places == 1 && r1.LinePlaces == 0, "one place where the i and the L merged (" + r1.Places + ")");

            // everything in one island: two places
            var all = new List<LetterMerge.Poly> { R(-0.1, -0.1, 2.5, 1.1) };
            Check(LetterMerge.Find(letters, all).Places == 2, "three letters in one outline: two places");

            // an outline with a hole: the hole is not an island and holds nothing
            var ringBand = Ring(-0.1, -0.1, 2.5, 1.1, 0.05).ToList();
            Check(LetterMerge.Find(letters, ringBand).Places == 2, "an outline's own hole is not counted");

            // two lines whose outlines ran together: a line place, not a letter place
            var two = new List<LetterMerge.Poly> { R(0, 2, 1, 3), R(0, 0, 1, 1) };
            var band2 = new List<LetterMerge.Poly> { R(-0.6, -0.6, 1.6, 3.6) };
            var r2 = LetterMerge.Find(two, band2);
            Check(r2.Places == 0 && r2.LinePlaces == 1, "lines ran together (" + r2.Places + ", " + r2.LinePlaces + ")");

            // script lettering already joined in the letters: one island, nothing new
            var script = new List<LetterMerge.Poly> { R(0, 0, 3, 1) };
            Check(LetterMerge.Find(script, new List<LetterMerge.Poly> { R(-0.1, -0.1, 3.1, 1.1) }).Places == 0, "letters already joined are not a merge");
            Check(LetterMerge.Find(new List<LetterMerge.Poly>(), all).Places == 0 && LetterMerge.Find(letters, null).Places == 0, "nothing to check");

            // a polygon outline (not a box): a diamond holds its center but not its corners' box
            var diamond = new LetterMerge.Poly(new[] { 0.0, 1, 2, 1 }, new[] { 1.0, 0, 1, 2 });
            Check(LetterMerge.Inside(diamond, 1, 1) && !LetterMerge.Inside(diamond, 0.1, 0.1), "a diamond");

            // a kerned pair: the o tucked under the bar of the T is its own letter, so their outlines running together is a merge
            var tee = new LetterMerge.Poly(new[] { 0.0, 1, 1, 0.6, 0.6, 0.4, 0.4, 0 }, new[] { 1.0, 1, 0.8, 0.8, 0, 0, 0.8, 0.8 });
            var kerned = new List<LetterMerge.Poly> { tee }.Concat(Ring(0.65, 0, 1.15, 0.6, 0.1)).ToList();
            var rk = LetterMerge.Find(kerned, new List<LetterMerge.Poly> { R(-0.05, -0.05, 1.2, 1.05) });
            Check(rk.Letters == 2 && rk.Places == 1, "a kerned T and o that ran together (" + rk.Letters + ", " + rk.Places + ")");

            // two lines of equal letters 0.3 of their height apart: four letters, never joined across the lines
            var lines2 = new List<LetterMerge.Poly> { R(0, 0, 1, 1), R(1.5, 0, 2.5, 1), R(0, 1.3, 1, 2.3), R(1.5, 1.3, 2.5, 2.3) };
            var apart2 = lines2.Select(p => R(p.L - 0.05, p.B - 0.05, p.R + 0.05, p.T + 0.05)).ToList();
            var rl0 = LetterMerge.Find(lines2, apart2);
            Check(rl0.Letters == 4 && rl0.Places == 0 && rl0.LinePlaces == 0, "tight lines: four letters, nothing merged (" + rl0.Letters + ")");
            var rl1 = LetterMerge.Find(lines2, new List<LetterMerge.Poly> { R(-0.2, -0.2, 1.2, 2.5), apart2[1], apart2[3] });
            Check(rl1.Places == 0 && rl1.LinePlaces == 1, "tight lines whose outlines ran together (" + rl1.Places + ", " + rl1.LinePlaces + ")");
            var rl2 = LetterMerge.Find(lines2, new List<LetterMerge.Poly> { R(-0.1, -0.1, 2.6, 1.1), apart2[2], apart2[3] });
            Check(rl2.Places == 1 && rl2.LinePlaces == 0, "letters in the lower line that ran together (" + rl2.Places + ", " + rl2.LinePlaces + ")");

            // a colon: its two dots are one mark
            var colon = new List<LetterMerge.Poly> { R(0.5, 0, 1.5, 1), R(2, 0, 3, 1), R(3.3, 0, 3.45, 0.15), R(3.3, 0.45, 3.45, 0.6) };
            Check(LetterMerge.Find(colon, colon.Select(p => R(p.L - 0.05, p.B - 0.05, p.R + 0.05, p.T + 0.05)).ToList()).Letters == 3, "the two dots of a colon are one mark");

            // spacing steps
            Check(Math.Abs(LetterMerge.SpacingStep(0.05, 72) - 20) < 1e-9, "spacing step for a 0.05 in outline at 72 pt (" + LetterMerge.SpacingStep(0.05, 72) + ")");
            Check(LetterMerge.SpacingStep(1, 10) == 50 && LetterMerge.SpacingStep(0.0001, 400) == 2 && LetterMerge.SpacingStep(0, 72) == 10, "spacing step limits");
        }
    }
}
