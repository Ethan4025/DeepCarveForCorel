using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Proofs;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Production
{
    /// <summary>
    /// The stage tabs' page actions (owner, 2026-12-09), answered the same way by the DeepCarve Orders docker
    /// (Docker\WebBridge.cs) and DeepCarve Files (src\DeepCarveFiles\FilesBridge.cs). A stage tab lists the line items at
    /// one step of DeepCarve's production Kanban, with the files of the tab's buckets (document types) of each order.
    /// Files can be opened, dragged out (the bridges' "dragOut" with kind "stagefile") and dropped on a line item to add
    /// them to the tab's bucket of that order. The steps, lists, documents and uploads use the server chosen in Settings
    /// (DeepCarve, or DeepCarve beta with its own sign-in); everything else in the programs stays on DeepCarve.
    ///
    ///   getStageTabs                               { settings, server, site, label, signedIn, canAdvance }
    ///   setStageTabs  { settings }                 the same, after saving
    ///   stageSteps    { server?, fresh? }          { ok, steps: [ { id, name, requireSignoff } ] } or { ok: false, code, error }
    ///   stageDocTypes { server? }                  { ok, groups: [ { category, types: [ { name, key } ] } ] }
    ///   stageList     { tabId, fresh? }            { ok, server, tab, step, rows: [ ... files by bucket ... ], note? }
    ///   stageOpen     { server, tabId, order, bucket, fileId }
    ///   stageUpload   { server, tabId, order, bucket } + the dropped file
    ///   stageAdvance  { server, tabId, lineItemId, version }   Next: { ok, lineItem } or { ok: false, code, error }; "conflict" = changed
    ///                                              by someone else (the page reads the list again), "refused" = what DeepCarve said
    /// "server" is the server of the list the page shows: when Settings (in either program) switched to the other
    /// server since, the action is refused ("switched") so a file never goes to the other site's order of that number.
    ///   stageSignIn   { server? }, stageSignOut { server? }
    /// Failures are { ok: false, code, error } with plain words: signed-out, no-kanban, no-step, network, refused, error.
    /// </summary>
    internal static class StageBridge
    {
        public static bool Handles(string action)
        {
            switch (action)
            {
                case "getStageTabs":
                case "setStageTabs":
                case "stageSteps":
                case "stageDocTypes":
                case "stageList":
                case "stageOpen":
                case "stageUpload":
                case "stageAdvance":
                case "stageSignIn":
                case "stageSignOut":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The actions that need an active DeepCarve subscription (WebBridge.LockedAction): an upload and Next.</summary>
        public static bool Locked(string action) => action == "stageUpload" || action == "stageAdvance";

        private static readonly object Gate = new object();
        // the orders each tab listed last, per server and tab ("beta|t-plotting"): an upload or a file is only for an
        // order the tab shows from that same server; emptied when the settings are saved
        private static readonly Dictionary<string, HashSet<string>> Listed = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, List<StageRow>> RowsOf = new Dictionary<string, List<StageRow>>(StringComparer.Ordinal);
        // the documents of an order, kept a minute per site
        private static readonly Dictionary<string, Tuple<DateTime, List<DocTypeFiles>>> Docs = new Dictionary<string, Tuple<DateTime, List<DocTypeFiles>>>(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan DocsFor = TimeSpan.FromSeconds(60);
        // the line items a Next call is out for ("site|row id"): a second press meanwhile sends nothing
        private static readonly HashSet<string> Moving = new HashSet<string>(StringComparer.Ordinal);
        // the document types seen in documents lists, per site, for the bucket picker
        private static readonly Dictionary<string, List<DocTypeFiles>> TypesSeen = new Dictionary<string, List<DocTypeFiles>>(StringComparer.OrdinalIgnoreCase);

        // Open works for documents, pictures and artwork only (as DeepCarve Files' Open); anything else is shown in its folder
        private static readonly HashSet<string> Opened = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic", ".svg",
            ".dxf", ".dwg", ".plt", ".eps", ".ai", ".cdr", ".cdt", ".cmx", ".psd", ".nc", ".tap", ".gcode",
            ".txt", ".csv", ".rtf", ".doc", ".docx", ".xls", ".xlsx", ".odt", ".ods"
        };

        public static async Task<object> RunAsync(string action, JObject payload, string droppedPath)
        {
            payload = payload ?? new JObject();
            switch (action)
            {
                case "getStageTabs":
                    return State(await LoadAsync().ConfigureAwait(false));
                case "setStageTabs":
                {
                    var saved = await Task.Run(() =>
                    {
                        var before = StageTabsSettings.Load().Server;
                        var s = StageTabsSettings.Save(payload["settings"]);
                        if (!string.Equals(before, s.Server, StringComparison.OrdinalIgnoreCase)) ProductionApi.ForgetSteps();
                        return s;
                    }).ConfigureAwait(false);
                    // the lists shown before were read with the old settings: an upload or a file needs a new list first
                    lock (Gate) { Listed.Clear(); RowsOf.Clear(); }
                    Log.Write("stage tabs: settings saved (" + saved.Tabs.Count + " tabs, " + saved.Server + ")");
                    return State(saved);
                }
                case "stageSteps":
                {
                    var session = await SessionForAsync(payload).ConfigureAwait(false);
                    var steps = await ProductionApi.GetStepsAsync(session, (bool?)payload["fresh"] ?? false).ConfigureAwait(false);
                    if (!steps.Ok) return Failed(steps.Code, steps.Error, session);
                    return new { ok = true, server = session.Profile.Key, steps = steps.Data.Select(s => new { id = s.Id, name = s.Name, requireSignoff = s.RequireSignoff }) };
                }
                case "stageDocTypes":
                    return await DocTypesAsync(await SessionForAsync(payload).ConfigureAwait(false)).ConfigureAwait(false);
                case "stageList":
                    return await ListAsync((string)payload["tabId"], (bool?)payload["fresh"] ?? false).ConfigureAwait(false);
                case "stageOpen":
                {
                    // no ConfigureAwait here: Windows opens the file from the caller's (UI) thread
                    var got = await FileAsync(payload);
                    var ext = Path.GetExtension(got.Item1);
                    if (Opened.Contains(ext)) Process.Start(new ProcessStartInfo(got.Item1) { UseShellExecute = true });
                    else Process.Start("explorer.exe", "/select,\"" + got.Item1 + "\"");
                    return new { ok = true, file = got.Item1, downloaded = got.Item2, renamed = got.Item3, shownInFolder = !Opened.Contains(ext) };
                }
                case "stageUpload":
                    return await UploadAsync(payload, droppedPath).ConfigureAwait(false);
                case "stageAdvance":
                {
                    var s = await LoadAsync().ConfigureAwait(false);
                    var session = AddonRuntime.Stages(s.Server);
                    var switched = Switched(payload, s);
                    if (switched != null) return Failed("switched", switched, session);
                    var tab = s.Tab((string)payload["tabId"]);
                    if (tab == null) return Failed("no-tab", "This stage tab is not in Settings any more.", session);
                    var key = KeyOf(s.Server, tab.Id);
                    StageRow row = null;
                    lock (Gate) if (RowsOf.TryGetValue(key, out var rows)) row = rows.FirstOrDefault(r => r.Id == (string)payload["lineItemId"]);
                    if (row == null) return Failed("error", "That line item is not in this tab's list any more. Press Refresh.", session);
                    // the page asked about the row it shows: when the list read since has another version of it, nothing is sent
                    if (!string.IsNullOrWhiteSpace(row.Version) && !SameVersion(payload["version"], row.Version)) return Failed("conflict", ProductionParse.AdvanceConflict, session);
                    var moving = session.Site + "|" + row.Id;
                    lock (Gate) if (!Moving.Add(moving)) return Failed("busy", row.LineItem + " is being moved already.", session);
                    try
                    {
                        // LoadAsync above left the caller's thread: the call never runs on CorelDRAW's UI thread
                        var res = await ProductionApi.AdvanceAsync(session, row).ConfigureAwait(false);
                        if (!res.Ok) return Failed(res.Code, res.Error, session);
                        // moved: it is not this tab's row any more (a second Next needs a new list)
                        lock (Gate) if (RowsOf.TryGetValue(key, out var now)) RowsOf[key] = now.Where(r => r.Id != row.Id).ToList();
                        return new { ok = true, lineItem = row.LineItem };
                    }
                    finally { lock (Gate) Moving.Remove(moving); }
                }
                case "stageSignIn":
                {
                    var session = await SessionForAsync(payload).ConfigureAwait(false);
                    bool signedIn = await session.SignInAsync().ConfigureAwait(false);     // the window is shown on the UI thread by the session
                    if (signedIn) ProductionApi.ForgetSteps();
                    return new { ok = signedIn, cancelled = !signedIn, server = session.Profile.Key, site = session.Site, signedIn = session.IsSignedIn };
                }
                case "stageSignOut":
                {
                    var session = await SessionForAsync(payload).ConfigureAwait(false);
                    // production's sign-out is the one of Settings > DeepCarve account; here only beta's is offered
                    if (session.Profile.IsProduction) return Failed("error", "Sign out of DeepCarve in Settings > DeepCarve account.", session);
                    await session.SignOutAsync().ConfigureAwait(false);
                    return new { ok = true, server = session.Profile.Key, site = session.Site, signedIn = session.IsSignedIn };
                }
                default:
                    return new { error = "Unknown action '" + action + "'" };
            }
        }

        // ---- the file a stage tab drags out (the bridges' dragOut, kind "stagefile") ---------------------------

        /// <summary>The local file for { server, tabId, order, bucket, fileId }, downloaded first when needed: (path, downloaded,
        /// renamed: a copy there that is not DeepCarve's was kept and the download has another name).</summary>
        public static async Task<Tuple<string, bool, bool>> FileAsync(JObject payload)
        {
            var s = await LoadAsync().ConfigureAwait(false);
            var session = AddonRuntime.Stages(s.Server);
            var switched = Switched(payload, s);
            if (switched != null) throw new InvalidOperationException(switched);
            var tab = s.Tab((string)payload["tabId"]) ?? throw new InvalidOperationException("That stage tab is not in Settings any more.");
            var order = (string)payload["order"];
            if (!Shows(s.Server, tab.Id, order)) throw new InvalidOperationException("Order " + order + " is not in this tab's list any more. Press Refresh.");
            var bucket = (string)payload["bucket"];
            if (!tab.Buckets.Any(b => string.Equals(b.Name, bucket, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("That bucket is not one of this tab's any more. Press Refresh.");
            var fileId = (string)payload["fileId"];
            var docs = await DocumentsAsync(session, order, false).ConfigureAwait(false);
            if (!docs.Ok) throw new InvalidOperationException(docs.Error);
            var type = docs.Data.FirstOrDefault(t => string.Equals(t.Name, bucket, StringComparison.OrdinalIgnoreCase));
            var file = type?.Files.FirstOrDefault(f => f.Id == fileId);
            if (file == null)
            {
                docs = await DocumentsAsync(session, order, true).ConfigureAwait(false);           // it may have been replaced meanwhile
                if (!docs.Ok) throw new InvalidOperationException(docs.Error);
                type = docs.Data.FirstOrDefault(t => string.Equals(t.Name, bucket, StringComparison.OrdinalIgnoreCase));
                file = type?.Files.FirstOrDefault(f => f.Id == fileId);
            }
            if (file == null) throw new InvalidOperationException("That file is no longer in the order's " + bucket + ". Press Refresh.");
            var address = ProductionParse.FileAddress(session.ApiHost, order, file);
            if (address == null) throw new InvalidOperationException("DeepCarve gave no address for " + file.Name + ", so it cannot be downloaded here. Open the order in DeepCarve.");
            var dest = LocalFiles.StageFile(order, type.Name, file.Name);
            DateTime? changed = null;
            if (DateTimeOffset.TryParse(file.CreatedAt ?? "", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var at)) changed = at.UtcDateTime;
            var got = await LocalFiles.DownloadAuthedAsync(session, address, dest, file.Size, changed).ConfigureAwait(false);
            return Tuple.Create(got.Item1, got.Item2, !string.Equals(got.Item1, dest, StringComparison.OrdinalIgnoreCase));
        }

        // ---- the list ------------------------------------------------------------------------------------

        private static async Task<object> ListAsync(string tabId, bool fresh)
        {
            var s = await LoadAsync().ConfigureAwait(false);
            var session = AddonRuntime.Stages(s.Server);
            var tab = s.Tab(tabId);
            if (tab == null) return Failed("no-tab", "This stage tab is not in Settings any more.", session);
            var steps = await ProductionApi.GetStepsAsync(session, fresh).ConfigureAwait(false);
            if (!steps.Ok) return Failed(steps.Code, steps.Error, session);
            var step = StageTabsSettings.MatchStep(tab, steps.Data, s.Server, out bool idChanged);
            if (step == null)
                return Failed("no-step", "The step \"" + (tab.StepName ?? "(none chosen)") + "\" is not on " + session.Profile.Label + " (" + session.Site + "). Choose its step in Settings > Stage tabs.", session);
            if (idChanged) StageTabsSettings.KeepStepId(tab.Id, tab.StepName, s.Server, step.Id);
            var stage = await ProductionApi.GetStageAsync(session, step.Id, default, ProductionApi.MaxPages, step.Kind).ConfigureAwait(false);
            if (!stage.Ok) return Failed(stage.Code, stage.Error, session);
            var rows = stage.Data;
            lock (Gate)
            {
                Listed[KeyOf(s.Server, tab.Id)] = new HashSet<string>(rows.Select(r => r.Order), StringComparer.OrdinalIgnoreCase);
                RowsOf[KeyOf(s.Server, tab.Id)] = rows;
            }

            // the documents of each order (4 at a time, kept a minute), only when the tab has buckets
            var byOrder = new Dictionary<string, ProductionResult<List<DocTypeFiles>>>(StringComparer.OrdinalIgnoreCase);
            if (tab.Buckets.Count > 0)
            {
                var orders = rows.Select(r => r.Order).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                using (var four = new SemaphoreSlim(4))
                {
                    var work = orders.Select(async o =>
                    {
                        await four.WaitAsync().ConfigureAwait(false);
                        try { var d = await DocumentsAsync(session, o, fresh).ConfigureAwait(false); lock (byOrder) byOrder[o] = d; }
                        finally { four.Release(); }
                    }).ToList();
                    await Task.WhenAll(work).ConfigureAwait(false);
                }
            }

            var outRows = rows.Select(r =>
            {
                ProductionResult<List<DocTypeFiles>> d = null;
                if (tab.Buckets.Count > 0) byOrder.TryGetValue(r.Order, out d);
                // a list, not a map: the bridges' camelCase settings would change the bucket names used as keys
                var files = new List<object>();
                var missing = new List<string>();
                if (d != null && d.Ok)
                    foreach (var pair in StageTabsSettings.MatchBuckets(tab.Buckets, d.Data.Select(t => new StageTabsSettings.DocType { Id = t.Id, Name = t.Name, Key = t.Key, Category = t.Category }).ToList()))
                    {
                        var type = pair.Value == null ? null : d.Data.FirstOrDefault(t => t.Name == pair.Value.Name && t.Id == pair.Value.Id);
                        if (type == null) { missing.Add(pair.Key.Name); continue; }
                        files.Add(new { bucket = pair.Key.Name, files = type.Files.Select(f => new { id = f.Id, name = f.Name, size = f.Size, createdAt = f.CreatedAt, url = f.Url != null }).ToList() });
                    }
                return new
                {
                    id = r.Id, version = r.Version, lineItem = r.LineItem, order = r.Order, family = r.Family, color = r.Color, type = r.Type,
                    org = r.Org, blocked = r.Blocked, days = r.Days, daysFrom = r.DaysFrom,
                    files, missing, docsError = d != null && !d.Ok ? d.Error : null
                };
            }).ToList();
            return new
            {
                ok = true,
                server = session.Profile.Key, site = session.Site, label = session.Profile.Label,
                tab = new { id = tab.Id, name = tab.Name, buckets = tab.Buckets.Select(b => new { name = b.Name, key = b.Key }) },
                step = new { id = step.Id, name = step.Name, requireSignoff = step.RequireSignoff },
                // no next step: each line item's workflow decides it, DeepCarve's advance call moves it there
                canAdvance = ProductionApi.CanAdvance,
                advanceNote = (string)null,
                rows = outRows,
                note = stage.Note,
                at = DateTime.UtcNow.ToString("o")
            };
        }

        // ---- the bucket picker: the document types DeepCarve has ---------------------------------------------------

        private static async Task<object> DocTypesAsync(DeepCarveSession session)
        {
            List<DocTypeFiles> types;
            lock (Gate) TypesSeen.TryGetValue(session.Site, out types);
            if (types == null)
            {
                // the documents list of one order at any step: every order has the same types
                var steps = await ProductionApi.GetStepsAsync(session).ConfigureAwait(false);
                if (!steps.Ok) return Failed(steps.Code, steps.Error, session);
                // owner test 2026-12-10: one step that could not be read (Ready to Start answered 404) must not hide the
                // list: the next step is tried, and the next order when one order's documents cannot be read
                object failed = null;
                foreach (var step in steps.Data)
                {
                    var stage = await ProductionApi.GetStageAsync(session, step.Id, default, 1, step.Kind).ConfigureAwait(false);
                    if (!stage.Ok) { failed = failed ?? Failed(stage.Code, stage.Error, session); continue; }
                    foreach (var order in stage.Data.Select(r => r.Order).Where(o => !string.IsNullOrWhiteSpace(o)).Distinct().Take(3))
                    {
                        var docs = await DocumentsAsync(session, order, false).ConfigureAwait(false);
                        if (!docs.Ok) { failed = failed ?? Failed(docs.Code, docs.Error, session); continue; }
                        lock (Gate) TypesSeen.TryGetValue(session.Site, out types);
                        if (types != null && types.Count > 0) break;
                        types = null;
                    }
                    if (types != null) break;
                }
                if (types == null && failed != null) return failed;
            }
            if (types == null) return Failed("no-orders", "No line item is at any step yet, so DeepCarve's document types cannot be read. They are listed here once an order is in production.", session);
            var groups = types.GroupBy(t => t.Category ?? "Other")
                .Select(g => new { category = g.Key, types = g.Select(t => new { name = t.Name, key = t.Key }).ToList() }).ToList();
            return new { ok = true, server = session.Profile.Key, groups };
        }

        private static async Task<ProductionResult<List<DocTypeFiles>>> DocumentsAsync(DeepCarveSession session, string order, bool fresh)
        {
            var key = session.Site + "|" + order;
            lock (Gate)
                if (!fresh && Docs.TryGetValue(key, out var kept) && DateTime.UtcNow - kept.Item1 < DocsFor)
                    return ProductionResult<List<DocTypeFiles>>.Good(kept.Item2);
            var res = await ProductionApi.GetDocumentsAsync(session, order).ConfigureAwait(false);
            if (res.Ok)
                lock (Gate)
                {
                    Docs[key] = Tuple.Create(DateTime.UtcNow, res.Data);
                    if (Docs.Count > 400)
                        foreach (var old in Docs.Where(p => DateTime.UtcNow - p.Value.Item1 > DocsFor).Select(p => p.Key).ToList()) Docs.Remove(old);
                    if (res.Data.Count > 0)
                    {
                        // the types every order has, without their files, for the bucket picker
                        var seen = TypesSeen.TryGetValue(session.Site, out var t) ? t : (TypesSeen[session.Site] = new List<DocTypeFiles>());
                        foreach (var d in res.Data)
                            if (!seen.Any(x => string.Equals(x.Name, d.Name, StringComparison.OrdinalIgnoreCase)))
                                seen.Add(new DocTypeFiles { Name = d.Name, Key = d.Key, Category = d.Category });
                    }
                }
            return res;
        }

        // ---- a file dropped on a line item --------------------------------------------------------------------------

        private static async Task<object> UploadAsync(JObject payload, string droppedPath)
        {
            var s = await LoadAsync().ConfigureAwait(false);
            var session = AddonRuntime.Stages(s.Server);
            var switched = Switched(payload, s);
            if (switched != null) return Failed("switched", switched, session);
            var tab = s.Tab((string)payload["tabId"]);
            if (tab == null) return Failed("no-tab", "This stage tab is not in Settings any more.", session);
            var order = (string)payload["order"];
            if (!Shows(s.Server, tab.Id, order)) return Failed("error", "Order " + order + " is not in this tab's list any more. Press Refresh.", session);
            var bucket = tab.Buckets.FirstOrDefault(b => string.Equals(b.Name, (string)payload["bucket"], StringComparison.OrdinalIgnoreCase));
            if (bucket == null) return Failed("error", "Choose one of this tab's buckets for the file.", session);
            if (string.IsNullOrEmpty(droppedPath)) return Failed("no-file", "Drag a file from a Windows folder (or the desktop) onto the line item.", session);
            if (Directory.Exists(droppedPath)) return Failed("no-file", "Drag a file, not a folder.", session);
            var docs = await DocumentsAsync(session, order, true).ConfigureAwait(false);
            if (!docs.Ok) return Failed(docs.Code, docs.Error, session);
            var pair = StageTabsSettings.MatchBuckets(new[] { bucket }, docs.Data.Select(t => new StageTabsSettings.DocType { Id = t.Id, Name = t.Name, Key = t.Key, Category = t.Category }).ToList()).First();
            if (pair.Value == null || !int.TryParse(pair.Value.Id, out var typeId))
                return Failed("refused", "Order " + order + " has no \"" + bucket.Name + "\" in its documents on " + session.Site + ".", session);
            var up = await ProductionApi.UploadAsync(session, order, typeId, bucket.Name, droppedPath).ConfigureAwait(false);
            lock (Gate) Docs.Remove(session.Site + "|" + order);            // the next list shows the new file
            if (!up.Ok) return Failed(up.Code, up.Error, session);
            return new { ok = true, message = "Added " + Path.GetFileName(droppedPath) + " to " + bucket.Name + " of order " + order + " on " + session.Site + "." };
        }

        // ---- helpers -----------------------------------------------------------------------------------------

        private static string KeyOf(string server, string tabId) => (server ?? "") + "|" + (tabId ?? "");

        /// <summary>Whether the version the page sent with Next is the one of the row listed last (as text: 3 and "3" are the same).</summary>
        internal static bool SameVersion(JToken sent, string listed)
        {
            if (sent == null || sent.Type == JTokenType.Null || string.IsNullOrWhiteSpace(listed)) return false;
            return string.Equals(sent.ToString().Trim(), listed.Trim(), StringComparison.Ordinal);
        }

        private static bool Shows(string server, string tabId, string order)
        {
            if (string.IsNullOrWhiteSpace(order)) return false;
            lock (Gate) return Listed.TryGetValue(KeyOf(server, tabId), out var set) && set.Contains(order);
        }

        /// <summary>Why an action on a shown list is refused because Settings now names another server (or the page did
        /// not say which server its list came from); null when it is the same server.</summary>
        internal static string Switched(JObject payload, StageTabsSettings s)
        {
            var shown = (string)payload?["server"];
            if (string.IsNullOrWhiteSpace(shown)) return "This list does not say which DeepCarve it came from. Press Refresh.";
            var now = SiteProfile.Of(s.Server);
            if (SiteProfile.Of(shown) == now) return null;
            return "The stage tabs were switched to " + now.Label + " (" + now.Site + ") in Settings. Nothing was done: press Refresh to see that list.";
        }

        /// <summary>The settings, read off the caller's thread (a disk read never holds up CorelDRAW).</summary>
        private static Task<StageTabsSettings> LoadAsync() => Task.Run(() => StageTabsSettings.Load());

        private static async Task<DeepCarveSession> SessionForAsync(JObject payload)
        {
            var server = (string)payload["server"];
            if (string.IsNullOrWhiteSpace(server)) server = (await LoadAsync().ConfigureAwait(false)).Server;
            return AddonRuntime.Stages(server);
        }

        private static object State(StageTabsSettings s)
        {
            var session = AddonRuntime.Stages(s.Server);
            return new
            {
                settings = s,
                loadProblem = s.LoadProblem,
                server = session.Profile.Key, site = session.Site, label = session.Profile.Label,
                signedIn = session.IsSignedIn, canAdvance = ProductionApi.CanAdvance,
                servers = new[] { SiteProfile.Production, SiteProfile.Beta }.Distinct().Select(p => new { key = p.Key, label = p.Label, site = p.Site })
            };
        }

        private static object Failed(string code, string error, DeepCarveSession session)
            => new { ok = false, code = code ?? "error", error = error ?? "Something went wrong.", server = session?.Profile.Key, site = session?.Site, label = session?.Profile.Label,
                     signedIn = session?.IsSignedIn ?? false };
    }
}
