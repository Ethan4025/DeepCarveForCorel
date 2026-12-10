using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// "Add a granite", the one button that adds a granite swatch (toolbar round 2, 2026-12-06), a two-step flow (no template
    /// file needed): the first click makes a granite sheet (a new drawing with one named box per finish: the pictures); the
    /// second click, with that sheet active, asks the name, search words and color group, and saves each box as a JPEG .fil,
    /// a thumbnail and Fill.settings into Documents\DeepCarve\Granite Fills\Fills\&lt;Name&gt;; the color group goes into the
    /// shop's granite-colors.json (<see cref="FillsColors.Set"/>). Never writes into the Granite textures folder.
    /// </summary>
    internal static class FillsNewGranite
    {
        private sealed class Box
        {
            public string Shape, Name, Hint, File;
            public double X, Y, W, H;
        }

        // the sheet: shape name (kept as is: it is how a sheet is found again), label (the finish words, FillsFinish.Words),
        // library file, place on a 50 x 38 in page. Owner, 2026-12-10: Frost.fil is the Sawn picture (Steeled and Dusted are
        // made a little brighter from it, FillsSteeled), Rough.fil the rock face of top pieces, Horizontal / Vertical the
        // rock pitch strip of bases
        private static readonly Box[] Boxes =
        {
            new Box { Shape = "Granite Polish", Name = FillsFinish.Words(GraniteFinish.Polish), Hint = " (its width is the tile size)", File = "Polish.fil", X = 1, Y = 21, W = 12, H = 12 },
            new Box { Shape = "Granite Frost", Name = FillsFinish.Words(GraniteFinish.Rough), Hint = " (" + FillsFinish.Words(GraniteFinish.Frost) + " and " + FillsFinish.Words(GraniteFinish.Dusted) + " are made a little brighter from it)", File = "Frost.fil", X = 15, Y = 21, W = 12, H = 12 },
            new Box { Shape = "Granite Rough", Name = FillsFinish.Words(GraniteFinish.Pitched) + " on top pieces", Hint = " (a rock face photo)", File = "Rough.fil", X = 29, Y = 21, W = 12, H = 12 },
            new Box { Shape = "Granite Starburst", Name = FillsFinish.Words(GraniteFinish.Starburst), File = "Starburst.fil", X = 1, Y = 3, W = 12, H = 12 },
            new Box { Shape = "Granite Pitched across", Name = FillsFinish.Words(GraniteFinish.Pitched) + " on bases, across", File = "Horizontal.fil", X = 15, Y = 5, W = 26, H = 8 },
            new Box { Shape = "Granite Pitched down", Name = FillsFinish.Words(GraniteFinish.Pitched) + " on bases, down", File = "Vertical.fil", X = 43, Y = 3, W = 6, H = 30 },
        };

        public static void Run()
        {
            Document doc = null;
            try { doc = ToolKit.App?.ActiveDocument; } catch { }
            if (doc != null && IsSheet(doc)) Save(doc);
            else MakeSheet();
        }

        private static bool IsSheet(Document d)
        {
            try { return d.ActivePage.FindShape(Boxes[0].Shape) != null; } catch { return false; }
        }

        // ------------------------------------------------------------------ step 1: the sheet

        private static void MakeSheet()
        {
            if (ToolKit.App == null) throw new ToolStop("CorelDRAW is not available to DeepCarve yet.");
            ToolKit.App.CreateDocument();
            ToolKit.Run("Granite sheet", d =>
            {
                var page = d.ActivePage;
                page.SetSize(50, 38);
                var layer = page.ActiveLayer;
                layer.Name = "Granite";
                var notes = page.CreateLayer("Notes");
                foreach (var b in Boxes)
                {
                    var s = layer.CreateRectangle2(b.X, b.Y, b.W, b.H);
                    s.Name = b.Shape;
                    s.Fill.ApplyUniformFill(ToolKit.Shade(FillsFinish.K(GraniteFinish.Frost)));
                    s.Outline.SetNoOutline();
                    notes.CreateArtisticText(b.X, b.Y + b.H + 0.3, b.Name + b.Hint, Size: 36);
                }
                notes.CreateArtisticText(1, 36,
                    "New granite: put the granite picture into each box (PowerClip it inside, or give the box a picture fill). " +
                    "Size the Polished box to one tile. Then click \"Add a granite\" again.", Size: 30);
                layer.Activate();
            });
            Log.Write("tools: granite sheet made");
        }

        // ------------------------------------------------------------------ step 2: saving it

        private static void Save(Document d)
        {
            // the color group: worked out from the picture, a built-in color or one of the shop's own color groups
            var groups = new List<(string Id, string Label)> { (null, "Worked out from the picture") };
            groups.AddRange(FillsColors.Families);
            try { groups.AddRange(FillsColors.Custom().Select(c => (c.Id, c.Label))); }
            catch (Exception ex) { Log.Write("tools: color groups not read: " + ex.Message); }
            var form = ToolDialogs.Form("Add a granite", "The granite is saved in Documents\\DeepCarve\\Granite Fills.",
                new FormField { Key = "name", Label = "Granite name", Kind = "text", Value = "" },
                new FormField { Key = "tags", Label = "Search words (optional)", Kind = "text", Value = "", Help = "For example: blue india 12" },
                new FormField { Key = "group", Label = "Color group", Kind = "choice", Options = groups.Select(g => g.Label).ToArray(), Value = 0,
                                Help = "Where it is listed in the Granite tab's library. Right-click it there to change it later." });
            if (form == null) return;
            var name = FillsLibrary.Clean((string)form["name"]);
            var tags = FillsLibrary.Clean((string)form["tags"]);
            int pick = 0;
            try { pick = Convert.ToInt32(form["group"], CultureInfo.InvariantCulture); } catch { }
            var groupId = pick > 0 && pick < groups.Count ? groups[pick].Id : null;
            var folderName = FillsLibrary.FolderName(name);
            if (folderName.Length == 0) throw new ToolStop("Type a name for the granite.");

            var folder = Path.Combine(FillsLibrary.OwnRoot, folderName);
            if (Directory.Exists(folder))
            {
                if (!ToolDialogs.Confirm("Add a granite", "DeepCarve's library already has \"" + name + "\". Replace its pictures? Its search words are kept.", "Replace", "Cancel"))
                    return;
                FillsLibrary.ReadSettings(folder, out _, out _, out var oldTags);
                tags = Merge(oldTags, tags);
            }

            var dpi = (int)Math.Round(ToolSettings.Number("fills.export-dpi"));
            var made = new List<string>();
            var empty = new List<string>();
            double size = 0;
            ToolKit.Look(dd =>
            {
                var page = dd.ActivePage;
                ShapeRange before = null;
                try { before = dd.SelectionRange; } catch { }
                Directory.CreateDirectory(folder);
                try
                {
                    foreach (var b in Boxes)
                    {
                        var s = page.FindShape(b.Shape);
                        if (s == null || IsEmpty(s)) { empty.Add(b.Name); continue; }
                        if (b.File == "Polish.fil") size = Math.Round(s.SizeWidth, 2);
                        Export(dd, s, Path.Combine(folder, b.File), cdrFilter.cdrJPEG, dpi);
                        made.Add(b.File);
                        if (b.File == "Polish.fil")
                            Export(dd, s, Path.Combine(folder, "Thumbnail.png"), cdrFilter.cdrPNG, Math.Max(1, (int)Math.Round(200 / Math.Max(0.1, s.SizeWidth))));
                    }
                }
                finally
                {
                    // the user's selection back (each box was selected to export it)
                    try { dd.ClearSelection(); if (before != null && before.Count > 0) before.CreateSelection(); } catch { }
                }
                return 0;
            });
            if (made.Count == 0) throw new ToolStop("All the boxes are empty. Put the granite picture into each box first.");
            if (size <= 0) size = ToolSettings.Number("fills.tile-default");
            File.WriteAllText(Path.Combine(folder, "Fill.settings"),
                name + "|" + size.ToString("0.##", CultureInfo.InvariantCulture) + "|" + tags, new UTF8Encoding(false));
            Log.Write("tools: granite saved to library, " + made.Count + " finishes at " + dpi + " dpi");

            var all = FillsLibrary.All(true);
            // its color group, when one was picked (else it is worked out from the picture, as for any granite)
            string groupNote = "";
            if (groupId != null)
            {
                var saved = all.FirstOrDefault(g => g.Own && SameFolder(g.Folder, folder));
                try
                {
                    if (saved != null) FillsColors.Set(saved, groupId);
                    else groupNote = "\n\nIts color group was not set: right-click it in the Granite tab's library, then Color group.";
                }
                catch (Exception ex)
                {
                    Log.Write("tools: new granite color group not set: " + ex.Message);
                    groupNote = "\n\nIts color group was not set (" + ex.Message + "). Right-click it in the Granite tab's library, then Color group.";
                }
            }
            ToolsDocker.Push("fills", "library", null);
            ToolDialogs.Info("Add a granite", "\"" + name + "\" is in the Granite panel (tile size " + ToolDialogs.Num(size) + " in)." +
                (empty.Count > 0 ? "\n\nNot saved because the box was empty: " + string.Join(", ", empty) + "." : "") + groupNote);
        }

        private static bool SameFolder(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        // a box nothing was put into: still a plain fill and nothing PowerClipped inside
        private static bool IsEmpty(Shape s)
        {
            try
            {
                var pc = s.PowerClip;
                if (pc != null && pc.Shapes.Count > 0) return false;
                var t = s.Fill.Type;
                return t == cdrFillType.cdrNoFill || t == cdrFillType.cdrUniformFill;
            }
            catch { return true; }
        }

        // the box (and what is inside it) as a picture; written next to the target first, then swapped in
        private static void Export(Document d, Shape s, string path, cdrFilter filter, int dpi)
        {
            var tmp = path + (filter == cdrFilter.cdrPNG ? ".tmp.png" : ".tmp.jpg");
            d.ClearSelection();
            s.CreateSelection();
            var f = d.ExportBitmap(tmp, filter, cdrExportRange.cdrSelection, cdrImageType.cdrRGBColorImage, 0, 0, dpi, dpi,
                                   cdrAntiAliasingType.cdrNormalAntiAliasing, false, false, true, false, cdrCompressionType.cdrCompressionNone);
            f.Finish();
            if (!File.Exists(tmp)) throw new ToolStop("CorelDRAW did not save the picture of the " + s.Name + " box.");
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        private static string Merge(string a, string b)
        {
            var words = (a ?? "").Split(' ').Concat((b ?? "").Split(' ')).Where(w => w.Length > 0);
            return string.Join(" ", words.Distinct(StringComparer.OrdinalIgnoreCase));
        }
    }
}
