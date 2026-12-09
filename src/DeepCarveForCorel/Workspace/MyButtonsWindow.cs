using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel.Workspace
{
    /// <summary>
    /// The My buttons window (owner answer 4, 2026-12-08): every DeepCarve menu entry that can be a button (MyButtons.All),
    /// by drop-down, with a tick box each. The ticked ones show on the DeepCarve Tools toolbar after the drop-downs, in the
    /// order they were ticked, at most MyButtons.Most. Opened from the toolbar's My buttons button (or a right-click on the
    /// toolbar). A small window of its own, not the Settings docker: the choice is this PC's own (Settings are mostly the
    /// shop's), and the list is long enough to want its own Find box and scrolling.
    /// </summary>
    internal static class MyButtonsWindow
    {
        private static readonly Brush Navy = Make(0x17, 0x3C, 0x79);
        private static readonly Brush Gray900 = Make(0x11, 0x18, 0x27);
        private static readonly Brush Gray500 = Make(0x6b, 0x72, 0x80);
        private static readonly Brush Gray200 = Make(0xe5, 0xe7, 0xeb);
        private static readonly Brush Red = Make(0xb9, 0x1c, 0x1c);
        private static readonly FontFamily Font = new FontFamily("Geist, Segoe UI");

        private static Window _open;

        /// <summary>Opens the window (or brings it to the front when it is open).</summary>
        internal static void Open()
        {
            if (_open != null) { try { _open.Activate(); return; } catch { _open = null; } }
            List<MyButtons.Choice> all;
            try { all = MyButtons.All(); }
            catch (Exception ex) { Log.Write("my buttons: list not made: " + ex.Message); return; }
            var known = new HashSet<string>(all.Select(c => c.Id), StringComparer.Ordinal);
            var picked = MyButtons.Clean(MyButtons.SavedIds(), known);

            var w = new Window
            {
                Title = "My buttons", Width = 440, Height = 600, MinWidth = 360, MinHeight = 360, ResizeMode = ResizeMode.CanResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
                Background = Brushes.White, FontFamily = Font, FontSize = 13, Foreground = Gray900
            };
            var root = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };
            w.Content = root;

            var top = new StackPanel();
            DockPanel.SetDock(top, Dock.Top);
            // no line of hints (house style): what the window does is in the Find box's and the count's tooltips
            var find = new TextBox { Height = 28, Margin = new Thickness(0, 0, 0, 0), Padding = new Thickness(6, 4, 6, 0), BorderBrush = Gray200, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Find a tool by its words. Tick the tools to show as buttons on the DeepCarve Tools toolbar, after the drop-downs." };
            AutomationName(find, "Find");
            top.Children.Add(find);
            root.Children.Add(top);

            var bottom = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(bottom, Dock.Bottom);
            var count = new TextBlock { Foreground = Gray500, ToolTip = "The toolbar stays one row. If it gets wider than your screen, CorelDRAW cuts off its end: untick some." };
            var error = new TextBlock { Foreground = Red, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
            bottom.Children.Add(count);
            bottom.Children.Add(error);
            var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = false };
            var usual = Btn("Usual buttons", false);
            usual.ToolTip = "Back to Family name text, Names and dates text and Epitaph text";
            usual.Margin = new Thickness(0);
            DockPanel.SetDock(usual, Dock.Left);
            // not IsDefault: Enter typed in the Find box must not save and close the window
            var save = Btn("Save", true);
            DockPanel.SetDock(save, Dock.Right);
            var cancel = Btn("Cancel", false);
            cancel.IsCancel = true;
            DockPanel.SetDock(cancel, Dock.Right);
            row.Children.Add(usual);
            row.Children.Add(save);
            row.Children.Add(cancel);
            bottom.Children.Add(row);
            root.Children.Add(bottom);

            var list = new StackPanel();
            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 0), BorderBrush = Gray200, BorderThickness = new Thickness(0, 1, 0, 1) };
            root.Children.Add(scroll);

            var boxes = new List<(CheckBox Box, MyButtons.Choice Choice, TextBlock Heading)>();
            bool quiet = false;
            void ShowCount() => count.Text = picked.Count + (picked.Count == 1 ? " button" : " buttons") + " chosen"
                + (picked.Count > 10 ? " (a long row: if its end is cut off, untick some)" : "");
            TextBlock heading = null; string group = null;
            foreach (var c in all)
            {
                if (c.Group != group)
                {
                    group = c.Group;
                    heading = new TextBlock { Text = (group ?? "").ToUpperInvariant(), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Gray500, Margin = new Thickness(2, 10, 0, 3) };
                    list.Children.Add(heading);
                }
                var choice = c;
                var box = new CheckBox { Content = c.Caption, IsChecked = picked.Contains(c.Id), Foreground = Gray900, Margin = new Thickness(2, 2, 0, 2) };
                if (!string.IsNullOrWhiteSpace(c.Tip)) box.ToolTip = new TextBlock { Text = c.Tip, MaxWidth = 340, TextWrapping = TextWrapping.Wrap };
                box.Checked += (s, e) =>
                {
                    if (quiet) return;
                    error.Visibility = Visibility.Collapsed;
                    if (picked.Contains(choice.Id)) return;
                    if (picked.Count >= MyButtons.Most)
                    {
                        quiet = true; box.IsChecked = false; quiet = false;
                        error.Text = "Up to " + MyButtons.Most + " buttons. Untick one first.";
                        error.Visibility = Visibility.Visible;
                        return;
                    }
                    picked.Add(choice.Id);
                    ShowCount();
                };
                box.Unchecked += (s, e) =>
                {
                    if (quiet) return;
                    error.Visibility = Visibility.Collapsed;
                    picked.Remove(choice.Id);
                    ShowCount();
                };
                list.Children.Add(box);
                boxes.Add((box, choice, heading));
            }
            ShowCount();

            // Find: only the entries whose words (or drop-down) hold every word typed; headings with nothing under them hide
            find.TextChanged += (s, e) =>
            {
                var words = (find.Text ?? "").ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var shownHeads = new HashSet<TextBlock>();
                foreach (var b in boxes)
                {
                    var hay = (b.Choice.Caption + " " + b.Choice.Group + " " + b.Choice.Tip).ToLowerInvariant();
                    bool show = words.All(x => hay.Contains(x));
                    b.Box.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                    if (show && b.Heading != null) shownHeads.Add(b.Heading);
                }
                foreach (var b in boxes)
                    if (b.Heading != null) b.Heading.Visibility = shownHeads.Contains(b.Heading) ? Visibility.Visible : Visibility.Collapsed;
            };

            // Enter in Find never saves: with exactly one tool showing, it ticks (or unticks) that one
            find.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter && e.Key != Key.Return) return;
                e.Handled = true;
                var shown = boxes.Where(b => b.Box.Visibility == Visibility.Visible).ToList();
                if (shown.Count == 1) shown[0].Box.IsChecked = shown[0].Box.IsChecked != true;
            };

            usual.Click += (s, e) =>
            {
                quiet = true;
                picked.Clear();
                picked.AddRange(MyButtons.Clean(null, known));
                foreach (var b in boxes) b.Box.IsChecked = picked.Contains(b.Choice.Id);
                quiet = false;
                error.Visibility = Visibility.Collapsed;
                ShowCount();
            };
            bool usualPressed = false;
            usual.Click += (s, e) => usualPressed = true;
            foreach (var b in boxes) { b.Box.Checked += (s, e) => usualPressed = false; b.Box.Unchecked += (s, e) => usualPressed = false; }

            save.Click += (s, e) =>
            {
                try
                {
                    // the usual buttons, unchanged: the saved list is removed, so a later add-on's usual buttons show here too
                    if (usualPressed) MyButtons.Reset(); else MyButtons.Save(picked);
                    if (ToolSettings.LastSaveFailed) { error.Text = "Not saved: this PC's DeepCarve settings file could not be written. See the add-on log."; error.Visibility = Visibility.Visible; return; }
                    w.DialogResult = true;
                }
                catch (Exception ex)
                {
                    Log.Write("my buttons: not saved: " + ex.Message);
                    error.Text = "Not saved: this PC's DeepCarve settings file could not be written. See the add-on log.";
                    error.Visibility = Visibility.Visible;
                }
            };
            w.Loaded += (s, e) => find.Focus();
            w.Closed += (s, e) => _open = null;

            _open = w;
            try
            {
                var owner = ToolKit.MainWindow;
                if (owner != IntPtr.Zero) new WindowInteropHelper(w).Owner = owner;
                else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                FloatKeeper.KeepInside(w, "my buttons");   // inside CorelDRAW's window: below its title bar, above the taskbar
                w.ShowDialog();
            }
            catch (Exception ex) { Log.Write("my buttons: window failed: " + ex.Message); }
            finally { _open = null; }
        }

        private static Button Btn(string text, bool primary) => new Button
        {
            Content = text, MinWidth = 76, Height = 30, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(8, 0, 0, 0),
            Background = primary ? Navy : Brushes.White, Foreground = primary ? Brushes.White : Gray900,
            BorderBrush = primary ? Navy : Gray200, BorderThickness = new Thickness(1), Cursor = Cursors.Hand
        };

        private static void AutomationName(UIElement e, string name) => System.Windows.Automation.AutomationProperties.SetName(e, name);

        private static Brush Make(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
    }
}
