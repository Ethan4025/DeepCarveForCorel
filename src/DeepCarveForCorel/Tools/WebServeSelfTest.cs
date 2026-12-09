using System;
using System.Collections.Generic;
using System.Threading;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// WebServe (owner's log 2026-12-09 09:27:19, "granite picture not served: CoreWebView2 members can only be accessed from
    /// the UI thread"), checked without WebView2 (tools\check-build.ps1 runs it: 'WebServeSelfTest' is in its list): with no
    /// SynchronizationContext (as inside CorelDRAW), the response and Complete() run only through the UI marshaller, and
    /// Complete() runs exactly once when the read works, finds nothing, or throws, and when the response itself throws.
    /// </summary>
    internal static class WebServeSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            var was = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            try
            {
                void Case(string what, Func<byte[]> read, bool respondThrows, bool wantBytes)
                {
                    int onUiDepth = 0, completes = 0, responds = 0, offUi = 0, marshalled = 0;
                    byte[] got = new byte[0];
                    var logged = new List<string>();
                    Action<Action> onUi = a => { marshalled++; onUiDepth++; try { a(); } finally { onUiDepth--; } };
                    try
                    {
                        WebServe.Run(onUi, read,
                            b => { responds++; if (onUiDepth == 0) offUi++; got = b; if (respondThrows) throw new InvalidOperationException("respond"); },
                            () => { completes++; if (onUiDepth == 0) offUi++; },
                            s => { lock (logged) logged.Add(s); }).Wait(5000);
                    }
                    catch (Exception ex) { fails.Add(what + ": Run threw " + ex.GetType().Name); return; }
                    if (marshalled != 1) fails.Add(what + ": the answer went through the UI marshaller " + marshalled + " times, not once");
                    if (offUi != 0) fails.Add(what + ": the response or Complete ran off the UI thread");
                    if (completes != 1) fails.Add(what + ": Complete ran " + completes + " times, not once");
                    if (responds != 1) fails.Add(what + ": the response was made " + responds + " times, not once");
                    if (wantBytes != (got != null)) fails.Add(what + ": the response got " + (got == null ? "nothing (404)" : "bytes"));
                    if ((read == Throws || respondThrows) && logged.Count == 0) fails.Add(what + ": the failure is not logged");
                }
                Case("a picture read", () => new byte[] { 1, 2, 3 }, false, true);
                Case("no picture (404)", () => null, false, false);
                Case("the read throws", Throws, false, false);
                Case("the response throws", () => new byte[] { 1 }, true, true);

                // a picture deleted between the path check and the read: 404, nothing logged as a failure
                {
                    var logged = new List<string>(); int completes = 0; byte[] got = new byte[0];
                    WebServe.Run(a => a(), () => throw new System.IO.FileNotFoundException("gone"), b => got = b, () => completes++, s => logged.Add(s)).Wait(5000);
                    if (got != null || completes != 1) fails.Add("a deleted picture: not answered 404 once");
                    if (logged.Count != 0) fails.Add("a deleted picture: logged as a failure");
                }
                // the UI thread's dispatcher is shutting down: the answer cannot be queued, the request is still completed once
                {
                    int completes = 0, direct = 0, responds = 0;
                    WebServe.Run(a => throw new InvalidOperationException("shutting down"), () => new byte[] { 1 }, b => responds++, () => completes++, s => { }, () => direct++).Wait(5000);
                    if (direct != 1 || completes != 0 || responds != 0) fails.Add("dispatcher shut down: completed " + direct + "/" + completes + " times, responded " + responds);
                }
            }
            finally { SynchronizationContext.SetSynchronizationContext(was); }
            return fails;
        }

        private static byte[] Throws() => throw new System.IO.IOException("offline");
    }
}
