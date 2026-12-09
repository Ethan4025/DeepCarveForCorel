using System;
using System.Collections.Generic;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Paints, finishes and special panels (2026-12-04): Save paint palette (Paint menu, 2026-12-06; Paint or gold leaf is
    /// listed with the Paint menu's other entries in FillsTools),
    /// Granite per piece (off the menus 2026-12-06; the Granite tab runs it by id) and Finish swatch (Granite), Bas-relief look and Etched portrait panel (Panels). The work is in FillsPaints,
    /// FillsFinishes, FillsPerPiece, FillsRelief and FillsEtch.
    /// </summary>
    internal static class FillsSpecialTools
    {
        internal static IEnumerable<ToolDef> Tools()
        {
            yield return new ToolDef
            {
                Id = "lettering.paint-palette", Group = "Paint", Section = null, Caption = "Save paint palette",
                Tip = "Saves the Lithichrome and metallic paints as a CorelDRAW color palette in Documents\\DeepCarve\\Palettes, to open in the Palette Manager.",
                Run = a =>
                {
                    var path = FillsPaints.SavePalette();
                    ToolDialogs.Info("Save paint palette", "Saved: " + path + "\n\nTo use it: Window > Color palettes > Palette Manager, then Open palette and pick this file.");
                }
            };
            yield return new ToolDef
            {
                Id = "fills.per-piece", Group = null, Caption = "Granite per piece", Run = FillsPerPiece.Run,
                Tip = "Gives each granite piece (statue, die, base...) its own granite: the selected pieces, or every piece on the page. " +
                      "Lettering and art on a piece are left alone. The proof info bar lists the granite per piece."
            };
            yield return new ToolDef
            {
                Id = "fills.finish-swatch", Group = "Granite", Section = "More", Caption = "Finish swatch", Run = FillsFinishes.Run,
                Tip = "Shows the selected faces, panels or edges as blued frost, steel-shot frost, stippled, bush-hammered (axed), rock pitch edge " +
                      "or buffed polish on the proof. Pick No finish swatch to take it off; a remembered granite comes back."
            };
            yield return new ToolDef
            {
                Id = "panels.bas-relief", Group = "Panels", Section = "Special panels", Caption = "Bas-relief look", Run = FillsRelief.Run,
                Tip = "Makes the selected emblem or panel look carved in low relief on the proof: soft shadow and highlight copies behind it " +
                      "(never plotted). Marked Bas-relief. Run it on a bas-relief group to take the look off.",
                Keys = "Hold Ctrl to change how far it stands out first."
            };
            yield return new ToolDef
            {
                Id = "panels.etched", Group = "Panels", Section = "Special panels", Caption = "Etched portrait panel", Run = FillsEtch.Run,
                Tip = "Turns the selected photo into an etching preview (gray on black) on a black panel, marked Laser etching or Hand diamond etching. " +
                      "The photo is kept hidden inside. Warns when the granite is too light to etch well."
            };
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            yield return new SettingDef
            {
                Key = FillsFinishes.TileKey, Group = "Granite", Label = "Finish swatch tile size",
                Help = "How big one tile of a finish swatch (blued frost, stippled...) is on the drawing.", Default = 4, Min = 0.5, Max = 48
            };
            yield return new SettingDef
            {
                Key = FillsRelief.DepthKey, Group = "Panels", Label = "Bas-relief depth",
                Help = "How far the shadow and highlight of the Bas-relief look are offset from the carving.", Default = 0.05, Min = 0.005, Max = 0.5
            };
            yield return new SettingDef
            {
                Key = FillsRelief.ShadowKey, Group = "Panels", Label = "Bas-relief shadow darkness", Unit = "%",
                Help = "How dark the Bas-relief shadow is (100 = black).", Default = 70, Min = 10, Max = 100
            };
            yield return new SettingDef
            {
                Key = FillsEtch.MarginKey, Group = "Panels", Label = "Etched panel border",
                Help = "The black border around the photo on an etched portrait panel.", Default = 0.5, Min = 0, Max = 12
            };
            yield return new SettingDef
            {
                Key = FillsEtch.LightKey, Group = "Panels", Label = "Too light to etch above", Unit = "%",
                Help = "Etched portrait panel warns when the granite under it is lighter than this (0 black, 100 white).", Default = 35, Min = 5, Max = 95
            };
            yield return new SettingDef
            {
                Key = FillsEtch.DpiKey, Group = "Panels", Label = "Etching preview resolution", Unit = "px/in",
                Help = "Pixels per inch of the etching preview picture.", Default = 200, Min = 72, Max = 600
            };
        }
    }

    /// <summary>Small checks the paint, finish and panel tools share.</summary>
    internal static class FillsSpecial
    {
        /// <summary>The selected top-level shapes, without the proof info bar and joint lines.</summary>
        internal static List<Shape> TopLevel(ShapeRange sel)
        {
            var list = new List<Shape>();
            if (sel == null) return list;
            foreach (Shape s in sel)
            {
                try { if (Proofs.ProofInfoBar.IsInfoBar(s) || Pieces.IsJoint(s)) continue; } catch { continue; }
                list.Add(s);
            }
            return list;
        }

        /// <summary>False for a locked shape, or one on a locked, hidden-from-editing or special layer.</summary>
        internal static bool Editable(Shape s)
        {
            try
            {
                if (s.Locked) return false;
                var l = s.Layer;
                return l == null || (l.Editable && !l.IsSpecialLayer);
            }
            catch { return false; }
        }

        internal static bool CanFill(Shape s)
        {
            try { return s.CanHaveFill; } catch { return false; }
        }

        internal static bool IsBitmap(Shape s)
        {
            try { return s.Type == cdrShapeType.cdrBitmapShape; } catch { return false; }
        }
    }
}
