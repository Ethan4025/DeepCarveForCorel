using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Production;

namespace DeepCarve.Corel.Connection
{
    /// <summary>The answer of one production call: the data, or why there is none (code and plain words).</summary>
    public sealed class ProductionResult<T>
    {
        public bool Ok { get; set; }
        public int Status { get; set; }
        /// <summary>signed-out, no-kanban, no-order, network, timeout, not-available, refused, error</summary>
        public string Code { get; set; }
        public string Error { get; set; }
        public string RequestId { get; set; }
        public T Data { get; set; }
        /// <summary>Plain words to show with good data (a list cut short).</summary>
        public string Note { get; set; }

        public static ProductionResult<T> Good(T data) => new ProductionResult<T> { Ok = true, Status = 200, Data = data };
        public static ProductionResult<T> Fail(string code, string error, int status = 0, string requestId = null)
            => new ProductionResult<T> { Ok = false, Code = code, Error = error, Status = status, RequestId = requestId };
    }

    /// <summary>
    /// DeepCarve's production Kanban calls for the stage tabs (owner, 2026-12-09), against the site of the session given
    /// (production, or DeepCarve beta: production has no Kanban yet). Only reads, the upload of a dropped file and the
    /// Next call (not known yet: <see cref="AdvanceAsync"/> answers "not-available"). Every call goes through
    /// <see cref="DeepCarveSession.SendApiAsync"/> (bearer token in memory only; never logged). Never throws for a
    /// refusal or a network fault.
    /// </summary>
    public static class ProductionApi
    {
        public const int PageSize = 50, MaxPages = 50;
        private static readonly TimeSpan StepsFor = TimeSpan.FromMinutes(5);
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Tuple<DateTime, List<StageTabsSettings.Step>>> StepsKept =
            new Dictionary<string, Tuple<DateTime, List<StageTabsSettings.Step>>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The steps of the production Kanban, in their order; kept 5 minutes per site unless <paramref name="fresh"/>.</summary>
        public static async Task<ProductionResult<List<StageTabsSettings.Step>>> GetStepsAsync(DeepCarveSession session, bool fresh = false, CancellationToken ct = default)
        {
            lock (Gate)
                if (!fresh && StepsKept.TryGetValue(session.Site, out var kept) && DateTime.UtcNow - kept.Item1 < StepsFor)
                    return ProductionResult<List<StageTabsSettings.Step>>.Good(kept.Item2);
            var res = await GetAsync(session, "/api/production/steps", ct).ConfigureAwait(false);
            if (!res.Ok) return Carry<List<StageTabsSettings.Step>>(res, session);
            var steps = ProductionParse.ParseSteps(res.Data);
            lock (Gate) StepsKept[session.Site] = Tuple.Create(DateTime.UtcNow, steps);
            return ProductionResult<List<StageTabsSettings.Step>>.Good(steps);
        }

        /// <summary>
        /// Every line item at one step: GET /api/production/stages/{step}?page=N&amp;limit=50, page after page. It stops when
        /// the answer's pagination says it was the last page (pages, total or hasMore), else on a page with nothing new: a
        /// site that gives fewer than 50 a page (beta's own page asks for 20) is still read to the end. At most
        /// <see cref="MaxPages"/> pages; when there may be more, <see cref="ProductionResult{T}.Note"/> says so.
        /// </summary>
        public static async Task<ProductionResult<List<StageRow>>> GetStageAsync(DeepCarveSession session, string stepId, CancellationToken ct = default, int maxPages = MaxPages)
        {
            var rows = new List<StageRow>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            bool more = true;
            for (int page = 1; page <= maxPages && more; page++)
            {
                var res = await GetAsync(session, "/api/production/stages/" + Uri.EscapeDataString(stepId ?? "") + "?page=" + page + "&limit=" + PageSize, ct).ConfigureAwait(false);
                if (!res.Ok) return Carry<List<StageRow>>(res, session);
                var got = ProductionParse.ParseStage(res.Data, DateTime.UtcNow);
                int added = 0;
                foreach (var r in got) if (seen.Add(r.Id)) { rows.Add(r); added++; }
                more = MorePages(ProductionParse.ParsePaging(res.Data), page, added, rows.Count);
            }
            var done = ProductionResult<List<StageRow>>.Good(rows);
            if (more) done.Note = "Only the first " + rows.Count + " line items at this step are shown.";
            return done;
        }

        /// <summary>Whether to read the page after <paramref name="page"/>: by the answer's pagination when it has one; else
        /// while the page brought line items not seen before.</summary>
        public static bool MorePages(ProductionParse.Paging p, int page, int added, int total)
        {
            if (added == 0) return false;                                   // an empty page, or the same page again
            if (p?.Pages != null) return page < p.Pages.Value;
            if (p?.Total != null) return total < p.Total.Value;
            if (p?.HasMore != null) return p.HasMore.Value;
            return true;
        }

        /// <summary>The order's document types with their files: GET /api/order-detail/{order}/documents.</summary>
        public static async Task<ProductionResult<List<DocTypeFiles>>> GetDocumentsAsync(DeepCarveSession session, string order, CancellationToken ct = default)
        {
            var res = await GetAsync(session, OrderDocuments.DocumentsPath(order), ct).ConfigureAwait(false);
            if (!res.Ok)
            {
                if (res.Status == 404) return ProductionResult<List<DocTypeFiles>>.Fail("no-order", "DeepCarve did not find the documents of order " + order + " (" + session.Site + ").", 404, res.RequestId);
                return Carry<List<DocTypeFiles>>(res, session);
            }
            return ProductionResult<List<DocTypeFiles>>.Good(ProductionParse.ParseDocTypes(res.Data));
        }

        /// <summary>
        /// Adds a file to one document type of the order (POST /api/order-detail/{order}/documents/files, multipart typeId
        /// and file, as OrderDocuments.BuildUploadRequest builds it for proofs), on the session's site. Up to 25 MB.
        /// </summary>
        public static async Task<ProductionResult<ProofUploadResult>> UploadAsync(DeepCarveSession session, string order, int typeId, string typeName, string path, CancellationToken ct = default)
        {
            try
            {
                // the file is checked and read off the caller's thread: a file on a slow share or stick never holds up CorelDRAW
                var length = await Task.Run(() => string.IsNullOrEmpty(path) || !File.Exists(path) ? -1L : new FileInfo(path).Length).ConfigureAwait(false);
                if (length < 0)
                    return ProductionResult<ProofUploadResult>.Fail("no-file", "Drag a file from a Windows folder (or the desktop) onto the line item.");
                if (length > OrderDocuments.MaxBytes)
                    return ProductionResult<ProofUploadResult>.Fail("too-big", "This file is over 25 MB. DeepCarve takes files up to 25 MB.");
                var bytes = await Task.Run(() => File.ReadAllBytes(path)).ConfigureAwait(false);
                var name = Path.GetFileName(path);
                var url = session.ApiHost + OrderDocuments.FilesPath(order);
                var res = await session.SendApiAsync(() => OrderDocuments.BuildUploadRequest(url, typeId, bytes, name, OrderDocuments.MimeOf(name)), ct).ConfigureAwait(false);
                var mapped = OrderDocuments.MapResponse(res.Status, res.Body, session.Site);
                Log.Write("stage tabs: " + (mapped.Ok ? "file added to " : "file not added (" + res.Status + ") to ") + typeName + " of an order (" + session.Site + ")");
                if (mapped.Ok) return ProductionResult<ProofUploadResult>.Good(mapped);
                var p = ProductionParse.Problem(res.Status, res.Body);
                return ProductionResult<ProofUploadResult>.Fail(mapped.Reason == "notSignedIn" ? "signed-out" : mapped.Reason ?? "refused", mapped.Message, res.Status, p.RequestId);
            }
            catch (NotSignedInException) { return SignedOut<ProofUploadResult>(session); }
            catch (HttpRequestException) { return Unreachable<ProofUploadResult>(session); }
            catch (TaskCanceledException) { return ProductionResult<ProofUploadResult>.Fail("timeout", "The upload took too long and was stopped. DeepCarve may still have the file: look at the order's documents before uploading again."); }
            catch (IOException ex) { return ProductionResult<ProofUploadResult>.Fail("no-file", "The file could not be read (" + ex.Message.TrimEnd('.') + ")."); }
            catch (UnauthorizedAccessException) { return ProductionResult<ProofUploadResult>.Fail("no-file", "Windows does not allow reading the file."); }
        }

        /// <summary>The words shown while moving a line item to the next step is not available.</summary>
        public const string AdvanceUnknown = "Moving to the next step is not available yet. Move it on the Kanban in DeepCarve for now.";

        /// <summary>
        /// Moves a line item to the next step. NOT AVAILABLE YET: DeepCarve's call for the Next button was not seen
        /// (the beta stage page needs a sign-in, 2026-12-09). Until it is known this answers "not-available" and sends
        /// nothing. When it is added: send ProductionParse.BuildAdvanceBody (with the entry's version) and answer a 409
        /// with code "conflict", so the page reads the list again. The next step is DeepCarve's to choose (each line item
        /// follows its own workflow): never send a step worked out here.
        /// </summary>
        public static Task<ProductionResult<bool>> AdvanceAsync(DeepCarveSession session, StageRow row, bool signoff, CancellationToken ct = default)
            => Task.FromResult(ProductionResult<bool>.Fail("not-available", AdvanceUnknown));

        /// <summary>Whether <see cref="AdvanceAsync"/> can move a line item yet.</summary>
        public static bool CanAdvance => false;

        // ---- helpers -----------------------------------------------------------------------------------

        private static async Task<ProductionResult<string>> GetAsync(DeepCarveSession session, string path, CancellationToken ct)
        {
            var url = session.ApiHost + path;
            try
            {
                var res = await session.SendApiAsync(() => new HttpRequestMessage(HttpMethod.Get, url), ct).ConfigureAwait(false);
                if (res.Ok) return ProductionResult<string>.Good(res.Body);
                var p = ProductionParse.Problem(res.Status, res.Body);
                Log.Write("stage tabs: " + PathOnly(path) + " answered " + res.Status + " (" + session.Site + ")");
                if (p.Code == "no-kanban")
                    return ProductionResult<string>.Fail("no-kanban", NoKanban(session), res.Status, p.RequestId);
                if (res.Status == 403)
                    return ProductionResult<string>.Fail("refused", "DeepCarve does not let this account see the production Kanban (" + session.Site + ", 403).", 403, p.RequestId);
                return ProductionResult<string>.Fail(p.Code ?? "refused", "DeepCarve answered " + res.Status + (p.Error == null ? "" : ": " + p.Error.TrimEnd('.')) + ".", res.Status, p.RequestId);
            }
            catch (NotSignedInException) { return SignedOut<string>(session); }
            catch (HttpRequestException) { return Unreachable<string>(session); }
            catch (TaskCanceledException) { return ProductionResult<string>.Fail("network", session.Label() + " took too long to answer. Try again."); }
            catch (InvalidOperationException ex) { return ProductionResult<string>.Fail("signed-out", ex.Message); }   // still starting: no browser yet
        }

        /// <summary>The words for a site without the production Kanban (production on 2026-12-09).</summary>
        public static string NoKanban(DeepCarveSession session)
            => session.Profile.IsProduction
                ? "DeepCarve (deepcarve.online) does not have the production Kanban yet. Choose DeepCarve beta in Settings > Stage tabs."
                : session.Profile.Label + " (" + session.Site + ") did not answer for the production Kanban.";

        private static string Label(this DeepCarveSession s) => s.Profile.Label;

        private static string PathOnly(string path) { var q = path.IndexOf('?'); var p = q < 0 ? path : path.Substring(0, q); return p.StartsWith("/api/order-detail/") ? "/api/order-detail/.../documents" : p; }

        private static ProductionResult<T> Carry<T>(ProductionResult<string> r, DeepCarveSession s)
            => ProductionResult<T>.Fail(r.Code, r.Error, r.Status, r.RequestId);

        private static ProductionResult<T> SignedOut<T>(DeepCarveSession s)
            => ProductionResult<T>.Fail("signed-out", "Sign in to " + s.Site + " to see the production stages.");

        private static ProductionResult<T> Unreachable<T>(DeepCarveSession s)
            => ProductionResult<T>.Fail("network", s.Profile.Label + " (" + s.Site + ") could not be reached. Check the internet connection.");

        /// <summary>Forgets the kept steps (Settings changed the server, or Refresh).</summary>
        public static void ForgetSteps() { lock (Gate) StepsKept.Clear(); }
    }
}
