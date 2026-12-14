/* DeepCarve Orders page (ui/app.js): the browser preview's stand-in for the host.
   app.js loads this file only when there is no host (no window.chrome.webview), so the DeepCarve Orders docker in
   CorelDRAW and DeepCarve Files never load it. Run node tools/preview-server.js, then open http://localhost:4173
   (?app=files for the DeepCarve Files page, ?stress=N for N made-up orders).
   DCMock.create(ctx) gives mock(action, payload, file): the answer the host would give. ctx is what it needs from app.js:
     files       true on the DeepCarve Files page (index.html?app=files)
     order(id)   the order in memory          footer       the proof sheet's first footer text
     fileName, picExt, localDate               app.js helpers
     picOther    the "Other" picture choice   formats, plotFormats   the proof and plot file formats
     hostCommand the toolbar command runner (window.dcCommand lets the preview stand in for the toolbar)
   DCMock.stress(sample, n) clones the sample orders to n orders (?stress=N). */
window.DCMock = (function () {
  "use strict";

  function create(ctx) {
    var FILES = !!ctx.files, fileName = ctx.fileName, picExt = ctx.picExt, localDate = ctx.localDate, PIC_OTHER = ctx.picOther;
    var mockProofs = [], mockPlots = [], mockPics = [], mockTT = {};
    if (ctx.hostCommand) window.dcCommand = ctx.hostCommand;   // lets the preview stand in for the toolbar

    function mock(action, payload, file) {
      var sample = window.__DC_SAMPLE || [];
      // the preview has no DeepCarve connection: always signed out, sample orders, nothing uploaded
      var signedOut = { connected: false, site: "deepcarve.online", sample: true };
      if (action === "ready" || action === "getAccount" || action === "signOut") return signedOut;
      if (action === "proofFooter") return { footer: ctx.footer };
      if (action === "signIn") { signedOut.error = "Signing in works in the DeepCarve Orders docker and in DeepCarve Files, not in the browser preview."; return signedOut; }
      if (action === "uploadProof") return { proof: mockProofs.filter(function (p) { return p.proofId === payload.proofId; })[0], upload: { ok: false, message: "The preview has no DeepCarve connection." } };
      if (action === "uploadPlot") return { plot: mockPlots.filter(function (p) { return p.plotId === payload.plotId; })[0], upload: { ok: false, message: "The preview has no DeepCarve connection." } };
      var mf = mockFiles(action, payload, file); if (mf) return mf;
      var mi = mockPicture(action, payload, file); if (mi) return mi;
      if (action === "searchOrders" || action === "refreshOrders") return { orders: sample, sample: true };
      if (action === "getOrder") return { order: sample.filter(function (o) { return o.orderId === payload.orderId; })[0] || null };
      if (action === "openArtboard") return { artboard: { orderId: payload.orderId, name: payload.orderId + ".cdr", created: false } };
      // signed out, as the add-on: a sample order keeps its own inscription, and Place inscription is refused
      if (action === "getInscription") return { signedOut: true };
      if (action === "placeInscription") return { error: "Sign in to DeepCarve first. The inscription comes from the order on DeepCarve (sample orders have none to place)." };
      // Library tab: a made-up answer of Import Monu-Cad (nothing is read or drawn in the preview)
      // Library tab: a made-up answer of Import Flexi (owner, 2026-12-12)
      if (action === "library.importFlexi") return { ok: true, message: "The Flexi document 26001 came in as one shape, 24 × 12 in, on the middle of the page: 38 outlines.\n\nNothing was marked as a granite piece or an emblem: use Mark as granite piece or Mark as emblem where it fits." };
      if (action === "library.importMonuCad") return { ok: true, message: "Check the lettering before cutting: Monu-Cad's letter spacing may have shifted in the import. Check the spacing of every line against the Monu-Cad drawing. The words are on the hidden LETTERING_TEXT layer.\n\n1 granite piece marked (use Not a granite piece for any that is not granite), 3 lettering lines, 1 emblem." };
      var mst = mockStage(action, payload); if (mst) return mst;
      var ml = mockLibrary(action, payload); if (ml) return ml;
      var mp = mockProof(action, payload); if (mp) return mp;
      var ms = mockSettings(action, payload); if (ms) return ms;
      return { error: "Not available in preview" };
    }
    // the browser preview's stand-in for the stage tabs (owner, 2026-12-09): made-up Kanban steps, document types and
    // line items (shaped like beta's answers); the tabs are kept in localStorage; nothing is read from or sent to DeepCarve
    var ST_KEY = "dc.preview.stagetabs";
    var stSteps = [{ id: "17", name: "Ready to Start", kind: "rts" }, { id: "18", name: "Plotting", kind: "step" }, { id: "19", name: "Layout", kind: "step" },
                   { id: "21", name: "Sandblasting", kind: "step" }, { id: "25", name: "Etching", kind: "step", requireSignoff: true }];
    var stTypes = [{ category: "Designs", types: [{ name: "Design Proof" }, { name: "Cut File" }, { name: "Designs Misc", key: "designs_misc" }] },
                   { category: "Production", types: [{ name: "Production Etching", key: "production_etching" }, { name: "CAM File" }] }];
    function stSettings() {
      try { var s = JSON.parse(localStorage.getItem(ST_KEY)); if (s && s.tabs) return s; } catch (e) { /* ignore */ }
      return { version: 1, server: "deepcarve", refreshSeconds: 60, tabs: [{ id: "t-plotting", name: "Plotting", stepId: null, stepName: "Plotting", buckets: [{ name: "Cut File" }] }] };
    }
    function stState(s) { return { settings: s, server: s.server, site: s.server === "beta" ? "beta.deepcarve.online" : "deepcarve.online", label: s.server === "beta" ? "DeepCarve beta" : "DeepCarve",
      signedIn: true, canAdvance: true, servers: [{ key: "deepcarve", label: "DeepCarve", site: "deepcarve.online" }, { key: "beta", label: "DeepCarve beta", site: "beta.deepcarve.online" }] }; }
    function mockStage(action, payload) {
      if (action.indexOf("stage") !== 0 && action !== "getStageTabs" && action !== "setStageTabs") return null;
      var s = stSettings();
      if (action === "getStageTabs") return stState(s);
      if (action === "setStageTabs") {
        var n = payload.settings || {}; n.tabs = (n.tabs || []).map(function (t, i) { t.id = t.id || "t-prev" + Date.now().toString(16).slice(-4) + i; return t; });
        try { localStorage.setItem(ST_KEY, JSON.stringify(n)); } catch (e) { /* ignore */ }
        return stState(n);
      }
      if (action === "stageSteps") return { ok: true, server: payload.server, steps: stSteps };
      if (action === "stageDocTypes") return { ok: true, server: payload.server, groups: stTypes };
      if (action === "stageSignIn" || action === "stageSignOut") return { error: "Signing in works in the DeepCarve Orders docker and in DeepCarve Files, not in the browser preview." };
      if (action === "stageOpen") return { error: "Files cannot be opened from the preview." };
      if (action === "stageUpload") return { ok: false, error: "The preview has no DeepCarve connection." };
      if (action === "stageAdvance") return { ok: false, code: "error", error: "The preview has no DeepCarve connection: nothing was moved." };
      if (action === "stageList") {
        var t = s.tabs.filter(function (x) { return x.id === payload.tabId; })[0];
        if (!t) return { ok: false, code: "no-tab", error: "This tab is not in Settings any more." };
        var step = stSteps.filter(function (x) { return x.id === t.stepId || (t.stepName && x.name.toLowerCase() === t.stepName.toLowerCase()); })[0];
        var site = s.server === "beta" ? "beta.deepcarve.online" : "deepcarve.online";
        if (!step) return { ok: false, code: "no-step", error: "The step " + (t.stepName || "") + " is not on " + site + ".", site: site, server: s.server };
        var sample = (window.__DC_SAMPLE || []).slice(0, step.name === "Plotting" ? 4 : 2);
        var rows = sample.map(function (o, i) {
          return { id: "r" + i, version: "1", lineItem: o.orderId + "-" + (i + 1), order: o.orderId, family: String(o.familyLastName || "SAMPLE").toUpperCase(), color: "Georgia Gray",
                   type: "Upright 24 \u00d7 6 \u00d7 36 in", org: o.organization || "", blocked: i === 2, days: i + 1, daysFrom: "at this step",
                   files: t.buckets.map(function (b, j) { return { bucket: b.name, files: i % 2 && j === 0 ? [] : [{ id: "f" + i + j, name: o.orderId + " " + b.name.toLowerCase().replace(/ /g, "-") + ".dxf", size: 20480 + i * 1000, createdAt: "2026-12-08T10:00:00Z", url: true }] }; }),
                   missing: [], docsError: "" };
        });
        return { ok: true, server: s.server, site: site, label: s.server === "beta" ? "DeepCarve beta" : "DeepCarve", tab: { id: t.id, name: t.name, buckets: t.buckets },
                 step: step, canAdvance: true, advanceNote: null, rows: rows, at: new Date().toISOString() };
      }
      return null;
    }
    // the browser preview's stand-in for the shop library (Library tab, round 3, owner 2026-12-09): made-up designs with
    // the starting folders, no pictures, nothing read or saved on disk and nothing drawn
    var libMock = null;
    function mockLibrary(action, payload) {
      if (action.indexOf("library.") !== 0 || action === "library.importMonuCad" || action === "library.importFlexi") return null;
      if (!libMock) libMock = {
        monument: { folders: ["Benches", "Bevels", "Companions", "Cremation", "Flats", "Infants", "Monu-Cad", "Singles", "Slants", "Uprights"],
          items: [
            { kind: "monument", number: "U-101", name: "Serp top upright", folder: "Uprights", tags: ["serp", "roses"], width: 36, height: 34,
              main: { w: 36, h: 24 }, pieces: 2, emblems: 1, lettering: [{ role: "family", words: "SAMPLE" }], source: "drawn", shopOnly: false, version: 2, saved: "2026-12-09T10:00:00", thumb: false },
            { kind: "monument", number: "FE01", name: "", folder: "Monu-Cad", tags: [], width: 42, height: 30, main: { w: 42, h: 22 }, pieces: 2, emblems: 0,
              lettering: [], source: "monucad", sourceFile: "FE01.mcd", shopOnly: true, version: 1, saved: "2026-12-09T10:05:00", thumb: false }
          ] },
        emblem: { folders: ["Animals", "Borders & Panels", "Floral", "Hobbies", "Military", "Monu-Cad", "Patriotic", "Religious"],
          items: [
            { kind: "emblem", number: "R-12", name: "Praying hands", folder: "Religious", tags: ["hands"], width: 5, height: 6, pieces: 0, emblems: 1,
              lettering: [], source: "drawn", shopOnly: false, version: 1, saved: "2026-12-09T10:10:00", thumb: false }
          ] }
      };
      var kind = payload.kind === "emblem" ? "emblem" : "monument", lib = libMock[kind];
      if (action === "library.list") return { folder: "C:\\Users\\(you)\\Documents\\DeepCarve\\Library", reachable: true, admin: true, linked: true, folders: lib.folders.slice(), items: lib.items.slice() };
      if (action === "library.onlineList") {
        // the online library's answer as the host makes it (Tools\DesignLibrary\OnlineLibrary.cs), searched very simply here
        var all = kind === "emblem" ? [
          { id: "m1", kind: "emblem", name: "Cross with roses", number: "R-1", preview: null, width: 5, height: 6, tags: ["Crosses", "Roses"], f: ["religious", "religious/crosses", "flowers", "flowers/roses"] },
          { id: "m2", kind: "emblem", name: "Praying hands", number: "", preview: null, width: 4, height: 5, tags: ["Praying hands"], f: ["religious", "religious/praying-hands"] }
        ] : [];
        var q = String(payload.q || "").toLowerCase().split(/[^a-z0-9]+/).filter(function (w) { return w && ["a", "an", "and", "the", "with", "of", "in", "on", "for", "to"].indexOf(w) < 0; });
        var fol = payload.folder || "";
        var items = all.filter(function (it) {
          var text = (it.name + " " + it.tags.join(" ") + " " + it.f.join(" ")).toLowerCase();
          return (!fol || it.f.indexOf(fol) >= 0) && q.every(function (w) { return text.indexOf(w.replace(/s$/, "")) >= 0; });
        });
        return { linked: true, read: true, folder: fol, message: all.length ? null : "No templates in your online library yet. (preview only)", total: all.length,
          folders: all.length ? [{ path: "flowers", name: "Flowers", depth: 0, count: 1 }, { path: "flowers/roses", name: "Roses", depth: 1, count: 1 },
                                 { path: "religious", name: "Religious", depth: 0, count: 2 }, { path: "religious/crosses", name: "Crosses", depth: 1, count: 1 },
                                 { path: "religious/praying-hands", name: "Praying hands", depth: 1, count: 1 }] : [],
          items: items };
      }
      if (action === "library.onlinePlace") return { error: "Placing from the online library works in CorelDRAW, not in the browser preview." };
      if (action === "library.thumb") return { png: null };
      if (action === "library.suggest") return { number: "", folder: null, shopOnly: false, selected: 0 };
      if (action === "library.delete") {
        lib.items = lib.items.filter(function (it) { return !(it.folder === payload.folder && it.number === payload.number); });
        return { ok: true, message: "Moved " + payload.number + " to the Deleted folder (preview only)." };
      }
      return { error: "Not available in the browser preview: this works in CorelDRAW." };
    }
    // the browser preview's stand-in for the pictures: the choices only (the slots and their ids are the host's table,
    // PictureSlots.Table), nothing saved on disk and nothing uploaded
    function mockPicture(action, payload, file) {
      if (action === "pictureSlots") {
        var pairs = [];
        ["Ceramic", "Etching"].forEach(function (u) { ["Production", "Proof", "Original"].forEach(function (k) { pairs.push({ use: u, kind: k }); }); });
        return { slots: pairs, formats: ["jpg", "jpeg", "png", "tif", "tiff", "bmp", "gif", "webp", "heic"] };
      }
      if (action === "checkPicture") {
        var nm = file ? file.name : payload.name || fileName(payload.path) || "Pasted picture.png";
        return { picture: { path: payload.path || "C:\\Users\\you\\Pictures\\" + nm, name: nm, size: file ? file.size : 412000, format: picExt(nm),
                            preview: payload.dataUrl || null, pasted: !!payload.dataUrl } };
      }
      if (action === "makeCeramicFiles" || action === "makeEtchingBmp")
        return { error: "Make ceramic files and Make etching BMP work in the DeepCarve Orders docker in CorelDRAW (they use the selection on the page), not in the browser preview." };
      if (action === "pickPicture") return { error: "Add picture opens the Windows file dialog in the DeepCarve Orders docker and in DeepCarve Files, not in the browser preview." };
      if (action === "savePicture") {
        var other = payload.use === PIC_OTHER, ext = picExt(payload.name) === "jpeg" ? "jpg" : picExt(payload.name);
        var rec = { pictureId: "m" + Date.now(), orderId: payload.orderId, use: other ? PIC_OTHER : payload.use, kind: other ? null : payload.kind,
                    format: ext, filePath: "C:\\Users\\you\\Documents\\DeepCarve\\Orders\\" + payload.orderId + "\\pictures\\" + payload.orderId + " " +
                    (other ? "Picture" : payload.use + " " + payload.kind) + "." + ext, createdAt: localDate() + "T09:00:00", uploaded: false, sample: true };
        if (!other) { rec.slotId = 1; rec.slotName = "the matching place"; }
        mockPics.unshift(rec);
        return other ? { picture: rec } : { picture: rec, upload: { ok: false, message: "The preview has no DeepCarve connection." } };
      }
      if (action === "uploadPicture") return { picture: mockPics.filter(function (p) { return p.pictureId === payload.pictureId; })[0], upload: { ok: false, message: "The preview has no DeepCarve connection." } };
      if (action === "listPictures") return { pictures: mockPics.filter(function (p) { return p.orderId === payload.orderId; }) };
      return null;
    }
    function mockTimer(action, payload) {
      var id = payload.orderId || "", t = mockTT[id] = mockTT[id] || { first: 42, rev: 0, added: 0, entries: [] };
      if (action === "timer.add") { t.added += +payload.minutes; t.entries.unshift({ id: String(Date.now()), at: localDate() + "T09:00:00", minutes: +payload.minutes, note: payload.note, kind: payload.minutes < 0 ? "correction" : "added" }); }
      if (action === "timer.sendToDeepCarve") return { ok: false, reason: "notSupported", message: "Sending notes is not connected in the preview.", text: "Design time: first design " + t.first + " min, total " + (t.first + t.rev + t.added) + " min" };
      if (action === "timer.getSettings" || action === "timer.setSettings") return { enabled: true, idleMinutes: 5 };
      return { orderId: id, active: false, running: false, state: "notActive", stateText: "Not timing: this order's drawing is not in front", firstDesignMin: t.first, revisionsMin: t.rev,
               addedMin: t.added, totalMin: t.first + t.rev + t.added, entries: t.entries, idleMinutes: 5, enabled: true };
    }
    function mockSettings(action, payload) {
      if (FILES) return null;
      if (/^timer\./.test(action)) return mockTimer(action, payload);
      if (action === "infoBar.preview" || action === "infoBar.hide") return { error: "The info bar is drawn inside CorelDRAW." };
      if (action === "openTools") return { ok: true };
      return null;
    }
    // DeepCarve Files (?app=files): the Windows folders and the window's own settings
    function mockFiles(action, payload, file) {
      if (!FILES) return null;
      var base = "C:\\Users\\you\\Documents\\DeepCarve\\Orders";
      if (action === "pickFile" || action === "dropFile" || action === "useFile") {
        var name = file ? file.name : payload.path ? fileName(payload.path) : (payload.kind === "plot" ? "tablet-front.svg" : "proof-layout.pdf");
        var fmt = (name.split(".").pop() || "").toLowerCase(), ok = (payload.kind === "plot" ? ctx.plotFormats : ctx.formats).map(function (f) { return f[0]; });
        if (ok.indexOf(fmt) < 0) return { error: (payload.kind === "plot" ? "A plot file must be an SVG, PDF, DXF, PLT or EPS file. " : "A proof must be a PDF, PNG or JPG file. ") + name + " is a ." + fmt + " file." };
        return { artwork: { count: 1, fromFile: true, fileName: name, format: fmt, sizeBytes: file ? file.size : 248000 } };
      }
      if (action === "orderFiles") {
        var saved = mockProofs.concat(mockPlots).filter(function (p) { return p.orderId === payload.orderId; });
        return { orderId: payload.orderId, folder: base + "\\" + payload.orderId, exists: !!saved.length, more: 0,
          files: saved.map(function (p) { return { name: fileName(p.filePath), path: p.filePath, rel: p.plotId ? "plots" : "proofs", size: 248000, modified: p.createdAt, format: p.format }; }) };
      }
      if (action === "listDir") {
        var at = payload.path || base, inOrders = at === base, sample = (window.__DC_SAMPLE || []).slice(0, 6);
        return { path: at, name: at.split("\\").pop(), parent: inOrders ? "C:\\Users\\you\\Documents\\DeepCarve" : base, isOrders: inOrders, more: 0,
          places: [{ name: "Orders", path: base }, { name: "Desktop", path: "C:\\Users\\you\\Desktop" }, { name: "Documents", path: "C:\\Users\\you\\Documents" }, { name: "Downloads", path: "C:\\Users\\you\\Downloads" }, { name: "This PC", path: "::pc" }],
          entries: inOrders ? sample.map(function (o) { return { name: o.orderId, path: base + "\\" + o.orderId, dir: true, modified: localDate() + "T00:00:00" }; })
            : [{ name: "proofs", path: at + "\\proofs", dir: true, modified: localDate() + "T00:00:00" },
               { name: "layout-final.pdf", path: at + "\\layout-final.pdf", size: 1843200, modified: localDate() + "T00:00:00", format: "pdf", proof: true, plot: true },
               { name: "tablet-front.svg", path: at + "\\tablet-front.svg", size: 96500, modified: localDate() + "T00:00:00", format: "svg", plot: true },
               { name: "family-notes.docx", path: at + "\\family-notes.docx", size: 20480, modified: localDate() + "T00:00:00", format: "docx" }] };
      }
      if (action === "openFolder" || action === "openFile" || action === "openPath" || action === "revealPath") return { error: "Folders and files cannot be opened from the preview." };
      if (action === "getKeepOnTop") {
        var on = true;
        try { on = localStorage.getItem("dc.files.top") !== "0"; } catch (e) { /* ignore */ }
        return { keepOnTop: on };
      }
      if (action === "getSettings" || action === "setSettings") {
        var top = true;
        try { top = localStorage.getItem("dc.files.top") !== "0"; } catch (e) { /* ignore */ }
        if (action === "setSettings" && typeof payload.keepOnTop === "boolean") { top = payload.keepOnTop; try { localStorage.setItem("dc.files.top", top ? "1" : "0"); } catch (e) { /* ignore */ } }
        return { settings: { keepOnTop: top, localFolder: "C:\\Users\\you\\Documents\\DeepCarve\\Files", localFolderSet: "", localFolderFrom: "default", localFolderOk: true },
                 plotRules: [{ pieceType: "Tablet", service: "Etching", plotFiles: 2 }] };
      }
      if (action === "chooseLocalFolder" || action === "openLocalFolder") return { error: "Choosing and opening folders works in DeepCarve Files, not in the browser preview." };
      // the top bar's window buttons (move, maximize, minimize, close): only the real window has them
      if (action === "window") return { ok: false, preview: true };
      return null;
    }
    // proofs, plot files, the artwork picture and the Settings page
    function mockProof(action, payload) {
      if (action === "placeFile") return { ok: true };
      if (action === "revealFile") return { error: "Folders cannot be opened from the preview." };
      if (action === "useWorkspace") return { ok: true };
      if (action === "getSettings" || action === "setSettings") {
        var st = { autosave: true, autosaveMinutes: 5 };
        try { st = JSON.parse(localStorage.getItem("dc.settings.v1")) || st; } catch (e) { /* ignore */ }
        if (action === "setSettings") {
          if (typeof payload.autosave === "boolean") st.autosave = payload.autosave;
          if (payload.autosaveMinutes) st.autosaveMinutes = Math.max(1, Math.min(120, payload.autosaveMinutes));
          try { localStorage.setItem("dc.settings.v1", JSON.stringify(st)); } catch (e) { /* ignore */ }
        }
        return { settings: st, plotRules: [{ pieceType: "Tablet", service: "Etching", plotFiles: 2 }, { pieceType: "Tablet", service: "Shape Carving", plotFiles: 2 }, { pieceType: "Base", service: "Etching", plotFiles: 2 }],
                 workspace: { available: true, active: false, current: "Default" } };
      }
      if (action === "listPlots") return { plots: mockPlots.filter(function (p) { return !payload.orderId || p.orderId === payload.orderId; }) };
      if (action === "submitPlot") {
        var po = JSON.parse(JSON.stringify(ctx.order(payload.orderId)));
        po.items.forEach(function (it) { if (it.itemNumber === payload.itemNumber && (!it.productionStage || it.productionStage === "Design")) it.productionStage = "Plotting"; });
        var plot = { plotId: "p" + mockPlots.length, orderId: payload.orderId, itemNumber: payload.itemNumber, slot: payload.slot || 1, notes: payload.notes, format: payload.format,
          filePath: "preview\\" + payload.orderId + "-" + payload.itemNumber + "-plot" + (payload.slot || 1) + "-" + localDate().replace(/-/g, "") + "-000000." + payload.format, createdAt: localDate() + "T00:00:00", uploaded: false };
        mockPlots.unshift(plot);
        (window.__DC_SAMPLE || []).forEach(function (s, i, a) { if (s.orderId === po.orderId) a[i] = po; });
        return { plot: plot, order: po, upload: { ok: false, message: "The preview has no DeepCarve connection." } };
      }
      if (action === "getArtwork") {
        var svg = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 360 240"><rect x="6" y="6" width="348" height="228" rx="96" ry="60" fill="#e5e7eb" stroke="#374151" stroke-width="3"/>' +
          '<text x="180" y="110" font-family="Georgia,serif" font-size="30" text-anchor="middle" fill="#111827">SAMPLE</text>' +
          '<text x="180" y="150" font-family="Georgia,serif" font-size="16" text-anchor="middle" fill="#374151">preview artwork</text></svg>';
        return { artwork: { count: 3, widthInches: 36, heightInches: 24, documentName: "Preview", dataUrl: "data:image/svg+xml;charset=utf-8," + encodeURIComponent(svg) } };
      }
      if (action === "listProofs") return { proofs: mockProofs.filter(function (p) { return !payload.orderId || p.orderId === payload.orderId; }) };
      if (action === "submitProof") {
        var o = ctx.order(payload.orderId), order = JSON.parse(JSON.stringify(o));
        order.proofVersion = Math.max(order.proofVersion || 0, payload.version);
        if (payload.send) {
          order.items.forEach(function (it) { if (payload.itemNumbers.indexOf(it.itemNumber) >= 0) it.proofStatus = "Proof in Process"; });
          if (payload.wholeOrder) order.status = "Proof in Process";
        }
        var proof = { proofId: "m" + mockProofs.length, orderId: payload.orderId, itemNumbers: payload.itemNumbers, wholeOrder: payload.wholeOrder, version: payload.version,
          notes: payload.notes, send: payload.send, format: payload.format, filePath: "preview\\" + payload.orderId + "-v" + payload.version + (payload.wholeOrder ? "" : "-item" + payload.itemNumbers.join("-")) + "." + payload.format, createdAt: localDate() + "T00:00:00", uploaded: false, emailed: false };
        mockProofs.unshift(proof);
        (window.__DC_SAMPLE || []).forEach(function (s, i, a) { if (s.orderId === order.orderId) a[i] = order; });
        return { proof: proof, order: order, upload: { ok: false, message: "The preview has no DeepCarve connection." } };
      }
      return null;
    }
    return mock;
  }

  // ?stress=N: the sample orders cloned to N orders, spread over made-up shops, to try the list with many orders
  function stress(sample, n) {
    var orgs = ["Gemstone Memorials", "Heritage Monument Co.", "Riverside Memorial Works", "Three Rivers Granite & Bronze",
      "Blue Ridge Memorials", "Lakeshore Monument", "Prairie Stone Works", "Cumberland Granite", "Old Town Memorial Co."];
    var out = [];
    for (var i = 0; i < n; i++) {
      var o = JSON.parse(JSON.stringify(sample[i % sample.length]));
      var org = i % orgs.length;
      o.orderId = ("000" + (org + 2)).slice(-4) + "-26-" + ("0000" + (n - i)).slice(-4);
      o.organization = orgs[org];
      if (i % 97 === 0) o.familyLastName = "Featherstonehaugh-Montgomery-Vandenberg";
      o.items.forEach(function (it) { it.orderId = o.orderId; });
      out.push(o);
    }
    return out;
  }

  return { create: create, stress: stress };
})();
