using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel.Workspace
{
    /// <summary>
    /// The DeepCarve Tools toolbar: one hosted control (Addon\AppUI.xslt) that starts with the DeepCarve wave mark and
    /// wordmark (<see cref="DeepCarveLogo"/>), then draws a drop-down button per group of design tools (Granite, Paint,
    /// Panels, Lettering, Shapes, Effects, Design, Library, Emblems, Lines, Plot, Arrange), then a (?) that opens the Help tab of
    /// the DeepCarve Tools docker and a cog that opens the DeepCarve Settings docker.
    /// Each drop-down lists the group's tools from <see cref="ToolCatalog"/>; a click runs the tool with the Ctrl /
    /// Shift keys held at that moment. The DeepCarve menu of CorelDRAW's menu bar shows the same drop-downs
    /// (<see cref="DeepCarveMenu"/>), so every tool has exactly two ways in: this toolbar and that menu.
    /// </summary>
    public sealed class ToolsToolbarHost : UserControl
    {
        private static readonly Brush Navy = Frozen(new SolidColorBrush(Color.FromRgb(0x17, 0x3C, 0x79)));
        private static readonly Brush Text = Frozen(new SolidColorBrush(Color.FromRgb(0x37, 0x41, 0x51)));
        private static readonly Brush Muted = Frozen(new SolidColorBrush(Color.FromRgb(0x6b, 0x72, 0x80)));
        private static readonly Brush Hover = Frozen(new SolidColorBrush(Color.FromArgb(0x1F, 0x17, 0x3C, 0x79)));
        private static readonly Brush Pressed = Frozen(new SolidColorBrush(Color.FromArgb(0x3D, 0x17, 0x3C, 0x79)));
        private static readonly Brush Edge = Frozen(new SolidColorBrush(Color.FromArgb(0x59, 0x17, 0x3C, 0x79)));
        private static readonly Brush Rule = Frozen(new SolidColorBrush(Color.FromArgb(0x40, 0x6b, 0x72, 0x80)));

        /// <summary>One line per group: what is in its drop-down (the group button's tooltip). Plain lowercase descriptions; only the names the owner asked for in Title Case (Set Grayscale, Letter Size, Font Sizes, Stroke to Shape) keep their capitals.</summary>
        internal static string GroupTip(string group)
        {
            switch (group)
            {
                case "Granite": return "Granite tools: apply granite, Set Grayscale and bring back granite, granite pieces (set piece type, mark as granite piece, not a granite piece, insert in another granite), finish swatches, and add a granite to the library.";
                case "Paint": return "Paint tools: Lithichrome and metallic paint, gold, silver and copper leaf, take the paint off, save the paint palette.";
                case "Panels": return "Panel tools: build V-cut panels and space objects and lettering exactly.";
                case "Lettering": return "Lettering tools: add a family name, names and dates or an epitaph, steeled, dusted and shadow outlines, Letter Size, engraving types and outlined letters, font sets and Font Sizes, welding letters, lettering checks and the letter count, cut presets, and the lot number.";
                case "Shapes": return "Shape tools: granite pieces, 3-D look, reflection and arcs, moldings, vases, benches and the sundial.";
                case "Effects": return "Effects tools: chisel bevel (V-cut look), remove bevels, and hide or show the drop shadows, inner shadows, chisel bevels and plain see-through of the drawing.";
                case "Design": return "Design tools: Band, a sunk frosted band on a die or tablet, plain or patterned, with a live preview.";
                case "Library": return "Library: the shop library of monument templates and emblems (place, save, replace an emblem, resize a template), Import Monu-Cad and Import Flexi.";
                // owner Q1, 2026-12-08: emblems get their own drop-down (emblems round 1, 2026-12-09)
                case "Emblems": return "Emblem tools: mark as emblem, not an emblem, compound emblems that touch into one piece, and uncompound it again. Panels built with the Panels tools count as emblems without a mark.";
                case "Lines": return "Line tools: stroke widths, contour, Stroke to Shape, checks and clean-up.";
                case "Plot": return "Plot tools: gray design from outlines and make cuttable, plot pages and marks, exports (PDF, AI, PLT, picture), quick print, proof, size and area.";
                case "Arrange": return "Arrange tools: mirror copy, true size, scale to line, and layers.";
                default: return group + " tools.";
            }
        }

        // a glyph per group on a 24 x 24 grid: stroked, filled
        internal static string[] GroupGlyph(string group)
        {
            switch (ToolCatalog.GroupName(group))
            {
                case "Granite": return new[] { "M12,3 C12,3 5,11 5,15 A7,7 0 0 0 19,15 C19,11 12,3 12,3 Z", null };
                case "Paint": return new[] { "M14,3 L21,10 13,18 6,11 Z M6,11 C3,14 3,19 4,20 C5,21 9,20 12,17", null };
                // Effects: a chiseled V seen end-on with a light ray (bevel and shadow)
                case "Effects": return new[] { "M3,6 L12,18 21,6 M7.5,6 L12,12 16.5,6", "M19,13 h3 v2 h-3 Z M17.5,17 h3 v2 h-3 Z" };
                case "Design": return new[] { "M3,12 C5,7 7,7 9,12 C11,17 13,17 15,12 C17,7 19,7 21,12 M3,5 L21,5 M3,19 L21,19", null };
                case "Library": return new[] { "M4,4 L8,4 8,20 4,20 Z M10,4 L14,4 14,20 10,20 Z M16,5 L19.5,4 22,19 18.5,20 Z", null };
                // Emblems: a shield with a cross on it (2026-12-09)
                case "Emblems": return new[] { "M12,2.5 L20,5.5 C20,13 17,18.5 12,21.5 C7,18.5 4,13 4,5.5 Z M12,7 L12,17 M8.5,10.5 L15.5,10.5", null };
                case "Panels": return new[] { "M3,5 L21,5 21,19 3,19 Z M7,9 L17,9 17,15 7,15 Z", null };
                case "Lettering": return new[] { "M5,5 L19,5 M12,5 L12,20 M9,20 L15,20", null };
                case "Shapes": return new[] { "M4,21 L4,10 C4,6 8,4.5 12,6.5 C16,4.5 20,6 20,10 L20,21 Z M2,21 L22,21", null };
                case "Lines": return new[] { "M4,20 L20,4 M4,13 L13,4 M11,20 L20,11", null };
                case "Plot": return new[] { "M5,18 C5,8 19,16 19,6", "M2.5,15.5 h5 v5 h-5 Z M16.5,3.5 h5 v5 h-5 Z" };
                case "Arrange": return new[] { "M4,3 L4,21 M8,6 L19,6 19,10 8,10 Z M8,14 L15,14 15,18 8,18 Z", null };
                default: return new[] { "M13,2 L5,13 11,13 10,22 19,10 13,10 Z", null };
            }
        }

        // the (?) and the cog
        private static readonly string[] HelpGlyph = { "M12,2.5 A9.5,9.5 0 1 0 12.01,2.5 Z M9.2,9.2 C9.2,6 14.8,6 14.8,9.2 C14.8,11.4 12,11.6 12,14", "M10.8,16.4 h2.4 v2.4 h-2.4 Z" };
        private static readonly string[] CogGlyph =
        {
            "M12,8.6 A3.4,3.4 0 1 0 12.01,8.6 Z M12,2.5 L12,5 M12,19 L12,21.5 M2.5,12 L5,12 M19,12 L21.5,12 M5.3,5.3 L7.1,7.1 M16.9,16.9 L18.7,18.7 M5.3,18.7 L7.1,16.9 M16.9,7.1 L18.7,5.3 M12,5 A7,7 0 1 0 12.01,5 Z",
            null
        };

        public ToolsToolbarHost() : this(null) { }

        public ToolsToolbarHost(object app)
        {
            Focusable = false; IsTabStop = false;
            Background = Brushes.Transparent;
            try
            {
                DockerUI.UseAddonFolder();
                // the update check, once per CorelDRAW start, in the background a little later (owner, 2026-12-09)
                Updates.UpdateService.EnsureStarted();
                DeepCarveCommands.Use(app);
                ToolKit.Use(app);
                DeepCarveMenu.Register(app);
                var bar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                // the wave mark left of the blue DeepCarve wordmark, sized to the 34 px toolbar (vector: crisp at any scale)
                var logo = DeepCarveLogo.Lockup(26, 15);
                logo.Margin = new Thickness(4, 0, 8, 0);
                bar.Children.Add(logo);
                foreach (var g in ToolCatalog.Groups) bar.Children.Add(GroupButton(g));
                // My buttons (owner answer 4, 2026-12-08): the buttons this PC chose (Tools\MyButtons.cs), still on this one row,
                // then the button that opens the My buttons window; a right-click on the toolbar opens it too
                // 2026-12-08: no 6-button limit any more, so the chosen buttons go LAST (after Help, Settings and the window
                // toggle): when the row is wider than the screen, CorelDRAW cuts off only chosen buttons, never the fixed ones
                _mine = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                FillMine();
                bar.Children.Add(IconButton(PickGlyph, "My buttons: choose the DeepCarve tools that show as buttons on this toolbar (this PC only)", MyButtonsWindow.Open));
                var pick = new MenuItem { Header = new TextBlock { Text = "Choose my buttons" } };
                pick.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { MyButtonsWindow.Open(); } catch (Exception ex) { Log.Write("tools toolbar: my buttons not opened: " + ex.Message); }
                }), System.Windows.Threading.DispatcherPriority.Background);
                ContextMenu = new ContextMenu { FontSize = 13 };
                ContextMenu.Items.Add(pick);
                Loaded += (s, e) => { MyButtons.Changed -= OnMineChanged; MyButtons.Changed += OnMineChanged; };
                Unloaded += (s, e) => MyButtons.Changed -= OnMineChanged;
                MyButtons.Changed += OnMineChanged;
                bar.Children.Add(new Border { Width = 1, Height = 20, Background = Rule, Margin = new Thickness(5, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
                bar.Children.Add(IconButton(HelpGlyph, "Help: how the DeepCarve tools, orders, proofs and plot files work", () => ToolsDocker.Show("help")));
                bar.Children.Add(IconButton(CogGlyph, "DeepCarve Settings: the shop folder, tool settings, tolerances, engraving by color and the granite library, in their own docker", () => DeepCarveCommands.Run("settings")));
                bar.Children.Add(WindowToggle.Make());   // the DeepCarve window on/off (Docker\WindowToggle.cs)
                bar.Children.Add(_mine);   // FillMine starts it with its own divider
                Content = bar;
                _bar = bar;
                bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Width = Math.Ceiling(bar.DesiredSize.Width) + 4; Height = 34;
                Log.Write("tools toolbar: loaded (" + ToolCatalog.All.Count + " tools, " + _mine.Children.OfType<Button>().Count() + " of my buttons)");
            }
            catch (Exception ex) { Log.Write("tools toolbar: not loaded: " + ex.Message); }
        }

        // ------------------------------------------------------------ My buttons

        // a 2 x 2 grid with a plus in the last square
        private static readonly string[] PickGlyph = { "M4,4 h6 v6 h-6 Z M14,4 h6 v6 h-6 Z M4,14 h6 v6 h-6 Z M17,13.5 L17,20.5 M13.5,17 L20.5,17", null };

        private StackPanel _bar, _mine;

        /// <summary>Draws this PC's chosen buttons (a rule before them when there are any). Never throws.</summary>
        private void FillMine()
        {
            if (_mine == null) return;
            _mine.Children.Clear();
            List<MyButtons.Choice> chosen;
            try { chosen = MyButtons.Chosen(); }
            catch (Exception ex) { Log.Write("tools toolbar: my buttons not read: " + ex.Message); return; }
            if (chosen.Count == 0) return;
            _mine.Children.Add(new Border { Width = 1, Height = 20, Background = Rule, Margin = new Thickness(5, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
            foreach (var c in chosen)
            {
                var id = c.Id;
                var b = new Button
                {
                    Content = new TextBlock { Text = c.Caption, Foreground = Text, FontSize = 12, Margin = new Thickness(0, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center },
                    Template = ButtonTemplate(), Focusable = false, IsTabStop = false,
                    Height = 30, Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(1, 0, 1, 0), Cursor = Cursors.Arrow
                };
                if (!string.IsNullOrWhiteSpace(c.Tip)) b.ToolTip = Tip(c.Tip);
                System.Windows.Automation.AutomationProperties.SetName(b, c.Caption);
                b.Click += (s, e) => MyButtons.Run(id);
                _mine.Children.Add(b);
            }
        }

        // a new list was saved in the My buttons window: the buttons are drawn again and the toolbar takes its new width
        private void OnMineChanged()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    FillMine();
                    if (_bar == null) return;
                    _bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    Width = Math.Ceiling(_bar.DesiredSize.Width) + 4;
                    InvalidateMeasure();
                    Log.Write("tools toolbar: my buttons drawn again (" + _mine.Children.OfType<Button>().Count() + ")");
                }
                catch (Exception ex) { Log.Write("tools toolbar: my buttons not drawn again: " + ex.Message); }
            }));
        }

        private Button GroupButton(string group)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Glyph(GroupGlyph(group), 18));
            row.Children.Add(new TextBlock { Text = group, Foreground = Text, FontSize = 12, Margin = new Thickness(5, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new Path { Data = Geometry.Parse("M0,0 L7,0 3.5,4 Z"), Fill = Muted, Margin = new Thickness(5, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var b = new Button
            {
                Content = row, ToolTip = Tip(GroupTip(group)), Template = ButtonTemplate(), Focusable = false, IsTabStop = false,
                Height = 30, Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(1, 0, 1, 0), Cursor = Cursors.Arrow
            };
            System.Windows.Automation.AutomationProperties.SetName(b, group + " tools");
            b.Click += (s, e) =>
            {
                try
                {
                    var menu = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom, FontSize = 13 };
                    Fill(menu.Items, group);
                    menu.IsOpen = true;
                }
                catch (Exception ex) { Log.Write("tools toolbar: menu not opened: " + ex.Message); }
            };
            return b;
        }

        private Button IconButton(string[] glyph, string tip, Action click)
        {
            var b = new Button
            {
                Content = Glyph(glyph, 18), ToolTip = Tip(tip), Template = ButtonTemplate(), Focusable = false, IsTabStop = false,
                Height = 30, Width = 32, Padding = new Thickness(0), Margin = new Thickness(1, 0, 1, 0), Cursor = Cursors.Arrow
            };
            System.Windows.Automation.AutomationProperties.SetName(b, tip.Split(':')[0]);
            b.Click += (s, e) =>
            {
                try { click(); }
                catch (Exception ex) { Log.Write("tools toolbar: " + tip.Split(':')[0] + " failed: " + ex.Message); }
            };
            return b;
        }

        /// <summary>
        /// Opens a group's drop-down at the mouse pointer: what the DeepCarve menu's group entries do (CorelDRAW's own
        /// menus cannot list the add-on's tools, so the same drop-down as the toolbar's opens where the menu was).
        /// </summary>
        internal static void ShowGroupAtPointer(string group)
        {
            group = ToolCatalog.GroupName(group);
            try
            {
                var menu = new ContextMenu { Placement = PlacementMode.MousePoint, FontSize = 13, StaysOpen = false };
                menu.Items.Add(new MenuItem { Header = group.ToUpperInvariant() + " TOOLS", IsEnabled = false, FontSize = 10, Padding = new Thickness(4, 4, 12, 1) });
                menu.Items.Add(new Separator());
                Fill(menu.Items, group);
                // keyboard: the arrows and Enter work at once (first tool focused), Esc closes
                var openedAt = DateTime.MinValue; bool reopened = false;
                menu.Opened += (s, e) =>
                {
                    openedAt = DateTime.UtcNow;
                    try
                    {
                        var first = menu.Items.OfType<MenuItem>().FirstOrDefault(i => i.IsEnabled);
                        if (first != null) Keyboard.Focus(first);
                    }
                    catch { }
                };
                // this drop-down has no owner window (it opens from CorelDRAW's own menu): if CorelDRAW takes the mouse
                // back and it closes at once, before anyone could click, it is opened once more
                menu.Closed += (s, e) =>
                {
                    if (reopened || (DateTime.UtcNow - openedAt).TotalMilliseconds > 300) return;
                    reopened = true;
                    Log.Write("DeepCarve menu: " + group + " closed at once; opened again");
                    menu.Dispatcher.BeginInvoke(new Action(() => { try { menu.IsOpen = true; } catch { } }),
                        System.Windows.Threading.DispatcherPriority.Background);
                };
                menu.IsOpen = true;
            }
            catch (Exception ex) { Log.Write("DeepCarve menu: " + group + " not opened: " + ex.Message); }
        }

        /// <summary>Adds a group's tools to a menu (the toolbar's drop-down, and the DeepCarve menu's group entries).</summary>
        internal static void Fill(ItemCollection items, string group)
        {
            string section = null; bool first = true;
            // a tool with a Sub goes into that submenu of its section (e.g. Paint > Leaf), made where the first of them stands
            var subs = new Dictionary<string, MenuItem>();
            foreach (var t in ToolCatalog.InGroup(group))
            {
                if (!first && t.Section != section) { items.Add(new Separator()); subs.Clear(); }
                if (t.Section != null && (first || t.Section != section))
                    items.Add(new MenuItem { Header = t.Section.ToUpperInvariant(), IsEnabled = false, FontSize = 10, Padding = new Thickness(4, 4, 12, 1) });
                section = t.Section; first = false;
                var into = items;
                if (!string.IsNullOrEmpty(t.Sub))
                {
                    if (!subs.TryGetValue(t.Sub, out var sub))
                    {
                        sub = new MenuItem { Header = new TextBlock { Text = t.Sub }, Padding = new Thickness(4, 4, 12, 4) };
                        subs[t.Sub] = sub; items.Add(sub);
                    }
                    into = sub.Items;
                }
                // Header as a TextBlock: an underscore in a caption is shown, not taken as a keyboard accelerator
                // a tool whose caption follows the drawing (Hide effects / Show effects) is asked each time the menu opens
                string caption = t.Caption;
                if (t.LiveCaption != null) { try { caption = t.LiveCaption() ?? t.Caption; } catch { caption = t.Caption; } }
                var item = new MenuItem { Header = new TextBlock { Text = caption }, Padding = new Thickness(4, 4, 12, 4) };
                var tip = t.Tip + (string.IsNullOrEmpty(t.Keys) ? "" : "\n\n" + t.Keys);
                if (!string.IsNullOrWhiteSpace(tip)) item.ToolTip = Tip(tip);
                // no shortcut column: Ctrl / Shift variants are not keyboard shortcuts, they are described in the tooltip
                var id = t.Id;
                item.Click += (s, e) =>
                {
                    var m = Keyboard.Modifiers;
                    var args = new ToolArgs { Ctrl = (m & ModifierKeys.Control) != 0, Shift = (m & ModifierKeys.Shift) != 0 };
                    // after the menu has closed, so a dialog or a click on the drawing is not under it
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => ToolCatalog.Run(id, args)),
                        System.Windows.Threading.DispatcherPriority.Background);
                };
                into.Add(item);
            }
            // an empty menu shows one grayed-out line
            if (first) items.Add(new MenuItem { Header = "Nothing here yet", IsEnabled = false });
        }

        private static object Tip(string text) => new TextBlock { Text = text, MaxWidth = 340, TextWrapping = TextWrapping.Wrap };

        private static ControlTemplate _template;
        private static ControlTemplate ButtonTemplate()
        {
            if (_template != null) return _template;
            var border = new FrameworkElementFactory(typeof(Border), "bd");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            var t = new ControlTemplate(typeof(Button)) { VisualTree = border };
            var over = new Trigger { Property = IsMouseOverProperty, Value = true };
            over.Setters.Add(new Setter(Border.BackgroundProperty, Hover, "bd"));
            over.Setters.Add(new Setter(Border.BorderBrushProperty, Edge, "bd"));
            var down = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            down.Setters.Add(new Setter(Border.BackgroundProperty, Pressed, "bd"));
            t.Triggers.Add(over); t.Triggers.Add(down);
            t.Seal();
            return _template = t;
        }

        internal static FrameworkElement Glyph(string[] glyph, double size)
        {
            var grid = new Grid { Width = 24, Height = 24 };
            if (glyph[0] != null)
                grid.Children.Add(new Path
                {
                    Data = Geometry.Parse(glyph[0]), Stroke = Navy, StrokeThickness = 2,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
                });
            if (glyph[1] != null) grid.Children.Add(new Path { Data = Geometry.Parse(glyph[1]), Fill = Navy });
            return new Viewbox { Width = size, Height = size, Child = grid };
        }

        private static Brush Frozen(SolidColorBrush b) { b.Freeze(); return b; }
    }
}
