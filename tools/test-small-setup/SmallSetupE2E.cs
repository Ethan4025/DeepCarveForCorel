// The small setup, end to end, on this PC only (2026-12-10). Built and run by tools\test-small-setup.ps1; never shipped
// (it is not in any project under src). It takes the release that tools\publish-release.ps1 -DryRun left in
// dist\release-preview (DeepCarveSetup.exe and release.json), serves it from a small HTTP server on 127.0.0.1 shaped like
// the GitHub releases API, and runs the small setup's own code against it:
//   - src\Shared\SetupFlow.cs with a FAKE sign-in through its seams (SignIn and Web point at the local server, which
//     answers /api/auth/session itself): no DeepCarve account, no real cookie, nothing sent to deepcarve.online;
//   - the add-on's GitHubReleaseSource through its test seam (local address, a made-up key), VerifiedDownload, and
//     SetupPayload.FromSetupFile on the downloaded bytes (the program is never started);
//   - the copy the elevated part of setup does (SetupInstall.InstallAddon) into a temp "Corel" folder, and the copy the
//     installed updater does (/quiet: Extract with the check code required, old files out, the list) into a second one;
//   - the DeepCarve Files shortcuts into a temp "Files" folder, with a stand-in writer.
// Never CorelDRAW's own folder, the registry, the Start menu or the desktop. Prints one line per check and "E2E OK".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Updates;
using DeepCarve.Shared;

namespace DeepCarve.SetupE2E
{
    internal static class Program
    {
        private const string FakeCookie = "e2e-session=not-a-real-cookie";
        private const string FakeKey = "e2e-not-a-real-key";
        private const string GoodSession = "{\"user\":{\"id\":1,\"email\":\"e2e@example.invalid\"},\"expires\":\"2099-01-01T00:00:00.000Z\",\"accessToken\":\"e2e-not-a-real-token\"}";

        private static int _fails;

        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what);
            if (!ok) _fails++;
        }

        private static int Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: SmallSetupE2E <release-preview folder> <version>"); return 2; }
            var preview = args[0];
            var want = args[1];
            var temp = Path.Combine(Path.GetTempPath(), "deepcarve-e2e-small-setup-" + Guid.NewGuid().ToString("N"));
            try
            {
                Run(preview, want, temp);
            }
            catch (Exception ex)
            {
                _fails++;
                Console.WriteLine("  FAIL  stopped: " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { /* only a temp folder */ }
            }
            Console.WriteLine(_fails == 0 ? "E2E OK" : "E2E FAILED: " + _fails + " checks");
            return _fails == 0 ? 0 : 1;
        }

        private static void Run(string preview, string want, string temp)
        {
            var exeBytes = File.ReadAllBytes(Path.Combine(preview, ReleaseInfo.SetupFile));
            var jsonBytes = File.ReadAllBytes(Path.Combine(preview, ReleaseInfo.InfoFile));
            var info = ReleaseInfo.Parse(Encoding.UTF8.GetString(jsonBytes).TrimStart('﻿'), out var infoError);
            Console.WriteLine("release-preview: " + ReleaseInfo.SetupFile + " " + exeBytes.Length + " bytes, release.json " + (info == null ? infoError : "version " + info.Version + ", channel " + info.Channel));
            Check(info != null, "release.json reads as the add-on and the small setup read it");
            if (info == null) return;
            Check(info.Version == want, "release.json is version " + want + " (" + info.Version + ")");
            Check(UpdateVersion.Compare(info.Version, "0.1.10") > 0, "the installed 0.1.10 add-ons see it as newer (updater: Compare(found, current) > 0)");
            Check(info.Size == exeBytes.Length && info.Sha256 == VerifiedDownload.Sha256Hex(exeBytes), "release.json's size and SHA-256 are the setup's");

            // ---- the production sign-in, as compiled into this code (the shipped exe is looked at by the script too)
            Check(SessionCheck.ProductionWeb == "https://deepcarve.online" && new SetupFlow().Web == SessionCheck.ProductionWeb,
                "SetupFlow signs in to production (https://deepcarve.online) unless a test points it elsewhere");

            using (var server = new LocalServer(exeBytes, jsonBytes, info))
            {
                var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false };
                var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
                var down = Path.Combine(temp, "Download");
                Directory.CreateDirectory(down);
                int sources = 0;
                var steps = new List<SetupStep>();
                SetupFlow Flow(Func<CancellationToken, Task<string>> signIn) => new SetupFlow
                {
                    Web = server.Base, Http = http, Folder = down, Channel = "beta",
                    SignIn = signIn,
                    Source = () => { sources++; return new GitHubReleaseSource(FakeKey, want, http, server.Base + "/repos/test/releases-repo"); },
                    Tell = (s, line) => steps.Add(s)
                };
                SetupFlow.Outcome Go(SetupFlow f)
                {
                    server.Clear(); sources = 0; steps.Clear();
                    return f.RunAsync(CancellationToken.None).GetAwaiter().GetResult();
                }
                bool NothingDownloaded() => sources == 0 && server.Count("/repos/") == 0 && !Directory.EnumerateFileSystemEntries(down).Any();

                // ---- sign-in NOT validated: no request reaches the download part of the server
                var r = Go(Flow(c => Task.FromResult<string>(null)));
                Check(!r.Ok && r.Step == SetupStep.SignIn && server.Total == 0 && NothingDownloaded(), "sign-in window closed: no request at all reaches the server (" + server.Total + ")");
                server.Session = "{}";
                r = Go(Flow(c => Task.FromResult(FakeCookie)));
                Check(!r.Ok && r.Step == SetupStep.Checking && r.Message == SetupFlow.RefusedWords && server.Count("/api/auth/session") == 1 && NothingDownloaded(),
                    "DeepCarve says signed out: only the sign-in check was asked, the release list and files never (" + server.Total + " request)");
                server.Session = GoodSession.Replace("2099", "2020");
                r = Go(Flow(c => Task.FromResult(FakeCookie)));
                Check(!r.Ok && r.Step == SetupStep.Checking && NothingDownloaded(), "a sign-in that ran out: nothing downloaded");
                server.Session = GoodSession; server.SessionStatus = 500;
                r = Go(Flow(c => Task.FromResult(FakeCookie)));
                Check(!r.Ok && r.Message == SetupFlow.NoAnswerWords && NothingDownloaded(), "DeepCarve answers 500: nothing downloaded");
                server.SessionStatus = 200;
                r = Go(Flow(c => Task.FromResult("someone-else=x")));
                Check(!r.Ok && r.Step == SetupStep.Checking && NothingDownloaded(), "a cookie DeepCarve does not know: nothing downloaded");

                // ---- a validated (fake) sign-in: found, downloaded, checked
                r = Go(Flow(c => Task.FromResult(FakeCookie)));
                Check(r.Ok && r.Step == SetupStep.Ready && r.Version == want && r.Payload != null, "fake validated sign-in: DeepCarve " + r.Version + " downloaded and checked" + (r.Ok ? "" : " (" + r.Message + ")"));
                if (!r.Ok) return;
                Check(server.Paths.FirstOrDefault() == "/api/auth/session" && server.Count("/repos/") == 3, "asked in order: sign-in check, then release list, release.json, setup (" + string.Join(" ", server.Paths) + ")");
                Check(steps.SequenceEqual(new[] { SetupStep.SignIn, SetupStep.Checking, SetupStep.Finding, SetupStep.Downloading, SetupStep.Verifying, SetupStep.Ready }), "the window's steps come in order");
                Check(!server.KeyLeftRepo && !server.CookieLeftSession, "the key went only to the releases API, the cookie only to the sign-in check");
                Check(File.ReadAllBytes(r.File).SequenceEqual(exeBytes) && r.Sha256 == info.Sha256, "the download is byte for byte the release's DeepCarveSetup.exe");

                // ---- what is inside: the add-on files, this version, no MLC fonts
                List<ZipArchiveEntry> entries;
                var zipped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                int mlc, geist; bool workspace;
                using (var zip = r.Payload.Open(true))
                {
                    entries = zip.Entries.ToList();
                    foreach (var e in entries)
                    {
                        if (!e.FullName.StartsWith("DeepCarve/", StringComparison.Ordinal) || e.FullName.EndsWith("/")) continue;
                        using (var s = e.Open()) zipped[e.FullName.Substring("DeepCarve/".Length).Replace('/', '\\')] = VerifiedDownload.Sha256Hex(s);
                    }
                    mlc = entries.Count(e => e.FullName.StartsWith("DeepCarve/Fonts/MLC/", StringComparison.OrdinalIgnoreCase) && e.Name.Length > 0);
                    geist = entries.Count(e => e.FullName.StartsWith("DeepCarve/Fonts/Geist/", StringComparison.OrdinalIgnoreCase) && e.Name.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase));
                    workspace = entries.Any(e => e.FullName == "make-workspace.ps1");
                }
                Console.WriteLine("payload: " + zipped.Count + " add-on files, " + geist + " Geist fonts, " + mlc + " MLC font files");
                Check(zipped.ContainsKey("DeepCarve.dll") && zipped.ContainsKey("DeepCarveFiles.exe") && zipped.Keys.Any(k => k.EndsWith(".addon", StringComparison.OrdinalIgnoreCase))
                      && zipped.ContainsKey("ui\\index.html"), "the payload holds the add-on (DeepCarve.dll, its .addon file, ui) and DeepCarve Files");
                Check(mlc == 0, "no MLC fonts in the payload (setup greys out the font option and says how to get them)");
                Check(workspace, "the workspace script is in the payload");

                // ---- the small setup's copy step into a temp CorelDRAW that has DeepCarve 0.1.10 with the MLC fonts
                var corel = Path.Combine(temp, "Corel");
                var files = Path.Combine(temp, "Files");
                var target = FakeOldInstall(corel);
                var has = InstalledBuild.Look(corel, r.Payload, r.Version, f => "0.1.10+e2e");
                Check(has.Kind == InstalledBuild.Kind.Older && !has.AskFirst && has.Words.Contains("updates it to " + want), "over 0.1.10: \"" + has.Words + "\" (no Install anyway)");
                var newer = InstalledBuild.Look(corel, r.Payload, r.Version, f => "9.0.0");   // always newer than the build tested (it once said 0.1.12, newer than 0.1.11 then)
                Check(newer.AskFirst, "over a newer 9.0.0: asks Install anyway");
                // exactly what the elevated part does (Installer.CopyAddon): the download read again against its check code
                var elevated = SetupPayload.FromSetupFile(r.File, r.Sha256);
                var result = SetupInstall.InstallAddon(elevated, corel);
                Console.WriteLine("installed (small setup): " + result);
                Check(result.Split('|')[0] == zipped.Count.ToString(), "every add-on file was written (" + result + ")");
                CheckInstalled(target, zipped, want, "small setup");
                int links = SetupInstall.FilesShortcuts(corel, new[] { Path.Combine(files, "Desktop"), Path.Combine(files, "Start menu") },
                    (link, exe, dir) => File.WriteAllText(link, exe + "|" + dir));
                Check(links == 2 && File.ReadAllText(Path.Combine(files, "Desktop", SetupInstall.FilesLink)) == Path.Combine(target, SetupInstall.FilesExe) + "|" + target,
                    "DeepCarve Files: its shortcuts point at DeepCarveFiles.exe in the add-on folder (temp Files folder)");
                Check(!File.Exists(Path.Combine(target, "make-workspace.ps1")), "the workspace script is not put in the add-on folder");

                // ---- the installed updater (/quiet) over the same 0.1.10, with the same files
                var corel2 = Path.Combine(temp, "Corel-update");
                var target2 = FakeOldInstall(corel2);
                var written = new List<string>();
                int copied = SetupInstall.Extract(elevated, SetupInstall.AddonFolder + "/", target2, written, out _, true);
                var still = new List<string>();
                int removed = SetupInstall.RemoveOldFiles(target2, written, still);
                SetupInstall.WriteInstalledList(target2, written.Concat(still));
                Console.WriteLine("installed (updater): " + copied + " files, " + removed + " old taken out, " + still.Count + " kept");
                Check(copied == zipped.Count, "the updater wrote every add-on file, with the check code required");
                CheckInstalled(target2, zipped, want, "updater");

                // ---- the "Install anyway" check now sees the same build
                var same = InstalledBuild.Look(corel, r.Payload, r.Version);
                Check(same.Kind == InstalledBuild.Kind.Same, "after the install the small setup sees the same DeepCarve " + want + " (" + same.Kind + ")");
            }
        }

        /// <summary>A CorelDRAW folder with a DeepCarve 0.1.10 put there by a setup with the MLC fonts: its list names a
        /// font in Fonts\MLC and a file the new version no longer has.</summary>
        private static string FakeOldInstall(string corel)
        {
            Directory.CreateDirectory(Path.Combine(corel, "Programs64"));
            File.WriteAllText(Path.Combine(corel, "Programs64", "CorelDRW.exe"), "not a program (e2e test)");
            var target = SetupInstall.AddonTarget(corel);
            Directory.CreateDirectory(Path.Combine(target, "Fonts", "MLC"));
            Directory.CreateDirectory(Path.Combine(target, "ui"));
            File.WriteAllText(Path.Combine(target, "Fonts", "MLC", "MLC Roman e2e.ttf"), "the shop's licensed font (stand-in)");
            File.WriteAllText(Path.Combine(target, "ui", "gone-in-0.1.11.js"), "old");
            File.WriteAllText(Path.Combine(target, "DeepCarve.dll"), "0.1.10 (stand-in)");
            SetupInstall.WriteInstalledList(target, new[] { "DeepCarve.dll", "ui\\gone-in-0.1.11.js", "Fonts\\MLC\\MLC Roman e2e.ttf" });
            return target;
        }

        private static void CheckInstalled(string target, Dictionary<string, string> zipped, string want, string how)
        {
            int same = 0;
            var bad = new List<string>();
            foreach (var kv in zipped)
            {
                var f = Path.Combine(target, kv.Key);
                string got;
                try { using (var s = File.OpenRead(f)) got = VerifiedDownload.Sha256Hex(s); } catch { got = null; }
                if (got == kv.Value) same++; else bad.Add(kv.Key);
            }
            Check(bad.Count == 0, how + ": the installed files match the payload byte for byte (" + same + " of " + zipped.Count + (bad.Count > 0 ? "; differ: " + string.Join(", ", bad.Take(5)) : "") + ")");
            var dllVersion = UpdateVersion.Clean(FileVersionInfo.GetVersionInfo(Path.Combine(target, "DeepCarve.dll")).ProductVersion);
            var filesVersion = UpdateVersion.Clean(FileVersionInfo.GetVersionInfo(Path.Combine(target, "DeepCarveFiles.exe")).ProductVersion);
            Check(dllVersion == want && filesVersion == want, how + ": DeepCarve.dll " + dllVersion + ", DeepCarveFiles.exe " + filesVersion);
            Check(!File.Exists(Path.Combine(target, "ui", "gone-in-0.1.11.js")), how + ": a file 0.1.10 had and this version does not is taken out");
            var fonts = Directory.Exists(Path.Combine(target, "Fonts", "MLC")) ? Directory.GetFiles(Path.Combine(target, "Fonts", "MLC")) : new string[0];
            Check(fonts.Length == 1 && File.ReadAllText(fonts[0]).StartsWith("the shop's licensed font"), how + ": no MLC font added, the one 0.1.10 left is kept as it was");
            var list = File.ReadAllLines(Path.Combine(target, SetupInstall.InstalledList));
            Check(list.Contains("Fonts\\MLC\\MLC Roman e2e.ttf") && list.Contains("DeepCarve.dll") && !list.Contains("ui\\gone-in-0.1.11.js"), how + ": the installed list keeps the font listed");
        }

        /// <summary>A tiny HTTP/1.1 server on 127.0.0.1 shaped like what setup asks: DeepCarve's /api/auth/session and the
        /// GitHub releases API (the setup file is answered straight away, as GitHub may; no redirect, which must be https).</summary>
        private sealed class LocalServer : IDisposable
        {
            private readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly byte[] _exe, _json;
            private readonly ReleaseInfo _info;
            private readonly List<string> _paths = new List<string>();
            private volatile bool _stop;
            public string Session = GoodSession;
            public int SessionStatus = 200;
            public bool KeyLeftRepo, CookieLeftSession;
            public string Base { get; }

            public LocalServer(byte[] exe, byte[] json, ReleaseInfo info)
            {
                _exe = exe; _json = json; _info = info;
                _listener.Start();
                Base = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;
                Task.Run(Loop);
            }

            public List<string> Paths { get { lock (_paths) return _paths.ToList(); } }
            public int Total { get { lock (_paths) return _paths.Count; } }
            public int Count(string prefix) { lock (_paths) return _paths.Count(p => p.StartsWith(prefix, StringComparison.Ordinal)); }
            public void Clear() { lock (_paths) _paths.Clear(); }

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
                    var q = path.IndexOf('?');
                    var bare = q >= 0 ? path.Substring(0, q) : path;
                    string Header(string name) => lines.Skip(1).Where(l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))
                                                       .Select(l => l.Substring(name.Length + 1).Trim()).FirstOrDefault();
                    lock (_paths) _paths.Add(bare);
                    var auth = Header("Authorization");
                    var cookie = Header("Cookie");
                    if (auth != null && !bare.StartsWith("/repos/", StringComparison.Ordinal)) KeyLeftRepo = true;
                    if (cookie != null && bare != "/api/auth/session") CookieLeftSession = true;

                    if (bare == "/api/auth/session")
                    {
                        var body = cookie == FakeCookie ? Session : "{}";
                        Send(s, SessionStatus, "application/json", Encoding.UTF8.GetBytes(body));
                        return;
                    }
                    if (!bare.StartsWith("/repos/test/releases-repo/", StringComparison.Ordinal) || auth != "Bearer " + FakeKey)
                    {
                        Send(s, bare.StartsWith("/repos/", StringComparison.Ordinal) ? 401 : 404, "application/json", Encoding.UTF8.GetBytes("{}"));
                        return;
                    }
                    var rest = bare.Substring("/repos/test/releases-repo".Length);
                    if (rest == "/releases")
                    {
                        var list = "[{\"tag_name\":\"v" + _info.Version + "\",\"prerelease\":" + (_info.Channel == "beta" ? "true" : "false") + ",\"draft\":false,\"assets\":[" +
                                   "{\"id\":1,\"name\":\"" + ReleaseInfo.SetupFile + "\",\"size\":" + _exe.Length + "},{\"id\":2,\"name\":\"" + ReleaseInfo.InfoFile + "\",\"size\":" + _json.Length + "}]}]";
                        Send(s, 200, "application/json", Encoding.UTF8.GetBytes(list));
                    }
                    else if (rest == "/releases/assets/1") Send(s, 200, "application/octet-stream", _exe);
                    else if (rest == "/releases/assets/2") Send(s, 200, "application/octet-stream", _json);
                    else Send(s, 404, "application/json", Encoding.UTF8.GetBytes("{}"));
                }
            }

            private static void Send(Stream s, int status, string type, byte[] body)
            {
                var head = "HTTP/1.1 " + status + " " + (status == 200 ? "OK" : "Error") + "\r\nContent-Type: " + type + "\r\nContent-Length: " + body.Length +
                           "\r\nConnection: close\r\n\r\n";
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
