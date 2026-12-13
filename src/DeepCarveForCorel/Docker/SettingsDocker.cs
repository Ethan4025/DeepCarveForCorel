using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeepCarve.Corel.Tools;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The DeepCarve Settings docker (Addon\AppUI.xslt; Window > Dockers > DeepCarve Settings; DeepCarve > Settings; the
    /// cog of the DeepCarve Tools toolbar). It shows ui\settings.html: every design tool setting, the shop settings folder,
    /// the folders, the granite library and the "Engraving by fill color" table, grouped in sections. The page talks to
    /// <see cref="SettingsBridge"/> (the same code the main docker's page used), with the main docker's message shape:
    /// { id, action, payload } -> { id, payload }; host news is { type, payload } (type "section": open a section).
    /// The DeepCarve account, order drawing autosave and the plot file rules stay on the DeepCarve Orders docker's own
    /// Settings page (they belong to that docker). The shop setup file (.dcsetup: Save shop setup… / Load shop setup… /
    /// Put back the settings from before) is settings.shopSetup.save / load / apply / undo; this class shows the
    /// Windows file windows, SettingsBridge does the rest (src\Shared\ShopSetupFile.cs, shared with DeepCarveSetup.exe).
    /// </summary>
    public sealed class SettingsDocker : UserControl
    {
        public const string DockerGuid = "1b8e26af-ec35-431c-a2c1-e3341118ad9d";

        private static JsonSerializerSettings Json => WebBridge.Json;     // the same camelCase settings as the other pages

        private static SettingsDocker _newest;
        private static string _pendingSection;

        private readonly TextBlock _status;
        private WebView2 _web;
        private bool _started, _ready;

        public SettingsDocker() : this(null) { }

        public SettingsDocker(object app)
        {
            DockerUI.UseAddonFolder();
            ToolKit.Use(app);
            try { Workspace.DeepCarveMenu.Register(app); }   // the DeepCarve menu works with only this docker open
            catch (Exception ex) { Log.Write("settings docker: DeepCarve menu not registered: " + ex.Message); }
            Background = Brushes.White;
            MinWidth = 280; MinHeight = 320;
            Width = double.NaN; Height = double.NaN;
            HorizontalAlignment = HorizontalAlignment.Stretch; VerticalAlignment = VerticalAlignment.Stretch;
            _status = new TextBlock { Text = "Loading DeepCarve Settings…", Margin = new Thickness(16), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x6b, 0x72, 0x80)) };
            Content = _status;
            FloatKeeper.Watch(this, "settings");   // floating: kept inside CorelDRAW's window (never docked ones)
            CrashGuard.Watch(this);   // crash review 2026-12-09: the safety net's note shows over this docker
            Loaded += async (s, e) =>
            {
                try { _newest = this; if (_started) { Flush(); return; } await StartAsync(); }
                catch (Exception ex) { CrashGuard.Caught("settings: opening the docker", ex, this); }
            };
        }

        /// <summary>
        /// Opens the docker (if closed), at one tab when named: "shop", "lettering", "engraving", "panels", "stones", "granite",
        /// "checks", "plot", "proofs", or an alias the page maps to a tab and group ("shop-setup", "files", "tolerances",
        /// "colors", "shapes", "shapebuilder", "pricing", "advanced", "time", "info-bar", "fills", "text", "tools" ...).
        /// </summary>
        public static void Show(string section = null)
        {
            section = (section ?? "").Trim().ToLowerInvariant();
            if (!System.Text.RegularExpressions.Regex.IsMatch(section, "^[a-z0-9-]{0,40}$")) section = "";
            _pendingSection = section.Length == 0 ? null : section;
            try { ToolKit.App?.FrameWork.ShowDocker(DockerGuid); }
            catch (Exception ex) { Log.Write("settings docker: not shown: " + ex.Message); }
            _newest?.Flush();
        }

        private void Flush()
        {
            if (!_ready) return;
            var s = _pendingSection; _pendingSection = null;
            Post(new { type = "section", payload = new { section = s } });   // null: the page is shown again (values read again)
        }

        private async Task StartAsync()
        {
            if (_started) return;
            _started = true;
            try
            {
                var folder = DockerUI.Folder;
                WebHost.EnsureLoader(folder);
                var userData = WebHost.UserData();

                _web = new WebView2();
                Content = _web;
                var env = await WebHost.CreateAsync(userData);
                await _web.EnsureCoreWebView2Async(env);
                var core = _web.CoreWebView2;
                CrashGuard.WatchWeb(core, "settings");
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.SetVirtualHostNameToFolderMapping("deepcarve.local", Path.Combine(folder, "ui"), CoreWebView2HostResourceAccessKind.Allow);
                // only our own pages: links elsewhere are not followed
                core.NavigationStarting += (s, e) =>
                {
                    if (!e.Uri.StartsWith("https://deepcarve.local/", StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
                };
                core.NewWindowRequested += (s, e) => { e.Handled = true; };
                core.WebMessageReceived += (s, e) =>
                {
                    string text = null;
                    try { text = e.TryGetWebMessageAsString(); } catch { }
                    if (text != null) Dispatcher.BeginInvoke(new Action(() => Handle(text)));
                };
                core.Navigate("https://deepcarve.local/settings.html");
                Log.Write("settings docker started");
            }
            catch (Exception ex)
            {
                Log.Write("settings docker failed: " + ex);
                _status.Text = "DeepCarve Settings could not start.\n\n" + ex.Message + "\n\nDetails: " + Log.FilePath;
                Content = _status;
            }
        }

        // { id, action, payload } -> { id, payload } (payload.error: a message for the user)
        private void Handle(string text)
        {
            JObject msg;
            try { msg = JObject.Parse(text); } catch { Log.Write("settings bridge: message not JSON"); return; }
            var id = (string)msg["id"];
            var action = (string)msg["action"];
            var payload = msg["payload"] as JObject ?? new JObject();
            if (action == null) return;
            object result;
            // Changes need an active DeepCarve subscription; reading the settings, Help and Sign in stay open.
            if (LockedAction(action) && !SubscriptionLock.Open(out var why))
            {
                Post(new { id, payload = SubscriptionLock.Reply(why) });
                return;
            }
            // Check now (owner, 2026-12-09): asks the update server off CorelDRAW's thread, answers when it is done
            if (action == "updates.checkNow") { var _ = CheckNowAsync(id); return; }
            // Settings > Virtual Display > Test key (2026-12-12): asks the Virtual Display off CorelDRAW's thread
            if (action == "display.testKey") { var _ = TestKeyAsync(id); return; }
            try
            {
                switch (action)
                {
                    case "signIn":                // the Sign in button of the "locked" note: the DeepCarve Orders docker's sign-in
                        SubscriptionLock.SignIn();
                        result = new { ok = true };
                        break;
                    case "ready":                 // the page has loaded: a section asked for meanwhile
                    {
                        _ready = true;
                        var s = _pendingSection; _pendingSection = null;
                        result = new { section = s };
                        break;
                    }
                    case "toolSettings.list": result = SettingsBridge.List(); break;
                    case "toolSettings.set": result = SettingsBridge.Set(payload); break;
                    case "toolSettings.reset": result = SettingsBridge.Reset(payload); break;
                    // About and updates (owner, 2026-12-09): { setUp, version, channel, checkOnStart, lastCheck, lastResult, state, available }
                    case "updates.status": result = Updates.UpdateService.Status(); break;
                    // Virtual Display key for Add to Display (owner, 2026-12-12; Proof3D\DisplayLibrary.cs): kept encrypted on this PC, never logged
                    case "display.key": result = Proof3D.DisplayLibrary.KeyState(); break;
                    case "display.setKey": result = Proof3D.DisplayLibrary.SetKey(payload); break;
                    case "display.clearKey": result = Proof3D.DisplayLibrary.ClearKey(); break;
                    case "updates.set": result = Updates.UpdateService.SetOptions(payload); break;   // { checkOnStart }
                    // Settings > Updates (owner, 2026-12-09): the same Update and Cancel update as the prompt and the DeepCarve window
                    case "updates.install":
                        if (Updates.UpdatePromptRules.MayInstall(Updates.UpdateService.Current.State))
                        {
                            Log.Write("Updates: Settings: Update clicked");
                            Task.Run(() => Updates.UpdateService.InstallAsync());
                        }
                        else Log.Write("Updates: Settings: Update clicked, but the update is already " + Updates.UpdateService.Current.State);
                        result = Updates.UpdateService.Status();
                        break;
                    case "updates.cancel":
                        Log.Write("Updates: Settings: Cancel update clicked");
                        Updates.UpdateService.Cancel();
                        result = Updates.UpdateService.Status();
                        break;
                    // owner, 2026-12-08: the fonts installed on this PC as CorelDRAW lists them, for the lettering font
                    // drop-downs (a setting of kind "font"); read only, on CorelDRAW's thread like the settings above
                    case "fonts.list": result = new { list = WindowFonts.All() }; break;
                    case "granite.libraries": result = SettingsBridge.Granite((bool?)payload["reload"] ?? false); break;
                    case "granite.switch": result = SettingsBridge.GraniteSwitch(payload); break;
                    case "granite.newGranite": result = SettingsBridge.NewGranite(); break;
                    case "chooseFolder":          // { title, current }: Windows' folder picker
                    {
                        var picked = FolderPicker.Pick(OwnerWindow(), (string)payload["title"] ?? "Choose a folder", (string)payload["current"]);
                        result = picked == null ? (object)new { cancelled = true } : new { path = picked };
                        break;
                    }
                    case "engraveByColor.apply":  // { page }: the selection, or the whole page
                        result = new { note = EngravingByColor.ApplyNow((bool?)payload["page"] ?? false) };
                        break;
                    case "openTools":             // { panel }: the DeepCarve Tools docker ("fills", "finishes", "help/settings" ...)
                        ToolsDocker.Show((string)payload["panel"] ?? "fills");
                        result = new { ok = true };
                        break;
                    // the shop setup file (.dcsetup): Settings > Shop > Shop setup file (SettingsBridge, src\Shared\ShopSetupFile.cs)
                    case "settings.shopSetup.save":   // {} -> { cancelled } | { path, file, count, date, leftOut, note }
                    {
                        var path = PickSetupFile(true);
                        result = path == null ? (object)new { cancelled = true } : SettingsBridge.SaveShopSetup(path);
                        break;
                    }
                    case "settings.shopSetup.load":   // {} -> { cancelled } | { token, file, date, count, changes, shopWide, notes } (nothing changed yet)
                    {
                        var path = PickSetupFile(false);
                        result = path == null ? (object)new { cancelled = true } : SettingsBridge.LoadShopSetup(path);
                        break;
                    }
                    case "settings.shopSetup.apply":  // { token } -> { applied, date, backupDate, note }
                        result = SettingsBridge.ApplyShopSetup(payload);
                        break;
                    case "settings.shopSetup.undo":   // {} -> { restored, note }
                        result = SettingsBridge.UndoShopSetup();
                        break;
                    case "openDockerSettings":    // the DeepCarve Orders docker's own Settings page (account, autosave, plot files)
                        Workspace.DeepCarveCommands.Run("docker-settings");
                        result = new { ok = true };
                        break;
                    case "windowTests":           // the DeepCarve window's CorelDRAW checks (developer only: the switch on this PC is on,
                                                  // the same rule that shows the Run link; the DeepCarve account does not decide this)
                        if (!ShapeBuilder.ShapeBuilderTools.SwitchOn) throw new ToolStop("The DeepCarve window checks are for developers: turn on Developer checks on this PC first (Settings > Stones > Shape Builder).");
                        // after this answer: the checks open a scratch drawing and end with a note
                        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
                        {
                            try { WindowLiveTest.Run(); }
                            catch (ToolStop stop) { ToolDialogs.Info("DeepCarve window checks", stop.Message); }
                            catch (Exception ex) { Log.Write("window tests failed: " + ex); ToolDialogs.Info("DeepCarve window checks", "The checks stopped: " + ex.Message); }
                        }));
                        result = new { ok = true };
                        break;
                    default:
                        result = new { error = "Unknown action '" + action + "'" };
                        break;
                }
            }
            catch (Exception ex)
            {
                var inner = ex is System.Reflection.TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                if (!(inner is ToolStop)) Log.Write("settings docker: " + action + " failed: " + inner);
                result = new { error = inner is ToolStop ? inner.Message : "This did not work: " + inner.Message };
            }
            Post(new { id, payload = result });
        }

        private async Task CheckNowAsync(string id)
        {
            object result;
            try
            {
                await Task.Run(() => Updates.UpdateService.CheckAsync(false)).ConfigureAwait(false);
                result = Updates.UpdateService.Status();
            }
            catch (Exception ex) { Log.Write("settings docker: updates.checkNow failed: " + ex.GetType().Name); result = new { error = "The update check did not work." }; }
            Post(new { id, payload = result });
        }

        private async Task TestKeyAsync(string id)
        {
            object result;
            try { result = await Task.Run(() => Proof3D.DisplayLibrary.TestKeyAsync()).ConfigureAwait(false); }
            catch (ToolStop stop) { result = new { error = stop.Message }; }
            catch (Exception ex) { Log.Write("settings docker: display.testKey failed: " + ex.GetType().Name); result = new { error = "The key could not be tested." }; }
            Post(new { id, payload = result });
        }

        // the Settings actions that change the tools or the drawing (SubscriptionLock)
        private static bool LockedAction(string action)
        {
            switch (action)
            {
                case "toolSettings.set":
                case "toolSettings.reset":
                case "granite.switch":
                case "granite.newGranite":
                case "engraveByColor.apply":
                case "settings.shopSetup.apply":
                case "settings.shopSetup.undo":
                    // updates.checkNow and updates.set are never locked (owner, 2026-12-09): they change neither the tools
                    // nor the drawing, and a signed-out user must still be able to turn off the check when CorelDRAW opens
                    return true;
                default:
                    return false;
            }
        }

        private static string _setupFolder;   // where the last shop setup file was saved or loaded (this session)

        /// <summary>Windows' Save / Open window for a shop setup file (*.dcsetup); null when cancelled.</summary>
        private static string PickSetupFile(bool save)
        {
            var name = DeepCarve.Shared.ShopSetupFile.DefaultFileName;
            var start = _setupFolder;
            if (string.IsNullOrEmpty(start) || !Directory.Exists(start)) start = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string path;
            if (ToolDialogs.Scripted != null)
                path = ToolDialogs.Scripted(save ? "save" : "open", save ? "Save shop setup" : "Load shop setup", Path.Combine(start ?? "", name)) as string;
            else if (save)
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save shop setup", FileName = name, DefaultExt = DeepCarve.Shared.ShopSetupFile.Extension, AddExtension = true,
                    OverwritePrompt = true, Filter = "DeepCarve shop setup (*.dcsetup)|*.dcsetup"
                };
                if (Directory.Exists(start)) dlg.InitialDirectory = start;
                path = dlg.ShowDialog() == true ? dlg.FileName : null;
            }
            else
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Load shop setup", CheckFileExists = true, Multiselect = false,
                    Filter = "DeepCarve shop setup (*.dcsetup)|*.dcsetup|All files (*.*)|*.*"
                };
                if (Directory.Exists(start)) dlg.InitialDirectory = start;
                path = dlg.ShowDialog() == true ? dlg.FileName : null;
            }
            if (string.IsNullOrWhiteSpace(path)) return null;
            if (save && !path.EndsWith(DeepCarve.Shared.ShopSetupFile.Extension, StringComparison.OrdinalIgnoreCase)) path += DeepCarve.Shared.ShopSetupFile.Extension;
            try { _setupFolder = Path.GetDirectoryName(path); } catch { }
            return path;
        }

        private IntPtr OwnerWindow() => WebHost.RootWindow(this);

        private void Post(object o)
        {
            var json = JsonConvert.SerializeObject(o, Json);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { _web?.CoreWebView2?.PostWebMessageAsString(json); }
                catch (Exception ex) { Log.Write("settings docker: post failed: " + ex.Message); }
            }));
        }
    }

    /// <summary>Windows' own "Select folder" window (the Vista-style picker: local drives, other drives and network
    /// locations). No Windows Forms needed.</summary>
    internal static class FolderPicker
    {
        /// <summary>The folder chosen, or null when cancelled.</summary>
        public static string Pick(IntPtr owner, string title, string start)
        {
            var dlg = (IFileDialog)new FileOpenDialogRcw();
            try
            {
                dlg.GetOptions(out uint opts);
                dlg.SetOptions(opts | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_NOCHANGEDIR | FOS_PATHMUSTEXIST);
                if (!string.IsNullOrWhiteSpace(title)) dlg.SetTitle(title);
                if (!string.IsNullOrWhiteSpace(start))
                {
                    try
                    {
                        var dir = Environment.ExpandEnvironmentVariables(start.Trim());
                        if (Directory.Exists(dir))
                        {
                            var iid = typeof(IShellItem).GUID;
                            if (SHCreateItemFromParsingName(dir, IntPtr.Zero, ref iid, out IShellItem item) == 0 && item != null) dlg.SetFolder(item);
                        }
                    }
                    catch { /* start where Windows likes */ }
                }
                int hr = dlg.Show(owner);
                if (hr != 0) return null;                    // cancelled (0x800704C7) or failed
                dlg.GetResult(out IShellItem result);
                result.GetDisplayName(SIGDN_FILESYSPATH, out string path);
                return string.IsNullOrWhiteSpace(path) ? null : path;
            }
            finally { try { Marshal.FinalReleaseComObject(dlg); } catch { } }
        }

        private const uint FOS_NOCHANGEDIR = 0x8, FOS_PICKFOLDERS = 0x20, FOS_FORCEFILESYSTEM = 0x40, FOS_PATHMUSTEXIST = 0x800;
        private const uint SIGDN_FILESYSPATH = 0x80058000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName([MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr pbc, ref Guid riid,
                                                              [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialogRcw { }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
            void SetFileTypeIndex(uint iFileType);
            void GetFileTypeIndex(out uint piFileType);
            void Advise(IntPtr pfde, out uint pdwCookie);
            void Unadvise(uint dwCookie);
            void SetOptions(uint fos);
            void GetOptions(out uint pfos);
            void SetDefaultFolder(IShellItem psi);
            void SetFolder(IShellItem psi);
            void GetFolder(out IShellItem ppsi);
            void GetCurrentSelection(out IShellItem ppsi);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
            void GetResult(out IShellItem ppsi);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }
    }
}
