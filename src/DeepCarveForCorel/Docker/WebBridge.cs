using System;
using System.Threading.Tasks;
using System.Linq;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Proofs;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace DeepCarve.Corel
{
    /// <summary>
    /// Marshals messages between the WebView2 UI and the host. The page posts
    /// { id, action, payload } via window.chrome.webview.postMessage (ui\app.js); we dispatch to
    /// IDeepCarveClient and answer with { id, payload }. Unsolicited host events are { type, payload }.
    /// </summary>
    public sealed class WebBridge
    {
        /// <summary>camelCase, nulls left out: every page message of the dockers and DeepCarve Files.</summary>
        internal static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            NullValueHandling = NullValueHandling.Ignore
        };

        private readonly IDeepCarveClient _client;
        private readonly Action<string> _postToPage;
        private readonly ProofService _proofs;
        private readonly Action _showPrintDialog;
        private readonly Artboards.ArtboardService _artboards;
        private readonly AddonSettings _settings;

        /// <summary>The docker's control: a file dragged out of the page starts its Windows drag from it (ProofsFileDrag.cs).</summary>
        public System.Windows.DependencyObject DragSource { get; set; }

        public WebBridge(IDeepCarveClient client, ProofService proofs, Artboards.ArtboardService artboards, AddonSettings settings,
                         Action<string> postToPage, Action showPrintDialog)
        {
            _settings = settings;
            _artboards = artboards;
            _showPrintDialog = showPrintDialog;
            _client = client;
            _proofs = proofs;
            _postToPage = postToPage;
            // the proof info bar names the designer (the signed-in user) and lists the orders this docker has read
            ProofInfoBar.Connect(client);
            // "Changed in DeepCarve" notices are kept by the add-on's Orders docker only (DeepCarve Files keeps none)
            OrderWatch.On = true;
            // the subscription lock changed: the page shows or hides its "locked" note; notes from the sign-in checks
            // ("Shop setup updated (version 7, December 6, 2026)." or why not) are shown on the page. Only the newest
            // docker's bridge listens: the one before is unhooked, so it is not kept alive and no note is shown twice.
            lock (HookGate)
            {
                if (_lockHandler != null) SubscriptionLock.Changed -= _lockHandler;
                if (_noticeHandler != null) DeepCarve.Shared.Subscription.Notice -= _noticeHandler;
                _lockHandler = () => _postToPage(SubscriptionEvent());
                _noticeHandler = (s, text) => { if (!string.IsNullOrWhiteSpace(text)) _postToPage(NoteEvent(text)); };
                SubscriptionLock.Changed += _lockHandler;
                DeepCarve.Shared.Subscription.Notice += _noticeHandler;
                // a new DeepCarve is ready: one note per CorelDRAW session (owner, 2026-12-09); the DeepCarve window has the buttons
                if (_updateHandler != null) Updates.UpdateService.StateChanged -= _updateHandler;
                _updateHandler = s => { var text = Updates.UpdateService.ToastOnce(s); if (text != null) _postToPage(NoteEvent(text)); };
                Updates.UpdateService.StateChanged += _updateHandler;
            }
        }

        private static readonly object HookGate = new object();
        private static Action _lockHandler;                          // the newest bridge's; replaced by the next one
        private static EventHandler<string> _noticeHandler;
        private static Action<Updates.UpdateState> _updateHandler;

        // ---- the subscription lock (SubscriptionLock), shared with DeepCarve Files ----------------------

        /// <summary>
        /// The page actions that need an active DeepCarve subscription: proofs and plot files (made, uploaded, placed), the
        /// file a proof is made from (DeepCarve Files), the time note sent to DeepCarve, and the Settings changes.
        /// Never: ready, sign in / out, the orders, the user's own saved files and folders, autosave, Help, the info bar.
        /// </summary>
        internal static bool LockedAction(string action)
        {
            switch (action)
            {
                case "getArtwork":
                case "submitProof":
                case "uploadProof":
                case "submitPlot":
                case "uploadPlot":
                case "placeFile":
                case "timer.sendToDeepCarve":
                case "changeRequest.send":    // an order change request to DeepCarve (or copied for its own screen)
                case "toolSettings.set":
                case "toolSettings.reset":
                case "granite.switch":
                case "granite.newGranite":
                case "pickFile":
                case "dropFile":
                case "useFile":
                case "placeInscription":      // lettering into the drawing, like the Lettering tools
                case "library.importMonuCad": // a Monu-Cad drawing or emblem into the drawing, like the Library tool
                case "library.importFlexi":   // a Flexi (.fs, .eps, .plt, .scv) file into the drawing, like the Library tool
                    return true;
                default:
                    return PictureActions.Locked(action)       // ceramic and etching pictures brought in, saved, uploaded
                        || Production.StageBridge.Locked(action)   // stage tabs: a file dropped into an order's documents, Next (owner, 2026-12-09)
                        || LibraryBridge.Locked(action);     // the Library tab: save, place, replace emblem, resize, delete (round 3, owner 2026-12-09)
            }
        }

        /// <summary>The unsolicited { type: "hostNote", payload: { text } } event: a plain note shown on the page.</summary>
        internal static string NoteEvent(string text)
            => JsonConvert.SerializeObject(new { type = "hostNote", payload = new { text } }, Json);

        /// <summary>The unsolicited { type: "companySyncPrompt", payload: { company, savedBy, savedAt } } event: the add-on's
        /// settings differ from the company's shared copy, so the page asks "Sync settings?". The page answers with
        /// companySync.apply (load the company copy over this PC's) or companySync.decline (keep this computer's).</summary>
        internal static string CompanySyncPrompt(string company, string savedBy, string savedAt)
            => JsonConvert.SerializeObject(new { type = "companySyncPrompt", payload = new { company, savedBy, savedAt } }, Json);

        /// <summary>The unsolicited { type: "subscription", payload: { locked, message } } event.</summary>
        internal static string SubscriptionEvent()
        {
            bool open = SubscriptionLock.Open(out var why);
            return JsonConvert.SerializeObject(new { type = "subscription", payload = new { locked = !open, message = open ? null : why } }, Json);
        }

        /// <summary>
        /// The "proofFooter" answer: { footer } with the approval footer (Settings > Proofs, proofs.approval-footer), so
        /// the printed proof sheet and the proof info bar always say the same (B41, owner 2026-12-06). "" when the shop
        /// left the footer empty (the sheet then leaves it off, as the bar does).
        /// </summary>
        internal static object ProofFooter()
        {
            string footer;
            try { footer = ProofInfoBarSettings.Footer ?? ""; }
            catch (Exception ex) { Log.Write("proof sheet: footer setting not read, the starting one used: " + ex.Message); footer = ProofInfoBarSettings.StartFooter; }
            return new { footer };
        }

        /// <summary>The answer to a locked action: { id, payload: { error, locked: true } }; null when the action may run.</summary>
        internal static string LockedReply(string id, string action)
        {
            if (!LockedAction(action) || SubscriptionLock.Open(out var why)) return null;
            Log.Write("subscription: locked: " + action);
            return JsonConvert.SerializeObject(new { id, payload = SubscriptionLock.Reply(why) }, Json);
        }

        /// <summary>Place inscription: plain words when the drawing in front is another order's; null when it may go there
        /// (this order's drawing, or a drawing that is no order's).</summary>
        private string InscriptionOtherDrawing(string orderId)
        {
            string active = null;
            try { active = _artboards.ActiveOrderId(); } catch (Exception ex) { Log.Write("inscription: drawing in front not read: " + ex.Message); }
            if (string.IsNullOrEmpty(active) || string.Equals(active, orderId, StringComparison.OrdinalIgnoreCase)) return null;
            return "The drawing in front is order " + active + "'s. Open order " + orderId + "'s drawing first (the drawing button at the top of the order).";
        }

        // ---- the DeepCarve sign-in, as the page gets it (shared with DeepCarve Files) ----------------

        /// <summary>{ connected, account: { name, email }, site, sample }: never the token or the cookies.</summary>
        internal static object AccountOf(IDeepCarveClient client)
        {
            var a = client.Account;
            return a == null ? null : new { name = a.Name, email = a.Email };
        }

        internal static object ConnectionState(IDeepCarveClient client)
            => new { connected = client.IsConnected, account = AccountOf(client), site = client.Site, sample = !client.IsConnected };

        /// <summary>The unsolicited { type: "connection", payload } event.</summary>
        internal static string ConnectionEvent(IDeepCarveClient client)
            => JsonConvert.SerializeObject(new { type = "connection", payload = ConnectionState(client) }, Json);

        /// <summary>
        /// Starts a handler so that what follows an await in it comes back to the UI thread. WebView2
        /// raises its events from the window's message loop, where CorelDRAW (not WPF) may be the one
        /// pumping: there is then no synchronization context unless one is set for the call.
        /// </summary>
        internal static Task OnUiContext(System.Windows.Threading.Dispatcher ui, Func<Task> work)
        {
            if (System.Threading.SynchronizationContext.Current != null) return work();
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(ui));
            try { return work(); }
            finally { System.Threading.SynchronizationContext.SetSynchronizationContext(null); }
        }

        /// <param name="droppedPath">A file dropped on the page (a picture brought into an order), read by the docker from
        /// the message's additional objects; null when none came with the message.</param>
        public async Task HandleMessageAsync(string json, string droppedPath = null)
        {
            JObject msg;
            try { msg = JObject.Parse(json); } catch { Log.Write("bridge: message not JSON"); return; }
            var id = (string)msg["id"];
            var action = (string)msg["action"];
            var payload = msg["payload"] as JObject ?? new JObject();
            if (action == null) return;
            // proofs, plot files, uploads and Settings changes need an active DeepCarve subscription
            var locked = LockedReply(id, action);
            if (locked != null) { _postToPage(locked); return; }

            object result;
            // Autosave waits while a request uses CorelDRAW. Requests that only talk to DeepCarve, or wait
            // for the sign-in window, take no hold: they can last minutes.
            bool usesCorel = !(action == "ready" || action == "getAccount" || action == "signIn" || action == "signOut" || action == "proofFooter" ||
                               action == "searchOrders" || action == "refreshOrders" || action == "getOrder" || action == "uploadProof" || action == "uploadPlot" ||
                               action == "getInscription" || action == "placeInscription" ||   // Place inscription holds only around its CorelDRAW work
                               action == "orderSeen" ||                // "Changed in DeepCarve": this PC's settings file only
                               action == "changeRequest.draft" || action == "changeRequest.send" || action == "changeRequest.cancel" || action == "changeRequest.open" ||   // DeepCarve and the clipboard only
                               PictureActions.Handles(action) ||        // pictures: files and DeepCarve only, never CorelDRAW
                               LibraryBridge.FilesOnly(action) ||      // the Library tab's list, pictures and Delete: the library folder only
                               Production.StageBridge.Handles(action)); // stage tabs: DeepCarve and the local folder only
            var hold = usesCorel ? _artboards.Hold() : null;
            // crash review 2026-12-09 (0.1.5): the last action is kept (CrashGuard: one log line, last-action-<pid>.txt)
            var trail = Tools.CrashGuard.Begin("orders", action);
            try
            {
                switch (action)
                {
                    case "ready":
                        await _client.ConnectAsync();         // the sign-in kept by the browser has been read
                        result = new { connected = _client.IsConnected, account = AccountOf(_client), site = _client.Site,
                                       sample = !_client.IsConnected, artboardOrderId = _artboards.ActiveOrderId() };
                        break;
                    // ---- answered the same way by DeepCarve Files (Docker\OrderActions.cs); orders read are kept for the info bar
                    case "getAccount":
                    case "proofFooter":
                    case "signIn":
                    case "signOut":
                    case "searchOrders":
                    case "refreshOrders":
                    case "getOrder":
                    case "uploadProof":
                    case "uploadPlot":
                    case "listPlots":
                    case "listProofs":
                    case "revealFile":
                        result = await OrderActions.RunAsync(action, payload, _client, _proofs, ProofInfoBar.Remember);
                        break;
                    case "getArtwork":            // the artwork selected on the CorelDRAW page { kind: "proof" | "plot" }
                    {
                        var artwork = _proofs.CaptureSelection();
                        // the checks a proof or plot file runs first (lines too thin to blast; open shapes for plot files):
                        // the page lists them, and the person saves anyway or goes back
                        System.Collections.Generic.List<string> checks = null;
                        try
                        {
                            var doc = Tools.ToolKit.App?.ActiveDocument;
                            if (doc != null) checks = Tools.ProofPreflight.Check(doc.SelectionRange, (string)payload["kind"] == "plot");
                        }
                        catch (Exception ex) { Log.Write("preflight not run: " + ex.Message); }
                        result = new { artwork, checks = checks != null && checks.Count > 0 ? checks : null };
                        break;
                    }
                    case "submitProof":
                    {
                        var items = (payload["itemNumbers"] as JArray ?? new JArray()).Select(t => (int)t).ToList();
                        var proofOrderId = (string)payload["orderId"];
                        // the order's details for the proof info bar: the one this docker last read, else ask DeepCarve
                        var forBar = ProofInfoBar.Known(proofOrderId);
                        if (forBar == null && ProofInfoBar.Enabled)
                        {
                            try { forBar = await _client.GetOrderAsync(proofOrderId); ProofInfoBar.Remember(forBar); }
                            catch (Exception ex) { Log.Write("proof: order details not read for the info bar: " + ex.Message); }
                        }
                        var proof = _proofs.Save(
                            (string)payload["orderId"], items, (bool?)payload["wholeOrder"] ?? true,
                            (int?)payload["version"] ?? 1, (string)payload["notes"],
                            (bool?)payload["send"] ?? true, (string)payload["format"],
                            sample: !_client.IsConnected,       // signed out: the order is a sample order
                            order: forBar);
                        hold.Dispose();                  // CorelDRAW is done: autosave does not wait for the upload
                        if (!proof.Sample) Orders.OrderTimer.ProofSubmitted(proof.OrderId);   // time from now on is Revisions (SAMPLE proofs do not count)
                        var order = await _client.RecordProofAsync(proof);
                        ProofInfoBar.Remember(order);
                        // The proof is saved. The upload (into the order's documents, Design Proof) comes after it and never undoes it.
                        var up = await ProofUploader.UploadAsync(_client, _proofs, proof);
                        // a new proof on an order already in Confirmed or later: the page offers a change request (round 7,
                        // batch cr; no call here, the page asks first)
                        object change = null;
                        try
                        {
                            change = OrderChange.Offer(proof.OrderId, (forBar ?? order)?.DeepCarveStatus, proof.Version,
                                                       System.IO.Path.GetFileName(up.Proof?.FilePath ?? proof.FilePath ?? ""), up.Ok, proof.Sample || !_client.IsConnected);
                        }
                        catch (Exception ex) { Log.Write("proof: change request offer not worked out: " + ex.GetType().Name); }
                        result = new { proof = up.Proof, order, upload = OrderActions.UploadReply(up.Ok, up.Message, up.HereOnly), change };
                        break;
                    }
                    case "changeRequest.draft":   // { orderId, version, file } (a new proof's offer) or { id, chosen }: the change request window
                    {
                        var draftId = (string)payload["id"];
                        if (!string.IsNullOrEmpty(draftId))
                        {
                            var picked = (payload["chosen"] as JObject)?.Properties().ToDictionary(p => p.Name, p => (string)p.Value, StringComparer.Ordinal);
                            result = await OrderChange.ChooseAsync(draftId, picked, _client.IsConnected);
                            break;
                        }
                        int ver = (int?)payload["version"] ?? 0;
                        var draft = new OrderChange.Draft
                        {
                            Order = ((string)payload["orderId"] ?? "").Trim(), Proof = true,
                            ProofNew = ver, ProofOld = Math.Max(0, ver - 1), ProofFile = (string)payload["file"]
                        };
                        result = await OrderChange.DraftAsync(draft, _client.IsConnected);
                        break;
                    }
                    case "changeRequest.send":    // { id, reason, another }: sent only when Settings turned it on on this PC; else copied
                        result = await OrderChange.SendAsync((string)payload["id"], (string)payload["reason"], (bool?)payload["another"] ?? false, _client.IsConnected);
                        break;
                    case "changeRequest.open":    // { id, copied }: after the add-on's copy failed and the window tried its own (round 9 review)
                        result = OrderChange.OpenPage((string)payload["id"], (bool?)payload["copied"] ?? false);
                        break;
                    case "changeRequest.cancel":  // { id }: the window was closed, nothing kept
                        OrderChange.Forget((string)payload["id"]);
                        result = new { ok = true };
                        break;
                    case "orderSeen":             // { orderId }: the order was opened; its "Changed in DeepCarve" notice is saved as seen (no call)
                    {
                        var seenId = ((string)payload["orderId"] ?? "").Trim();
                        if (_client.IsConnected && seenId.Length > 0)
                        {
                            OrderWatch.Acknowledge(seenId);
                            (_client as SessionBridgeClient)?.ClearChanged(seenId);
                        }
                        result = new { ok = true };
                        break;
                    }
                    case "getInscription":        // { orderId }: the order's inscription from DeepCarve, for its Inscription box (read only)
                    {
                        if (!_client.IsConnected) { result = new { signedOut = true }; break; }     // a sample order keeps its own
                        var read = await OrderInscription.ReadAsync(_client, (string)payload["orderId"]);
                        // the same read tells whether the order was changed in DeepCarve since this PC last opened it; the
                        // order is opened now, so it is saved as seen (OrderWatch; no extra call)
                        var changed = read.Detail == null ? new System.Collections.Generic.List<string>() : OrderWatch.CompareDetail((string)payload["orderId"], read.Detail);
                        read.Detail = null;
                        if (read.Plan != null) (_client as SessionBridgeClient)?.ClearChanged(((string)payload["orderId"] ?? "").Trim());
                        result = read.Plan == null ? (object)new { error = read.Error }
                            : new { inscription = read.Plan.ToSummary(), has = read.Plan.HasInscription, changed };
                        break;
                    }
                    case "placeInscription":      // { orderId }: the order's inscription as DeepCarve lettering in the drawing (one undo step)
                    {
                        var insOrder = ((string)payload["orderId"] ?? "").Trim();
                        if (insOrder.Length == 0) { result = new { error = "Open an order first." }; break; }
                        if (!_client.IsConnected)
                        {
                            result = new { error = "Sign in to DeepCarve first. The inscription comes from the order on DeepCarve (sample orders have none to place)." };
                            break;
                        }
                        string otherDrawing;
                        using (_artboards.Hold()) otherDrawing = InscriptionOtherDrawing(insOrder);
                        if (otherDrawing != null) { result = new { error = otherDrawing }; break; }
                        var read = await OrderInscription.ReadAsync(_client, insOrder);   // no hold: autosave does not wait for DeepCarve
                        if (read.Plan == null) { result = new { error = read.Error }; break; }
                        if (!read.Plan.HasInscription)
                        {
                            result = new { error = "Order " + insOrder + " has no inscription on DeepCarve yet: no names, dates, wedding date or epitaph.",
                                           inscription = read.Plan.ToSummary(), has = false };
                            break;
                        }
                        using (_artboards.Hold())        // CorelDRAW from here: autosave waits; nothing awaits inside
                        {
                            otherDrawing = InscriptionOtherDrawing(insOrder);   // the drawing in front may have changed during the read
                            if (otherDrawing != null) { result = new { error = otherDrawing }; break; }
                            // a DeepCarve tool waiting for clicks or a question (its undo step still open) while DeepCarve
                            // answered: never a second step inside it (review 2026-12-07)
                            if (Tools.ToolKit.Running || Tools.ToolCatalog.Active)
                            {
                                result = new { error = WindowBridge.BusyWords, inscription = read.Plan.ToSummary(), has = true };
                                break;
                            }
                            try
                            {
                                var placedWords = Tools.InscriptionPlace.Place(read.Plan, out var placed);   // asks first when already placed
                                result = new { ok = true, placed, message = placedWords, inscription = read.Plan.ToSummary(), has = true };
                            }
                            catch (Tools.ToolStop stop) { result = new { error = stop.Message, inscription = read.Plan.ToSummary(), has = true }; }
                        }
                        break;
                    }
                    case "library.importMonuCad":    // Library tab: Import Monu-Cad (file picker, one undo step, the message box)
                    {
                        using (_artboards.Hold())        // CorelDRAW from here: autosave waits; nothing awaits inside
                        {
                            // a DeepCarve tool waiting for clicks or a question (its undo step still open): never a second step inside it
                            if (Tools.ToolKit.Running || Tools.ToolCatalog.Active) { result = new { error = WindowBridge.BusyWords }; break; }
                            try
                            {
                                Tools.ToolCatalog.RunForWindow(Tools.LibraryTools.ImportMonuCadId, new Tools.ToolArgs());
                                // message: null when the file pick was cancelled (nothing imported)
                                result = new { ok = true, message = Tools.MonuCadImport.LastResult };
                            }
                            catch (Tools.ToolStop stop) { result = new { error = stop.Message }; }
                        }
                        break;
                    }
                    case "library.importFlexi":      // Library tab: Import Flexi (owner, 2026-12-12), the same way as Import Monu-Cad
                    {
                        using (_artboards.Hold())
                        {
                            if (Tools.ToolKit.Running || Tools.ToolCatalog.Active) { result = new { error = WindowBridge.BusyWords }; break; }
                            try
                            {
                                Tools.ToolCatalog.RunForWindow(Tools.LibraryTools.ImportFlexiId, new Tools.ToolArgs());
                                result = new { ok = true, message = Tools.FlexiImport.LastResult };
                            }
                            catch (Tools.ToolStop stop) { result = new { error = stop.Message }; }
                        }
                        break;
                    }
                    // ---- the Library tab's shop library (Docker\LibraryBridge.cs; round 3, owner 2026-12-09)
                    case LibraryBridge.List:
                    case LibraryBridge.Thumb:
                    case LibraryBridge.Suggest:
                    case LibraryBridge.Save:
                    case LibraryBridge.Place:
                    case LibraryBridge.ReplaceEmblem:
                    case LibraryBridge.Resize:
                    case LibraryBridge.Delete:
                    case LibraryBridge.Online:
                    case LibraryBridge.OnlinePlace:
                        result = await LibraryBridge.RunAsync(action, payload);
                        break;
                    case "printProof":            // the page has put the proof sheet in its print layout
                        _showPrintDialog();
                        result = new { ok = true };
                        break;
                    case "submitPlot":
                    {
                        var plot = _proofs.SavePlot((string)payload["orderId"], (int?)payload["itemNumber"] ?? 0,
                                                    (int?)payload["slot"] ?? 1, (string)payload["notes"], (string)payload["format"],
                                                    sample: !_client.IsConnected);      // signed out: the order is a sample order
                        hold.Dispose();                  // CorelDRAW is done: autosave does not wait for the upload
                        var order = await _client.RecordPlotAsync(plot);
                        // The plot file is saved. The upload (into the order's documents, Cut File) comes after it and never undoes it.
                        var up = await ProofUploader.UploadPlotAsync(_client, _proofs, plot);
                        result = new { plot = up.Plot ?? plot, order, upload = OrderActions.UploadReply(up.Ok, up.Message, up.HereOnly) };
                        break;
                    }
                    // ---- ceramic and etching pictures (Proofs\PictureService.cs): asked, saved, uploaded to the Documents
                    case "pictureSlots":
                    case "checkPicture":
                    case "pickPicture":
                    case "savePicture":
                    case "uploadPicture":
                    case "listPictures":
                        // Add picture's Open dialog belongs to the window the docker is in. When that is not a WPF window (a
                        // docker inside CorelDRAW's own frame), the dialog takes the active window (CorelDRAW's) as before.
                        System.Windows.Window pickOwner = null;
                        if (action == "pickPicture" && DragSource != null)
                            try { pickOwner = System.Windows.Window.GetWindow(DragSource); } catch (InvalidOperationException) { pickOwner = null; }
                        result = await PictureActions.RunAsync(action, payload, droppedPath, _client, PictureService.Default, pickOwner);
                        break;
                    // ---- ceramic and etching files made from the CorelDRAW selection (Proofs\PictureMake.cs, round 11)
                    case "makeCeramicFiles":      // { orderId }: print PDF (Production Ceramic) + light PNG (Ceramic Design)
                    case "makeEtchingBmp":        // { orderId, dpi? }: 1-bit BMP (Etching proof)
                    {
                        var madeOrder = ((string)payload["orderId"] ?? "").Trim();
                        if (madeOrder.Length == 0) { result = new { error = "No order was given." }; break; }
                        // the files go into this order: never from another order's drawing in front (review fix 2026-12-08,
                        // the same check as Place inscription)
                        var madeOther = InscriptionOtherDrawing(madeOrder);
                        if (madeOther != null) { result = new { error = madeOther }; break; }
                        // a DeepCarve tool waiting for clicks or a question (its undo step still open): the export changes the
                        // drawing's PDF settings for a moment, never inside that step (review fix 2026-12-08)
                        if (Tools.ToolKit.Running || Tools.ToolCatalog.Active) { result = new { error = WindowBridge.BusyWords }; break; }
                        string madeNote = null;
                        System.Collections.Generic.List<MadePicture> made;
                        if (action == "makeCeramicFiles")
                        {
                            made = PictureMake.Ceramic(Tools.ToolKit.App, out madeNote);
                            hold.Dispose();              // CorelDRAW is done: autosave does not wait for the upload
                        }
                        else
                        {
                            var askedDpi = (int?)payload["dpi"];
                            var grayFile = PictureMake.EtchingGray(Tools.ToolKit.App, askedDpi);
                            hold.Dispose();              // CorelDRAW is done: autosave does not wait for the dots or the upload
                            // the dots and the BMP off CorelDRAW's thread: a large etching does not hold CorelDRAW
                            made = await Task.Run(() => PictureMake.EtchingFinish(grayFile));
                            madeNote = PictureMake.EtchDpiWords(askedDpi, grayFile.Dpi);
                        }
                        result = await PictureActions.SaveMadeAsync(madeOrder, made, madeNote, _client, PictureService.Default);
                        break;
                    }
                    case "placeFile":             // put a saved proof or plot file onto the order's artboard
                    {
                        _proofs.FindFile((string)payload["kind"], (string)payload["id"], out var fileOrder, out var filePath);
                        // even when the import fails the artboard may already be the open document: say so
                        try { _artboards.Place(fileOrder, filePath); result = new { ok = true, orderId = fileOrder }; }
                        catch (Exception ex) { result = new { error = ex.Message, orderId = _artboards.ActiveOrderId() }; }
                        break;
                    }
                    case "dragOut":               // { kind, id }: a saved proof or plot file dragged out of the page, onto the
                    {                             // drawing (CorelDRAW imports it there) or into another program
                        // a stage tab's file (owner, 2026-12-09): { kind: "stagefile", tabId, order, bucket, fileId }, downloaded first
                        string dragPath; bool dragDownloaded;
                        if ((string)payload["kind"] == "stagefile")
                        {
                            var sf = await Production.StageBridge.FileAsync(payload);
                            dragPath = sf.Item1; dragDownloaded = sf.Item2;
                        }
                        else
                        {
                            var found = await LocalFiles.ResolveAsync(_proofs, (string)payload["kind"], (string)payload["id"]);
                            dragPath = found.Path; dragDownloaded = found.Downloaded;
                        }
                        // the Windows drag runs its own message loop: start it after WebView2's message event has
                        // returned (posted to the UI thread), never inside it
                        await Task.Yield();
                        var drag = FileDrag.Start(DragSource, dragPath);
                        result = new { started = drag.Started, dropped = drag.Dropped, file = drag.File, downloaded = dragDownloaded, note = drag.Note };
                        break;
                    }
                    // ---- stage tabs (owner, 2026-12-09): the line items at a production step, with their files (Production\StageBridge.cs)
                    case "getStageTabs":
                    case "setStageTabs":
                    case "stageSteps":
                    case "stageDocTypes":
                    case "stageList":
                    case "stageOpen":
                    case "stageUpload":           // a file dropped on a line item: into the tab's bucket of that order
                    case "stageAdvance":
                    case "stageSignIn":
                    case "stageSignOut":
                        result = await Production.StageBridge.RunAsync(action, payload, droppedPath);
                        break;
                    case "takeCommand":           // a toolbar click made while the page was loading
                        result = new { name = Workspace.DeepCarveCommands.PageReady() };
                        break;
                    case "getSettings":
                        result = new { settings = _settings, plotRules = await _client.GetPlotRulesAsync(),
                                       workspace = Workspace.DeepCarveCommands.WorkspaceState() };
                        break;
                    case "openTools":             // the DeepCarve Tools docker, on a panel (Tools tab; "help" = the Help tab)
                        Tools.ToolsDocker.Show((string)payload?["panel"] ?? "fills");
                        result = new { ok = true };
                        break;
                    case "openSettingsDocker":    // { section? }: the DeepCarve Settings docker (design tool settings, shop folder, granite)
                        SettingsDocker.Show((string)payload?["section"]);
                        result = new { ok = true };
                        break;
                    case "openFiles":             // DeepCarve Files, the separate proof/plot file program
                        Workspace.DeepCarveCommands.Run("files");
                        result = new { ok = true };
                        break;
                    case "useWorkspace":          // switch CorelDRAW to the DeepCarve workspace
                        Workspace.DeepCarveCommands.ActivateWorkspace();
                        result = new { ok = true };
                        break;
                    case "setSettings":
                    {
                        bool oldOn = _settings.Autosave; int oldMin = _settings.AutosaveMinutes;
                        _settings.Autosave = (bool?)payload["autosave"] ?? oldOn;
                        _settings.AutosaveMinutes = (int?)payload["autosaveMinutes"] ?? oldMin;
                        try { _settings.Save(); }
                        catch { _settings.Autosave = oldOn; _settings.AutosaveMinutes = oldMin; throw; }
                        _artboards.ConfigureAutosave(_settings.Autosave, _settings.AutosaveMinutes, null);
                        result = new { settings = _settings };
                        break;
                    }
                    case "openArtboard":          // open (or make) the order's CorelDRAW document
                        result = new { artboard = _artboards.Open((string)payload["orderId"]) };
                        break;
                    // ---- the one Settings page: design tool presets and the granite library (Docker\SettingsBridge.cs)
                    case "toolSettings.list":     // every SettingDef of Tools.ToolCatalog, with its value (and the other settings)
                        Orders.OrderTimer.Ensure(_artboards, _postToPage);     // the time tracker's settings are listed too
                        result = SettingsBridge.List();
                        break;
                    case "toolSettings.set":      // { key, value }
                        result = SettingsBridge.Set(payload);
                        Policy.CompanyConfigHook.OnSettingSaved((string)payload["key"]);
                        break;
                    case "toolSettings.reset":    // { key }
                        result = SettingsBridge.Reset(payload);
                        Policy.CompanyConfigHook.OnSettingSaved((string)payload["key"]);
                        break;
                    // the "Sync settings?" prompt's answer (company shop-settings sync)
                    case "companySync.apply":     // load the company copy over this PC's settings
                        Policy.CompanyConfigHook.ApplyFromPrompt(_postToPage);
                        result = new { ok = true };
                        break;
                    case "companySync.decline":   // keep this PC's settings; do not ask for this version again
                        Policy.CompanyConfigHook.DeclineFromPrompt();
                        result = new { ok = true };
                        break;
                    case "granite.libraries":     // { reload? }: folders, counts and the granite switches
                        result = SettingsBridge.Granite((bool?)payload["reload"] ?? false);
                        break;
                    case "granite.switch":        // { key, on }
                        result = SettingsBridge.GraniteSwitch(payload);
                        break;
                    case "granite.newGranite":    // the Add a granite tool
                        result = SettingsBridge.NewGranite();
                        break;
                    // ---- the proof info bar, previewed on the page (Proofs\ProofInfoBar.cs)
                    case "infoBar.preview":       // { orderId? }: shows the bar around the artwork, or hides it when showing
                    {
                        var oid = (string)payload["orderId"];
                        if (Proofs.ProofInfoBar.IsShowing()) { Proofs.ProofInfoBar.Remove(); result = new { showing = false }; }
                        else
                        {
                            var note = Proofs.ProofInfoBar.Preview(string.IsNullOrWhiteSpace(oid) ? null : oid);
                            result = new { showing = true, note, enabled = Proofs.ProofInfoBar.Enabled };
                        }
                        break;
                    }
                    case "infoBar.hide":
                        Proofs.ProofInfoBar.Remove();
                        result = new { showing = false };
                        break;
                    // ---- per-order design time (Orders\OrderTimer.cs); updates come as { type: "timer" }
                    case "timer.get":             // { orderId? } (empty: the active order)
                        Orders.OrderTimer.Ensure(_artboards, _postToPage);
                        result = Orders.OrderTimer.Get((string)payload["orderId"]);
                        break;
                    case "timer.add":             // { orderId, minutes (minus to correct), note }
                        Orders.OrderTimer.Ensure(_artboards, _postToPage);
                        result = Orders.OrderTimer.Add((string)payload["orderId"], (double?)payload["minutes"] ?? 0, (string)payload["note"]);
                        break;
                    case "timer.pause":
                        Orders.OrderTimer.Ensure(_artboards, _postToPage);
                        result = Orders.OrderTimer.Pause();
                        break;
                    case "timer.resume":
                        Orders.OrderTimer.Ensure(_artboards, _postToPage);
                        result = Orders.OrderTimer.Resume();
                        break;
                    case "timer.getSettings":
                        Orders.OrderTimer.Ensure(_artboards, _postToPage);
                        result = Orders.OrderTimer.GetSettings();
                        break;
                    case "timer.setSettings":     // { enabled?, idleMinutes? }
                        Orders.OrderTimer.Ensure(_artboards, _postToPage);
                        result = Orders.OrderTimer.SetSettings((bool?)payload["enabled"], (int?)payload["idleMinutes"]);
                        break;
                    case "timer.sendToDeepCarve": // { orderId }: the time as a note on the order
                        Orders.OrderTimer.Ensure(_artboards, _postToPage);
                        hold?.Dispose();          // only DeepCarve from here: autosave does not wait
                        result = await Orders.OrderTimer.SendAsync(_client, (string)payload["orderId"]);
                        break;
                    default:
                        result = new { error = "Unknown action '" + action + "'" };
                        break;
                }
            }
            catch (Exception ex)
            {
                result = new { error = ex.Message };
            }
            finally { hold?.Dispose(); trail?.Dispose(); }
            _postToPage(JsonConvert.SerializeObject(new { id, payload = result }, Json));
        }
    }
}
