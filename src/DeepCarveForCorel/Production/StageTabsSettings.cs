using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Production
{
    /// <summary>One file bucket of a stage tab: a document type of the order's Documents, kept by name (and key when
    /// the site gives one). Type ids differ per shop and order, so an id is never kept: each order's own list gives it.</summary>
    public sealed class StageBucket
    {
        public string Name { get; set; }
        public string Key { get; set; }
    }

    /// <summary>One stage tab: the name the user typed, the production step it shows, and its file buckets.</summary>
    public sealed class StageTab
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>The step's id on the chosen site; null until the steps are first read (the "Plotting" tab made from the old Plot tab).</summary>
        public string StepId { get; set; }
        /// <summary>The step's name when it was chosen: the tab finds its step again by name when the id is gone.</summary>
        public string StepName { get; set; }
        /// <summary>The server ("deepcarve" or "beta") <see cref="StepId"/> belongs to: each server numbers its steps
        /// itself, so an id is only used on its own server (MatchStep); on the other one the step is found by name.</summary>
        public string StepServer { get; set; }
        public List<StageBucket> Buckets { get; set; } = new List<StageBucket>();
    }

    /// <summary>
    /// The stage tabs of this PC (owner, 2026-12-09): %LOCALAPPDATA%\DeepCarveForCorel\stage-tabs.json, shared by the
    /// DeepCarve Orders docker and DeepCarve Files on this PC. Each tab shows the line items at one step of DeepCarve's
    /// production Kanban, with the files of the chosen buckets. The file is read fresh on every request, and saved
    /// through a temporary file (as FilesSettings). The rules below (Normalize, Migrate, MatchStep, MatchBuckets) read
    /// and write no file, so the self-test runs them on text.
    /// </summary>
    public sealed class StageTabsSettings
    {
        public const int MaxTabs = 30, MaxBuckets = 12, MaxName = 40;
        public const int DefaultRefresh = 60, MinRefresh = 15, MaxRefresh = 900;

        public int Version { get; set; } = 1;
        /// <summary>"deepcarve" (production, the default) or "beta": where the stage tabs read their steps and lists.</summary>
        public string Server { get; set; } = "deepcarve";
        public int RefreshSeconds { get; set; } = DefaultRefresh;
        public List<StageTab> Tabs { get; set; } = new List<StageTab>();
        /// <summary>Set by <see cref="Load"/> when stage-tabs.json could not be read (a copy was kept as stage-tabs.json.bad):
        /// Settings shows it. Not kept in the file.</summary>
        [JsonIgnore] public string LoadProblem { get; set; }

        // ---- the rules (no file read or written) ----------------------------------------------------------

        /// <summary>
        /// The settings in a kept or sent text, cleaned: names trimmed and cut to <see cref="MaxName"/>, tabs without a
        /// name left out, ids made unique (a missing one is made), buckets without a name left out, no bucket twice,
        /// at most <see cref="MaxBuckets"/> buckets and <see cref="MaxTabs"/> tabs, an unknown server is "deepcarve" and
        /// the refresh is kept between 15 seconds and 15 minutes. Text that cannot be read gives the empty settings.
        /// </summary>
        public static StageTabsSettings Normalize(JToken json)
        {
            var s = new StageTabsSettings();
            var o = json as JObject;
            if (o == null) return s;
            var server = Str(o["server"]);
            s.Server = string.Equals(server, "beta", StringComparison.OrdinalIgnoreCase) ? "beta" : "deepcarve";
            var refresh = o["refreshSeconds"];
            if (refresh != null && (refresh.Type == JTokenType.Integer || refresh.Type == JTokenType.Float))
                s.RefreshSeconds = Math.Max(MinRefresh, Math.Min(MaxRefresh, (int)Math.Round((double)refresh)));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in (o["tabs"] as JArray) ?? new JArray())
            {
                if (s.Tabs.Count >= MaxTabs) break;
                if (!(t is JObject to)) continue;
                var name = Cut(Str(to["name"]), MaxName);
                if (name == null) continue;
                var id = Str(to["id"]);
                if (id == null || id.Length > 40 || ids.Contains(id) || !IsSafeId(id)) id = NewId(ids);
                ids.Add(id);
                var stepServer = Str(to["stepServer"]);
                var tab = new StageTab { Id = id, Name = name, StepId = Cut(Str(to["stepId"]), 40), StepName = Cut(Str(to["stepName"]), 80),
                                         StepServer = stepServer == null ? null : string.Equals(stepServer, "beta", StringComparison.OrdinalIgnoreCase) ? "beta" : "deepcarve" };
                if (tab.StepId == null) tab.StepServer = null;
                foreach (var b in (to["buckets"] as JArray) ?? new JArray())
                {
                    if (tab.Buckets.Count >= MaxBuckets) break;
                    string bn, bk = null;
                    if (b is JObject bo) { bn = Cut(Str(bo["name"]), 80); bk = Cut(Str(bo["key"]), 80); }
                    else bn = Cut(Str(b), 80);
                    if (bn == null) continue;
                    if (tab.Buckets.Any(x => string.Equals(x.Name, bn, StringComparison.OrdinalIgnoreCase))) continue;
                    tab.Buckets.Add(new StageBucket { Name = bn, Key = bk });
                }
                s.Tabs.Add(tab);
            }
            return s;
        }

        /// <summary>
        /// The tabs a PC gets the first time (no stage-tabs.json yet): the old Plot tab becomes a stage tab named
        /// "Plotting", for the step named Plotting (its id is found the first time the steps are read, MatchStep), with
        /// the "Cut File" bucket, where the old Plot tab's files went (there is no "Plot File" type). plots.json is not
        /// read or changed: the saved plot files stay on each order's screen.
        /// </summary>
        public static StageTabsSettings Migrate()
        {
            return new StageTabsSettings
            {
                Tabs = new List<StageTab>
                {
                    new StageTab { Id = "t-plotting", Name = "Plotting", StepName = "Plotting", StepId = null,
                                   Buckets = new List<StageBucket> { new StageBucket { Name = Connection.OrderDocuments.CutFile } } }
                }
            };
        }

        /// <summary>A step of the production Kanban, as the stage tabs need it.</summary>
        public sealed class Step
        {
            public string Id { get; set; }
            public string Name { get; set; }
            public string Kind { get; set; }
            public int Order { get; set; }
            public bool RequireSignoff { get; set; }
        }

        /// <summary>
        /// The step a tab shows on <paramref name="server"/>: its kept id only when that id was kept for this same server
        /// (each server numbers its steps itself: beta's 18 may be another step on DeepCarve), or, with no server kept,
        /// when the step of that id also has the kept name. Otherwise the kept step name, case ignored.
        /// <paramref name="idChanged"/> says the tab's id (and its server) should be kept anew. Null when neither is found.
        /// </summary>
        public static Step MatchStep(StageTab tab, IList<Step> steps, string server, out bool idChanged)
        {
            idChanged = false;
            if (tab == null || steps == null) return null;
            server = string.Equals(server, "beta", StringComparison.OrdinalIgnoreCase) ? "beta" : "deepcarve";
            var name = (tab.StepName ?? "").Trim();
            if (!string.IsNullOrEmpty(tab.StepId))
            {
                var byId = steps.FirstOrDefault(s => s.Id == tab.StepId);
                if (byId != null)
                {
                    if (tab.StepServer == server) return byId;
                    if (tab.StepServer == null && name.Length > 0 && string.Equals((byId.Name ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase))
                    {
                        idChanged = true;
                        return byId;
                    }
                }
            }
            if (name.Length == 0) return null;
            var byName = steps.FirstOrDefault(s => string.Equals((s.Name ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase));
            if (byName != null) idChanged = byName.Id != tab.StepId || tab.StepServer != server;
            return byName;
        }

        /// <summary>A document type of one order's documents list.</summary>
        public sealed class DocType
        {
            public string Id { get; set; }
            public string Name { get; set; }
            public string Key { get; set; }
            public string Category { get; set; }
        }

        /// <summary>
        /// Each bucket with the order's own type for it: by key first (when both have one), then by name, case ignored.
        /// A bucket the order's list does not have is paired with null.
        /// </summary>
        public static List<KeyValuePair<StageBucket, DocType>> MatchBuckets(IList<StageBucket> buckets, IList<DocType> types)
        {
            var list = new List<KeyValuePair<StageBucket, DocType>>();
            foreach (var b in buckets ?? new List<StageBucket>())
            {
                DocType hit = null;
                if (!string.IsNullOrEmpty(b.Key))
                    hit = (types ?? new List<DocType>()).FirstOrDefault(t => !string.IsNullOrEmpty(t.Key) && string.Equals(t.Key, b.Key, StringComparison.OrdinalIgnoreCase));
                if (hit == null)
                    hit = (types ?? new List<DocType>()).FirstOrDefault(t => string.Equals((t.Name ?? "").Trim(), (b.Name ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
                list.Add(new KeyValuePair<StageBucket, DocType>(b, hit));
            }
            return list;
        }

        /// <summary>The tab with this id; null when there is none.</summary>
        public StageTab Tab(string id) => Tabs.FirstOrDefault(t => t.Id == id);

        // ---- the file ------------------------------------------------------------------------------------

        /// <summary>%LOCALAPPDATA%\DeepCarveForCorel\stage-tabs.json. The self-test sets another path.</summary>
        internal static string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "stage-tabs.json");

        private static readonly object FileGate = new object();
        /// <summary>The Orders docker and DeepCarve Files both read and write the file: one lock for both programs.</summary>
        private const string MutexName = "Local\\DeepCarveForCorel.StageTabs";

        /// <summary>Runs <paramref name="work"/> holding this program's lock and the lock both programs share (waits up
        /// to 3 s for the other program; after that it goes on, as the file is always replaced whole).</summary>
        private static T Locked<T>(Func<T> work)
        {
            lock (FileGate)
            {
                Mutex m = null; bool owned = false;
                try
                {
                    try { m = new Mutex(false, MutexName); owned = m.WaitOne(3000); }
                    catch (AbandonedMutexException) { owned = true; }
                    catch (Exception ex) { Log.Write("stage tabs: shared lock not taken: " + ex.GetType().Name); }
                    return work();
                }
                finally
                {
                    if (m != null)
                    {
                        if (owned) { try { m.ReleaseMutex(); } catch { /* not held */ } }
                        m.Dispose();
                    }
                }
            }
        }

        /// <summary>
        /// This PC's stage tabs, read fresh. No file yet: the tabs of <see cref="Migrate"/>, saved (best effort) so both
        /// programs show the same. A file that cannot be read: a copy is kept as stage-tabs.json.bad (so a Save in
        /// Settings never loses it), and the empty settings come back with <see cref="LoadProblem"/> set.
        /// </summary>
        public static StageTabsSettings Load()
        {
            return Locked(() =>
            {
                var path = FilePath;
                if (!File.Exists(path))
                {
                    var first = Migrate();
                    try { SaveTo(first, path); Log.Write("stage tabs: first start, the Plot tab is now the stage tab Plotting"); }
                    catch (Exception ex) { Log.Write("stage tabs: first tabs not saved: " + ex.GetType().Name); }
                    return first;
                }
                try { return Normalize(JToken.Parse(File.ReadAllText(path))); }
                catch (Exception ex)
                {
                    Log.Write("stage tabs: settings unreadable, none shown: " + ex.GetType().Name);
                    var bad = path + ".bad";
                    var problem = "This PC's stage tabs file could not be read, so no tabs are shown.";
                    try
                    {
                        // one copy of the unreadable file: a newer unreadable file replaces the copy, the same one does not
                        if (!File.Exists(bad) || File.GetLastWriteTimeUtc(bad) < File.GetLastWriteTimeUtc(path)) File.Copy(path, bad, true);
                        problem += " A copy was kept as " + bad + ".";
                    }
                    catch (Exception cx) { Log.Write("stage tabs: unreadable file not copied: " + cx.GetType().Name); problem += " Saving here replaces it."; }
                    return new StageTabsSettings { LoadProblem = problem };
                }
            });
        }

        /// <summary>Saves the settings (cleaned by <see cref="Normalize"/> first) and gives the cleaned settings back. A
        /// step id kept for the other server is dropped (the step is found again by name). Anything but settings with a
        /// tabs list is refused, so a broken message never empties the tabs.</summary>
        public static StageTabsSettings Save(JToken sent)
        {
            if (!(sent is JObject o) || !(o["tabs"] is JArray))
                throw new InvalidOperationException("No stage tab settings were sent, so nothing was saved.");
            var clean = Normalize(sent);
            foreach (var t in clean.Tabs)
                if (t.StepId != null && t.StepServer != null && t.StepServer != clean.Server) { t.StepId = null; t.StepServer = null; }
            Locked(() => { SaveTo(clean, FilePath); return true; });
            return clean;
        }

        /// <summary>Keeps a step id found by name (MatchStep) for the tab and server, so the next read finds it at once:
        /// only while the file still has that tab at the step name matched and the same server (Settings in either program
        /// may have changed it meanwhile). Best effort.</summary>
        public static void KeepStepId(string tabId, string stepName, string server, string stepId)
        {
            Locked(() =>
            {
                try
                {
                    if (!File.Exists(FilePath)) return false;
                    var s = Normalize(JToken.Parse(File.ReadAllText(FilePath)));
                    var t = s.Tab(tabId);
                    if (t == null || s.Server != server) return false;
                    if (!string.Equals((t.StepName ?? "").Trim(), (stepName ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) return false;
                    if (t.StepId == stepId && t.StepServer == server) return false;
                    t.StepId = stepId; t.StepServer = server;
                    SaveTo(s, FilePath);
                }
                catch (Exception ex) { Log.Write("stage tabs: step id not kept: " + ex.GetType().Name); }
                return true;
            });
        }

        /// <summary>Writes through a temporary file of its own (both programs may save) and replaces the file whole; tried
        /// once more after a moment when the file is busy.</summary>
        internal static void SaveTo(StageTabsSettings s, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var text = JsonConvert.SerializeObject(s, WebBridge.Json);
            for (int attempt = 0; ; attempt++)
            {
                var tmp = path + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                try
                {
                    File.WriteAllText(tmp, text);
                    if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                    return;
                }
                catch (IOException) when (attempt == 0) { Thread.Sleep(200); }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best effort */ }
                }
            }
        }

        // ---- small helpers -----------------------------------------------------------------------------

        private static string Str(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null || t is JContainer) return null;
            var s = t.ToString().Trim();
            return s.Length == 0 ? null : s;
        }

        private static string Cut(string s, int max)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = new string(s.Trim().Where(c => !char.IsControl(c)).ToArray());
            if (s.Length == 0) return null;
            return s.Length <= max ? s : s.Substring(0, max).TrimEnd();
        }

        private static bool IsSafeId(string id) => id.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');

        private static string NewId(HashSet<string> used)
        {
            string id;
            do id = "t-" + Guid.NewGuid().ToString("N").Substring(0, 8); while (used.Contains(id));
            return id;
        }
    }
}
