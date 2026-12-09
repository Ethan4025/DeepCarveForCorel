using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using DeepCarve.Corel.Tools;
using Microsoft.Web.WebView2.Core;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The WebView2 start-up steps every DeepCarve page host shares (the DeepCarve window, DeepCarve Tools, DeepCarve
    /// Settings, the Shape Builder and the DeepCarve Orders docker; DeepCarve Files uses only <see cref="EnsureLoader"/>):
    /// the native loader beside the add-on, the browser data folder, the browser environment and the dclib.local address
    /// of the DeepCarve folder. Each host keeps its own page, settings and messages.
    /// </summary>
    internal static class WebHost
    {
        /// <summary>The browser data folder of the add-on dockers (they share it: the DeepCarve sign-in lives there).
        /// DeepCarve Files keeps its own ("WebView2Files"), because a docker may be running at the same time.</summary>
        internal const string DockerDataName = "WebView2";

        /// <summary>The address of the DeepCarve folder (granite thumbnails from Granite Textures and Granite Fills).</summary>
        internal const string LibraryHost = "dclib.local";

        /// <summary>Loads WebView2Loader.dll from <paramref name="folder"/> (or its runtimes\win-x64\native), so WebView2
        /// finds it: CorelDRAW's own folder is Programs64, not the add-on's.</summary>
        internal static void EnsureLoader(string folder)
        {
            var loader = Path.Combine(folder, "WebView2Loader.dll");
            if (!File.Exists(loader)) loader = Path.Combine(folder, "runtimes", "win-x64", "native", "WebView2Loader.dll");
            if (File.Exists(loader)) LoadLibrary(loader);
        }

        /// <summary>%LOCALAPPDATA%\DeepCarveForCorel\&lt;name&gt;, made if missing.</summary>
        internal static string UserData(string name = DockerDataName)
        {
            var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", name);
            Directory.CreateDirectory(userData);
            return userData;
        }

        /// <summary>The browser environment on <paramref name="userData"/> (from <see cref="UserData"/>).</summary>
        internal static Task<CoreWebView2Environment> CreateAsync(string userData)
            => CoreWebView2Environment.CreateAsync(null, userData);

        /// <summary>
        /// dclib.local = the DeepCarve folder (ToolPaths.Own). <paramref name="mapped"/> is the folder this browser has now
        /// (null at first); it is mapped again only when the folder setting points somewhere else. True when an earlier
        /// mapping was replaced.
        /// </summary>
        internal static bool MapOwnFolder(CoreWebView2 core, ref string mapped)
        {
            var own = ToolPaths.Own("");
            if (string.Equals(own, mapped, StringComparison.OrdinalIgnoreCase)) return false;
            bool again = mapped != null;
            if (again) { try { core.ClearVirtualHostNameToFolderMapping(LibraryHost); } catch { } }
            core.SetVirtualHostNameToFolderMapping(LibraryHost, own, CoreWebView2HostResourceAccessKind.Allow);
            mapped = own;
            return again;
        }

        /// <summary>The top window <paramref name="visual"/> is in (CorelDRAW's window, or a floating docker's own window);
        /// zero when it is not shown.</summary>
        internal static IntPtr RootWindow(Visual visual)
        {
            var source = PresentationSource.FromVisual(visual) as System.Windows.Interop.HwndSource;
            return source == null ? IntPtr.Zero : Root(source.Handle);
        }

        /// <summary>The top window of a window handle (GA_ROOT).</summary>
        internal static IntPtr Root(IntPtr window) => GetAncestor(window, 2 /* GA_ROOT */);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string path);
    }
}
