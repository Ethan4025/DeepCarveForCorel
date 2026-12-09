using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace DeepCarve.Corel.Tools
{
    /// <summary>One field of <see cref="ToolDialogs.Form"/>.</summary>
    public sealed class FormField
    {
        public string Key;
        public string Label;
        /// <summary>"length" (inches, whole numbers and decimals only: 12, 1.5, .5; see LengthText), "number", "text", "check" or "choice".</summary>
        public string Kind = "length";
        /// <summary>double for length/number, string for text, bool for check, int (index) for choice.</summary>
        public object Value;
        public string[] Options;    // choice
        public string Unit;         // shown after a number box ("in" for length when null)
        public string Help;         // a line under the field
        public double Min = double.MinValue, Max = double.MaxValue;
    }

    /// <summary>
    /// DeepCarve's small dialogs for the design tools, drawn in the DeepCarve style (one navy button)
    /// and owned by CorelDRAW's window. Cancelling a dialog always cancels the tool, never breaks it.
    /// </summary>
    public static class ToolDialogs
    {
        private static readonly Brush Navy = Make(0x17, 0x3C, 0x79);
        private static readonly Brush Gray900 = Make(0x11, 0x18, 0x27);
        private static readonly Brush Gray500 = Make(0x6b, 0x72, 0x80);
        private static readonly Brush Gray200 = Make(0xe5, 0xe7, 0xeb);
        private static readonly Brush Red = Make(0xb9, 0x1c, 0x1c);
        private static readonly FontFamily Font = new FontFamily("Geist, Segoe UI");

        /// <summary>
        /// For test scripts only (never set by the add-on): when set, no dialog is shown and this answers
        /// instead. It gets (kind, title, message) — kind is "info", "confirm", "confirm-dontask", "choose" or "form" — and
        /// returns: for confirm a bool, for confirm-dontask a bool (box unchecked) or a string (see <see cref="ConfirmDontAsk"/>),
        /// for choose an int, for a form null (= OK with the values shown) or "cancel".
        /// </summary>
        public static Func<string, string, string, object> Scripted;

        private static object Script(string kind, string title, string message)
        {
            try { return Scripted(kind, title, message); }
            catch (Exception ex) { Log.Write("tools: scripted answer failed: " + ex.Message); return null; }
        }

        /// <summary>A note with one OK button.</summary>
        public static void Info(string title, string message)
        {
            if (Scripted != null) { Script("info", title, message); return; }
            var w = Frame(title);
            var body = Body(w, message);
            Buttons(w, body, "OK", null);
            Show(w);
        }

        /// <summary>A question: true for <paramref name="yes"/>, false for <paramref name="no"/> or closing.</summary>
        public static bool Confirm(string title, string message, string yes = "OK", string no = "Cancel")
        {
            if (Scripted != null) return Script("confirm", title, message) as bool? ?? true;
            var w = Frame(title);
            var body = Body(w, message);
            Buttons(w, body, yes, no);
            return Show(w) == true;
        }

        /// <summary>
        /// A question with a "Don't ask me again" check box: true for <paramref name="yes"/>, false for <paramref name="no"/>,
        /// null when the window is closed (or Esc). <paramref name="dontAsk"/> is the check box (false when closed).
        /// Scripted kind "confirm-dontask": a bool answers yes/no with the box unchecked; a string "yes", "no",
        /// "yes+dontask", "no+dontask" or "cancel" answers with the box as given; anything else is yes, box unchecked.
        /// </summary>
        public static bool? ConfirmDontAsk(string title, string message, out bool dontAsk, string yes = "Yes", string no = "No")
        {
            dontAsk = false;
            if (Scripted != null)
            {
                var a = Script("confirm-dontask", title, message);
                if (a is bool b) return b;
                if (a is string text)
                {
                    var t = text.Trim().ToLowerInvariant();
                    if (t == "cancel") return null;
                    dontAsk = t.Contains("dontask");
                    return !t.StartsWith("no");
                }
                return true;
            }
            var w = Frame(title);
            var body = Body(w, message);
            var box = new CheckBox { Content = "Don't ask me again", Foreground = Gray900, Margin = new Thickness(0, 12, 0, 0) };
            body.Children.Add(box);
            bool? answer = null;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var noBtn = Btn(no, false);
            noBtn.Click += (s, e) => { answer = false; w.DialogResult = true; };
            var yesBtn = Btn(yes, true);
            yesBtn.IsDefault = true;
            yesBtn.Click += (s, e) => { answer = true; w.DialogResult = true; };
            row.Children.Add(noBtn);
            row.Children.Add(yesBtn);
            body.Children.Add(row);
            w.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; w.Close(); } };
            Show(w);
            dontAsk = answer != null && box.IsChecked == true;
            return answer;
        }

        /// <summary>Several answers: the index of the button pressed, or -1 when closed. The first option is the navy one.</summary>
        public static int Choose(string title, string message, params string[] options)
        {
            if (Scripted != null) return Script("choose", title, message + " [" + string.Join(" | ", options) + "]") as int? ?? 0;
            var w = Frame(title);
            var body = Body(w, message);
            int picked = -1;
            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            for (int i = 0; i < options.Length; i++)
            {
                int n = i;
                var b = Btn(options[i], i == 0);
                b.Click += (s, e) => { picked = n; w.DialogResult = true; };
                row.Children.Add(b);
            }
            var cancel = Btn("Cancel", false);
            cancel.IsCancel = true;
            row.Children.Add(cancel);
            body.Children.Add(row);
            Show(w);
            return picked;
        }

        /// <summary>One length or number. Null when cancelled.</summary>
        public static double? AskNumber(string title, string prompt, double value, string unit = "in", double min = double.MinValue, double max = double.MaxValue)
        {
            var r = Form(title, prompt, new FormField { Key = "v", Label = null, Kind = unit == "in" ? "length" : "number", Value = value, Unit = unit, Min = min, Max = max });
            return r == null ? (double?)null : Convert.ToDouble(r["v"], CultureInfo.InvariantCulture);
        }

        /// <summary>One line of text. Null when cancelled.</summary>
        public static string AskText(string title, string prompt, string value = "")
        {
            var r = Form(title, prompt, new FormField { Key = "v", Kind = "text", Value = value ?? "" });
            return r == null ? null : (string)r["v"];
        }

        /// <summary>A form of fields. Returns Key → value (double, string, bool, int), or null when cancelled.</summary>
        public static Dictionary<string, object> Form(string title, string prompt, params FormField[] fields)
        {
            if (Scripted != null)
            {
                var answer = Script("form", title, prompt + " {" + string.Join(", ", fields.Select(f => f.Key + "=" + f.Value)) + "}");
                if (answer as string == "cancel") return null;
                if (answer is Dictionary<string, object> given) return given;
                return fields.ToDictionary(f => f.Key, f => f.Value ?? (f.Kind == "check" ? (object)false : f.Kind == "choice" ? (object)0 : f.Kind == "text" ? "" : (object)0.0));
            }
            var w = Frame(title);
            var body = Body(w, prompt);
            var reads = new List<Func<string>>();                 // each returns an error, or null
            var result = new Dictionary<string, object>();
            UIElement first = null;
            foreach (var f in fields)
            {
                var block = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
                if (!string.IsNullOrEmpty(f.Label) && f.Kind != "check")
                    block.Children.Add(new TextBlock { Text = f.Label, FontWeight = FontWeights.Medium, Foreground = Gray900, Margin = new Thickness(0, 0, 0, 4) });
                var field = f;
                switch (f.Kind)
                {
                    case "check":
                        var cb = new CheckBox { Content = f.Label, IsChecked = f.Value is bool b && b, Foreground = Gray900 };
                        block.Children.Add(cb);
                        reads.Add(() => { result[field.Key] = cb.IsChecked == true; return null; });
                        first = first ?? cb;
                        break;
                    case "choice":
                        var combo = new ComboBox { ItemsSource = f.Options, SelectedIndex = f.Value is int i ? i : 0, Height = 28 };
                        block.Children.Add(combo);
                        reads.Add(() => { result[field.Key] = combo.SelectedIndex; return null; });
                        first = first ?? combo;
                        break;
                    case "text":
                        var tb = Box(f.Value as string ?? "");
                        block.Children.Add(tb);
                        reads.Add(() => { result[field.Key] = tb.Text; return null; });
                        first = first ?? tb;
                        break;
                    default:
                        double start = f.Value == null ? 0 : Convert.ToDouble(f.Value, CultureInfo.InvariantCulture);
                        var nb = Box(Num(start));
                        var row = new DockPanel();
                        var unit = f.Unit ?? (f.Kind == "length" ? "in" : "");
                        if (unit.Length > 0)
                        {
                            var u = new TextBlock { Text = unit, Foreground = Gray500, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
                            DockPanel.SetDock(u, Dock.Right);
                            row.Children.Add(u);
                        }
                        row.Children.Add(nb);
                        block.Children.Add(row);
                        reads.Add(() =>
                        {
                            double? v = field.Kind == "length" ? ParseLength(nb.Text) : ParsePlain(nb.Text);
                            var name = string.IsNullOrEmpty(field.Label) ? "The value" : field.Label;
                            if (v == null) return name + ": " + LengthText.Refusal;
                            if (v < field.Min || v > field.Max) return name + " must be between " + Num(field.Min) + " and " + Num(field.Max) + ".";
                            result[field.Key] = v.Value;
                            return null;
                        });
                        first = first ?? nb;
                        break;
                }
                if (!string.IsNullOrEmpty(f.Help))
                    block.Children.Add(new TextBlock { Text = f.Help, Foreground = Gray500, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
                body.Children.Add(block);
            }
            var error = new TextBlock { Foreground = Red, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
            body.Children.Add(error);
            var ok = Buttons(w, body, "OK", "Cancel", false);
            ok.Click += (s, e) =>
            {
                foreach (var read in reads)
                {
                    var problem = read();
                    if (problem != null) { error.Text = problem; error.Visibility = Visibility.Visible; return; }
                }
                w.DialogResult = true;
            };
            if (first != null) w.Loaded += (s, e) => { first.Focus(); if (first is TextBox t) t.SelectAll(); };
            return Show(w) == true ? result : null;
        }

        /// <summary>
        /// Inches from what a person types, by the one rule (<see cref="LengthText"/>): 12, 1.5, .5 or 1.5".
        /// Null when it is not a whole number or a decimal (fractions, feet, mm and cm are refused).
        /// </summary>
        public static double? ParseLength(string text) => LengthText.Parse(text);

        // a plain number box (not a length): the same rule, with a % or ° after it taken
        private static double? ParsePlain(string s)
        {
            var t = (s ?? "").Trim().TrimEnd('%', '°').Trim();
            return t.EndsWith("\"", StringComparison.Ordinal) ? null : LengthText.Parse(t);
        }

        /// <summary>A number as the dialogs show it: up to 4 decimals, no trailing zeros.</summary>
        public static string Num(double v) => Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ drawing

        private static Window Frame(string title)
        {
            return new Window
            {
                Title = title, Width = 380, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
                Background = Brushes.White, FontFamily = Font, FontSize = 13, Foreground = Gray900
            };
        }

        private static StackPanel Body(Window w, string message)
        {
            var body = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };
            if (!string.IsNullOrEmpty(message))
                body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 19 });
            w.Content = body;
            return body;
        }

        // the buttons under the body; returns the navy one
        private static Button Buttons(Window w, StackPanel body, string yes, string no, bool closes = true)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var ok = Btn(yes, true);
            ok.IsDefault = true;
            if (closes) ok.Click += (s, e) => w.DialogResult = true;
            if (no != null)
            {
                var cancel = Btn(no, false);
                cancel.IsCancel = true;
                row.Children.Add(cancel);
            }
            else ok.IsCancel = true;
            row.Children.Add(ok);
            body.Children.Add(row);
            return ok;
        }

        private static Button Btn(string text, bool primary)
        {
            var b = new Button
            {
                Content = text, MinWidth = 76, Height = 30, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(8, 0, 0, 0),
                Background = primary ? Navy : Brushes.White, Foreground = primary ? Brushes.White : Gray900,
                BorderBrush = primary ? Navy : Gray200, BorderThickness = new Thickness(1), Cursor = Cursors.Hand
            };
            return b;
        }

        private static TextBox Box(string text) => new TextBox
        {
            Text = text, Height = 28, Padding = new Thickness(6, 4, 6, 0), BorderBrush = Gray200, VerticalContentAlignment = VerticalAlignment.Center
        };

        private static bool? Show(Window w)
        {
            try
            {
                var owner = ToolKit.MainWindow;
                if (owner != IntPtr.Zero) new WindowInteropHelper(w).Owner = owner;
                else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                FloatKeeper.KeepInside(w, "dialog");   // inside CorelDRAW's window: below its title bar, above the taskbar
                return w.ShowDialog();
            }
            catch (Exception ex) { Log.Write("tools: dialog failed: " + ex.Message); return null; }
        }

        private static Brush Make(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
    }
}
