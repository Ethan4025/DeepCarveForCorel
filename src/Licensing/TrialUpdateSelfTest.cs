using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Updates;
using DeepCarve.Shared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Licensing
{
    /// <summary>
    /// The Trial edition's updates and restore without a GitHub key (owner, 2026-12-12; TrialUpdates.cs, RestoreFlow.cs),
    /// against a made-up deepcarve.design and deepcarve.online on 127.0.0.1 (a small HTTP server in this process: nothing
    /// leaves this PC) and temp folders (run by tools\check-license.ps1). The routes are the PROPOSED ones
    /// (docs\trial-key.md, "Updates and restore (proposed)"):
    ///   update: a newer Trial build is downloaded and checked (size, SHA-256, the trial gate inside); download null ->
    ///           nothing; 403 expired -> no download; a Full build offered -> refused; 429 retryAfter -> no check until
    ///           then; 404 / too_many_computers / 500 -> no download; no trial key -> the website is not asked.
    ///   restore: a confirmed sign-in's token goes as "Authorization: Bearer" to /api/full/restore only, the Full build it
    ///           links is downloaded, checked and handed to the helper; the token is in no log line, message or file;
    ///           401 -> stays locked with its words; a Trial build offered -> refused.
    /// </summary>
    public static class TrialUpdateSelfTest
    {
        private const string Key = "DCT-7K3P-9QXM-2HFD";
        private static readonly string Pc = MachineId.Compute("11111111-2222-3333-4444-555555555555", "001A2B3C4D5E");
        private const string Token = "selftest-restore-token-not-real-7Q2Z";
        private const string Cookie = "selftest-session=not-a-real-cookie";

        public static string[] SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var root = Path.Combine(Path.GetTempPath(), "deepcarve-selftest-trialupdates-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                // ---- the answers, read without a network
                var j = SiteDownloadClient.JudgeUpdate(200, "{\"download\":null}");
                Check(j.Kind == TrialUpdateKind.UpToDate, "update: download null is not up to date");
                j = SiteDownloadClient.JudgeUpdate(200, "{\"download\":{\"url\":\"https://files.example.invalid/DeepCarveSetup-Trial.exe\",\"sha256\":\"" + new string('a', 64) + "\",\"size\":10,\"version\":\"0.1.13\"}}");
                Check(j.Kind == TrialUpdateKind.Newer && j.Version == "0.1.13" && j.Size == 10, "update: a download is not read");
                Check(SiteDownloadClient.JudgeUpdate(200, "{\"download\":{\"url\":\"http://files.example.invalid/x.exe\",\"sha256\":\"" + new string('a', 64) + "\",\"size\":10,\"version\":\"0.1.13\"}}").Kind == TrialUpdateKind.BadAnswer,
                      "update: an http (not https) link is taken");
                Check(SiteDownloadClient.JudgeUpdate(200, "{}").Kind == TrialUpdateKind.BadAnswer && SiteDownloadClient.JudgeUpdate(200, "<html>").Kind == TrialUpdateKind.BadAnswer,
                      "update: an answer without download is taken");
                Check(SiteDownloadClient.JudgeUpdate(403, "{\"error\":\"expired\"}").Kind == TrialUpdateKind.Ended && SiteDownloadClient.JudgeUpdate(403, "{\"error\":\"revoked\"}").Kind == TrialUpdateKind.Ended,
                      "update: expired / revoked are not the end");
                Check(SiteDownloadClient.JudgeUpdate(403, "{\"error\":\"too_many_computers\"}").Kind == TrialUpdateKind.TooManyComputers, "update: too_many_computers");
                Check(SiteDownloadClient.JudgeUpdate(404, "{\"error\":\"unknown_key\"}").Kind == TrialUpdateKind.UnknownKey, "update: unknown_key");
                Check(SiteDownloadClient.JudgeUpdate(500, "{\"error\":\"server_error\"}").Kind == TrialUpdateKind.ServerError && SiteDownloadClient.JudgeUpdate(502, "").Kind == TrialUpdateKind.ServerError,
                      "update: a server error");
                var slow = SiteDownloadClient.JudgeUpdate(429, "{\"error\":\"rate_limited\",\"retryAfter\":90}");
                Check(slow.Kind == TrialUpdateKind.SlowDown && slow.RetryAfter == 90, "update: 429 retryAfter is not read");
                Check(SiteDownloadClient.JudgeUpdate(429, "{\"retryAfter\":99999999}").RetryAfter == (int)TrialUpdates.MaxHold.TotalSeconds, "update: a huge retryAfter is not cut to a week");
                Check(SiteDownloadClient.JudgeRestore(401, "{\"error\":\"not_signed_in\"}").Kind == RestoreKind.NotSignedIn && SiteDownloadClient.JudgeRestore(503, "").Kind == RestoreKind.ServerError,
                      "restore: 401 / 5xx are not read");
                Check(TrialSite.UpdatePath == "/api/trial/update" && TrialSite.RestorePath == "/api/full/restore", "the proposed paths changed without the docs");

                // ---- which builds are taken (payload.zip stand-ins)
                var trialZip = Zip("DeepCarve/DeepCarve.dll", "DeepCarve/DeepCarveLicense.dll", "DeepCarve/DeepCarveLicenseHelper.exe");
                var fullZip = Zip("DeepCarve/DeepCarve.dll", "DeepCarve/DeepCarveFiles.exe");
                string Saved(string name, byte[] bytes) { var p = Path.Combine(root, name); File.WriteAllBytes(p, bytes); return p; }
                Check(TrialUpdates.Is(SetupPayload.FromZipFile(Saved("t.zip", trialZip)), true) && !TrialUpdates.Is(SetupPayload.FromZipFile(Saved("t.zip", trialZip)), false),
                      "a Trial payload is not taken as Trial");
                Check(TrialUpdates.Is(SetupPayload.FromZipFile(Saved("f.zip", fullZip)), false) && !TrialUpdates.Is(SetupPayload.FromZipFile(Saved("f.zip", fullZip)), true),
                      "a Full payload is not taken as Full");
                Check(!TrialUpdates.Is(SetupPayload.FromZipFile(Saved("e.zip", Zip("DeepCarve/DeepCarveFiles.exe"))), false), "a payload without the add-on is taken");
                Check(!TrialUpdates.IsTrialSetup(Path.Combine(root, "missing.exe")) && !TrialUpdates.IsFullSetup(Saved("not-a-setup.exe", Encoding.ASCII.GetBytes("MZ not a setup"))),
                      "a missing file or one without add-on files is taken as a setup");

                using (var site = new FakeSite())
                {
                    var folder = Path.Combine(root, "License");
                    Directory.CreateDirectory(folder);
                    var log = new List<string>();
                    var now = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
                    var http = TrialClient.MakeHttp();
                    TrialUpdateAnswer Ask(string key = Key) =>
                        TrialUpdates.AskAsync(http, site.Base, key, Pc, "0.1.12", folder, () => now, l => { lock (log) log.Add(l); }, CancellationToken.None).GetAwaiter().GetResult();
                    var down = Path.Combine(root, "Updates");
                    Directory.CreateDirectory(down);

                    // the add-on's own steps after the answer: the link (LinkReleaseSource), the checked download
                    // (VerifiedDownload), then the build check (UpdatePolicy.Accepts -> TrialUpdates.IsTrialSetup)
                    string Fetch(TrialUpdateAnswer a, out string why)
                    {
                        why = null;
                        var link = new LinkReleaseSource(LinkReleaseSource.MakeHttp(), a.Url, a.Sha256, a.Size, a.Version);
                        var found = link.FindNewestAsync("beta", CancellationToken.None).GetAwaiter().GetResult();
                        var exe = Path.Combine(down, "DeepCarveSetup-" + found.Version + ".exe");
                        var got = VerifiedDownload.RunAsync(link, found, exe, null, CancellationToken.None).GetAwaiter().GetResult();
                        if (!got.Ok) { why = "mismatch"; return null; }
                        if (!TrialUpdates.Is(SetupPayload.FromZipFile(exe), true)) { File.Delete(exe); why = "not a Trial build"; return null; }
                        return exe;
                    }
                    bool NoFiles() => !Directory.EnumerateFiles(down).Any();

                    // 1. a newer Trial build: downloaded, size and SHA-256 checked, the trial gate inside
                    site.UpdateWith(200, site.Offer(trialZip, "0.1.13"));
                    var a1 = Ask();
                    var body = site.LastBody(TrialSite.UpdatePath);
                    Check(a1.Kind == TrialUpdateKind.Newer && a1.Version == "0.1.13", "update: a newer build is not offered (" + a1.Kind + ")");
                    Check(body != null && (string)body["key"] == Key && (string)body["machineId"] == Pc && (string)body["appVersion"] == "0.1.12" && body.Count == 3,
                          "update: the call does not carry {key, machineId, appVersion}: " + body);
                    Check(site.LastAuthorization(TrialSite.UpdatePath) == null, "update: the call carries an Authorization header");
                    var file = a1.Kind == TrialUpdateKind.Newer ? Fetch(a1, out var why1) : null;
                    Check(file != null && File.Exists(file) && VerifiedDownload.Sha256Hex(File.ReadAllBytes(file)) == VerifiedDownload.Sha256Hex(trialZip), "update: the newer Trial build is not downloaded and checked");
                    foreach (var f in Directory.GetFiles(down)) File.Delete(f);

                    // 2. download null: nothing happens
                    int files0 = site.Count("/files");
                    site.UpdateWith(200, new JObject { ["download"] = JValue.CreateNull() });
                    var a2 = Ask();
                    Check(a2.Kind == TrialUpdateKind.UpToDate && a2.Url == null && site.Count("/files") == files0 && NoFiles(), "update: download null does something");

                    // 3. 403 expired: no download
                    site.UpdateWith(403, new JObject { ["error"] = "expired" });
                    var a3 = Ask();
                    Check(a3.Kind == TrialUpdateKind.Ended && a3.Error == "expired" && a3.Url == null && site.Count("/files") == files0 && NoFiles(), "update: 403 expired gives a download");
                    site.UpdateWith(403, new JObject { ["error"] = "too_many_computers" });
                    Check(Ask().Kind == TrialUpdateKind.TooManyComputers && site.Count("/files") == files0, "update: too_many_computers gives a download");
                    site.UpdateWith(404, new JObject { ["error"] = "unknown_key" });
                    Check(Ask().Kind == TrialUpdateKind.UnknownKey && site.Count("/files") == files0, "update: unknown_key gives a download");
                    site.UpdateWith(500, new JObject { ["error"] = "server_error" });
                    Check(Ask().Kind == TrialUpdateKind.ServerError && site.Count("/files") == files0, "update: server_error gives a download");

                    // 4. a Full build offered to the Trial update: downloaded and checked, then refused and deleted
                    site.UpdateWith(200, site.Offer(fullZip, "0.1.14"));
                    var a4 = Ask();
                    var refused = a4.Kind == TrialUpdateKind.Newer ? Fetch(a4, out var why4) : "not offered";
                    Check(refused == null && NoFiles(), "update: a Full build offered to the Trial update is kept (" + refused + ")");
                    // a wrong SHA-256: deleted, never handed on
                    var wrongSha = site.Offer(trialZip, "0.1.15"); ((JObject)wrongSha["download"])["sha256"] = new string('b', 64);
                    site.UpdateWith(200, wrongSha);
                    var a4b = Ask();
                    Check(a4b.Kind == TrialUpdateKind.Newer && Fetch(a4b, out _) == null && NoFiles(), "update: a download with the wrong SHA-256 is kept");

                    // 5. 429 retryAfter: kept, the website is not asked again until then (also after a restart: a file)
                    site.UpdateWith(429, new JObject { ["error"] = "rate_limited", ["retryAfter"] = 600 });
                    var a5 = Ask();
                    int asked = site.Count(TrialSite.UpdatePath);
                    Check(a5.Kind == TrialUpdateKind.SlowDown && a5.RetryAfter == 600 && File.Exists(Path.Combine(folder, TrialUpdates.HoldFile)), "update: 429 retryAfter is not kept");
                    site.UpdateWith(200, new JObject { ["download"] = JValue.CreateNull() });
                    now = now.AddMinutes(5);
                    var a5b = Ask();
                    Check(a5b.Kind == TrialUpdateKind.Waiting && a5b.RetryAfter > 0 && a5b.RetryAfter <= 300 && site.Count(TrialSite.UpdatePath) == asked,
                          "update: deepcarve.design is asked again before its retryAfter (" + a5b.Kind + ")");
                    now = now.AddMinutes(6);
                    var a5c = Ask();
                    Check(a5c.Kind == TrialUpdateKind.UpToDate && site.Count(TrialSite.UpdatePath) == asked + 1 && !File.Exists(Path.Combine(folder, TrialUpdates.HoldFile)),
                          "update: not asked again after retryAfter, or the wait is kept");

                    // 6. no trial key on this PC, or a site that is down: the website is not asked / no download
                    asked = site.Count(TrialSite.UpdatePath);
                    Check(Ask(null).Kind == TrialUpdateKind.NoKey && Ask("not a key").Kind == TrialUpdateKind.NoKey && site.Count(TrialSite.UpdatePath) == asked, "update: asked without a trial key");
                    var down2 = TrialUpdates.AskAsync(http, FakeSite.ClosedPort(), Key, Pc, "0.1.12", folder, () => now, null, CancellationToken.None).GetAwaiter().GetResult();
                    Check(down2.Kind == TrialUpdateKind.NoAnswer, "update: a site that is down is not \"no answer\"");
                    Check(!log.Any(l => l.Contains(Key) || l.Contains(Pc) || l.Contains("http")), "update: the log has the key, the PC id or the link");

                    // ---- the restore: a confirmed sign-in, then /api/full/restore with the token
                    var lic = Path.Combine(root, "Restore");
                    var addon = Path.Combine(root, "Addon");
                    Directory.CreateDirectory(addon);
                    var said = new List<string>();
                    var rlog = new List<string>();
                    var started = new List<string>();
                    int signedIn = 0;
                    RestoreFlow.Parts Parts() => new RestoreFlow.Parts
                    {
                        SignIn = c => Task.FromResult(Cookie),
                        Say = l => said.Add(l),
                        Web = site.Base,
                        Site = site.Base,
                        Http = TrialClient.MakeHttp(),
                        LinkHttp = LinkReleaseSource.MakeHttp(),
                        Folder = Path.Combine(lic, "download"),
                        Addon = addon,
                        Key = Key,
                        MachineId = Pc,
                        Start = (ad, f, sha) => started.Add(ad + "|" + f + "|" + sha),
                        SignedIn = () => signedIn++,
                        Log = l => rlog.Add(l),
                        OpenDownload = f => SetupPayload.FromZipFile(f),
                    };
                    string Restore() => RestoreFlow.RunAsync(Parts(), CancellationToken.None).GetAwaiter().GetResult();
                    bool TokenNowhere(string words) =>
                        !said.Concat(rlog).Concat(new[] { words ?? "" }).Any(l => l.Contains(Token))
                        && !Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Any(f => File.ReadAllText(f).Contains(Token));

                    // 7. a confirmed sign-in with a subscription: the Full build is downloaded, checked and handed to the helper
                    site.RestoreWith(200, site.Offer(fullZip, "0.1.20"));
                    var w7 = Restore();
                    var rb = site.LastBody(TrialSite.RestorePath);
                    Check(w7 == LicenseWords.RestoreReady && started.Count == 1 && signedIn == 1, "restore: a confirmed sign-in does not restore (" + w7 + ")");
                    Check(site.LastAuthorization(TrialSite.RestorePath) == "Bearer " + Token, "restore: the token does not go as Authorization: Bearer");
                    Check(rb != null && (string)rb["key"] == Key && (string)rb["machineId"] == Pc && rb.Count == 2, "restore: the call does not carry {key, machineId}: " + rb);
                    var parts = started.Count == 1 ? started[0].Split('|') : new string[3];
                    Check(parts[0] == addon && parts[1] != null && File.Exists(parts[1]) && parts[2] == VerifiedDownload.Sha256Hex(fullZip)
                          && TrialUpdates.Is(SetupPayload.FromZipFile(parts[1]), false), "restore: the Full build is not what the helper is handed");
                    Check(site.Count("/api/auth/session") == 1 && site.LastAuthorization("/api/auth/session") == null && site.Count("/files") > 0, "restore: the sign-in check or the download went wrong");
                    Check(site.AuthorizationOutside(TrialSite.RestorePath) == 0, "restore: the token went somewhere other than /api/full/restore");
                    Check(TokenNowhere(w7), "restore: the token is in a log line, a message or a file");

                    // 8. 401 not_signed_in: stays locked, says so, nothing downloaded or handed on
                    started.Clear(); signedIn = 0; said.Clear(); rlog.Clear();
                    int files8 = site.Count("/files");
                    site.RestoreWith(401, new JObject { ["error"] = "not_signed_in" });
                    var w8 = Restore();
                    Check(w8 == LicenseWords.RestoreNotSignedIn && started.Count == 0 && signedIn == 0 && site.Count("/files") == files8
                          && !Directory.EnumerateFiles(Path.Combine(lic, "download")).Any(), "restore: 401 does not stay locked with its words (" + w8 + ")");
                    Check(TokenNowhere(w8), "restore 401: the token is in a log line, a message or a file");

                    // 9. a Trial build offered to the restore: refused and deleted
                    started.Clear(); signedIn = 0;
                    site.RestoreWith(200, site.Offer(trialZip, "0.1.21"));
                    var w9 = Restore();
                    Check(w9 == LicenseWords.RestoreNotFull && started.Count == 0 && !Directory.EnumerateFiles(Path.Combine(lic, "download")).Any(), "restore: a Trial build is put in place (" + w9 + ")");

                    // 10. a server error: no download, its words, nothing handed on
                    started.Clear();
                    site.RestoreWith(503, new JObject { ["error"] = "server_error" });
                    var w10 = Restore();
                    Check(w10 == SetupFlow.NoServerWords && started.Count == 0, "restore: a server error is not \"could not be reached\" (" + w10 + ")");

                    // 11. the sign-in not confirmed by deepcarve.online: deepcarve.design is never asked
                    started.Clear(); signedIn = 0;
                    int restoreAsked = site.Count(TrialSite.RestorePath);
                    site.SessionBody = "{}";
                    var w11 = Restore();
                    Check(w11 == SetupFlow.RefusedWords && site.Count(TrialSite.RestorePath) == restoreAsked && signedIn == 0 && started.Count == 0, "restore: deepcarve.design asked without a confirmed sign-in");
                }
            }
            catch (Exception ex) { fails.Add("stopped: " + ex.GetType().Name + ": " + ex.Message); }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { /* only a temp folder */ }
            }
            return fails.ToArray();
        }

        /// <summary>A payload.zip stand-in with these files (each holds its own name).</summary>
        private static byte[] Zip(params string[] names)
        {
            using (var ms = new MemoryStream())
            {
                using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
                    foreach (var name in names)
                        using (var w = new StreamWriter(zip.CreateEntry(name).Open())) w.Write(name);
                return ms.ToArray();
            }
        }

        /// <summary>
        /// A made-up deepcarve.design (the two proposed routes and one file) and deepcarve.online (the session) on 127.0.0.1.
        /// Keeps every call's path, body and Authorization header.
        /// </summary>
        private sealed class FakeSite : IDisposable
        {
            private readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly List<Tuple<string, JObject, string>> _calls = new List<Tuple<string, JObject, string>>();
            private volatile bool _stop;
            public string Base { get; }
            private volatile byte[] _file;
            private int _updateStatus = 200, _restoreStatus = 200;
            private JObject _update = new JObject { ["download"] = JValue.CreateNull() }, _restore = new JObject { ["download"] = JValue.CreateNull() };
            public volatile string SessionBody = "{\"user\":{\"id\":7},\"expires\":\"2099-01-01T00:00:00.000Z\",\"accessToken\":\"" + Token + "\"}";

            public FakeSite()
            {
                _listener.Start();
                Base = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;
                Task.Run(Loop);
            }

            public static string ClosedPort()
            {
                var l = new TcpListener(IPAddress.Loopback, 0);
                l.Start();
                var port = ((IPEndPoint)l.LocalEndpoint).Port;
                l.Stop();
                return "http://127.0.0.1:" + port;
            }

            /// <summary>Serves <paramref name="bytes"/> (through one redirect, as download hosts do) and gives the answer
            /// that links it.</summary>
            public JObject Offer(byte[] bytes, string version)
            {
                _file = bytes;
                return new JObject { ["download"] = new JObject { ["url"] = Base + "/go/files", ["sha256"] = VerifiedDownload.Sha256Hex(bytes), ["size"] = bytes.Length, ["version"] = version } };
            }

            public void UpdateWith(int status, JObject answer) { lock (_calls) { _updateStatus = status; _update = answer; } }
            public void RestoreWith(int status, JObject answer) { lock (_calls) { _restoreStatus = status; _restore = answer; } }

            public int Count(string prefix) { lock (_calls) return _calls.Count(c => c.Item1.StartsWith(prefix, StringComparison.Ordinal)); }
            public JObject LastBody(string path) { lock (_calls) return _calls.LastOrDefault(c => c.Item1 == path)?.Item2; }
            public string LastAuthorization(string path) { lock (_calls) return _calls.LastOrDefault(c => c.Item1 == path)?.Item3; }
            public int AuthorizationOutside(string path) { lock (_calls) return _calls.Count(c => c.Item1 != path && c.Item3 != null); }

            private async Task Loop()
            {
                while (!_stop)
                {
                    TcpClient c;
                    try { c = await _listener.AcceptTcpClientAsync().ConfigureAwait(false); }
                    catch { return; }
                    _ = Task.Run(() => Serve(c));
                }
            }

            private void Serve(TcpClient c)
            {
                using (c)
                using (var s = c.GetStream())
                {
                    var head = new StringBuilder();
                    int b;
                    while ((b = s.ReadByte()) >= 0)
                    {
                        head.Append((char)b);
                        if (head.Length >= 4 && head.ToString(head.Length - 4, 4) == "\r\n\r\n") break;
                        if (head.Length > 65536) return;
                    }
                    var lines = head.ToString().Split(new[] { "\r\n" }, StringSplitOptions.None);
                    var parts = lines[0].Split(' ');
                    if (parts.Length < 2) return;
                    var path = parts[1];
                    int length = 0;
                    string auth = null;
                    foreach (var l in lines)
                    {
                        if (l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(l.Substring(15).Trim(), out length);
                        if (l.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase)) auth = l.Substring(14).Trim();
                    }
                    var bytes = new byte[length];
                    for (int read = 0; read < length;) { int k = s.Read(bytes, read, length - read); if (k <= 0) break; read += k; }
                    JObject body = null;
                    try { if (length > 0) body = JObject.Parse(Encoding.UTF8.GetString(bytes)); } catch (JsonException) { }
                    lock (_calls) _calls.Add(Tuple.Create(path, body, auth));

                    if (path == "/go/files") { Redirect(s, Base + "/files/DeepCarveSetup.exe"); return; }
                    if (path.StartsWith("/files/", StringComparison.Ordinal) && _file != null) { Send(s, 200, "application/octet-stream", _file); return; }
                    if (path == "/api/auth/session") { Send(s, 200, "application/json", Encoding.UTF8.GetBytes(SessionBody)); return; }
                    int status; JObject answer;
                    if (parts[0] == "POST" && path == TrialSite.UpdatePath) lock (_calls) { status = _updateStatus; answer = _update; }
                    else if (parts[0] == "POST" && path == TrialSite.RestorePath)
                    {
                        // as the proposed route: no Bearer token -> 401 not_signed_in
                        if (auth == null || !auth.StartsWith("Bearer ", StringComparison.Ordinal)) { status = 401; answer = new JObject { ["error"] = "not_signed_in" }; }
                        else lock (_calls) { status = _restoreStatus; answer = _restore; }
                    }
                    else { status = 404; answer = new JObject { ["error"] = "not_found" }; }
                    Send(s, status, "application/json", Encoding.UTF8.GetBytes(answer.ToString(Formatting.None)));
                }
            }

            private static void Redirect(Stream s, string location)
            {
                var head = Encoding.ASCII.GetBytes("HTTP/1.1 302 Found\r\nLocation: " + location + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                try { s.Write(head, 0, head.Length); s.Flush(); } catch { /* the client went away */ }
            }

            private static void Send(Stream s, int status, string type, byte[] body)
            {
                var head = "HTTP/1.1 " + status + " " + (status == 200 ? "OK" : "Error") + "\r\nContent-Type: " + type + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n";
                var h = Encoding.ASCII.GetBytes(head);
                try { s.Write(h, 0, h.Length); s.Write(body, 0, body.Length); s.Flush(); } catch { /* the client went away */ }
            }

            public void Dispose()
            {
                _stop = true;
                try { _listener.Stop(); } catch { }
            }
        }
    }
}
