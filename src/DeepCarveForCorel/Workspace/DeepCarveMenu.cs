using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel.Workspace
{
    /// <summary>
    /// The DeepCarve menu in CorelDRAW's menu bar (after Help). Its entries are declared in Addon\AppUI.xslt; the
    /// menu is put into the menu bar by Addon\UserUI.xslt (new workspaces), tools\make-workspace.ps1 (the DeepCarve
    /// workspace) and, as a fallback for any other workspace, by <see cref="Register"/> once the add-on has loaded.
    ///
    /// How the entries reach this code: CorelDRAW menu entries can only call a "data source" (a named object CorelDRAW
    /// asks for methods by name: onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Granite)"). <see cref="Register"/>
    /// registers <see cref="DeepCarveMenuSource"/> under that name the first time a DeepCarve toolbar or docker loads.
    /// CorelDRAW's native menus cannot list the add-on's tools themselves (they are WPF and built from ToolCatalog),
    /// so each group entry (Granite, Panels, ...) opens the same drop-down as the toolbar's, at the mouse pointer.
    /// The two "Show ... docker" entries use CorelDRAW's own *Docker() check and work even before the add-on loads.
    /// The DeepCarve window floats on its own (Docker\WindowFloat.cs, not a docker since 2026-12-07): its two entries
    /// call Window() and take their check mark from WindowShown, so they work once the add-on has loaded.
    /// </summary>
    internal static class DeepCarveMenu
    {
        public const string DataSourceName = "DeepCarveMenuDS";
        /// <summary>The DeepCarve menu's entry in the menu bar (Addon\AppUI.xslt).</summary>
        public const string MenuItemGuid = "0d4aa852-0fc0-44e6-80d4-eb7c93ca2eb6";

        // Registration and placement are retried until they work: the first call usually comes while CorelDRAW is
        // still building its frame at startup, when either can fail. Each is tried at most MaxTries times (by later
        // Register calls and a few timed retries), so a CorelDRAW that keeps saying no does not fill the log.
        private const int MaxTries = 6;
        private static bool _registered;
        private static int _registerTries, _placeTries;
        private static string _placedIn;                     // the workspace whose menu bar has the menu (checked or added)
        private static System.Windows.Threading.DispatcherTimer _retry;

        /// <summary>
        /// Called by each DeepCarve toolbar and docker as CorelDRAW creates it, by every toolbar / menu command and
        /// after a workspace switch. Cheap once done; retries what did not work yet.
        /// </summary>
        public static void Register(object corelApp)
        {
            var app = corelApp as Application ?? ToolKit.App;
            if (app == null) return;
            if (!_registered && _registerTries < MaxTries)
            {
                _registerTries++;
                try
                {
                    var ui = app.FrameWork.Application;   // CorelDRAW's user-interface side (ICUIApplication)
                    var factory = ui.CreateDataSourceFactory(new DeepCarveMenuFactory());
                    _registered = ui.RegisterDataSource(DataSourceName, factory, "", false);
                    Log.Write("DeepCarve menu: commands " + (_registered ? "registered" : "not registered yet (CorelDRAW said no, try " + _registerTries + ")"));
                }
                catch (Exception ex) { Log.Write("DeepCarve menu: commands not registered yet (try " + _registerTries + "): " + ex.Message); }
            }
            // the menu bar belongs to the active workspace: check it again whenever the workspace changed
            string ws = WorkspaceName(app);
            if (!string.Equals(_placedIn, ws, StringComparison.OrdinalIgnoreCase))
            {
                if (_placeTries < MaxTries)
                {
                    _placeTries++;
                    if (PlaceInMenuBar(app)) { _placedIn = ws; _placeTries = 0; }
                }
            }
            bool placedHere = string.Equals(_placedIn, ws, StringComparison.OrdinalIgnoreCase);
            if ((!_registered && _registerTries < MaxTries) || (!placedHere && _placeTries < MaxTries)) RetrySoon(app);
        }

        private static string WorkspaceName(Application app)
        {
            try { return app.ActiveWorkspace?.Name ?? ""; } catch { return ""; }
        }

        // one timed retry a few seconds later, once CorelDRAW has finished starting
        private static void RetrySoon(Application app)
        {
            try
            {
                if (_retry != null) return;
                _retry = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                _retry.Tick += (s, e) =>
                {
                    _retry.Stop(); _retry = null;
                    try { Register(app); } catch (Exception ex) { Log.Write("DeepCarve menu: retry failed: " + ex.Message); }
                };
                _retry.Start();
            }
            catch (Exception ex) { Log.Write("DeepCarve menu: retry not scheduled: " + ex.Message); }
        }

        // A workspace whose menu bar has no DeepCarve menu (one made before this version, other than the DeepCarve
        // workspace) gets it for this session only (Temporary): the workspace file itself is not changed.
        // True when the menu bar has the DeepCarve menu afterwards.
        private static bool PlaceInMenuBar(Application app)
        {
            try
            {
                var bar = app.FrameWork.MainMenu;
                if (bar == null) return false;
                var controls = bar.Controls;
                foreach (Control c in controls)
                {
                    string id = null;
                    try { id = c.ID; } catch { }
                    if (id != null && id.Trim('{', '}').Equals(MenuItemGuid, StringComparison.OrdinalIgnoreCase)) return true;
                }
                try { controls.Add(MenuItemGuid, controls.Count + 1, true); }
                catch { controls.Add(MenuItemGuid, 0, true); }
                Log.Write("DeepCarve menu: added to this workspace's menu bar for this session");
                return true;
            }
            catch (Exception ex) { Log.Write("DeepCarve menu: not added to the menu bar yet (try " + _placeTries + "): " + ex.Message); return false; }
        }

        // ---------------------------------------------------------------- what the entries do

        internal static void Group(string group)
        {
            Log.Write("DeepCarve menu: " + group);
            ToolsToolbarHost.ShowGroupAtPointer(group);
        }

        internal static void Command(string name)
        {
            Log.Write("DeepCarve menu: " + name);
            try
            {
                DeepCarveCommands.Use(ToolKit.App);
                switch (name)
                {
                    case "help": ToolsDocker.Show("help"); break;
                    case "settings": DeepCarveCommands.Run("settings"); break;
                    case "files": DeepCarveCommands.Run("files"); break;
                    case "about": About(); break;
                    case "shapebuilder": ShapeBuilder.ShapeBuilderDocker.Show("edit"); break;
                    // the 3D Proof docker (2026-12-07): shows the drawing's Shape Builder stones in 3D
                    case "proof3d": DeepCarve.Corel.Proof3D.Proof3DDocker.Show(true); break;
                    // the Pricing docker (owner, 2026-12-09): the shop's table of our names against DeepCarve's
                    case "pricing": DeepCarve.Corel.Pricing.PricingDocker.Show(true); break;
                    // Make proof (owner, 2026-12-09): the Proofs tab is gone; the Orders docker starts a proof of the open order
                    case "proof": DeepCarveCommands.Run("proof"); break;
                    case "window": WindowDocker.Toggle(); break;
                }
            }
            catch (Exception ex) { Log.Write("DeepCarve menu: " + name + " failed: " + ex.Message); }
        }

        // ---------------------------------------------------------------- the DeepCarve window's check mark

        // the proxies CorelDRAW gave with each data source it made: told when the floating DeepCarve window is shown or
        // hidden, so the check mark of Window > Dockers > DeepCarve and "Show DeepCarve window" follows it
        private static readonly System.Collections.Generic.List<object> _proxies = new System.Collections.Generic.List<object>();
        private static bool _watchingWindow, _proxyFailed;

        internal static void AddProxy(object proxy)
        {
            if (proxy != null && !_proxies.Contains(proxy)) _proxies.Add(proxy);
            if (_watchingWindow) return;
            _watchingWindow = true;
            // after the change, never inside a CorelDRAW call
            WindowDocker.VisibleChanged += () =>
            {
                try
                {
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(new Action(WindowCheckChanged),
                        System.Windows.Threading.DispatcherPriority.Background);
                }
                catch { }
            };
        }

        private static void WindowCheckChanged()
        {
            if (WindowFloat.Ended) return;   // the window was closed for good: CorelDRAW is closing, its menus are not called
            foreach (var p in _proxies.ToArray())
            {
                try { p.GetType().InvokeMember("UpdateListeners", BindingFlags.InvokeMethod, null, p, new object[] { "WindowShown" }); }
                catch (Exception ex)
                {
                    if (!_proxyFailed) Log.Write("DeepCarve menu: the DeepCarve window's check mark was not updated: " + ex.Message);
                    _proxyFailed = true;
                }
            }
        }

        /// <summary>About DeepCarve: the add-on's version and the date it was built.</summary>
        internal static void About()
        {
            var asm = typeof(DeepCarveMenu).Assembly;
            var version = Updates.UpdateVersion.Current();       // one version for About and the updater (owner, 2026-12-09)
            string built = "unknown";
            try { built = File.GetLastWriteTime(asm.Location).ToString("MMMM d, yyyy"); } catch { }
            ToolDialogs.Info("About DeepCarve",
                "DeepCarve for CorelDRAW\n\n" +
                "Version " + version + "\n" +
                "Built " + built + "\n\n" +
                "Orders, proofs and plot files with DeepCarve, and the shop's design tools.\n" +
                "Help: DeepCarve > Help, or the (?) on the DeepCarve Tools toolbar.");
        }
    }

    /// <summary>Makes the DeepCarve menu's data source when CorelDRAW first asks for it. AutoDual, not AutoDispatch:
    /// CorelDRAW's CreateDataSourceFactory rejects an object without type information ("Value does not fall within the
    /// expected range"), tested 2026-12-04.</summary>
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.AutoDual)]
    public sealed class DeepCarveMenuFactory
    {
        public object CreateDataSource(string DataSourceName, object Proxy)
        {
            try { DeepCarveMenu.AddProxy(Proxy); } catch { }
            return new DeepCarveMenuSource();
        }
    }

    /// <summary>
    /// The DeepCarve menu's data source: CorelDRAW calls these by name (Addon\AppUI.xslt, onInvoke). Each one only
    /// hands the click on; nothing here may throw back into CorelDRAW.
    /// </summary>
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.AutoDual)]
    public sealed class DeepCarveMenuSource
    {
        public void Granite() => Later(() => DeepCarveMenu.Group("Granite"));
        public void Paint() => Later(() => DeepCarveMenu.Group("Paint"));
        public void Panels() => Later(() => DeepCarveMenu.Group("Panels"));
        public void Lettering() => Later(() => DeepCarveMenu.Group("Lettering"));
        public void Shapes() => Later(() => DeepCarveMenu.Group("Shapes"));
        public void Effects() => Later(() => DeepCarveMenu.Group("Effects"));
        public void Design() => Later(() => DeepCarveMenu.Group("Design"));
        public void Library() => Later(() => DeepCarveMenu.Group("Library"));
        /// <summary>DeepCarve &gt; Emblems (owner Q1, 2026-12-08; emblems round 1, 2026-12-09).</summary>
        public void Emblems() => Later(() => DeepCarveMenu.Group("Emblems"));
        public void Lines() => Later(() => DeepCarveMenu.Group("Lines"));
        public void Plot() => Later(() => DeepCarveMenu.Group("Plot"));
        public void Arrange() => Later(() => DeepCarveMenu.Group("Arrange"));
        public void Help() => Later(() => DeepCarveMenu.Command("help"));
        public void Settings() => Later(() => DeepCarveMenu.Command("settings"));
        public void Files() => Later(() => DeepCarveMenu.Command("files"));
        public void About() => Later(() => DeepCarveMenu.Command("about"));
        public void ShapeBuilder() => Later(() => DeepCarveMenu.Command("shapebuilder"));
        /// <summary>DeepCarve &gt; 3D Proof: opens the 3D Proof docker and shows the drawing's stones.</summary>
        public void Proof3D() => Later(() => DeepCarveMenu.Command("proof3d"));
        /// <summary>DeepCarve &gt; Pricing: opens the Pricing docker (owner, 2026-12-09).</summary>
        public void Pricing() => Later(() => DeepCarveMenu.Command("pricing"));
        /// <summary>DeepCarve &gt; Make proof: a proof of the open order in the Orders docker (owner, 2026-12-09).</summary>
        public void Proof() => Later(() => DeepCarveMenu.Command("proof"));
        /// <summary>Window &gt; Dockers &gt; DeepCarve and DeepCarve &gt; Show DeepCarve window: the floating DeepCarve
        /// window on/off (it is no longer a docker, so CorelDRAW's own *Docker() check cannot show it).</summary>
        public void Window() => Later(() => DeepCarveMenu.Command("window"));
        /// <summary>The check mark of those two entries: true while the DeepCarve window is open.</summary>
        public bool WindowShown { get { try { return WindowDocker.IsShown(); } catch { return false; } } }

        // after CorelDRAW's menu has closed, so the drop-down or dialog is not covered or closed by it
        private static void Later(Action a)
        {
            try
            {
                System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() =>
                {
                    try { a(); } catch (Exception ex) { Log.Write("DeepCarve menu: " + ex.Message); }
                }), System.Windows.Threading.DispatcherPriority.Background);
            }
            catch (Exception ex) { Log.Write("DeepCarve menu: " + ex.Message); }
        }
    }
}
