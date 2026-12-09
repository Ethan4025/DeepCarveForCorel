using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The DeepCarve Tools toolbar's on/off button for the DeepCarve window (build plan 4.5, option A): pressed while the
    /// window is shown, and its tooltip says so in words. It follows <see cref="WindowDocker.VisibleChanged"/>, and a 1 s
    /// check of WindowDocker.IsShown (only while the toolbar is loaded) is the fallback. The first toolbar to load also
    /// opens the floating window again when it was open when CorelDRAW last closed (WindowFloat.RestoreOnce).
    /// ToolsToolbarHost adds it right after the cog: docs\DeepCarveWindow_Integration_Todo.md.
    /// </summary>
    internal static class WindowToggle
    {
        private static readonly Brush Navy = Frozen(Color.FromRgb(0x17, 0x3C, 0x79));
        private static readonly Brush PressedBack = Frozen(Color.FromArgb(0x24, 0x17, 0x3C, 0x79));
        private static readonly Brush HoverBack = Frozen(Color.FromArgb(0x14, 0x17, 0x3C, 0x79));

        private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public static string TipFor(bool on) =>
            on ? "DeepCarve window: On. Click to hide." : "DeepCarve window: Off. Click to show.";

        /// <summary>A new toggle for one toolbar (each toolbar control makes its own).</summary>
        public static ToggleButton Make()
        {
            var b = new ToggleButton
            {
                Content = Picture(),
                Template = Template(),
                Focusable = false, IsTabStop = false,
                Height = 30, Width = 32, Padding = new Thickness(0), Margin = new Thickness(1, 0, 1, 0),
                Cursor = Cursors.Arrow, Background = Brushes.Transparent,
            };
            System.Windows.Automation.AutomationProperties.SetName(b, "DeepCarve window");
            bool syncing = false;
            void Sync()
            {
                bool on = WindowDocker.IsShown();
                syncing = true;
                try { if (b.IsChecked != on) b.IsChecked = on; } finally { syncing = false; }
                b.ToolTip = TipFor(on);
            }
            b.Click += (s, e) =>
            {
                if (syncing) return;
                try { WindowDocker.Toggle(); }
                catch (Exception ex) { Log.Write("tools toolbar: DeepCarve window toggle failed: " + ex.Message); }
                Sync();
            };
            Action onChange = () => b.Dispatcher.BeginInvoke(new Action(Sync));
            var timer = new DispatcherTimer(DispatcherPriority.Background, b.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (s, e) => Sync();
            b.Loaded += (s, e) => { WindowDocker.VisibleChanged += onChange; timer.Start(); Sync(); WindowFloat.RestoreOnce(b.Dispatcher); };
            b.Unloaded += (s, e) => { WindowDocker.VisibleChanged -= onChange; timer.Stop(); };
            b.ToolTip = TipFor(false);
            return b;
        }

        // a small window: a frame with a title bar and two field lines
        private static UIElement Picture()
        {
            var c = new Canvas { Width = 18, Height = 18, IsHitTestVisible = false };
            c.Children.Add(new Rectangle { Width = 15, Height = 13, Stroke = Navy, StrokeThickness = 1.4, RadiusX = 1.5, RadiusY = 1.5, Margin = new Thickness(1.5, 2.5, 0, 0) });
            c.Children.Add(new Rectangle { Width = 15, Height = 3, Fill = Navy, Margin = new Thickness(1.5, 2.5, 0, 0) });
            c.Children.Add(new Rectangle { Width = 8, Height = 1.4, Fill = Navy, Margin = new Thickness(4, 8.5, 0, 0) });
            c.Children.Add(new Rectangle { Width = 6, Height = 1.4, Fill = Navy, Margin = new Thickness(4, 11.5, 0, 0) });
            return c;
        }

        private static ControlTemplate Template()
        {
            var t = new ControlTemplate(typeof(ToggleButton));
            var border = new FrameworkElementFactory(typeof(Border), "bd");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            t.VisualTree = border;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, HoverBack, "bd"));
            t.Triggers.Add(hover);
            var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            on.Setters.Add(new Setter(Border.BackgroundProperty, PressedBack, "bd"));
            on.Setters.Add(new Setter(Border.BorderBrushProperty, Navy, "bd"));
            t.Triggers.Add(on);
            return t;
        }
    }
}
