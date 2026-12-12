using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Updates;
using DeepCarve.Shared;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The small setup's self-test (owner, 2026-12-10: "the download starts after a valid login"): the whole way from the
    /// sign-in to the installed files, against a made-up server (no network) and temp folders (never CorelDRAW's own
    /// folder, the desktop or the Start menu). A good sign-in downloads, checks and installs; a closed, refused or
    /// run-out sign-in never asks the download source for anything; a damaged download installs nothing; a file that is
    /// held open leaves the folder as it was. Run by tools\check-build.ps1.
    /// </summary>
    internal static class SetupFlowSelfTest
    {
        private const string Web = "https://deepcarve.test";
        private const string Api = "https://releases.test/repos/shop/releases-repo";
        private const string FilesHost = "files.test";
        private const string Cookie = "selftest-session=not-a-real-cookie";
        private const string Key = "selftest-not-a-real-key";
        private const string GoodSession = "{\"user\":{\"id\":7},\"expires\":\"2099-01-01T00:00:00.000Z\",\"accessToken\":\"selftest-not-a-real-token\"}";

        /// <summary>The made-up DeepCarve site, releases API and file storage. Keeps what was asked, in order.</summary>
        private sealed class FakeServer : HttpMessageHandler
        {
            public readonly List<string> Asked = new List<string>();
            public string Session = GoodSession;
            public HttpStatusCode SessionStatus = HttpStatusCode.OK;
            public bool Offline;
            public byte[] Setup = new byte[0];
            /// <summary>What the storage host hands out (the setup itself unless a test damages it).</summary>
            public byte[] Served;
            public string Version = "9.9.9";
            public bool KeyLeft, CookieLeft;   // the key or the cookie went to a host it must never reach
            /// <summary>The release names of this build (Policy\ReleaseNames.cs): the same test runs in every build.</summary>
            private static readonly ReleaseNames Names = ReleaseNames.Current;

            public int AskedOf(string host) => Asked.Count(a => new Uri(a).Host == host);

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken cancel)
            {
                var u = req.RequestUri;
                lock (Asked) Asked.Add(u.ToString());
                bool hasKey = req.Headers.Authorization != null, hasCookie = req.Headers.Contains("Cookie");
                if (u.Host != "releases.test" && hasKey) KeyLeft = true;
                if (u.Host != "deepcarve.test" && hasCookie) CookieLeft = true;
                if (Offline) throw new HttpRequestException("offline");
                if (u.Host == "deepcarve.test" && u.AbsolutePath == "/api/auth/session")
                    return Text(SessionStatus, Session);
                bool repo = u.Host == "releases.test" && u.AbsolutePath.StartsWith("/repos/");
                if (repo && u.AbsolutePath.EndsWith("/releases"))
                    return Text(HttpStatusCode.OK, "[{\"tag_name\":\"" + Names.TagPrefix + Version + "\",\"prerelease\":true,\"draft\":false,\"assets\":[" +
                        "{\"id\":1,\"name\":\"" + Names.SetupFile + "\",\"size\":" + Setup.Length + "},{\"id\":2,\"name\":\"" + Names.InfoFile + "\",\"size\":200}]}]");
                if (repo && u.AbsolutePath.EndsWith("/releases/assets/2"))
                    return Text(HttpStatusCode.OK, "{\"version\":\"" + Version + "\",\"channel\":\"beta\",\"file\":\"" + Names.SetupFile + "\",\"sha256\":\"" +
                        VerifiedDownload.Sha256Hex(Setup) + "\",\"size\":" + Setup.Length + ",\"date\":\"2026-12-10T00:00:00Z\",\"notes\":\"Self-test.\"}");
                if (repo && u.AbsolutePath.EndsWith("/releases/assets/1"))
                {
                    // as GitHub: a redirect to its file storage
                    var res = new HttpResponseMessage(HttpStatusCode.Found);
                    res.Headers.Location = new Uri("https://" + FilesHost + "/DeepCarveSetup.exe");
                    return Task.FromResult(res);
                }
                if (u.Host == FilesHost)
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Served ?? Setup) });
                return Text(HttpStatusCode.NotFound, "");
            }

            private static Task<HttpResponseMessage> Text(HttpStatusCode code, string body)
                => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }

        /// <summary>The releases-repo source on the made-up server: the add-on's own (GitHubReleaseSource, with a made-up key)
        /// where it is compiled in; in a copy built without the key code (DEEPCARVE_NO_UPDATE_KEY) a stand-in that asks the
        /// same made-up API the same way, without any key, so the setup flow is checked the same in every build.</summary>
        private static IUpdateSource Repo(HttpClient http, string api)
#if DEEPCARVE_NO_UPDATE_KEY
            => new StandInRepo(http, api);
#else
            => new GitHubReleaseSource(Key, "0", http, api);
#endif

#if DEEPCARVE_NO_UPDATE_KEY
        /// <summary>The made-up releases API read as the add-on's releases-repo source reads it (the list, the newest
        /// release with both files, release.json, then the setup through the storage redirect), with no key at all.</summary>
        private sealed class StandInRepo : IUpdateSource
        {
            private readonly HttpClient _http;
            private readonly string _api;
            private static readonly ReleaseNames Names = ReleaseNames.Current;
            public StandInRepo(HttpClient http, string api) { _http = http; _api = api; }
            public string Name => "stand-in releases";

            private async Task<HttpResponseMessage> GetAsync(string url, CancellationToken cancel)
            {
                var res = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
                int code = (int)res.StatusCode;
                if (code >= 300 && code < 400 && res.Headers.Location != null)
                {
                    var to = res.Headers.Location;
                    res.Dispose();
                    if (to.Scheme != Uri.UriSchemeHttps) throw new UpdateCheckException("the download address is not https");
                    res = await _http.GetAsync(to, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
                }
                if (!res.IsSuccessStatusCode) { var c = (int)res.StatusCode; res.Dispose(); throw new UpdateCheckException("HTTP " + c); }
                return res;
            }

            public async Task<FoundRelease> FindNewestAsync(string channel, CancellationToken cancel)
            {
                string list;
                using (var res = await GetAsync(_api + "/releases?per_page=30", cancel).ConfigureAwait(false)) list = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                var rel = Newtonsoft.Json.Linq.JArray.Parse(list).OfType<Newtonsoft.Json.Linq.JObject>().FirstOrDefault(o => Names.IsTag((string)o["tag_name"]));
                if (rel == null) return null;
                var assets = ((Newtonsoft.Json.Linq.JArray)rel["assets"]).OfType<Newtonsoft.Json.Linq.JObject>().ToList();
                var exe = assets.First(a => (string)a["name"] == Names.SetupFile);
                var infoAsset = assets.First(a => (string)a["name"] == Names.InfoFile);
                string text;
                using (var res = await GetAsync(_api + "/releases/assets/" + (long)infoAsset["id"], cancel).ConfigureAwait(false)) text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                var info = ReleaseInfo.Parse(text, Names, out var error);
                if (info == null) throw new UpdateCheckException(error);
                return new FoundRelease { Tag = (string)rel["tag_name"], Version = Names.VersionOf((string)rel["tag_name"]), AssetId = (long)exe["id"], AssetSize = (long)exe["size"], Info = info };
            }

            public async Task DownloadAsync(FoundRelease release, string assetName, Stream target, IProgress<long> progress, CancellationToken cancel)
            {
                using (var res = await GetAsync(_api + "/releases/assets/" + release.AssetId, cancel).ConfigureAwait(false))
                using (var body = await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    await body.CopyToAsync(target).ConfigureAwait(false);
            }
        }
#endif

        /// <summary>A payload.zip as tools\make-setup.ps1 makes it: the add-on files under "DeepCarve/", in this order.</summary>
        private static byte[] Zip(params (string Name, string Text)[] files)
        {
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                    foreach (var f in files)
                    {
                        var e = zip.CreateEntry(f.Name);
                        using (var w = new StreamWriter(e.Open(), new UTF8Encoding(false))) w.Write(f.Text);
                    }
                return ms.ToArray();
            }
        }

        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var temp = Path.Combine(Path.GetTempPath(), "deepcarve-selftest-setup-" + Guid.NewGuid().ToString("N"));
            try
            {
                // ---- how setup was started: only the small setup's window asks for the sign-in
                Check(SetupMode.Of(new[] { "/waitpid", "123", "/quiet", "/log", "x" }) == SetupModeKind.QuietUpdate, "/waitpid /quiet is the update mode");
                Check(SetupMode.Of(new[] { "--copy", "a", "b" }) == SetupModeKind.Copy && SetupMode.Of(new[] { "--copy", "a", "b", "c", "d" }) == SetupModeKind.Copy, "--copy is the copy step");
                Check(SetupMode.Of(new string[0]) == SetupModeKind.Window && SetupMode.Of(new[] { "Shop.dcsetup" }) == SetupModeKind.Window && SetupMode.Of(null) == SetupModeKind.Window, "anything else is the window");
                Check(SetupMode.Of(new[] { "/quiet" }) == SetupModeKind.Window, "/quiet without /waitpid is not the update mode");
                Check(SetupMode.NeedsSignIn(SetupModeKind.Window, false), "the small setup's window asks for the sign-in");
                Check(!SetupMode.NeedsSignIn(SetupModeKind.Window, true), "the full setup's window does not (it works without internet)");
                Check(!SetupMode.NeedsSignIn(SetupModeKind.QuietUpdate, false) && !SetupMode.NeedsSignIn(SetupModeKind.QuietUpdate, true)
                      && !SetupMode.NeedsSignIn(SetupModeKind.Copy, false), "the add-on's update and the copy step never ask for the sign-in");

                // ---- reading DeepCarve's answer about a sign-in
                var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
                SessionCheck.State Judge(int status, string body) => SessionCheck.Judge(new SessionCheck.Answer { Status = status, Body = body }, now);
                Check(Judge(200, GoodSession) == SessionCheck.State.SignedIn, "a token that has not run out is signed in");
                Check(Judge(200, "{}") == SessionCheck.State.SignedOut && Judge(200, "{\"user\":{}}") == SessionCheck.State.SignedOut
                      && Judge(200, "{\"accessToken\":\" \"}") == SessionCheck.State.SignedOut, "{} or no token is signed out");
                Check(Judge(200, GoodSession.Replace("2099", "2020")) == SessionCheck.State.SignedOut, "a token that ran out is signed out");
                Check(Judge(200, "<html>maintenance</html>") == SessionCheck.State.NoAnswer && Judge(502, GoodSession) == SessionCheck.State.NoAnswer
                      && SessionCheck.Judge(null, now) == SessionCheck.State.NoAnswer, "not JSON or not 2xx is no answer");
                Check(SessionCheck.Read("{}", out _, out var t0, out _) && t0 == null && !SessionCheck.Read("nope", out _, out _, out _), "Read: {} is an answer, text is not");
                Check(Connection.DeepCarveSession.ParseSession(GoodSession, out var t1, out var e1, out var a1) && t1 == "selftest-not-a-real-token" && e1.Year == 2099 && a1 != null
                      && Connection.DeepCarveSession.ParseSession("{}", out var t2, out _, out var a2) && t2 == null && a2 == null
                      && !Connection.DeepCarveSession.ParseSession("nope", out _, out _, out _), "the add-on reads a session answer as before");

                // ---- finding the add-on files inside a setup program's bytes
                Check(SetupPayload.FromSetupBytes(null) == null && SetupPayload.FromSetupBytes(new byte[4096]) == null
                      && SetupPayload.FromSetupBytes(Encoding.ASCII.GetBytes("MZ" + new string('x', 4096))) == null, "bytes that are no program hold no files");
                // this DLL's own built-in files, found by the same reader, are the ones .NET itself gives
                var self = typeof(SetupFlowSelfTest).Assembly;
                var selfBytes = File.ReadAllBytes(self.Location);
                var given = new List<string>();
                foreach (var name in self.GetManifestResourceNames())
                    using (var s = self.GetManifestResourceStream(name)) given.Add(VerifiedDownload.Sha256Hex(s));
                var read = SetupPayload.SetupProgramFiles(selfBytes).Where(p => p.Item2 > 0)
                    .Select(p => VerifiedDownload.Sha256Hex(selfBytes.Skip(p.Item1).Take(p.Item2).ToArray())).ToList();
                Check(given.OrderBy(x => x).SequenceEqual(read.OrderBy(x => x)), "the files built into a program are read from its bytes (" + read.Count + " of " + given.Count + ")");
                Check(SetupPayload.FromSetupBytes(selfBytes) == null, "a program without add-on files inside is not a setup to install from");

                // ---- the files: version 1 is installed first, version 2 comes through the flow
                Directory.CreateDirectory(temp);
                string corel = Path.Combine(temp, "Corel"), files = Path.Combine(temp, "Files"), down = Path.Combine(temp, "Download");
                Directory.CreateDirectory(Path.Combine(corel, "Programs64"));
                File.WriteAllText(Path.Combine(corel, "Programs64", "CorelDRW.exe"), "not a program (self-test)");
                var target = SetupInstall.AddonTarget(corel);
                Check(target == Path.Combine(corel, "Programs64", "Addons", "DeepCarve"), "the add-on folder is Programs64\\Addons\\DeepCarve");

                var v1 = Zip(("DeepCarve/ui/index.html", "one"), ("DeepCarve/DeepCarve.dll", "one"), ("DeepCarve/DeepCarveFiles.exe", "one"),
                             ("DeepCarve/ui/old.js", "one"), ("make-workspace.ps1", "# one"));
                var v2 = Zip(("DeepCarve/ui/index.html", "two"), ("DeepCarve/DeepCarve.dll", "two"), ("DeepCarve/DeepCarveFiles.exe", "two"),
                             ("DeepCarve/../../outside.txt", "never"), ("DeepCarve/Fonts/Geist/Geist.ttf", "two"), ("make-workspace.ps1", "# two"));
                var v1File = Path.Combine(temp, "v1.zip");
                File.WriteAllBytes(v1File, v1);
                string Read(string rel) => File.Exists(Path.Combine(target, rel)) ? File.ReadAllText(Path.Combine(target, rel)) : null;

                // a place that is not CorelDRAW, and CorelDRAW running: nothing is copied
                bool Throws(Action a, string words)
                {
                    try { a(); return false; }
                    catch (InvalidOperationException ex) { return words == null || ex.Message.IndexOf(words, StringComparison.Ordinal) >= 0; }
                }
                Check(Throws(() => SetupInstall.InstallAddon(SetupPayload.FromZipFile(v1File), files), "was not found"), "a folder without CorelDRAW is refused");
                Check(Throws(() => SetupInstall.InstallAddon(SetupPayload.FromZipFile(v1File), corel, () => "CorelDRAW is running. Close it, then install again."), "CorelDRAW is running")
                      && !Directory.Exists(target), "while CorelDRAW runs nothing is copied");
                Check(Throws(() => SetupInstall.InstallAddon(SetupPayload.FromZipFile(v1File, new string('0', 64)), corel), SetupPayload.DamagedWords)
                      && !Directory.EnumerateFileSystemEntries(target).Any(), "files that do not match their check code are not installed");
                Check(Throws(() => SetupPayload.FromZipFile(v1File).Check(true), "no check code"), "the update mode refuses files without a check code");
                Check(SetupInstall.InstallAddon(SetupPayload.FromZipFile(v1File, VerifiedDownload.Sha256Hex(v1)), corel) == "4", "version one installs its 4 files");
                Check(Read("ui\\index.html") == "one" && Read("ui\\old.js") == "one" && Read(SetupInstall.InstalledList) != null, "version one is in the add-on folder with its list");
                Check(!File.Exists(Path.Combine(target, "make-workspace.ps1")), "the workspace script is not an add-on file");

                // ---- 1. a closed sign-in window: nothing is asked of anyone
                var server = new FakeServer { Setup = v2 };
                var http = new HttpClient(server);
                var steps = new List<SetupStep>();
                int sources = 0;
                SetupFlow Flow(string cookie) => new SetupFlow
                {
                    Web = Web, Http = http, Folder = down, Channel = "beta",
                    SignIn = c => Task.FromResult(cookie),
                    Source = () => { sources++; return Repo(http, Api); },
                    OpenDownload = f => SetupPayload.FromZipFile(f),
                    Tell = (s, line) => steps.Add(s),
                    NowUtc = () => now
                };
                SetupFlow.Outcome Run(SetupFlow f) { steps.Clear(); server.Asked.Clear(); sources = 0; return f.RunAsync(CancellationToken.None).GetAwaiter().GetResult(); }
                bool NoDownload() => sources == 0 && server.AskedOf("releases.test") == 0 && server.AskedOf(FilesHost) == 0
                                     && (!Directory.Exists(down) || !Directory.EnumerateFileSystemEntries(down).Any());

                var r = Run(Flow(null));
                Check(!r.Ok && r.Step == SetupStep.SignIn && r.Message == SetupFlow.CancelledWords && server.Asked.Count == 0 && NoDownload(), "sign-in window closed: stops, nothing asked");
                r = Run(Flow("  "));
                Check(!r.Ok && r.Step == SetupStep.SignIn && server.Asked.Count == 0, "no cookie is no sign-in");

                var noWindow = Flow(Cookie); noWindow.SignIn = c => throw new InvalidOperationException("no browser on this PC");
                r = Run(noWindow);
                Check(!r.Ok && r.Step == SetupStep.SignIn && r.Message == "no browser on this PC" && server.Asked.Count == 0, "a sign-in window that can't open: its own words, nothing asked");
                Check(SessionCheck.IsSitePage("https://deepcarve.online/login") && SessionCheck.IsSitePage("https://auth.deepcarve.online/x") && SessionCheck.IsSitePage("about:blank")
                      && !SessionCheck.IsSitePage("http://deepcarve.online/login") && !SessionCheck.IsSitePage("https://deepcarve.online.example.com/") && !SessionCheck.IsSitePage("https://notdeepcarve.online/"),
                      "only DeepCarve's own https pages open in the sign-in window");

                // ---- 2. DeepCarve says signed out, run out, or nothing: the download source is never asked
                server.Session = "{}";
                r = Run(Flow(Cookie));
                Check(!r.Ok && r.Step == SetupStep.Checking && r.Message == SetupFlow.RefusedWords && server.AskedOf("deepcarve.test") == 1 && NoDownload(), "signed out: stops before the download source");
                server.Session = GoodSession.Replace("2099", "2020");
                r = Run(Flow(Cookie));
                Check(!r.Ok && r.Step == SetupStep.Checking && r.Message == SetupFlow.RefusedWords && NoDownload(), "a sign-in that ran out: stops before the download source");
                server.Session = "<html>maintenance</html>";
                r = Run(Flow(Cookie));
                Check(!r.Ok && r.Message == SetupFlow.NoAnswerWords && NoDownload(), "no usable answer: stops before the download source");
                server.Session = GoodSession; server.SessionStatus = HttpStatusCode.InternalServerError;
                r = Run(Flow(Cookie));
                Check(!r.Ok && r.Message == SetupFlow.NoAnswerWords && NoDownload(), "HTTP 500: stops before the download source");
                server.SessionStatus = HttpStatusCode.OK; server.Offline = true;
                r = Run(Flow(Cookie));
                Check(!r.Ok && r.Step == SetupStep.Checking && r.Message == SetupFlow.NoInternetWords && NoDownload(), "no internet: stops before the download source");
                server.Offline = false;
                Check(Read("ui\\index.html") == "one", "after every refused sign-in the add-on folder is untouched");

                // ---- 3. signed in, but this setup has no key
                var noKey = Flow(Cookie); noKey.Source = () => null;
                r = Run(noKey);
                Check(!r.Ok && r.Step == SetupStep.Finding && r.Message == SetupFlow.NoKeyWords && server.AskedOf("releases.test") == 0, "no key: says so, nothing downloaded");

                // ---- 4. a damaged download: deleted, nothing to install
                server.Served = (byte[])v2.Clone(); server.Served[server.Served.Length / 2] ^= 0x55;
                r = Run(Flow(Cookie));
                Check(!r.Ok && r.Step == SetupStep.Verifying && r.Message == SetupFlow.MismatchWords && r.Payload == null && r.File == null, "a changed byte: refused");
                Check(!Directory.EnumerateFileSystemEntries(down).Any(), "the damaged download is deleted");
                server.Served = v2.Take(v2.Length - 10).ToArray();
                r = Run(Flow(Cookie));
                Check(!r.Ok && r.Step == SetupStep.Verifying && !Directory.EnumerateFileSystemEntries(down).Any(), "a download that is too short: refused and deleted");
                server.Served = null;
                Check(Read("ui\\index.html") == "one" && Read("DeepCarve.dll") == "one", "after a damaged download the add-on folder is untouched");
                // the download is whole, but the add-on files inside it do not match their own check code
                var badInside = Flow(Cookie); badInside.OpenDownload = f => SetupPayload.FromZipFile(f, new string('0', 64));
                r = Run(badInside);
                Check(!r.Ok && r.Step == SetupStep.Verifying && r.Message == SetupPayload.DamagedWords, "files inside that do not match their check code: refused");
                // the release list cannot be used
                var gone = Flow(Cookie); gone.Source = () => Repo(http, "https://releases.test/nothing-here");
                r = Run(gone);
                Check(!r.Ok && r.Step == SetupStep.Finding && r.Message == SetupFlow.SourceRefusedWords, "a download source that refuses: says so");
                foreach (var f in Directory.GetFiles(down)) File.Delete(f);

                // ---- 5. a good sign-in: asked in the right order, downloaded, checked
                r = Run(Flow(Cookie));
                Check(r.Ok && r.Step == SetupStep.Ready && r.Version == "9.9.9" && r.Payload != null && r.Sha256 == VerifiedDownload.Sha256Hex(v2), "a good sign-in gets the checked download (" + r.Message + ")");
                Check(server.Asked.Count > 0 && new Uri(server.Asked[0]).Host == "deepcarve.test" && server.AskedOf("deepcarve.test") == 1, "the sign-in check is the first thing asked");
                Check(sources == 1 && server.AskedOf("releases.test") == 3 && server.AskedOf(FilesHost) == 1, "then the release list, release.json and the setup");
                Check(!server.KeyLeft, "the download key goes to the releases API only (never the file storage or DeepCarve)");
                Check(!server.CookieLeft, "the sign-in cookie goes to DeepCarve only");
                Check(steps.SequenceEqual(new[] { SetupStep.SignIn, SetupStep.Checking, SetupStep.Finding, SetupStep.Downloading, SetupStep.Verifying, SetupStep.Ready }), "the steps come in order: " + string.Join(" ", steps));
                Check(r.File != null && File.Exists(r.File) && File.ReadAllBytes(r.File).SequenceEqual(v2) && !File.Exists(r.File + ".part"), "the download is kept under its own name");

                // ---- 5b. what this PC has now, against the download (version one is installed, the download is 9.9.9):
                // an older or another build never goes over a newer one without a second press
                InstalledBuild.Found Has(string version) => InstalledBuild.Look(corel, r.Payload, "v9.9.9", f => version);
                Check(InstalledBuild.Look(files, r.Payload, "9.9.9", f => "9.9.9").Kind == InstalledBuild.Kind.None, "no DeepCarve in the folder: nothing to say");
                var has = Has("9.9.8+abc123");
                Check(has.Kind == InstalledBuild.Kind.Older && !has.AskFirst && has.Version == "9.9.8" && has.Words.Contains("updates it to 9.9.9"), "an older DeepCarve: updated without asking again");
                has = Has("9.9.9+abc123");
                Check(has.Kind == InstalledBuild.Kind.OtherBuild && has.AskFirst && has.Words.Contains("not the same build") && has.Words.Contains("Install anyway"), "the same number but another build: asks first");
                has = Has("9.10.0");
                Check(has.Kind == InstalledBuild.Kind.Newer && has.AskFirst && has.Words.Contains("newer than this download (9.9.9)") && has.Words.Contains("keep 9.10.0"), "a newer DeepCarve: asks first");
                has = Has(null);
                Check(has.Kind == InstalledBuild.Kind.Older && !has.AskFirst && has.Version == "" && has.Words.Length > 0, "a DeepCarve whose version can't be read: said, not blocked");
                Check(InstalledBuild.Look(corel, r.Payload, "9.9.9", f => throw new IOException("held")).Kind == InstalledBuild.Kind.Older, "a version that can't be read never stops setup");
                Check(Read("DeepCarve.dll") == "one", "looking changes nothing");

                // ---- 6. a file of the add-on is held open: reported, and the folder is as it was
                using (new FileStream(Path.Combine(target, "DeepCarve.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
                    Check(Throws(() => SetupInstall.InstallAddon(r.Payload, corel), "put back as it was"), "a held file: the copy says the add-on was put back");
                Check(Read("ui\\index.html") == "one" && Read("DeepCarve.dll") == "one" && Read("DeepCarveFiles.exe") == "one" && Read("ui\\old.js") == "one"
                      && Read("Fonts\\Geist\\Geist.ttf") == null, "a held file: no file of the new version stays");

                // ---- 7. Try again: installed for CorelDRAW and DeepCarve Files, old files gone, nothing outside the folder
                Check(SetupInstall.InstallAddon(r.Payload, corel) == "4|1", "the new version installs 4 files and takes 1 old one out");
                Check(Read("ui\\index.html") == "two" && Read("DeepCarve.dll") == "two" && Read("DeepCarveFiles.exe") == "two" && Read("Fonts\\Geist\\Geist.ttf") == "two", "the new files are in the add-on folder");
                Check(Read("ui\\old.js") == null, "a file the new version no longer has is taken out");
                Check(!File.Exists(Path.Combine(corel, "Programs64", "outside.txt")) && !File.Exists(Path.Combine(corel, "Programs64", "Addons", "outside.txt"))
                      && Directory.GetFiles(temp, "outside.txt", SearchOption.AllDirectories).Length == 0, "an entry that points outside the add-on folder is never written");
                has = Has("9.9.9+abc123");
                Check(has.Kind == InstalledBuild.Kind.Same && !has.AskFirst && has.Words.Contains("already has this DeepCarve 9.9.9"), "the very same DeepCarve: said, installs again without asking");
                Check(Has("9.10.0").Kind == InstalledBuild.Kind.Same, "the same file is the same build, whatever number it shows");
                var list = (Read(SetupInstall.InstalledList) ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                Check(list.Length == 4 && list.Contains("DeepCarveFiles.exe") && !list.Contains("ui\\old.js"), "the list of installed files is the new version's");

                // ---- 8. releases without the MLC fonts (2026-12-10): the fonts an older setup put in the add-on folder stay,
                // and stay listed, when a setup or update without them goes over it
                var keep = Path.Combine(temp, "Keep");
                Directory.CreateDirectory(Path.Combine(keep, "Fonts", "MLC"));
                Directory.CreateDirectory(Path.Combine(keep, "ui"));
                File.WriteAllText(Path.Combine(keep, "Fonts", "MLC", "Roman.ttf"), "font");
                File.WriteAllText(Path.Combine(keep, "ui", "old.js"), "old");
                File.WriteAllText(Path.Combine(keep, "DeepCarve.dll"), "new");
                SetupInstall.WriteInstalledList(keep, new[] { "DeepCarve.dll", "ui\\old.js", "Fonts\\MLC\\Roman.ttf" });
                var kept = new List<string>();
                int takenOut = SetupInstall.RemoveOldFiles(keep, new List<string> { "DeepCarve.dll" }, kept);
                Check(takenOut == 1 && !File.Exists(Path.Combine(keep, "ui", "old.js")) && File.Exists(Path.Combine(keep, "Fonts", "MLC", "Roman.ttf"))
                      && kept.Contains("Fonts\\MLC\\Roman.ttf"), "the MLC fonts in the add-on folder stay (and stay listed) when the new version has none");
                Check(SetupInstall.IsKept("Fonts/MLC/x.otf") && SetupInstall.IsKept("fonts\\mlc\\x.ttf") && !SetupInstall.IsKept("Fonts\\Geist\\Geist.ttf")
                      && !SetupInstall.IsKept("ui\\Fonts\\MLC\\x.ttf") && !SetupInstall.IsKept(null), "only Fonts\\MLC is kept");

                // ---- 9. the registration setup (owner, 2026-12-11: "collects emails and does not require a log in"): the
                // HubSpot form takes the place of the sign-in. No submission, a sender that is not HubSpot, another form,
                // a form that does not load: nothing is asked of the download source. HubSpot's "sent": downloaded,
                // checked and installed (into a temp "Corel" folder). Never the real form: a stand-in Register step.
                Check(HubSpotForm.Snippet == "<script src=\"https://js-na2.hsforms.net/forms/embed/246566616.js\" defer></script>\n<div class=\"hs-form-frame\" data-region=\"na2\" data-form-id=\"85b016d9-74dc-4732-a666-a9c46a88a134\" data-portal-id=\"246566616\"></div>",
                      "the owner's HubSpot snippet is unchanged");
                const string ok = "event|" + HubSpotForm.SuccessEvent + "|" + HubSpotForm.FormId;
                Check(HubSpotForm.Judge(ok) == HubSpotForm.Signal.Submitted && HubSpotForm.Judge(ok.ToUpperInvariant().Replace("EVENT|HS-FORM-EVENT:ON-SUBMISSION:SUCCESS", "event|" + HubSpotForm.SuccessEvent)) == HubSpotForm.Signal.Submitted,
                      "HubSpot's success event for the owner's form is a registration");
                Check(HubSpotForm.Judge("event|" + HubSpotForm.ReadyEvent + "|" + HubSpotForm.FormId) == HubSpotForm.Signal.Ready
                      && HubSpotForm.Judge("event|" + HubSpotForm.FailedEvent + "|" + HubSpotForm.FormId) == HubSpotForm.Signal.Refused, "ready and failed are told apart");
                Check(HubSpotForm.Judge("event|" + HubSpotForm.SuccessEvent + "|00000000-0000-0000-0000-000000000000") == HubSpotForm.Signal.None
                      && HubSpotForm.Judge("event|" + HubSpotForm.SuccessEvent + "|") == HubSpotForm.Signal.None
                      && HubSpotForm.Judge("event|hs-form-event:on-ready:x|" + HubSpotForm.FormId) == HubSpotForm.Signal.None, "another form, no form id or another event is not a registration");
                Check(HubSpotForm.Judge("message|https://js-na2.hsforms.net|onFormSubmitted|" + HubSpotForm.FormId) == HubSpotForm.Signal.Submitted
                      && HubSpotForm.Judge("message|https://forms-na2.hsforms.com|onFormSubmitted|" + HubSpotForm.FormId) == HubSpotForm.Signal.Submitted,
                      "a legacy 'form sent' message from HubSpot counts");
                Check(HubSpotForm.Judge("message|https://setup.deepcarve.example|onFormSubmitted|" + HubSpotForm.FormId) == HubSpotForm.Signal.None
                      && HubSpotForm.Judge("message|http://js-na2.hsforms.net|onFormSubmitted|" + HubSpotForm.FormId) == HubSpotForm.Signal.None
                      && HubSpotForm.Judge("message|https://hsforms.net.example.com|onFormSubmitted|" + HubSpotForm.FormId) == HubSpotForm.Signal.None
                      && HubSpotForm.Judge("message|https://nothsforms.net|onFormSubmitted|" + HubSpotForm.FormId) == HubSpotForm.Signal.None
                      && HubSpotForm.Judge("message|null|onFormSubmitted|" + HubSpotForm.FormId) == HubSpotForm.Signal.None
                      && HubSpotForm.Judge("message|https://js-na2.hsforms.net:8443|onFormSubmitted|" + HubSpotForm.FormId) == HubSpotForm.Signal.None,
                      "a 'form sent' message from any other origin is ignored");
                Check(HubSpotForm.Judge("message|https://js-na2.hsforms.net|onBeforeFormSubmit|" + HubSpotForm.FormId) == HubSpotForm.Signal.None
                      && HubSpotForm.Judge(null) == HubSpotForm.Signal.None && HubSpotForm.Judge("submitted") == HubSpotForm.Signal.None
                      && HubSpotForm.Judge("event|" + HubSpotForm.SuccessEvent + "|" + HubSpotForm.FormId + "|x") == HubSpotForm.Signal.None
                      && HubSpotForm.Judge("load-failed|offline") == HubSpotForm.Signal.LoadFailed, "a form only being sent, or a line of another shape, is not a registration");
                // owner, 2026-12-11 (review): only HubSpot's embed script failing to load means "the form could not be
                // loaded". HubSpot puts reCAPTCHA into the page from google.com and falls back to recaptcha.net itself.
                Check(HubSpotForm.Judge("load-failed|script|https://js-na2.hsforms.net/forms/embed/246566616.js") == HubSpotForm.Signal.LoadFailed
                      && HubSpotForm.Judge("load-failed|script|https://google.com/recaptcha/enterprise.js") == HubSpotForm.Signal.None
                      && HubSpotForm.Judge("load-failed|script|https://recaptcha.net/recaptcha/enterprise.js") == HubSpotForm.Signal.None
                      && HubSpotForm.Judge("load-failed|script|https://js-na2.hsforms.net.example.com/forms/embed/x.js") == HubSpotForm.Signal.None
                      && HubSpotForm.Judge("load-failed|script") == HubSpotForm.Signal.None && HubSpotForm.Judge("load-failed|other") == HubSpotForm.Signal.None,
                      "a script that did not load ends the form only when it is HubSpot's embed script");
                var watch = new HubSpotForm.Watch();
                var early = new HubSpotForm.Watch();
                Check(early.Next("load-failed|script|" + HubSpotForm.EmbedScripts + "246566616.js") == HubSpotForm.Signal.LoadFailed
                      && watch.Next("event|" + HubSpotForm.ReadyEvent + "|" + HubSpotForm.FormId) == HubSpotForm.Signal.Ready && watch.Ready
                      && watch.Next("load-failed|script|" + HubSpotForm.EmbedScripts + "246566616.js") == HubSpotForm.Signal.None
                      && watch.Next("load-failed|offline") == HubSpotForm.Signal.None
                      && watch.Next("event|" + HubSpotForm.SuccessEvent + "|" + HubSpotForm.FormId) == HubSpotForm.Signal.Submitted,
                      "once the form is ready, a later 'could not load' does not end it (the form can still be sent)");

                string corel2 = Path.Combine(temp, "Corel2"), down2 = Path.Combine(temp, "Download2");
                Directory.CreateDirectory(Path.Combine(corel2, "Programs64"));
                File.WriteAllText(Path.Combine(corel2, "Programs64", "CorelDRW.exe"), "not a program (self-test)");
                var target2 = SetupInstall.AddonTarget(corel2);
                bool NoDownload2() => sources == 0 && server.AskedOf("releases.test") == 0 && server.AskedOf(FilesHost) == 0 && server.AskedOf("deepcarve.test") == 0
                                      && (!Directory.Exists(down2) || !Directory.EnumerateFileSystemEntries(down2).Any());
                SetupFlow RegFlow(Func<HubSpotForm.Signal> form) => new SetupFlow
                {
                    Web = Web, Http = http, Folder = down2, Channel = "beta",
                    // no sign-in in this setup: a sign-in asked for would fail the test
                    SignIn = c => throw new InvalidOperationException("the registration setup asked for a sign-in"),
                    // a stand-in for the form window: the page's lines, judged as the window judges them
                    Register = c =>
                    {
                        var signal = form();
                        return Task.FromResult(new Registration { Done = signal == HubSpotForm.Signal.Submitted, Message = signal == HubSpotForm.Signal.LoadFailed ? "form did not load" : null });
                    },
                    Source = () => { sources++; return Repo(http, Api); },
                    OpenDownload = f => SetupPayload.FromZipFile(f),
                    Tell = (st, line) => steps.Add(st),
                    NowUtc = () => now
                };
                r = Run(RegFlow(() => HubSpotForm.Signal.None));
                Check(!r.Ok && r.Step == SetupStep.Register && r.Message == SetupFlow.NotRegisteredWords && server.Asked.Count == 0 && NoDownload2(), "registration: no submission, nothing downloaded");
                r = Run(RegFlow(() => HubSpotForm.Judge("message|https://evil.example|onFormSubmitted|" + HubSpotForm.FormId)));
                Check(!r.Ok && r.Step == SetupStep.Register && NoDownload2(), "registration: a 'sent' from a wrong origin is ignored, nothing downloaded");
                r = Run(RegFlow(() => HubSpotForm.Judge("event|" + HubSpotForm.ReadyEvent + "|" + HubSpotForm.FormId)));
                Check(!r.Ok && NoDownload2(), "registration: a form that only loaded downloads nothing");
                r = Run(RegFlow(() => HubSpotForm.Judge("load-failed|offline")));
                Check(!r.Ok && r.Step == SetupStep.Register && r.Message == "form did not load" && NoDownload2() && !Directory.Exists(target2), "registration: offline or the form failed to load: its words, no download, no install");
                var noForm = RegFlow(() => HubSpotForm.Signal.None); noForm.Register = c => throw new InvalidOperationException("no browser on this PC");
                r = Run(noForm);
                Check(!r.Ok && r.Step == SetupStep.Register && r.Message == "no browser on this PC" && NoDownload2(), "registration: no form window: its own words, nothing downloaded");
                var nullForm = RegFlow(() => HubSpotForm.Signal.None); nullForm.Register = c => Task.FromResult<Registration>(null);
                r = Run(nullForm);
                Check(!r.Ok && r.Message == SetupFlow.NotRegisteredWords && NoDownload2(), "registration: a window closed without an answer downloads nothing");
                // a registration that needs DeepCarve's help (the key could not be had): its words, the help screen, no download
                var helpForm = RegFlow(() => HubSpotForm.Signal.None); helpForm.Register = c => Task.FromResult(new Registration { Done = false, NeedsHelp = true, Message = "call DeepCarve" });
                r = Run(helpForm);
                Check(!r.Ok && r.Step == SetupStep.Register && r.NeedsHelp && r.Message == "call DeepCarve" && NoDownload2(), "registration: needs help: the help screen, nothing looked for or downloaded");
                r = Run(RegFlow(() => HubSpotForm.Signal.None));
                Check(!r.NeedsHelp, "registration: a form not sent is not the help screen");
                server.Offline = true;
                r = Run(RegFlow(() => HubSpotForm.Judge(ok)));
                Check(!r.Ok && r.Step == SetupStep.Finding && r.Message == SetupFlow.NoServerWords && !Directory.Exists(target2), "registration sent, then no internet: says so, nothing installed");
                server.Offline = false;
                r = Run(RegFlow(() => HubSpotForm.Judge(ok)));
                Check(r.Ok && r.Version == "9.9.9" && r.Sha256 == VerifiedDownload.Sha256Hex(v2) && server.AskedOf("deepcarve.test") == 0 && sources == 1,
                      "registration sent: the newest release is downloaded and checked, no sign-in asked (" + r.Message + ")");
                Check(steps.SequenceEqual(new[] { SetupStep.Register, SetupStep.Finding, SetupStep.Downloading, SetupStep.Verifying, SetupStep.Ready }), "registration: the steps come in order: " + string.Join(" ", steps));
                Check(!server.KeyLeft && !server.CookieLeft, "registration: the download key goes to the releases API only");
                // owner, 2026-12-11: the animation first, then the form (Get started leads to it); "Where is CorelDRAW?" only
                // when it was not found; no "Also add" ticks, the workspace and the shortcuts are always in the install
                Check(RegisterSteps.First == RegisterScreen.Intro && RegisterSteps.Next(RegisterScreen.Intro, true) == RegisterScreen.Form
                      && RegisterSteps.Next(RegisterScreen.Form, true) == RegisterScreen.PhoneCheck && RegisterSteps.Next(RegisterScreen.PhoneCheck, true) == RegisterScreen.Download
                      && RegisterSteps.Next(RegisterScreen.Download, true) == RegisterScreen.Install,
                      "registration: the animation comes first, Get started leads to the form, the form to the phone check, then the download");
                Check(RegisterSteps.BarStep(RegisterScreen.PhoneCheck) == 0 && RegisterSteps.BarStep(RegisterScreen.Help) == 0, "registration: the phone check and the help screen are under Register in the step bar");
                Check(RegisterSteps.Next(RegisterScreen.Intro, false) == RegisterScreen.CorelFolder && RegisterSteps.Next(RegisterScreen.CorelFolder, false) == RegisterScreen.CorelFolder
                      && RegisterSteps.Next(RegisterScreen.CorelFolder, true) == RegisterScreen.Form, "registration: CorelDRAW not found: \"Where is CorelDRAW?\" before the form, until a CorelDRAW folder is chosen");
                Check(RegisterSteps.BarStep(RegisterScreen.Intro) == -1 && RegisterSteps.BarStep(RegisterScreen.CorelFolder) == 0 && RegisterSteps.BarStep(RegisterScreen.Form) == 0
                      && RegisterSteps.BarStep(RegisterScreen.Download) == 1 && RegisterSteps.BarStep(RegisterScreen.Install) == 2 && RegisterSteps.BarStep(RegisterScreen.Done) == 4
                      && string.Join(",", RegisterSteps.Bar) == "Register,Download,Install,Done", "registration: the step bar is Register, Download, Install, Done; the animation has none");
                Check(RegisterSteps.AddWorkspace && RegisterSteps.AddShortcuts, "registration: no ticks, the DeepCarve workspace and the DeepCarve Files shortcuts are always installed");
                // review, 2026-12-11: the form's browser is started once and shared, but a failed start is not kept, so Try
                // again starts it again (a busy temp folder or a slow first start of WebView2 does not end the registration)
                {
                    int starts = 0;
                    var pending = new TaskCompletionSource<int>();
                    var outcomes = new Queue<Func<Task<int>>>(new Func<Task<int>>[]
                    {
                        () => { var f = new TaskCompletionSource<int>(); f.SetException(new IOException("busy temp folder")); return f.Task; },
                        () => { var c = new TaskCompletionSource<int>(); c.SetCanceled(); return c.Task; },
                        () => pending.Task,
                    });
                    var once = new StartOnce<int>(() => { starts++; return outcomes.Dequeue()(); });
                    var first = once.Get();
                    var second = once.Get();
                    var third = once.Get();
                    var shared = once.Get();
                    pending.SetResult(7);
                    var after = once.Get();
                    Check(first.IsFaulted && second.IsCanceled && third == shared && shared == after && after.Result == 7 && starts == 3,
                          "registration: a failed or cancelled browser start is made again on Try again; one under way or done is shared (" + starts + " starts)");
                }
                Check(r.Ok && SetupInstall.InstallAddon(r.Payload, corel2) == "4" && File.ReadAllText(Path.Combine(target2, "DeepCarve.dll")) == "two", "registration: the checked download installs into the temp CorelDRAW folder");

                // a registration that names a file the download must carry (review, 2026-12-11): a download without it is
                // deleted, nothing is installed, and the help screen shows; with it, the download is used as before
                SetupFlow Needs(string file) { var f = RegFlow(() => HubSpotForm.Signal.None); f.Register = c => Task.FromResult(new Registration { Done = true, RequiredFile = file, WrongBuildWords = "not this build" }); return f; }
                var wrongBuild = Run(Needs("DeepCarve/NotInThisDownload.dll"));
                Check(!wrongBuild.Ok && wrongBuild.NeedsHelp && wrongBuild.Step == SetupStep.Verifying && wrongBuild.Message == "not this build" && wrongBuild.Payload == null
                      && !File.Exists(Path.Combine(down2, "DeepCarveSetup-9.9.9.exe")), "registration: a download without the file it must carry is kept or installed (" + wrongBuild.Message + ")");
                var rightBuild = Run(Needs("DeepCarve/DeepCarve.dll"));
                Check(rightBuild.Ok && rightBuild.Payload != null && File.Exists(rightBuild.File), "registration: a download with the file it must carry is refused (" + rightBuild.Message + ")");
                var plain = RegFlow(() => HubSpotForm.Signal.None); plain.Register = c => Task.FromResult(new Registration { Done = true });
                Check(Run(plain).Ok, "registration: a registration that names no file refuses the download");

                // the add-on folder's "Users: Modify" rule (src\Shared\AddonFolderAccess.cs): added on a temp folder as a setup
                // adds it, then taken away; the folder's other rules stay
                var aclDir = Path.Combine(temp, "AclFolder");
                Directory.CreateDirectory(aclDir);
                Check(!AddonFolderAccess.HasUsersModify(aclDir) && AddonFolderAccess.RemoveUsersModify(aclDir) == null, "folder rule: a folder without it is left as it is");
                var aclInfo = new DirectoryInfo(aclDir);
                int RuleCount() => aclInfo.GetAccessControl().GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Count;
                int rulesBefore = RuleCount();
                var acl = aclInfo.GetAccessControl();
                acl.AddAccessRule(AddonFolderAccess.UsersModifyRule());
                aclInfo.SetAccessControl(acl);
                Check(AddonFolderAccess.HasUsersModify(aclDir), "folder rule: the rule a setup adds is not seen");
                var removed = AddonFolderAccess.RemoveUsersModify(aclDir);
                Check(removed == null && !AddonFolderAccess.HasUsersModify(aclDir) && RuleCount() == rulesBefore, "folder rule: not taken away, or other rules changed (" + removed + ")");
                Check(AddonFolderAccess.RemoveUsersModify(Path.Combine(temp, "NoSuchFolder")) == null, "folder rule: a missing folder is an error");

                // DeepCarve Files: its program is in the add-on folder, its shortcuts go where they are told
                var made = new List<string>();
                int n = SetupInstall.FilesShortcuts(corel, new[] { Path.Combine(files, "Desktop"), "", Path.Combine(files, "Start menu") }, (link, exe, dir) =>
                {
                    File.WriteAllText(link, exe);   // a stand-in: the real shortcut is made by setup with Windows' own shortcut writer
                    made.Add(link + "|" + exe + "|" + dir);
                });
                Check(n == 2 && made.Count == 2 && made[0] == Path.Combine(files, "Desktop", "DeepCarve Files.lnk") + "|" + Path.Combine(target, "DeepCarveFiles.exe") + "|" + target
                      && File.Exists(Path.Combine(files, "Start menu", "DeepCarve Files.lnk")), "DeepCarve Files gets its two shortcuts to the program in the add-on folder");
                File.Delete(Path.Combine(target, "DeepCarveFiles.exe"));
                bool refused = false;
                try { SetupInstall.FilesShortcuts(corel, new[] { files }, (a, b, c) => { }); } catch (FileNotFoundException) { refused = true; }
                Check(refused, "no shortcut to a DeepCarve Files that is not there");
            }
            catch (Exception ex) { fails.Add("stopped: " + ex.GetType().Name + ": " + ex.Message); }
            finally
            {
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { /* only a temp folder */ }
            }
            return fails;
        }
    }
}
