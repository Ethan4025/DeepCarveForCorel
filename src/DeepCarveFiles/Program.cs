using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeepCarve.Corel;
using DeepCarve.Corel.Artboards;
using DeepCarve.Corel.Proofs;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace DeepCarve.Files
{
    /// <summary>
    /// DeepCarve Files: the DeepCarve order screens (ui\index.html, the page the CorelDRAW docker shows)
    /// in a window of their own that stays on top of other programs. Proof and plot files come from
    /// Windows folders instead of the CorelDRAW selection, and the Files tab browses folders.
    /// </summary>
    public static class Program
    {
        public const string Title = "DeepCarve Files";

        [STAThread]
        public static void Main()
        {
            using (var one = new Mutex(true, "DeepCarveFiles.OneWindow", out bool first))
            {
                if (!first) { ShowRunningWindow(); return; }
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.DispatcherUnhandledException += (s, e) =>
                {
                    Log.Write("files: unhandled error: " + e.Exception);
                    e.Handled = true;
                };
                app.Run(new MainWindow());
                GC.KeepAlive(one);
            }
        }

        /// <summary>Started a second time: bring the window that is already open to the front.</summary>
        private static void ShowRunningWindow()
        {
            // by its process, not its title: a folder window can be called "DeepCarve Files" too
            try
            {
                var me = Process.GetCurrentProcess();
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    foreach (var p in Process.GetProcessesByName(me.ProcessName))
                    {
                        if (p.Id == me.Id || p.SessionId != me.SessionId) continue;
                        p.Refresh();
                        var h = p.MainWindowHandle;
                        if (h == IntPtr.Zero) continue;
                        if (IsIconic(h)) ShowWindow(h, 9 /* SW_RESTORE */);
                        SetForegroundWindow(h);
                        return;
                    }
                    Thread.Sleep(100);            // the first one may still be opening its window
                }
            }
            catch (Exception ex) { Log.Write("files: could not show the running window: " + ex.Message); }
        }

        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    }
}
