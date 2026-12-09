using System;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Workspace
{
    /// <summary>
    /// DeepCarve commands run from inside CorelDRAW (the docker's page, its menu, the workspace switch).
    /// They were first the buttons of a DeepCarve toolbar, since retired. A command works whether or not
    /// the docker is open: it opens the docker if need be and is passed to its page or, for DeepCarve Files
    /// and Settings, done here.
    /// CorelDRAW's own tools, menus and colors are left as they are: an add-on cannot restyle those.
    /// </summary>
    internal static class DeepCarveCommands
    {
        public const string WorkspaceName = "DeepCarve";
        private const string DockerGuid = "e6ab395f-e56f-403b-a33b-770406ce73fb";
        private static readonly TimeSpan PendingFor = TimeSpan.FromSeconds(45);   // a click waits this long for a docker

        private static Application _app;
        private static Action<string> _toPage;                     // the newest docker's page
        private static Func<bool> _alive;                          // ... and whether that docker is still on screen
        private static Artboards.ArtboardService _artboards;
        private static Action<Action> _later;
        private static bool _pageReady;                            // the newest docker's page can take a command
        private static string _pending;                            // a click made before it could
        private static DateTime _pendingAt;

        /// <summary>Called by the toolbar as CorelDRAW draws it: the commands need CorelDRAW to open the docker.</summary>
        public static void Use(object corelApp)
        {
            var app = corelApp as Application;
            if (app != null && _app == null) _app = app;
            if (app != null) DeepCarveMenu.Register(app);
        }

        /// <summary>Called by every docker as it starts: the newest one receives the toolbar's clicks.</summary>
        public static void Attach(object corelApp, Artboards.ArtboardService artboards,
                                  Action<string> toPage, Action<Action> later, Func<bool> alive)
        {
            var app = corelApp as Application;
            if (app == null) return;
            _app = app; _artboards = artboards; _toPage = toPage; _later = later; _alive = alive; _pageReady = false;
            DeepCarveMenu.Register(app);   // the DeepCarve menu of the menu bar works from now on
        }

        private static string TakePending()
        {
            var p = _pending; _pending = null;
            if (p != null && DateTime.UtcNow - _pendingAt > PendingFor) { Log.Write("toolbar: " + p + " dropped, the docker took too long"); return null; }
            return p;
        }

        /// <summary>The page of the newest docker has loaded: hands over a toolbar click that was waiting for it.</summary>
        public static string PageReady()
        {
            _pageReady = true;
            return TakePending();
        }

        /// <summary>A docker that was closed is on screen again: it takes the click that reopened it.</summary>
        public static void Shown(Action<string> toPage)
        {
            if (toPage != _toPage || !_pageReady) return;
            var p = TakePending();
            if (p == null) return;
            Post("command", new { name = p });
        }

        public static bool DockerVisible()
        {
            try { return _app != null && _app.FrameWork.IsDockerVisible(DockerGuid); } catch { return false; }
        }

        // the newest docker can take a command now
        private static bool Ready()
        {
            if (_toPage == null || !_pageReady) return false;
            try { return _alive == null || _alive(); } catch { return false; }
        }

        /// <summary>A toolbar button or an entry of the DeepCarve menu was pressed.</summary>
        internal static void Run(string name)
        {
            try
            {
                Log.Write("toolbar: " + name);
                if (_app == null) _app = Tools.ToolKit.App;
                if (_app == null) { Log.Write("toolbar: CorelDRAW was not given to the toolbar"); return; }
                if (name == "files") { StartFiles(); return; }
                // Settings ("settings", "settings:granite" ...): the DeepCarve Settings docker of its own, at the section.
                // "docker-settings" is the main docker's own Settings page (account, autosave, plot files): passed to its page below.
                if (name == "settings" || name.StartsWith("settings:") || name.StartsWith("settings.") || name.StartsWith("settings/"))
                {
                    SettingsDocker.Show(name.Length > 9 ? name.Substring(9) : null);
                    return;
                }
                if (name == "docker")
                {
                    if (DockerVisible()) _app.FrameWork.HideDocker(DockerGuid); else _app.FrameWork.ShowDocker(DockerGuid);
                    return;
                }
                // the DeepCarve window: on/off, or only on (Edit artboard)
                if (name == "window") { WindowDocker.Toggle(); return; }
                if (name == "window-show") { WindowDocker.Show(); return; }
                // every other command is a screen of the docker: it is opened first if it is closed
                try { _app.FrameWork.ShowDocker(DockerGuid); }
                catch (Exception ex) { Log.Write("toolbar: docker not shown: " + ex.Message); return; }
                // a docker that is still loading, or coming back on screen, takes the click when it is ready
                if (Ready()) Post("command", new { name }); else { _pending = name; _pendingAt = DateTime.UtcNow; }
            }
            catch (Exception ex) { Log.Write("toolbar: command failed: " + ex.Message); }
        }

        // DeepCarve Files (DeepCarveFiles.exe beside DeepCarve.dll): started, or brought to the front if it runs.
        private static void StartFiles()
        {
            var exe = System.IO.Path.Combine(DockerUI.Folder, "DeepCarveFiles.exe");
            try
            {
                if (!System.IO.File.Exists(exe)) throw new System.IO.FileNotFoundException("DeepCarveFiles.exe is not in " + DockerUI.Folder + ".");
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = DockerUI.Folder });
            }
            catch (Exception ex)
            {
                Log.Write("toolbar: DeepCarve Files not started: " + ex.Message);
                Post("hostNote", new { text = "DeepCarve Files could not be started: " + ex.Message });
            }
        }

        private static void Post(string type, object payload)
            => _toPage?.Invoke(Newtonsoft.Json.JsonConvert.SerializeObject(new { type, payload }));

        // ---------------------------------------------------------------- the workspace

        private static string ActiveWorkspaceName()
        {
            try { return _app?.ActiveWorkspace?.Name ?? ""; } catch { return ""; }
        }

        public static bool WorkspaceActive()
            => string.Equals(ActiveWorkspaceName(), WorkspaceName, StringComparison.OrdinalIgnoreCase);

        private static global::Corel.Interop.VGCore.Workspace FindWorkspace()
        {
            try
            {
                if (_app == null) return null;
                foreach (global::Corel.Interop.VGCore.Workspace w in _app.Workspaces)
                    if (string.Equals(w.Name, WorkspaceName, StringComparison.OrdinalIgnoreCase)) return w;
            }
            catch (Exception ex) { Log.Write("workspace: list failed: " + ex.Message); }
            return null;
        }

        /// <summary>What the Settings panel shows about the DeepCarve workspace.</summary>
        public static object WorkspaceState()
        {
            if (_app == null) return new { available = false, active = false, current = "" };
            return new { available = FindWorkspace() != null, active = WorkspaceActive(), current = ActiveWorkspaceName() };
        }

        /// <summary>Switches CorelDRAW to the DeepCarve workspace (after the reply has gone to the page),
        /// then shows the docker in it.</summary>
        public static void ActivateWorkspace()
        {
            if (_app == null) throw new InvalidOperationException("CorelDRAW is not available to the DeepCarve Orders docker.");
            var w = FindWorkspace();
            if (w == null) throw new InvalidOperationException(
                "The DeepCarve workspace is not installed on this PC yet. Run DeepCarve Setup again with 'Also add the DeepCarve workspace' ticked.");
            if (WorkspaceActive()) return;
            var app = _app; var later = _later;
            Action after = () =>
            {
                try { app.FrameWork.ShowDocker(DockerGuid); } catch (Exception ex) { Log.Write("workspace: docker not shown: " + ex.Message); }
                DeepCarveMenu.Register(app);   // the new workspace's menu bar gets the DeepCarve menu if it lacks it
                Post("workspace", new { state = WorkspaceState() });
            };
            Action go = () =>
            {
                try { w.Activate(); Log.Write("workspace: switched to " + WorkspaceName); }
                catch (Exception ex)
                {
                    Log.Write("workspace: switch failed: " + ex.Message);
                    Post("workspace", new { state = WorkspaceState(), error = "CorelDRAW could not switch to the DeepCarve workspace: " + ex.Message });
                    return;
                }
                if (later != null) later(after); else after();
            };
            if (later != null) later(go); else go();
        }
    }
}
