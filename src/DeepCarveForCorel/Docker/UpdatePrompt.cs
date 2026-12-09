using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DeepCarve.Corel.Updates;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The update prompt (owner, 2026-12-09: "Ask, install on close" on every CorelDRAW start). He saw "Updates: 0.1.2 is
    /// ready" in the log but no prompt: the note only showed inside the DeepCarve window. Now, when the check when CorelDRAW
    /// opens finds a newer release (<see cref="UpdateService.ReadyAtStart"/>), a small window of its own shows:
    /// "DeepCarve 0.1.x is ready." with What's new, Update (the quiet install when CorelDRAW closes) and Later (asked again
    /// the next time CorelDRAW opens; nothing is stored).
    ///
    /// Owned by CorelDRAW's main window (over CorelDRAW, never over other programs: not topmost), placed at the top right
    /// inside CorelDRAW's window area and kept there (<see cref="FloatKeeper"/>, <see cref="WindowFit"/>), non-modal, not
    /// activated (it never takes the keyboard from CorelDRAW). Never while CorelDRAW shows a dialog of its own: it waits
    /// until CorelDRAW's main window is enabled again, and is disabled itself while a dialog opens later. Once per CorelDRAW
    /// session per version (<see cref="UpdatePromptRules"/>). Uses UpdateService's own state and actions, so the DeepCarve
    /// window's note and Settings > Updates stay in step. What was shown and clicked goes to the add-on log.
    /// </summary>
    internal static class UpdatePrompt
    {
        private static readonly Brush Navy = Make(0x17, 0x3C, 0x79);
        private static readonly Brush Gray900 = Make(0x11, 0x18, 0x27);
        private static readonly Brush Gray500 = Make(0x6b, 0x72, 0x80);
        private static readonly Brush Gray200 = Make(0xe5, 0xe7, 0xeb);
        private static readonly Brush Red = Make(0xb9, 0x1c, 0x1c);
        private static readonly FontFamily Font = new FontFamily("Geist, Segoe UI");

        private static readonly UpdatePromptRules Rules = new UpdatePromptRules();
        private static int _attached;
        private static Dispatcher _ui;
        private static DispatcherTimer _wait;
        private static string _waitVersion;
        private static bool _waitLogged;
        private static Window _open;
        private static Action<UpdateState> _follow;

        /// <summary>Called by UpdateService.EnsureStarted: kept the first time it runs on a thread with a WPF dispatcher
        /// (CorelDRAW's), so the prompt shows on CorelDRAW's thread. Never throws.</summary>
        internal static void Attach()
        {
            try
            {
                if (Volatile.Read(ref _attached) != 0) return;
                if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA) return;
                var d = Dispatcher.FromThread(Thread.CurrentThread);
                if (d == null) return;
                if (Interlocked.Exchange(ref _attached, 1) != 0) return;
                _ui = d;
                UpdateService.ReadyAtStart += OnReadyAtStart;
            }
            catch (Exception ex) { Log.Write("Updates: prompt not attached: " + ex.GetType().Name); }
        }

        // a background thread: on to CorelDRAW's
        private static void OnReadyAtStart(UpdateState s)
        {
            var ui = _ui;
            if (ui == null || s == null) return;
            ui.BeginInvoke(DispatcherPriority.Background, new Action(() => Queue(s)));
        }

        private static void Queue(UpdateState s)
        {
            try
            {
                if (!Rules.Want(s.State, s.Version, true)) { Log.Write("Updates: prompt for " + s.Version + " already shown in this session"); return; }
                if (_open != null) return;
                _waitVersion = s.Version;
                _waitLogged = false;
                if (_wait == null)
                {
                    _wait = new DispatcherTimer(DispatcherPriority.Background, Dispatcher.CurrentDispatcher) { Interval = TimeSpan.FromSeconds(1) };
                    _wait.Tick += (o, e) => TryShow();
                }
                _wait.Start();
                TryShow();
            }
            catch (Exception ex) { Log.Write("Updates: prompt not queued: " + ex.GetType().Name); }
        }

        // once a second until CorelDRAW is free (no dialog of its own open, not minimized), then shown once
        private static void TryShow()
        {
            try
            {
                var now = UpdateService.Current;
                if (UpdatePromptRules.Passing(now.State)) return;   // Check now is running: wait for its result
                if (!UpdatePromptRules.StillReady(now.State, now.Version, _waitVersion))
                {
                    StopWait();
                    Log.Write("Updates: prompt not shown (the update is now " + now.State + ")");
                    return;
                }
                // first without CorelDRAW's COM: the process's main window is disabled while one of its dialogs is open
                var proc = ProcessMain();
                if (proc != IntPtr.Zero && !IsWindowEnabled(proc)) { Waiting("a CorelDRAW dialog is open"); return; }
                var main = WindowFitNative.CorelMain();
                bool known = main != IntPtr.Zero && IsWindow(main);
                if (!UpdatePromptRules.CorelFree(known, known && IsWindowEnabled(main), known && IsIconic(main)))
                {
                    Waiting(!known ? "CorelDRAW's window is not known yet" : IsIconic(main) ? "CorelDRAW is minimized" : "a CorelDRAW dialog is open");
                    return;
                }
                StopWait();
                Show(now, main);
            }
            catch (Exception ex) { StopWait(); Log.Write("Updates: prompt not shown: " + ex.GetType().Name + ": " + ex.Message); }
        }

        private static void Waiting(string why)
        {
            if (_waitLogged) return;
            _waitLogged = true;
            Log.Write("Updates: prompt waits: " + why);
        }

        private static void StopWait() { try { _wait?.Stop(); } catch { } }

        private static IntPtr ProcessMain()
        {
            try { using (var p = Process.GetCurrentProcess()) return p.MainWindowHandle; } catch { return IntPtr.Zero; }
        }

        // ------------------------------------------------------------------ the window

        private static void Show(UpdateState first, IntPtr main)
        {
            var version = first.Version;
            Rules.Shown(version);
            var w = new Window
            {
                Title = "DeepCarve update", Width = 400, SizeToContent = SizeToContent.Height, MinWidth = 320, MinHeight = 120,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,   // moved to the top right once it has its size
                Background = Brushes.White, FontFamily = Font, FontSize = 13, Foreground = Gray900
            };
            var root = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };
            w.Content = root;
            var head = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            var line = new TextBlock { Foreground = Gray500, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            var message = new TextBlock { Foreground = Red, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
            // the notes as plain text, never HTML
            var notes = new TextBox
            {
                IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 180, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                BorderBrush = Gray200, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed
            };
            root.Children.Add(head);
            root.Children.Add(line);
            root.Children.Add(message);
            root.Children.Add(notes);
            var row = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
            var whatsNew = Btn("What's new", false);
            whatsNew.Margin = new Thickness(0);
            DockPanel.SetDock(whatsNew, Dock.Left);
            var update = Btn("Update", true);
            update.ToolTip = "Download it now; it installs when you close CorelDRAW (one Windows permission prompt)";
            DockPanel.SetDock(update, Dock.Right);
            var later = Btn("Later", false);
            later.ToolTip = "Ask again the next time CorelDRAW opens";
            DockPanel.SetDock(later, Dock.Right);
            row.Children.Add(whatsNew);
            row.Children.Add(update);
            row.Children.Add(later);
            root.Children.Add(row);

            bool clicked = false;
            void Draw(UpdateState s)
            {
                var v = string.IsNullOrEmpty(s.Version) ? version : s.Version;
                whatsNew.Visibility = string.IsNullOrWhiteSpace(s.Notes ?? first.Notes) ? Visibility.Collapsed : Visibility.Visible;
                message.Visibility = string.IsNullOrWhiteSpace(s.Message) ? Visibility.Collapsed : Visibility.Visible;
                message.Text = s.Message ?? "";
                switch (s.State)
                {
                    case UpdateState.Ready:
                        head.Text = "DeepCarve " + v + " is ready.";
                        line.Text = "Update installs it when you close CorelDRAW. Your drawings and settings are not changed.";
                        update.Visibility = Visibility.Visible; update.IsEnabled = true;
                        later.Content = "Later";
                        break;
                    case UpdateState.Downloading:
                        head.Text = "Downloading DeepCarve " + v + "... " + Math.Max(0, Math.Min(100, s.Percent)) + "%";
                        line.Text = "You can keep working.";
                        update.Visibility = Visibility.Visible; update.IsEnabled = false;
                        later.Content = "Hide";
                        break;
                    case UpdateState.Waiting:
                        head.Text = "DeepCarve " + v + " will install when you close CorelDRAW.";
                        line.Text = "Save your work as usual. To keep this version, use Cancel update in the DeepCarve window or Settings > Updates.";
                        update.Visibility = Visibility.Collapsed;
                        later.Content = "Close";
                        break;
                    case UpdateState.Error:
                        head.Text = "The update did not work.";
                        line.Text = "";
                        update.Visibility = Visibility.Collapsed;
                        later.Content = "Close";
                        break;
                    case UpdateState.Checking:
                        // Check now in Settings passes through "checking" before "ready" again: the prompt stays as it is
                        break;
                    default:
                        // Later in the DeepCarve window, or another change: the prompt goes
                        try { w.Close(); } catch { }
                        break;
                }
            }

            whatsNew.Click += (o, e) =>
            {
                bool open = notes.Visibility != Visibility.Visible;
                notes.Text = (UpdateService.Current.Notes ?? first.Notes ?? "").Trim();
                if (notes.Text.Length == 0) notes.Text = "No notes for this update.";
                notes.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                if (open) Log.Write("Updates: prompt: What's new opened");
            };
            update.Click += (o, e) =>
            {
                clicked = true;
                update.IsEnabled = false;
                Log.Write("Updates: prompt: Update clicked (" + version + ")");
                System.Threading.Tasks.Task.Run(() => UpdateService.InstallAsync());
            };
            later.Click += (o, e) =>
            {
                var now = UpdateService.Current;
                if (now.State == UpdateState.Ready) { Rules.Later(version); Log.Write("Updates: prompt: Later clicked (" + version + "; asked again when CorelDRAW opens next)"); }
                else Log.Write("Updates: prompt: closed (" + now.State + ")");
                clicked = true;
                w.Close();
            };

            // follow the update's state (Update clicked here or in the DeepCarve window, a download, a refused prompt)
            _follow = s => { try { w.Dispatcher.BeginInvoke(new Action(() => { if (_open == w) Draw(s); })); } catch { } };
            UpdateService.StateChanged += _follow;

            // disabled while a CorelDRAW (or DeepCarve) dialog is open, so nothing is clicked behind it
            var mirror = new DispatcherTimer(DispatcherPriority.Background, w.Dispatcher) { Interval = TimeSpan.FromMilliseconds(500) };
            mirror.Tick += (o, e) =>
            {
                try
                {
                    var h = new WindowInteropHelper(w).Handle;
                    if (h == IntPtr.Zero || !IsWindow(main)) return;
                    bool want = IsWindowEnabled(main);
                    if (IsWindowEnabled(h) != want) EnableWindow(h, want);
                }
                catch { }
            };

            // the top right of CorelDRAW's window area (below its title bar, above the taskbar), then kept inside it
            w.Loaded += (o, e) => w.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                try
                {
                    var h = new WindowInteropHelper(w).Handle;
                    var area = WindowFitNative.CorelArea();
                    var rect = WindowFitNative.Rect(h);
                    if (area != null && rect != null)
                    {
                        int gap = WindowFitNative.Px(h, 24), top = WindowFitNative.Px(h, 64);
                        var a = area.Value;
                        var want = ScreenBox.Of(a.R - rect.Value.W - gap, a.T + top, rect.Value.W, rect.Value.H);
                        WindowFitNative.Place(h, want, w.MinWidth, w.MinHeight, "update prompt");
                        FloatKeeper.Want(w, WindowFitNative.Rect(h) ?? want);
                    }
                }
                catch (Exception ex) { Log.Write("Updates: prompt not placed: " + ex.Message); }
            }));
            w.Closed += (o, e) =>
            {
                try { mirror.Stop(); } catch { }
                if (_follow != null) { UpdateService.StateChanged -= _follow; _follow = null; }
                if (!clicked) Log.Write("Updates: prompt closed without a choice (" + version + ")");
                _open = null;
            };

            _open = w;
            try
            {
                new WindowInteropHelper(w).Owner = main;   // over CorelDRAW only, never topmost over other programs
                FloatKeeper.KeepInside(w, "update prompt");
                Draw(first);
                w.Show();
                mirror.Start();
                Log.Write("Updates: prompt shown: DeepCarve " + version + " is ready (Update, Later, What's new)");
            }
            catch (Exception ex)
            {
                Log.Write("Updates: prompt failed: " + ex.GetType().Name + ": " + ex.Message);
                try { w.Close(); } catch { }
                _open = null;
            }
        }

        private static Button Btn(string text, bool primary) => new Button
        {
            Content = text, MinWidth = 76, Height = 30, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(8, 0, 0, 0),
            Background = primary ? Navy : Brushes.White, Foreground = primary ? Brushes.White : Gray900,
            BorderBrush = primary ? Navy : Gray200, BorderThickness = new Thickness(1), Cursor = Cursors.Hand
        };

        private static Brush Make(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool EnableWindow(IntPtr hWnd, bool enable);
    }
}
