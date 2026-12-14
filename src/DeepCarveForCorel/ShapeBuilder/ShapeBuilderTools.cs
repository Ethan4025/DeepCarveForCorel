using System;
using System.Collections.Generic;
using System.IO;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel.ShapeBuilder
{
    /// <summary>
    /// The Shape Builder's entries in the toolbar drop-downs (registered in <see cref="ToolCatalog"/>) and its settings
    /// (docs\ShapeBuilder_Bridge.md section 6): the shared folder, the unit, the end view, the granite of a new piece and
    /// the end view gap (Shapes group), and the Gemstone photo size and automatic import (Granite group).
    /// </summary>
    internal static class ShapeBuilderTools
    {
        /// <summary>The shared folder where the Shape Builder's custom shapes and lists are kept (text setting).</summary>
        public const string FolderKey = "shapebuilder.folder";
        /// <summary>"in" or "ft" (2-6 style): how the Shape Builder shows sizes (text setting).</summary>
        public const string UnitKey = "shapebuilder.unit";
        /// <summary>1 = draw the end view beside the piece on Insert.</summary>
        public const string EndViewKey = "shapebuilder.endView";
        /// <summary>The granite of a new piece (the builder's granite id, e.g. "georgia-grey"; text setting).</summary>
        public const string GraniteKey = "shapebuilder.granite";
        /// <summary>The gap between the piece and its end view, inches.</summary>
        public const string GapKey = "shapebuilder.gap";
        /// <summary>How many inches one Gemstone granite photo covers (one tile), when the photo list does not say.</summary>
        public const string PhotoSizeKey = "shapebuilder.photo-size";
        /// <summary>1 = add the Gemstone granite photos to the DeepCarve granite library by itself when the Shape Builder opens.</summary>
        public const string AutoGemstoneKey = "shapebuilder.auto-gemstone";
        /// <summary>
        /// 1 = this PC shows the developer-only DeepCarve window checks; off by default. Since owner Q11 (2026-12-07) it no
        /// longer gives the Shape Builder's Admin tools: the DeepCarve account decides those (<see cref="AdminFrom"/>).
        /// </summary>
        public const string AdminKey = "shapebuilder.admin";
        /// <summary>Move3D step 3 (owner, 2026-12-14): 1 = stretching a face in the 3D view also moves the pieces round it
        /// (its base grows with it, pieces beside it move out). On by default.</summary>
        public const string StretchAutoKey = "shapebuilder.stretch-auto-scale";
        /// <summary>Move3D step 3: 1 = a stretched face grows equally both ways from the piece's centre (else the opposite
        /// face stays put). Off by default.</summary>
        public const string StretchCenterKey = "shapebuilder.stretch-center";

        private const string DefaultUnit = "in";
        private const string DefaultGranite = "georgia-grey";

        internal static IEnumerable<ToolDef> Tools()
        {
            yield return new ToolDef
            {
                Id = "shapes.builder", Group = "Shapes", Section = "Stone", Caption = "Open Shape Builder",
                Tip = "Opens the DeepCarve Shape Builder: design a granite piece (tablet, base, slant, bench and more), set the finish of every face and put it on the drawing. With a built piece selected it opens that piece.",
                Run = a => ShapeBuilderDocker.Show("edit")
            };
            // Add Gemstone granites (fills.gemstone) left the menus in toolbar round 2 and its hidden id was removed (T1):
            // the shop setup and the automatic import add them (setting "Add Gemstone granites")
        }

        internal static IEnumerable<SettingDef> Settings()
        {
            KeepText();
            yield return new SettingDef
            {
                Key = FolderKey, Group = "Shapes", Label = "Shape Builder folder", Unit = "", Kind = "text", DefaultText = DefaultFolder,
                Help = "Where the Shape Builder keeps custom shapes and lists. Use a shared network folder so every PC sees the same shapes and lists. Empty: Documents\\DeepCarve\\Shape Builder. Set on each PC."
            };
            yield return new SettingDef
            {
                Key = UnitKey, Group = "Shapes", Label = "Shape Builder sizes shown in", Unit = "", Kind = "choice", Options = new[] { "in", "ft" },
                Help = "How sizes are written in the Shape Builder: Inches (36 x 8 x 24) or Ft - Inch (3-0 x 0-8 x 2-0). Size boxes take both, whichever is chosen: inches like 36 or 36 1/2, or feet and inches like 3-6 or 3' 6\"."
            };
            yield return new SettingDef
            {
                Key = EndViewKey, Group = "Shapes", Label = "Draw the end view", Unit = "on/off", Default = 1, Min = 0, Max = 1,
                Help = "Insert also draws the piece's end (side profile) beside it. It is a drawing only: never filled, never plotted."
            };
            yield return new SettingDef
            {
                Key = GapKey, Group = "Shapes", Label = "End view gap", Unit = "in", Default = 6, Min = 0, Max = 120,
                Help = "The space between the piece and its end view."
            };
            yield return new SettingDef
            {
                Key = GraniteKey, Group = "Shapes", Label = "Granite of a new piece", Unit = "", Kind = "text", DefaultText = DefaultGranite,
                Help = "The granite a new Shape Builder piece starts with, as the builder names it (for example georgia-grey)."
            };
            yield return new SettingDef
            {
                Key = PhotoSizeKey, Group = "Granite", Label = "Gemstone photo size",
                Help = "How many inches one Gemstone granite photo covers when it is used as a granite fill (one tile), when the photo list does not say.",
                Unit = "in", Default = 12, Min = 1, Max = 120
            };
            yield return new SettingDef
            {
                Key = AutoGemstoneKey, Group = "Granite", Label = "Add Gemstone granites",
                Help = "When the Shape Builder opens, new Gemstone granite photos are added to DeepCarve's granite library.",
                Unit = "on/off", Default = 1, Min = 0, Max = 1
            };
            yield return new SettingDef
            {
                Key = StretchAutoKey, Group = "Shapes", Label = "Stretch: Auto scale", Unit = "on/off", Default = 1, Min = 0, Max = 1,
                Help = "Dragging a face's arrow in the Shape Builder's 3D view also moves the pieces round it: the base grows with the die and keeps its margin, pieces beside it move out. Off: only the piece changes. Also on the 3D view bar."
            };
            yield return new SettingDef
            {
                Key = StretchCenterKey, Group = "Shapes", Label = "Stretch: Center", Unit = "on/off", Default = 0, Min = 0, Max = 1,
                Help = "Dragging a face's arrow grows the piece equally both ways from its centre. Off: the opposite face stays where it is. Also on the 3D view bar."
            };
            yield return new SettingDef
            {
                Key = AdminKey, Group = "Shapes", Label = "Developer checks on this PC", Unit = "on/off", Default = 0, Min = 0, Max = 1,
                Help = "Shows the DeepCarve window checks (for developers) on this PC. It no longer gives Shape Builder rights: your DeepCarve account decides those (an admin account, or one allowed to change pricing settings). Set on each PC."
            };
        }

        /// <summary>The default shared folder: Documents\DeepCarve\Shape Builder (or under the DeepCarve folder setting).</summary>
        public static string DefaultFolder => ToolPaths.Own("Shape Builder");

        /// <summary>
        /// The shared folder in use (created): the folder typed in Settings when it is a whole path and can be made,
        /// else the default.
        /// </summary>
        public static string Folder
        {
            get
            {
                KeepText();
                var set = (ToolSettings.Text(FolderKey) ?? "").Trim().Trim('"');
                if (set.Length > 0)
                {
                    try
                    {
                        set = Environment.ExpandEnvironmentVariables(set);
                        if (Path.IsPathRooted(set))
                        {
                            var full = Path.GetFullPath(set);
                            Directory.CreateDirectory(full);
                            return full;
                        }
                    }
                    catch (Exception ex) { Log.Write("shape builder: shared folder not usable, the default is used: " + ex.Message); }
                }
                return DefaultFolder;
            }
        }

        /// <summary>The folder as typed (or the default), without creating it: for messages.</summary>
        public static string FolderText
        {
            get
            {
                var set = (ToolSettings.Text(FolderKey) ?? "").Trim().Trim('"');
                return set.Length > 0 ? set : DefaultFolder;
            }
        }

        public static string Unit
        {
            get
            {
                var u = (ToolSettings.Text(UnitKey) ?? "").Trim().ToLowerInvariant();
                return u.StartsWith("f") || u == "'" ? "ft" : "in";
            }
        }

        public static bool EndView => ToolSettings.Switch(EndViewKey, true);

        /// <summary>
        /// The Admin tools are shown (shape Save and edit controls, the Admin tab) and saves to the shared folder are allowed.
        /// Sent as "admin". Owner Q11 (2026-12-07): only the DeepCarve account decides: role "admin", or an account whose
        /// permissions include the pricing settings (shops make their own roles, so another role with that permission counts
        /// too). Signed out, or any other account: no Admin tools, and the page hides them. The switch on this PC
        /// (shapebuilder.admin) no longer counts here: it only shows the developer DeepCarve window checks.
        /// </summary>
        public static bool Admin { get { try { var a = Account(); return AdminFrom(a.Role, a.CanEditPricing).Admin; } catch { return false; } } }

        /// <summary>The words of a save refused for want of Admin rights, saying which rule refused it.</summary>
        public static string NotAdminText { get { try { var a = Account(); return AdminFrom(a.Role, a.CanEditPricing).Why; } catch { return SbStore.NotAdmin; } } }

        /// <summary>The switch on this PC alone: only the developer-only DeepCarve window checks use it.</summary>
        internal static bool SwitchOn { get { try { return ToolSettings.Switch(AdminKey, false); } catch { return false; } } }

        // the signed-in account's role and pricing settings permission, or nulls when signed out or when DeepCarve gave none
        private static (string Role, bool? CanEditPricing) Account()
        {
            try
            {
                if (!SbPricing.SignedIn) return (null, null);
                var acc = AddonRuntime.Session?.Account;
                return (acc?.Role, acc?.CanEditPricing);
            }
            catch { return (null, null); }
        }

        /// <summary>
        /// The rule, without CorelDRAW or settings (SbQuoteSelfTest checks it): role "admin" (any case) or the pricing
        /// settings permission true is Admin. Anything else is not: signed out (no role), the permission false or not given.
        /// </summary>
        internal static (bool Admin, string Why) AdminFrom(string role, bool? canEditPricing)
        {
            if (!string.IsNullOrWhiteSpace(role) && string.Equals(role.Trim(), "admin", StringComparison.OrdinalIgnoreCase)) return (true, null);
            if (canEditPricing == true) return (true, null);
            if (string.IsNullOrWhiteSpace(role) && canEditPricing == null) return (false, SbStore.NotAdmin);
            return (false, "Only a DeepCarve admin, or an account allowed to change pricing settings, can save shapes and lists in the Shape Builder. Your DeepCarve account may not"
                           + (string.IsNullOrWhiteSpace(role) ? "." : " (its type is " + role.Trim() + ")."));
        }

        public static double Gap
        {
            get
            {
                var g = ToolSettings.Number(GapKey, 6);
                return g >= 0 && g <= 120 ? g : 6;
            }
        }

        public static string Granite
        {
            get
            {
                var g = (ToolSettings.Text(GraniteKey) ?? "").Trim();
                return g.Length > 0 ? g : DefaultGranite;
            }
        }

        /// <summary>The settings as the page gets them (hello and the settings event): { folder, unit, endView, granite, gap,
        /// exact3d, stepShapeOnly, stretchAuto, stretchCenter } (stretchAuto / stretchCenter: the 3D view's stretch arrow, Move3D
        /// step 3; exact3d: Exact 3D (OpenCascade) on, branch opencascade; stepShapeOnly: Save STEP's
        /// "Shape only" as chosen last on this PC, owner 2026-12-10).</summary>
        public static object PageSettings()
        {
            // the folder as set (not created or checked here: this is read every few seconds and a network folder can be slow)
            string folder;
            try { folder = Environment.ExpandEnvironmentVariables(FolderText); } catch { folder = FolderText; }
            return new { folder, unit = Unit, endView = EndView, granite = Granite, gap = Gap, exact3d = DeepCarve.Corel.Proof3D.Exact3D.On,
                         stepShapeOnly = DeepCarve.Corel.Proof3D.Exact3D.ShapeOnlyLast,
                         stretchAuto = ToolSettings.Switch(StretchAutoKey, true), stretchCenter = ToolSettings.Switch(StretchCenterKey, false) };
        }

        // The Settings page shows a setting as a text box when its saved value is text. An empty or missing value is
        // written back as the default, so the page always shows the value in use. Written on this PC only (Remember),
        // never into the shop file: the default folder is a path on this PC.
        private static void KeepText()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(ToolSettings.Text(FolderKey))) ToolSettings.RememberText(FolderKey, DefaultFolder);
                if (string.IsNullOrWhiteSpace(ToolSettings.Text(UnitKey))) ToolSettings.RememberText(UnitKey, DefaultUnit);
                if (string.IsNullOrWhiteSpace(ToolSettings.Text(GraniteKey))) ToolSettings.RememberText(GraniteKey, DefaultGranite);
            }
            catch (Exception ex) { Log.Write("shape builder: text settings not kept: " + ex.Message); }
        }
    }
}
