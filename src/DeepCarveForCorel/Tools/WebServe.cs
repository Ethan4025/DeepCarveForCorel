using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Serves one picture to a WebView2 page from a WebResourceRequested handler without holding CorelDRAW's thread: the file
    /// is read in the background and the answer is made ON THE UI THREAD (owner's log, 2026-12-09 09:27:19: "shape builder:
    /// granite picture not served: CoreWebView2 members can only be accessed from the UI thread."). The old code awaited
    /// Task.Run inside CorelDRAW, where the docker's thread has no SynchronizationContext, so everything after the await
    /// (e.Response, CreateWebResourceResponse, the 404 in the catch, Complete) ran on a pool thread: the request threw and was
    /// never answered. Here the deferral is taken on the UI thread, the read runs in Task.Run (errors caught), and the
    /// response and Complete() are put back on the UI thread through the Dispatcher, so the deferral is completed exactly
    /// once, on the UI thread, whether the read worked, found nothing, threw, or the docker closed meanwhile.
    /// </summary>
    internal static class WebServe
    {
        /// <summary>
        /// Call from the WebResourceRequested handler (the UI thread). read runs in the background (null: 404). alive: false
        /// when the docker's browser is gone (then no response is made, the deferral is only completed). okHeaders /
        /// notFoundHeaders: the response headers of a 200 / 404. logName: the start of the log line ("shape builder: granite picture").
        /// </summary>
        internal static void Deferred(Dispatcher ui, CoreWebView2WebResourceRequestedEventArgs e, CoreWebView2Environment env,
            Func<byte[]> read, string okHeaders, string notFoundHeaders, Func<bool> alive, string logName)
        {
            if (ui == null || e == null || env == null || read == null) return;
            // guard: WebView2 raises this event on the UI thread. Called from anywhere else, e cannot be touched (and by the time
            // a re-queued call ran WebView2 would have given up on the request), so it is only logged and left alone.
            if (!ui.CheckAccess()) { OffThread(logName); return; }
            CoreWebView2Deferral wait;
            try { wait = e.GetDeferral(); }
            catch (Exception ex) { Log.Write(logName + " not served: " + ex.Message); return; }
            _ = Run(a =>
                {
                    // a dispatcher that is shutting down would take the answer silently and never run it: the request is
                    // completed here instead (its browser is being torn down anyway)
                    if (ui.HasShutdownStarted) throw new InvalidOperationException("the docker's dispatcher is shutting down");
                    ui.BeginInvoke(a);
                }, read,
                bytes =>
                {
                    if (alive != null && !alive()) return;
                    e.Response = bytes == null
                        ? env.CreateWebResourceResponse(null, 404, "Not Found", notFoundHeaders ?? "")
                        : env.CreateWebResourceResponse(new MemoryStream(bytes, false), 200, "OK", okHeaders ?? "");
                },
                () => wait.Complete(),
                why => Log.Write(logName + " not served: " + why),
                () => { try { wait.Complete(); } catch { } });
        }

        /// <summary>
        /// The testable core (WebServeSelfTest): read in the background (an error counts as nothing found), then respond
        /// and complete through onUi, the UI thread's marshaller; complete runs exactly once, in a finally, after respond
        /// (also when respond throws). log gets the reason of a failure. Never throws.
        /// </summary>
        internal static async Task Run(Action<Action> onUi, Func<byte[]> read, Action<byte[]> respond, Action complete, Action<string> log,
            Action completeNoUi = null)
        {
            byte[] bytes = null;
            try { bytes = await Task.Run(read).ConfigureAwait(false); }
            // a picture deleted or moved between the path check and the read is an ordinary 404, not a failure for the log
            catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException) { bytes = null; }
            catch (Exception ex) { bytes = null; Say(log, ex.Message); }
            try
            {
                onUi(() =>
                {
                    try { respond?.Invoke(bytes); }
                    catch (Exception ex) { Say(log, ex.Message); }
                    finally
                    {
                        try { complete?.Invoke(); }
                        catch (Exception ex) { Say(log, "not completed: " + ex.Message); }
                    }
                });
            }
            catch (Exception ex)
            {
                // the UI thread could not take the answer (its dispatcher is shutting down): the deferral is still completed
                Say(log, "the docker's thread is gone: " + ex.Message);
                try { completeNoUi?.Invoke(); } catch { }
            }
        }

        private static void Say(Action<string> log, string what) { try { log?.Invoke(what); } catch { } }

        private static bool _offLogged;
        private static void OffThread(string logName)
        {
            if (_offLogged) return;
            _offLogged = true;
            Log.Write((logName ?? "picture") + ": called off the UI thread, not served");
        }

        /// <summary>The whole file (shared read, so a file open elsewhere still reads), or null when it is empty, bigger than
        /// max, or changed length while read. Runs in the background.</summary>
        internal static byte[] ReadAll(string file, long max)
        {
            if (string.IsNullOrEmpty(file)) return null;
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long len = fs.Length;
                if (len <= 0 || len > max) return null;
                var buf = new byte[len];
                int at = 0, n;
                while (at < buf.Length && (n = fs.Read(buf, at, buf.Length - at)) > 0) at += n;
                return at == buf.Length ? buf : null;
            }
        }
    }
}
