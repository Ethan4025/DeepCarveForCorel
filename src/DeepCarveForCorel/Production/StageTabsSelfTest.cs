using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Production;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The self-test of the stage tabs (owner, 2026-12-09): the settings rules (StageTabsSettings), the answers of the
    /// production calls (ProductionParse, on samples shaped like beta's answers of 2026-12-09), the pages of a list, the Next
    /// body and the cookie rule of the beta sign-out. Text only: no network, no CorelDRAW; the settings file is written
    /// only in a temporary folder (the real stage-tabs.json is never touched). Run by tools\check-build.ps1.
    /// </summary>
    internal static class StageTabsSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            try
            {
                // ---- Migrate and Load: no file gives one Plotting tab with Cut File; a file there is read, not changed
                var m = StageTabsSettings.Migrate();
                Check(m.Tabs.Count == 1 && m.Tabs[0].Name == "Plotting" && m.Tabs[0].StepName == "Plotting" && m.Tabs[0].StepId == null, "migrate: one Plotting tab for the step Plotting");
                Check(m.Tabs[0].Buckets.Count == 1 && m.Tabs[0].Buckets[0].Name == "Cut File", "migrate: the Cut File bucket");
                Check(m.Server == "deepcarve" && m.RefreshSeconds == 60, "migrate: DeepCarve, every 60 s");
                var keepPath = StageTabsSettings.FilePath;
                var dir = Path.Combine(Path.GetTempPath(), "deepcarve-stagetabs-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    Directory.CreateDirectory(dir);
                    StageTabsSettings.FilePath = Path.Combine(dir, "stage-tabs.json");
                    var first = StageTabsSettings.Load();
                    Check(first.Tabs.Count == 1 && first.Tabs[0].Name == "Plotting" && File.Exists(StageTabsSettings.FilePath), "load: no file gives the Plotting tab, saved");
                    var mine = "{\"version\":1,\"server\":\"beta\",\"tabs\":[{\"id\":\"t-a\",\"name\":\"Etching\",\"stepId\":\"25\",\"stepName\":\"Etching\",\"buckets\":[{\"name\":\"Production Etching\"}]}]}";
                    File.WriteAllText(StageTabsSettings.FilePath, mine);
                    var read = StageTabsSettings.Load();
                    Check(read.Server == "beta" && read.Tabs.Count == 1 && read.Tabs[0].Name == "Etching", "load: an existing file is read");
                    Check(File.ReadAllText(StageTabsSettings.FilePath) == mine, "load: an existing file is not changed");
                    StageTabsSettings.KeepStepId("t-a", "Etching", "beta", "99");
                    var kept = StageTabsSettings.Load().Tabs[0];
                    Check(kept.StepId == "99" && kept.StepServer == "beta", "a step id found by name is kept, with its server");
                    StageTabsSettings.KeepStepId("t-a", "Plotting", "beta", "18");
                    Check(StageTabsSettings.Load().Tabs[0].StepId == "99", "a step id is not kept when the tab's step was changed meanwhile");
                    StageTabsSettings.KeepStepId("t-a", "Etching", "deepcarve", "5");
                    Check(StageTabsSettings.Load().Tabs[0].StepId == "99", "a step id is not kept when the server was changed meanwhile");
                    var before = File.ReadAllText(StageTabsSettings.FilePath);
                    bool refused = false;
                    try { StageTabsSettings.Save(null); } catch (InvalidOperationException) { refused = true; }
                    try { StageTabsSettings.Save(JObject.Parse("{\"server\":\"beta\"}")); refused = false; } catch (InvalidOperationException) { }
                    Check(refused && File.ReadAllText(StageTabsSettings.FilePath) == before, "save: no settings sent is refused, the file kept");
                    var switched = StageTabsSettings.Save(JObject.Parse("{\"server\":\"deepcarve\",\"tabs\":[{\"id\":\"t-a\",\"name\":\"Etching\",\"stepId\":\"99\",\"stepServer\":\"beta\",\"stepName\":\"Etching\"}]}"));
                    Check(switched.Tabs[0].StepId == null && switched.Tabs[0].StepName == "Etching", "save: a step id of the other server is dropped, the name kept");
                    Check(!Directory.GetFiles(dir).Any(f => f.Contains(".tmp")), "save: no temporary file left");
                    File.WriteAllText(StageTabsSettings.FilePath, "{ not json");
                    var broken = StageTabsSettings.Load();
                    Check(broken.Tabs.Count == 0 && broken.LoadProblem != null && File.ReadAllText(StageTabsSettings.FilePath + ".bad") == "{ not json", "load: an unreadable file is copied to .bad and said");
                    File.WriteAllText(StageTabsSettings.FilePath, mine);
                    var saved = StageTabsSettings.Save(JObject.Parse("{\"server\":\"nope\",\"tabs\":[{\"name\":\"  Milling \",\"buckets\":[\"Cut File\",\"cut file\",{\"name\":\"Designs Misc\",\"key\":\"designs_misc\"}]}]}"));
                    Check(saved.Server == "deepcarve" && saved.Tabs[0].Name == "Milling" && saved.Tabs[0].Buckets.Count == 2 && saved.Tabs[0].Buckets[1].Key == "designs_misc", "save: cleaned first");
                }
                finally
                {
                    StageTabsSettings.FilePath = keepPath;
                    try { Directory.Delete(dir, true); } catch { /* temp */ }
                }

                // ---- Normalize
                var n = StageTabsSettings.Normalize(JObject.Parse(
                    "{\"server\":\"BETA\",\"refreshSeconds\":3,\"tabs\":[{\"id\":\"t-1\",\"name\":\"A\"},{\"id\":\"t-1\",\"name\":\"B\"},{\"name\":\"\"},{\"id\":\"bad id!\",\"name\":\"C\"}," +
                    "{\"id\":\"t-4\",\"name\":\"" + new string('x', 60) + "\",\"buckets\":[" + string.Join(",", Enumerable.Range(0, 20).Select(i => "{\"name\":\"T" + i + "\"}")) + "]}]}"));
                Check(n.Server == "beta", "normalize: beta kept (case ignored)");
                Check(n.RefreshSeconds == StageTabsSettings.MinRefresh, "normalize: refresh at least 15 s");
                Check(n.Tabs.Count == 4, "normalize: a tab with no name is left out");
                Check(n.Tabs.Select(t => t.Id).Distinct().Count() == 4 && n.Tabs[0].Id == "t-1" && n.Tabs[1].Id != "t-1", "normalize: ids made unique");
                Check(n.Tabs[2].Id != "bad id!" && n.Tabs[2].Id.StartsWith("t-"), "normalize: an unsafe id is replaced");
                Check(n.Tabs[3].Name.Length == StageTabsSettings.MaxName && n.Tabs[3].Buckets.Count == StageTabsSettings.MaxBuckets, "normalize: name and buckets cut");
                Check(StageTabsSettings.Normalize(JObject.Parse("{\"server\":\"staging\"}")).Server == "deepcarve", "normalize: an unknown server is DeepCarve");
                Check(StageTabsSettings.Normalize(null).Tabs.Count == 0 && StageTabsSettings.Normalize(new JArray()).Server == "deepcarve", "normalize: no settings");

                // ---- MatchStep
                var steps = ProductionParse.ParseSteps(StepsSample);
                var byId = StageTabsSettings.MatchStep(new StageTab { StepId = "18", StepServer = "beta", StepName = "Old name" }, steps, "beta", out bool ch1);
                Check(byId != null && byId.Name == "Plotting" && !ch1, "match step: by id on its own server");
                var otherServer = StageTabsSettings.MatchStep(new StageTab { StepId = "18", StepServer = "beta", StepName = "Layout" }, steps, "deepcarve", out bool ch4);
                Check(otherServer != null && otherServer.Id == "19" && ch4, "match step: an id of the other server is not used, the name is");
                Check(StageTabsSettings.MatchStep(new StageTab { StepId = "18", StepServer = "beta", StepName = "Milling" }, steps, "deepcarve", out _) == null, "match step: the other server's id alone finds nothing");
                Check(StageTabsSettings.MatchStep(new StageTab { StepId = "18", StepName = "Milling" }, steps, "beta", out _) == null, "match step: an id with no server only with its name");
                var byName = StageTabsSettings.MatchStep(new StageTab { StepId = "7", StepServer = "beta", StepName = "plotting" }, steps, "beta", out bool ch2);
                Check(byName != null && byName.Id == "18" && ch2, "match step: by name when the id changed, case ignored");
                var noId = StageTabsSettings.MatchStep(new StageTab { StepName = "Plotting" }, steps, "deepcarve", out bool ch3);
                Check(noId != null && noId.Id == "18" && ch3, "match step: the migrated tab finds Plotting");
                Check(StageTabsSettings.MatchStep(new StageTab { StepId = "7", StepName = "Milling" }, steps, "beta", out _) == null, "match step: not found");

                // ---- MatchBuckets
                var types = new List<StageTabsSettings.DocType>
                {
                    new StageTabsSettings.DocType { Id = "4", Name = "Cut File" },
                    new StageTabsSettings.DocType { Id = "31", Name = "Production Etching", Key = "production_etching" },
                };
                var mb = StageTabsSettings.MatchBuckets(new List<StageBucket>
                {
                    new StageBucket { Name = "Etch files", Key = "production_etching" },
                    new StageBucket { Name = "cut file" },
                    new StageBucket { Name = "Map" },
                }, types);
                Check(mb[0].Value?.Id == "31", "match buckets: by key");
                Check(mb[1].Value?.Id == "4", "match buckets: by name, case ignored");
                Check(mb[2].Value == null, "match buckets: missing");

                // ---- ParseSteps (with a Kanban batching card)
                Check(steps.Count == 4 && steps[0].Name == "Ready to Start" && steps[1].Name == "Plotting" && steps[3].Name == "Etching", "steps: in display order, batching left out");
                Check(steps.First(s => s.Name == "Etching").RequireSignoff, "steps: requireSignoff read");
                var kanban = ProductionParse.ParseSteps("{\"data\":{\"cards\":[{\"kind\":\"batching\",\"step\":null,\"count\":2},{\"kind\":\"step\",\"step\":{\"id\":\"18\",\"name\":\"Plotting\",\"displayOrder\":2}}]}}");
                Check(kanban.Count == 1 && kanban[0].Id == "18", "steps: Kanban cards read, batching left out");
                Check(ProductionParse.ParseSteps("<html>Cannot GET</html>").Count == 0, "steps: not JSON gives none");

                // ---- the pages of a stage list
                var pg = ProductionParse.ParsePaging("{\"entries\":[],\"pagination\":{\"page\":1,\"limit\":20,\"total\":45,\"totalPages\":3}}");
                Check(pg.Total == 45 && pg.Pages == 3, "paging: total and pages read");
                Check(ProductionParse.ParsePaging("{\"entries\":[]}").Total == null && ProductionParse.ParsePaging("{\"meta\":{\"pagination\":{\"hasMore\":true}}}").HasMore == true, "paging: none, or has more");
                Check(ProductionApi.MorePages(pg, 1, 20, 20) && !ProductionApi.MorePages(pg, 3, 5, 45), "paging: a page of 20 of 45 goes on, the last page stops");
                Check(ProductionApi.MorePages(new ProductionParse.Paging(), 1, 20, 20) && !ProductionApi.MorePages(new ProductionParse.Paging(), 2, 0, 20), "paging: with no paging, on until an empty page");
                Check(!ProductionApi.MorePages(new ProductionParse.Paging { Total = 20 }, 1, 20, 20), "paging: stops at the total");

                // ---- a downloaded stage file changed on this PC is never written over
                Check(Proofs.LocalFiles.Numbered(@"C:\x\cut.cdr", 2) == @"C:\x\cut (2).cdr" && Proofs.LocalFiles.Numbered(@"C:\x\cut", 3) == @"C:\x\cut (3)", "a stage file's other names");

                // ---- ParseStageRow
                var now = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
                var rows = ProductionParse.ParseStage(StageSample, now);
                Check(rows.Count == 2, "stage: two line items (one without a number left out)");
                var r = rows[0];
                Check(r.LineItem == "2189-26-0002-2" && r.Order == "2189-26-0002" && r.Version == "3" && r.Id == "501", "stage: line item, order, version");
                Check(r.Type == "Upright 24 × 6 × 36.5 in", "stage: type and size (" + r.Type + ")");
                Check(r.Org == "Smith Memorials" && r.Family == "JONES" && r.Color == "Georgia Gray", "stage: organization, family, colour");
                Check(!r.Blocked && r.Days == 3 && r.DaysFrom == "at this step", "stage: days at this step (" + r.Days + ")");
                Check(rows[1].Blocked && rows[1].Order == "2188-26-0009" && rows[1].Days == 1 && rows[1].DaysFrom == "since the last change" && rows[1].Type == "Base", "stage: blocked, order from the line item, days since the change");
                Check(ProductionParse.SizeText(JObject.Parse("{\"length\":0}")) == null, "size: none");

                // ---- ParseDocTypes
                var docs = ProductionParse.ParseDocTypes(DocsSample);
                var cut = docs.FirstOrDefault(d => d.Name == "Cut File");
                Check(docs.Count == 4 && cut != null && cut.Category == "Designs" && cut.Id == "4", "documents: types read");
                Check(cut != null && cut.Files.Count == 2 && cut.Files[0].Name == "stone.dxf" && cut.Files[0].Url == "https://files.example.test/a/stone.dxf" && cut.Files[0].Size == 2048, "documents: files[] read");
                Check(cut != null && cut.Files[1].Name == "panel 2.plt" && cut.Files[1].Id == "f2", "documents: a file name from its address");
                var proof = docs.FirstOrDefault(d => d.Name == "Design Proof");
                Check(proof != null && proof.Files.Count == 0, "documents: no files[] gives none");
                var ack = docs.FirstOrDefault(d => d.Name == "Order Acknowledgement");
                Check(ack != null && ack.Key == "order_acknowledgement" && ack.Files.Count == 2 && ack.Files.All(x => x.Source == "generated"), "documents: a generated type's versions are its files");
                // seen on beta 2026-12-10: a file has no address of its own; its bytes are at .../documents/{source}/{id}/content
                Check(cut != null && cut.Files[0].Source == "uploaded" && ProductionParse.FileAddress("https://api.example.test", "A-1", cut.Files[0]) == "https://files.example.test/a/stone.dxf", "documents: a file's own address is used");
                Check(ack != null && ProductionParse.FileAddress("https://api.example.test/", "0007-26-0052", ack.Files[1]) == "https://api.example.test/api/order-detail/0007-26-0052/documents/generated/v0/content", "documents: the address of a file without one");
                Check(ProductionParse.FileAddress("https://api.example.test", "A-1", new DocFile { Id = "7" }) == null && ProductionParse.FileAddress(null, "A-1", new DocFile { Id = "7", Source = "uploaded" }) == null, "documents: no source or no site gives no address");

                // ---- the Next body and the answers
                var body = ProductionParse.BuildAdvanceBody(r);
                Check(body != null && body.ToString(Newtonsoft.Json.Formatting.None) == "{\"version\":3}", "next body: only the version, as a number (no step, no holdMinutes)");
                Check(ProductionParse.AdvancePath(r) == "/api/production/execution/501/next", "next address: the entry's id");
                Check(r.EntryId == "501" && r.OrderLineItemId == "77" && rows[1].EntryId == "502", "stage: the entry's id is kept apart from the order line item's");
                Check(ProductionParse.AdvancePath(new StageRow { EntryId = "a/b 1?", Id = "x" }) == "/api/production/execution/a%2Fb%201%3F/next", "next address: the id is escaped");
                var bare = ProductionParse.ParseStageRow(JObject.Parse("{\"lineItemNumber\":\"2188-26-0009-3\",\"version\":2}"), now);
                Check(bare.Id == "2188-26-0009-3" && bare.EntryId == null && ProductionParse.AdvancePath(bare) == null, "next address: none without the entry's id (the line item number is never sent)");
                Check(ProductionParse.AdvancePath(null) == null && ProductionParse.BuildAdvanceBody(null) == null, "next: no row, nothing to send");
                Check(ProductionParse.BuildAdvanceBody(new StageRow { EntryId = "1" }) == null && ProductionParse.BuildAdvanceBody(new StageRow { EntryId = "1", Version = "abc" }) == null
                      && ProductionParse.BuildAdvanceBody(new StageRow { EntryId = "1", Version = "-1" }) == null, "next body: none without a whole-number version");
                Check((long)ProductionParse.BuildAdvanceBody(new StageRow { Version = " 12 " })["version"] == 12, "next body: the version read as a number");
                // conflicts: a 409, or a version error under another status
                const string conflictBody = "{\"status\":409,\"code\":\"VERSION_CONFLICT\",\"error\":\"Changed by someone else\",\"requestId\":\"rq-1\"}";
                Check(ProductionParse.IsAdvanceConflict(409, conflictBody) && ProductionParse.IsAdvanceConflict(409, null) && ProductionParse.IsAdvanceConflict(412, "{}"), "next: a 409 or 412 is a conflict");
                Check(ProductionParse.IsAdvanceConflict(400, "{\"code\":\"STALE_VERSION\",\"message\":\"x\"}") && ProductionParse.IsAdvanceConflict(422, "{\"code\":\"version_mismatch\"}"), "next: a version error is a conflict");
                Check(!ProductionParse.IsAdvanceConflict(400, "{\"code\":\"SIGNOFF_REQUIRED\"}") && !ProductionParse.IsAdvanceConflict(403, "") && !ProductionParse.IsAdvanceConflict(500, "<html>"), "next: other refusals are not conflicts");
                var c1 = ProductionParse.AdvanceRefusal(409, conflictBody, "2189-26-0002-2", "kanban.example.test");
                Check(c1.Item1 == "conflict" && c1.Item2 == "This item was changed by someone else. The list was refreshed; try again.", "next: the words for a conflict");
                var c2 = ProductionParse.AdvanceRefusal(422, "{\"status\":422,\"code\":\"SIGNOFF_REQUIRED\",\"message\":\"This step requires sign-off.\"}", "2189-26-0002-2", "kanban.example.test");
                Check(c2.Item1 == "refused" && c2.Item2 == "DeepCarve did not move 2189-26-0002-2 (422): This step requires sign-off. Move it on the Kanban in DeepCarve (kanban.example.test).", "next: a refusal shows what DeepCarve said and points to the Kanban (" + c2.Item2 + ")");
                var c3 = ProductionParse.AdvanceRefusal(400, "{\"code\":\"BLOCKED\",\"errors\":[{\"message\":\"Line item has an open blocker\"}]}", "A-1", null);
                Check(c3.Item1 == "refused" && c3.Item2 == "DeepCarve did not move A-1 (400): Line item has an open blocker. Move it on the Kanban in DeepCarve.", "next: the first of errors[] when there is no message (" + c3.Item2 + ")");
                var c4 = ProductionParse.AdvanceRefusal(500, "<html>oops</html>", null, "kanban.example.test");
                Check(c4.Item1 == "refused" && c4.Item2 == "DeepCarve did not move this line item (500). Move it on the Kanban in DeepCarve (kanban.example.test).", "next: a refusal with no words");
                Check(ProductionParse.AdvanceMessage("{\"details\":\"QA pass needed\"}") == "QA pass needed" && ProductionParse.AdvanceMessage("{\"errors\":[\"Needs QA\"]}") == "Needs QA" && ProductionParse.AdvanceMessage("{}") == null, "next: details and errors read");
                Check(StageBridge.SameVersion(new JValue(3), "3") && StageBridge.SameVersion(new JValue("3"), " 3 ") && !StageBridge.SameVersion(new JValue(2), "3") && !StageBridge.SameVersion(null, "3") && !StageBridge.SameVersion(new JValue(3), null), "next: only the version the page showed");
                Check(StageBridge.Locked("stageAdvance") && StageBridge.Locked("stageUpload") && !StageBridge.Locked("stageList"), "Next and uploads need the subscription");
                Check(StageBridge.Switched(JObject.Parse("{\"server\":\"beta\"}"), new StageTabsSettings { Server = "deepcarve" }) != null && StageBridge.Switched(new JObject(), new StageTabsSettings { Server = "beta" }) != null
                      && StageBridge.Switched(JObject.Parse("{\"server\":\"beta\"}"), new StageTabsSettings { Server = "beta" }) == null, "Next is refused when Settings names another site than the list");
                Check(ProductionParse.Problem(404, "<!DOCTYPE html><pre>Cannot GET /api/production/steps</pre>").Code == "no-kanban", "404 Cannot GET is no Kanban");
                var p409 = ProductionParse.Problem(409, "{\"code\":\"VERSION_CONFLICT\",\"error\":\"Changed by someone else\",\"requestId\":\"rq-1\"}");
                Check(p409.Code == "VERSION_CONFLICT" && p409.RequestId == "rq-1" && p409.Error == "Changed by someone else", "an answer's code, error and request id");
                Check(ProductionApi.CanAdvance, "Next is on (2026-12-10)");

#if DEEPCARVE_PINNED_HOSTS
                // ---- a build pinned to deepcarve.online (src\Directory.Build.props): no beta site, "beta" is production
                Check(SiteProfile.Beta == SiteProfile.Production && SiteProfile.Of("beta") == SiteProfile.Production && SiteProfile.Of("beta").IsProduction,
                      "a pinned build has no beta site");
                Check(SiteProfile.Production.ApiHost == "https://api.deepcarve.online" && SiteProfile.Production.Web == "https://deepcarve.online", "API hosts");
#else
                // ---- the beta sign-out keeps production's cookies
                Check(!SiteProfile.Beta.OwnsCookie(".deepcarve.online") && !SiteProfile.Beta.OwnsCookie("deepcarve.online"), "beta does not own production's cookies");
                Check(SiteProfile.Beta.OwnsCookie("beta.deepcarve.online") && SiteProfile.Beta.OwnsCookie(".beta.deepcarve.online"), "beta owns its own cookies");
                Check(SiteProfile.Production.OwnsCookie(".deepcarve.online") && SiteProfile.Production.OwnsCookie("deepcarve.online"), "production keeps every cookie it is given");
                Check(SiteProfile.Of("beta") == SiteProfile.Beta && SiteProfile.Of("x") == SiteProfile.Production && SiteProfile.Of(null) == SiteProfile.Production, "site by key");
                Check(SiteProfile.Production.ApiHost == "https://api.deepcarve.online" && SiteProfile.Beta.ApiHost == "https://api-beta.deepcarve.online", "API hosts");
#endif

                // ---- where a stage file is kept
                Check(Proofs.LocalFiles.SafeFileName("a/b:c.dxf", "f") == "a_b_c.dxf" && Proofs.LocalFiles.SafeFileName("...", "f") == "f" && Proofs.LocalFiles.SafeFileName(new string('n', 200) + ".dxf", "f").EndsWith(".dxf"), "safe file names");
            }
            catch (Exception ex) { fails.Add("stopped: " + ex.GetType().Name + ": " + ex.Message); }
            return fails;
        }

        private const string StepsSample = @"{""entries"":[
  {""id"":""25"",""kind"":""step"",""name"":""Etching"",""requireSignoff"":true,""displayOrder"":9},
  {""id"":""17"",""kind"":""rts"",""isAnchor"":true,""name"":""Ready to Start"",""displayOrder"":0,""defaultTime"":{""v"":1,""u"":""d""}},
  {""id"":""b"",""kind"":""batching"",""name"":""Batching""},
  {""id"":""19"",""kind"":""step"",""name"":""Layout"",""displayOrder"":2},
  {""id"":""18"",""kind"":""step"",""name"":""Plotting"",""displayOrder"":1},
  {""kind"":""step"",""name"":""No id""}
], ""pagination"":{""page"":1}}";

        private const string StageSample = @"{""step"":{""id"":""18"",""kind"":""step"",""name"":""Plotting""},""facets"":{},""entries"":[
  {""id"":""501"",""version"":3,""lineItemNumber"":""2189-26-0002-2"",""orderNumber"":""2189-26-0002"",""orderLineItemId"":""77"",""familyName"":""JONES"",
   ""organization"":{""id"":""9"",""name"":""Smith Memorials""},""itemType"":{""id"":""2"",""name"":""Upright""},""dimensions"":{""length"":24,""width"":6,""height"":36.5},
   ""stoneColor"":""Georgia Gray"",""finishings"":[],""services"":[],""state"":""in_production"",""currentStepId"":""18"",""blockers"":[],""enteredStepAt"":""2026-12-06T09:00:00Z""},
  {""id"":""502"",""version"":1,""lineItemNumber"":""2188-26-0009-1"",""familyName"":""SMITH"",""itemType"":{""name"":""Base""},""dimensions"":{},
   ""blockers"":[{""reason"":""waiting""}],""updatedAt"":""2026-12-08T06:00:00Z""},
  {""id"":""503"",""familyName"":""NO NUMBER""}
]}";

        private const string DocsSample = @"{""documents"":{""groups"":[
  {""category"":""Order"",""types"":[{""id"":11,""name"":""Order Acknowledgement"",""key"":""order_acknowledgement"",""generated"":true,""files"":[],
     ""versions"":[{""id"":""v1"",""url"":""https://files.example.test/ack.pdf"",""createdAt"":""2026-12-01T00:00:00Z""},{""id"":""v0""}]}]},
  {""category"":""Designs"",""types"":[
     {""id"":20,""name"":""Design Proof"",""key"":null,""multiple"":true},
     {""id"":4,""name"":""Cut File"",""files"":[{""id"":""f1"",""name"":""stone.dxf"",""url"":""https://files.example.test/a/stone.dxf"",""size"":2048,""createdAt"":""2026-12-08T10:00:00Z""},
                                          {""id"":""f2"",""url"":""https://files.example.test/b/panel%202.plt""}]},
     {""name"":""""}]},
  {""category"":""Production"",""types"":[{""id"":31,""name"":""Production Etching"",""key"":""production_etching"",""files"":[{""id"":""x""}]}]}
]}}";
    }
}
