/* DeepCarve Orders docker UI. Spec: docs/docker-ui-spec.md
   - Host bridge: window.chrome.webview (Docker/WebBridge.cs). { id, action, payload } -> { id, payload }.
   - Plain browser (no bridge): ui/preview-mock.js (DCMock, loaded only then) plays the host with sample-orders.json;
     ?stress=N clones it to N orders.
   - DeepCarve sign-in: the host says { connected, account, site, sample } (ready, getAccount, signIn, signOut and the
     "connection" event). Signed out, the orders are SAMPLE orders; signed in, they are the user's DeepCarve orders.
   - All filter / sort / group / search goes through queryOrders(): the seam where server paging lands later. */
(function () {
  "use strict";

  // the SAMPLE orders' proof statuses, then (Q3, 2026-12-07) a signed-in order's own DeepCarve status as the add-on gives it
  // (DeepCarveMapper.SiteStatus): Revise first (it needs work), then the order's stages in their order
  var STATUS_ORDER = ["Draft", "Pending", "Need to Revise", "Proof in Process", "Rejected", "Approved",
                      "Revise", "Design uploaded", "Confirmed", "Production", "Ready to Ship", "Ready to Deliver", "Delivered"];
  // DeepCarve's status values stay as they are (data, colours); the screens show them in plain words
  var STATUS_LABEL = { "Need to Revise": "Needs revision", "Proof in Process": "Proof in process" };
  function stLabel(s) { return STATUS_LABEL[s] || s || "Draft"; }
  var FLAT_CHUNK = 100, STORE_KEY = "dc.orders.view.v1";
  var hasHost = !!(window.chrome && window.chrome.webview);
  // DeepCarve Files: the same page in a window of its own, outside CorelDRAW (DeepCarveFiles.exe opens
  // index.html?app=files). Proof and plot files come from Windows folders, not the CorelDRAW selection.
  var FILES = /[?&]app=files(&|$)/.test(location.search);
  if (FILES) document.documentElement.classList.add("app-files");
  var $ = function (id) { return document.getElementById(id); };
  var el = DCPage.el, closest = DCPage.closest;   // ui/common/page-kit.js (loaded before this file)

  var all = [];            // every order in memory
  var byId = {};
  var loaded = false, loadFailed = false, loadError = "";
  // The DeepCarve sign-in as the host reports it. sample: the orders shown are the built-in samples.
  var ACC = { connected: false, account: null, sample: true }, accBusy = false, accNote = "";
  var upBusy = {};         // proofs being uploaded to DeepCarve, by proof id
  var view = { groups: [], flat: [], counts: {} };   // last queryOrders() result
  var S = {                // view state (persisted except q / selection)
    tab: "orders", groupBy: "status", sort: "oldest",
    orgs: [], statuses: [], types: [], cat: "__all",
    q: "", shown: {}, selectedId: null, detailId: null, pieces: [], pendingPiece: null, allOrgs: false
  };

  // ---- persistence ---------------------------------------------------------
  function save() {
    try {
      localStorage.setItem(STORE_KEY, JSON.stringify({
        tab: S.tab, groupBy: S.groupBy, sort: S.sort, orgs: S.orgs, statuses: S.statuses, types: S.types, cat: S.cat
      }));
    } catch (e) { /* storage unavailable: defaults apply */ }
  }
  function restore() {
    try {
      var v = JSON.parse(localStorage.getItem(STORE_KEY) || "null");
      if (!v) return;
      ["tab", "groupBy", "sort", "orgs", "statuses", "types", "cat"].forEach(function (k) { if (v[k] != null) S[k] = v[k]; });
    } catch (e) { /* ignore */ }
    // the Proofs and Plot tabs were removed (2026-12-09) and an unknown tab is Orders. A stage tab ("st:<id>") is known
    // only once this PC's stage tabs are read (ui/stage-tabs.js): Orders until then, and that tab again if it is still there.
    if (DCStageModel.isStage(S.tab)) wantStage = S.tab;
    S.tab = DCStageModel.restoreTab(S.tab, []);
  }
  var wantStage = null;
  // the section of a tab: every stage tab shows the one #mod-stage
  function modOf(tab) { return DCStageModel.isStage(tab) ? "mod-stage" : "mod-" + tab; }
  // hides every tab's section (Settings and Dev notes open over them)
  function hideModules() { [].forEach.call(document.querySelectorAll('section.module[id^="mod-"]'), function (m) { m.hidden = true; }); }

  // ---- host bridge ---------------------------------------------------------
  var pending = {}, reqSeq = 0;
  // file: a File dropped on the page. It travels beside the message, so the host can read its path.
  function send(action, payload, file) {
    var id = "r" + (++reqSeq);
    return new Promise(function (resolve) {
      pending[id] = resolve;
      if (hasHost) {
        var text = JSON.stringify({ id: id, action: action, payload: payload || {} });
        if (file && window.chrome.webview.postMessageWithAdditionalObjects) window.chrome.webview.postMessageWithAdditionalObjects(text, [file]);
        else window.chrome.webview.postMessage(text);
      }
      else previewMock().then(function (mock) { setTimeout(function () { delete pending[id]; resolve(mock(action, payload || {}, file)); }, 60); });
    });
  }
  if (hasHost) {
    window.chrome.webview.addEventListener("message", function (e) {
      var msg = e.data;
      try { if (typeof msg === "string") msg = JSON.parse(msg); } catch (_) { return; }
      if (msg && msg.id && pending[msg.id]) {
        var r = pending[msg.id]; delete pending[msg.id];
        if (msg.payload && msg.payload.locked) lockedNote(msg.payload.error);   // no active DeepCarve subscription: the note with Sign in
        r(msg.payload);
      }
      else if (msg && msg.type === "subscription") lockedNote(msg.payload && msg.payload.locked ? msg.payload.message : "");
      else if (msg && msg.type === "connection") applyConn(msg.payload);
      else if (msg && msg.type === "artboard") followArtboard(msg.payload && msg.payload.orderId);
      else if (msg && msg.type === "command" && msg.payload) hostCommand(msg.payload.name);
      else if (msg && msg.type === "workspace" && msg.payload) { fillWorkspace(msg.payload.state); if (msg.payload.error) $("setWs").textContent = msg.payload.error; }
      else if (msg && msg.type === "hostNote" && msg.payload) {
        if (S.tab === "orders" && !$("detailView").hidden && $("setView").hidden && $("devView").hidden) proofMsg(msg.payload.text); else cmdNote(msg.payload.text);
      }
      else if (msg && msg.type === "companySyncPrompt" && msg.payload) companySyncAsk(msg.payload);
      else if (msg && msg.type === "timer") ttUpdate(msg.payload);
      else if (msg && msg.type === "autosaved" && msg.payload) {
        lastAutosave[msg.payload.orderId] = String(msg.payload.at || "").slice(11, 16);
        if (S.detailId === msg.payload.orderId && byId[S.detailId] && !$("detailView").hidden) setOpenLabel(byId[S.detailId]);
      }
    });
  }
  // The DeepCarve tools are locked (no active DeepCarve subscription; the host says so with locked: true): one note at
  // the top of the page with Sign in. "" hides it. Signing in, the orders and the saved files keep working.
  function lockedNote(text) {
    DCPage.lockedNote(text, function () { signInOut("signIn"); });   // ui/common/page-kit.js
  }
  // ---- browser preview ---------------------------------------------------------
  // No host (a plain browser): ui/preview-mock.js plays the host. app.js loads it only then, so the DeepCarve Orders
  // docker in CorelDRAW and DeepCarve Files never load it.
  var mockLoad = null;
  function previewMock() {
    return mockLoad || (mockLoad = new Promise(function (resolve) {
      var sc = document.createElement("script");
      sc.src = "preview-mock.js";
      sc.onload = function () {
        resolve(window.DCMock.create({ files: FILES, order: function (id) { return byId[id]; }, footer: SHEET_FOOTER_START, fileName: fileName,
          picExt: picExt, localDate: localDate, picOther: PIC_OTHER, formats: FORMATS, plotFormats: PLOT_FORMATS, hostCommand: hostCommand }));
      };
      sc.onerror = function () { resolve(function () { return { error: "The browser preview could not load preview-mock.js." }; }); };
      document.head.appendChild(sc);
    }));
  }

  // ---- helpers -------------------------------------------------------------
  // el(tag, cls, text) and closest(node, sel) are set at the top, from ui/common/page-kit.js (shared with settings.js)
  function statusEl(status) {
    var s = el("span", "status");
    var d = el("span", "dot"); d.setAttribute("data-status", status || "Draft");
    s.appendChild(d); s.appendChild(document.createTextNode(stLabel(status)));
    return s;
  }
  function arr(v) { return Array.isArray(v) ? v : (v ? [v] : []); }
  function digits(s) { return String(s || "").replace(/[^0-9]/g, ""); }
  function fmtSize(n) {
    n = +n || 0;
    if (n < 1024) return n + " bytes";
    if (n < 1024 * 1024) return Math.max(1, Math.round(n / 1024)) + " KB";
    return (n / 1048576).toFixed(n < 10485760 ? 1 : 0) + " MB";
  }
  function fmtDate(v) {
    if (!v) return "";
    var m = /^(\d{4})-(\d{2})-(\d{2})/.exec(String(v));
    if (!m) return "";
    return (+m[3]) + " " + ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"][+m[2] - 1] + " " + m[1];
  }
  function urgency(st) { var i = STATUS_ORDER.indexOf(st); return i < 0 ? 99 : i; }
  // An order shows the MOST URGENT status among itself and its pieces (STATUS_ORDER = urgency order).
  function eff(o) {
    var best = o.status || "Draft";
    (o.items || []).forEach(function (it) { if (it.proofStatus && urgency(it.proofStatus) < urgency(best)) best = it.proofStatus; });
    return best;
  }
  function typesOf(o) {
    var seen = {}, out = [];
    (o.items || []).forEach(function (it) { var t = it.pieceType || "Piece"; if (!seen[t]) { seen[t] = 1; out.push(t); } });
    return out;
  }
  function bold(parent, text, q) {       // matched text in heavier weight, no background
    var i = q ? text.toLowerCase().indexOf(q.toLowerCase()) : -1;
    if (i < 0) { parent.textContent = text; return; }
    parent.appendChild(document.createTextNode(text.slice(0, i)));
    parent.appendChild(el("b", null, text.slice(i, i + q.length)));
    parent.appendChild(document.createTextNode(text.slice(i + q.length)));
  }
  // A small (?) icon: hover shows the explanation as a tooltip, a click or Enter shows it in a bubble (#tipPop).
  function helpEl(text, label) {
    var b = el("button", "help", "?"); b.type = "button";
    b.setAttribute("data-help", text); b.setAttribute("aria-label", label || "Help"); b.title = text;
    return b;
  }
  function showTip(btn) {
    var p = $("tipPop"), text = btn.getAttribute("data-help");
    if (!p.hidden && p._for === btn) { p.hidden = true; p._for = null; return; }
    closePopovers();
    p.textContent = text; p._for = btn; p.hidden = false;
    var r = btn.getBoundingClientRect(), w = Math.min(260, window.innerWidth - 16);
    p.style.width = w + "px";
    p.style.left = Math.max(8, Math.min(r.left + r.width / 2 - w / 2, window.innerWidth - w - 8)) + "px";
    var below = r.bottom + 6, h = p.offsetHeight;
    p.style.top = (below + h > window.innerHeight - 8 && r.top - h - 6 > 8 ? r.top - h - 6 : below) + "px";
  }
  // ---- slots kept for features wired in by the integrator ----------------------
  // window.DeepCarveSlots.<name> = function (slotEl, ctx) { ... } fills a slot; the slot shows only when it has content.
  //   timeTracker     order detail, under the order's heading           ctx = { order }
  //   infoBarPreview  proof confirm screen, beside Preview and Print    ctx = { proof, order }
  window.DeepCarveSlots = window.DeepCarveSlots || {};
  function fillSlot(name, node, ctx) {
    if (!node) return;
    node.textContent = "";
    var fn = window.DeepCarveSlots[name];
    if (typeof fn === "function") {
      try { fn(node, ctx || {}); } catch (e) {
        if (window.console) console.error(e);
        node.textContent = "";
        node.appendChild(el(node.tagName === "SPAN" ? "span" : "p", "note warn", name === "timeTracker" ? "The design time could not be shown." : "This part could not be shown."));
      }
    }
    node.hidden = !node.childNodes.length;
  }

  // ---- the order's design time and the proof info bar preview: ui/orders-slots.js (DCOrders.slots, loaded before this file) ----
  var slotKit = DCOrders.slots({ $: $, el: el, closest: closest, send: send, helpEl: helpEl, fmtStamp: fmtStamp, copy: copy,
    copyFailed: function () { return COPY_FAILED; }, files: FILES, hasHost: hasHost });
  var ttAct = slotKit.ttAct, ttUpdate = slotKit.ttUpdate;
  // ---- the Library tab's shop library: ui/orders-library.js (DCOrders.library, loaded before this file; owner, 2026-12-09) ----
  var libKit = FILES ? null : DCOrders.library({ $: $, el: el, closest: closest, send: send });
  var facets = { org: [], type: [] };          // every organization / item type present in the data
  function narrowed(list, allKeys) { return list.length > 0 && list.length < allKeys.length; }
  function filtersActive() {
    return (narrowed(S.orgs, facets.org) ? S.orgs.length : 0) + S.statuses.length + (narrowed(S.types, facets.type) ? S.types.length : 0);
  }

  // ---- the one query function ----------------------------------------------
  var SORTS = {
    oldest: function (a, b) { return String(a.receivedOn || "").localeCompare(String(b.receivedOn || "")) || a.orderId.localeCompare(b.orderId); },
    newest: function (a, b) { return String(b.receivedOn || "").localeCompare(String(a.receivedOn || "")) || a.orderId.localeCompare(b.orderId); },
    family: function (a, b) { return (a.familyLastName || "").localeCompare(b.familyLastName || "") || a.orderId.localeCompare(b.orderId); },
    id: function (a, b) { return a.orderId.localeCompare(b.orderId); }
  };
  function rank(o, q) {
    var isId = /^[0-9\- ]+$/.test(q);
    if (isId) {
      var qd = digits(q), od = digits(o.orderId), last = o.orderId.split("-").pop();
      if (!qd) return -1;
      if (od === qd || +last === +qd && qd.length <= last.length) return 0;
      if (od.slice(-qd.length) === qd) return 1;
      if (od.indexOf(qd) >= 0) return 2;
      return -1;
    }
    var ql = q.toLowerCase(), fam = (o.familyLastName || "").toLowerCase();
    if (fam.indexOf(ql) === 0) return 3;
    if (fam.indexOf(ql) > 0) return 4;
    if (arr(o.inscription && o.inscription.names).join(" ").toLowerCase().indexOf(ql) >= 0) return 5;
    return -1;
  }
  function queryOrders() {
    var q = S.q.trim(), searching = q.length >= 2;
    var counts = { org: {}, status: {}, type: {}, total: all.length };
    all.forEach(function (o) {
      var st = eff(o);
      counts.org[o.organization] = (counts.org[o.organization] || 0) + 1;
      counts.status[st] = (counts.status[st] || 0) + 1;
      typesOf(o).forEach(function (t) { counts.type[t] = (counts.type[t] || 0) + 1; });
    });
    facets.org = Object.keys(counts.org).sort(); facets.type = Object.keys(counts.type).sort();
    var orgOk = function (o) { return !S.orgs.length || S.orgs.indexOf(o.organization) >= 0; };
    var statusOk = function (o) { return !S.statuses.length || S.statuses.indexOf(eff(o)) >= 0; };
    var typeOk = function (o) { return !S.types.length || typesOf(o).some(function (t) { return S.types.indexOf(t) >= 0; }); };

    if (searching) {
      S.pendingPiece = null;
      var run = function (qq) {
        var hits = [], hidden = 0;
        all.forEach(function (o) {
          var r = rank(o, qq);
          if (r < 0) return;
          if (!S.allOrgs && !orgOk(o)) { hidden++; return; }
          hits.push({ o: o, r: r });
        });
        hits.sort(function (a, b) { return a.r - b.r || SORTS.oldest(a.o, b.o); });
        return { hits: hits, hidden: hidden };
      };
      var res = run(q), m;
      if (!res.hits.length && (m = /^(.*\d)-(\d{1,2})$/.exec(q))) {      // "0052-2" = order + item
        var res2 = run(m[1]);
        if (res2.hits.length) { res = res2; S.pendingPiece = +m[2]; }
      }
      var flat = res.hits.map(function (h) { return h.o; });
      return { searching: true, q: q, groups: [], flat: flat, hiddenByOrg: res.hidden, counts: counts };
    }

    var rows = all.filter(function (o) { return orgOk(o) && statusOk(o) && typeOk(o); }).sort(SORTS[S.sort] || SORTS.oldest);
    if (S.groupBy === "none") return { searching: false, groups: [], flat: rows, counts: counts, ungrouped: true };

    var key = S.groupBy === "organization" ? "organization" : "status", map = {}, order = [];
    rows.forEach(function (o) { var k = (key === "status" ? eff(o) : o[key]) || "—"; if (!map[k]) { map[k] = []; order.push(k); } map[k].push(o); });
    if (key === "status") order.sort(function (a, b) { return urgency(a) - urgency(b); }); else order.sort();
    var groups = order.map(function (k) { return { key: k, isStatus: key === "status", rows: map[k] }; });
    // Categories are tabs: one category (or All) is listed at a time.
    var active = groups.filter(function (g) { return g.key === S.cat; })[0];
    return { searching: false, groups: groups, flat: active ? active.rows : rows, total: rows.length,
             cat: active ? active.key : "__all", catIsStatus: !!active && key === "status", tabsAreStatus: key === "status", counts: counts };
  }

  // ---- list rendering ------------------------------------------------------
  function colsEl() {
    var c = el("div", "cols");
    ["Order", "Organization", "Received", "Pieces", "Proof"].forEach(function (t, i) { c.appendChild(el("span", i > 1 ? "num" : null, t)); });
    c.children[0].title = "Order ID, with the family name under it"; c.children[1].title = "Organization";
    c.children[2].title = "Date received"; c.children[3].title = "Number of pieces";
    c.children[4].title = "Proof version: how many times a proof has come back for revision";
    return c;
  }
  // The proof version as the screens show it: "v2", or a dash when no proof has come back yet.
  function verText(v) { return v ? "v" + v : "—"; }
  function verTip(v) { return v ? "Proof version " + v + ": it has come back for revision " + v + (v === 1 ? " time" : " times") : "No proof has come back for revision"; }
  // One grid per row: Order (ID over family) | Organization | Received | Pcs | Ver; status sits under the numbers.
  function rowEl(o, q, hideStatus) {
    var r = el("div", "row" + (o.orderId === S.selectedId ? " selected" : ""));
    r.setAttribute("data-id", o.orderId); r.tabIndex = -1;
    var id = el("span", "oid"), fam = el("span", "fam"), org = el("span", "c-org", o.organization || "");
    bold(id, o.orderId, q && /^[0-9\- ]+$/.test(q) ? q.trim() : "");
    bold(fam, o.familyLastName || "(no family name)", q && !/^[0-9\- ]+$/.test(q) ? q : "");
    fam.title = o.familyLastName || ""; org.title = o.organization || "";
    var n = (o.items || []).length, v = o.proofVersion || 0;
    var ver = el("span", "c-ver" + (v ? "" : " zero"), verText(v));
    ver.title = verTip(v);
    r.appendChild(id); r.appendChild(org);
    r.appendChild(el("span", "c-date", fmtDate(o.receivedOn)));
    r.appendChild(el("span", "c-pcs", String(n)));
    r.appendChild(ver); r.appendChild(fam);
    if (!hideStatus) r.appendChild(statusEl(eff(o)));       // the status tab already says it
    var cw = o.changedInDeepCarve;                          // changed in DeepCarve since this PC opened it (until opened)
    if (cw && cw.length) {
      var cg = el("span", "chg"); cg.appendChild(el("span", "dot")); cg.appendChild(document.createTextNode("Changed in DeepCarve"));
      cg.title = cw.join("\n"); r.appendChild(cg);
    }
    return r;
  }
  // Category tabs, styled like browser tabs. When they do not all fit, the tabs that are not
  // selected shrink (status tabs to dot + count) and the selected one keeps its name.
  function renderCats() {
    var c = $("cats"), show = loaded && !loadFailed && all.length && !view.searching && !view.ungrouped && view.groups.length;
    c.hidden = !show;
    if (!show) return;
    c.textContent = "";
    var tab = function (key, label, count, status) {
      var b = el("button", "cat" + (status ? "" : " nodot")); b.setAttribute("role", "tab"); b.setAttribute("data-cat", key);
      b.setAttribute("aria-selected", view.cat === key ? "true" : "false");
      if (status) { var d = el("span", "dot"); d.setAttribute("data-status", status); b.appendChild(d); }
      b.appendChild(el("span", "cat-label", label)); b.appendChild(el("span", "cat-count", String(count)));
      b.title = label + ": " + count + (count === 1 ? " order" : " orders");
      b.setAttribute("aria-label", b.title);
      c.appendChild(b);
    };
    tab("__all", "All", view.total);
    view.groups.forEach(function (g) { tab(g.key, g.isStatus ? stLabel(g.key) : g.key, g.rows.length, g.isStatus ? g.key : null); });
    fitCats();
  }
  // Fit order: one row of full names -> two stacked rows of full names -> one row of dots + counts.
  // Family names that do not fit: stack onto two lines at a smaller size, then step the size down again until
  // the whole name shows; only a name that still cannot fit at the smallest size is cut with "...".
  var FAM_SIZES = [11, 10];          // a stacked name is always set smaller than the one-line 13px
  function fitNames() {
    var out = $("outlet"); if (!out.getClientRects().length) return;
    var fams = out.querySelectorAll(".row .fam"), i, f, cut = [];
    for (i = 0; i < fams.length; i++) { f = fams[i]; if (f.className !== "fam") { f.className = "fam"; f.style.fontSize = ""; } }
    for (i = 0; i < fams.length; i++) if (fams[i].scrollWidth > fams[i].clientWidth + 1) cut.push(fams[i]);   // read pass
    cut.forEach(function (f) {
      f.className = "fam stack";
      for (var s = 0; s < FAM_SIZES.length; s++) {
        f.style.fontSize = FAM_SIZES[s] + "px";
        if (f.scrollHeight <= f.clientHeight + 1) return;
      }
      f.className = "fam stack x3";      // last resort for a very long name: a third line at the smallest size
    });
  }
  function fitAll() { fitCats(); fitNames(); }
  function fitCats() {
    var c = $("cats"); if (c.hidden || !c.getClientRects().length) return;
    c.classList.remove("compact", "wrap");
    var over = function () { return c.scrollWidth > c.clientWidth + 1; };
    if (over()) {
      c.classList.add("wrap");
      var tops = {}, last = 0;
      [].forEach.call(c.children, function (t) { tops[t.offsetTop] = 1; last = Math.max(last, t.offsetTop); });
      if (Object.keys(tops).length > 2 || over()) { c.classList.remove("wrap"); c.classList.add("compact"); }
      else [].forEach.call(c.children, function (t, i) {
        t.classList.toggle("upper", t.offsetTop < last);
        t.classList.toggle("rs", i > 0 && t.offsetTop !== c.children[i - 1].offsetTop);   // first tab of a row: no separator
      });
    }
    var sel = c.querySelector('[aria-selected="true"]');
    if (sel && over()) c.scrollLeft = Math.max(0, sel.offsetLeft - 24);
  }
  function moreEl(key, left, chunk) {
    var m = el("div", "more");
    var b = el("button", "link", "Show " + Math.min(chunk, left) + " more (" + left + " left)");
    b.setAttribute("data-more", key);
    m.appendChild(b);
    return m;
  }
  function emptyEl(title, text, links) {
    var e = el("div", "empty");
    e.appendChild(el("h2", null, title));
    if (text) e.appendChild(el("p", null, text));
    (links || []).forEach(function (l) { var b = el("button", "link", l[0]); b.setAttribute("data-act", l[1]); e.appendChild(b); });
    return e;
  }
  function renderList() {
    var out = $("outlet"), frag = document.createDocumentFragment();
    renderChrome();
    if (!loaded) {
      for (var i = 0; i < 8; i++) { var s = el("div", "skel"); s.appendChild(el("i")); s.appendChild(el("i")); frag.appendChild(s); }
    } else if (loadFailed) {
      var l = el("div", "line"); l.appendChild(el("span", null, "Could not load orders." + (loadError ? " " + loadError : "")));
      var rb = el("button", "link", "Retry"); rb.setAttribute("data-act", "refresh"); l.appendChild(rb); frag.appendChild(l);
    } else {
      view = queryOrders();
      if (all.length && !view.searching && !view.ungrouped && view.cat !== undefined && S.cat !== view.cat) { S.cat = view.cat; save(); }
      if (!all.length) {
        frag.appendChild(emptyEl("No open orders", "Orders of your organizations are listed here."));
      } else if (view.searching) {
        var info = el("div", "line");
        info.appendChild(el("span", null, view.flat.length + (view.flat.length === 1 ? " result" : " results") + " · all statuses"));
        frag.appendChild(info);
        if (!view.flat.length && !view.hiddenByOrg)
          frag.appendChild(emptyEl("No orders match “" + view.q + "”.", null, [["Clear search", "clearSearch"]]));
        if (view.flat.length) frag.appendChild(colsEl());
        appendChunk(frag, "__flat", view.flat, FLAT_CHUNK, view.q);
        if (view.hiddenByOrg) {
          var h = el("div", "line"), hb = el("button", "link", view.hiddenByOrg + " more in other organizations · Show");
          hb.setAttribute("data-act", "allOrgs"); h.appendChild(hb); frag.appendChild(h);
        }
      } else if (!view.flat.length && view.cat !== undefined && !view.groups.length || view.ungrouped && !view.flat.length) {
        frag.appendChild(emptyEl("No orders match these filters.", null, [["Clear filters", "clearFilters"]]));
      } else if (view.ungrouped) {
        frag.appendChild(colsEl());
        appendChunk(frag, "__flat", view.flat, FLAT_CHUNK, "");
      } else {
        frag.appendChild(colsEl());
        appendChunk(frag, "cat:" + view.cat, view.flat, FLAT_CHUNK, "", view.catIsStatus);
      }
    }
    renderCats();
    out.textContent = "";
    out.appendChild(frag);
    fitNames();
  }
  function appendChunk(frag, key, rows, chunk, q, hideStatus) {
    var n = Math.min(rows.length, S.shown[key] || chunk);
    for (var i = 0; i < n; i++) frag.appendChild(rowEl(rows[i], q, hideStatus));
    if (rows.length > n) frag.appendChild(moreEl(key, rows.length - n, chunk));
  }
  function renderChrome() {
    var n = filtersActive(), badge = $("filterBadge"), sum = $("summary");
    badge.hidden = !n; badge.textContent = n;
    $("qClear").hidden = !S.q;
    if (n && S.q.trim().length < 2) {
      var parts = [];
      if (narrowed(S.orgs, facets.org)) parts.push(S.orgs[0] + (S.orgs.length > 1 ? " +" + (S.orgs.length - 1) : ""));
      if (S.statuses.length) parts.push(S.statuses.length === 1 ? stLabel(S.statuses[0]) : S.statuses.length + " statuses");
      if (narrowed(S.types, facets.type)) parts.push(S.types.length === 1 ? S.types[0] : S.types.length + " piece types");
      sum.textContent = "";
      sum.appendChild(el("span", null, parts.join(" · ")));
      var c = el("button", "link", "Clear"); c.setAttribute("data-act", "clearFilters"); sum.appendChild(c);
      sum.hidden = false;
    } else sum.hidden = true;
  }
  function markSelected(id) {
    var out = $("outlet"), old = out.querySelector(".row.selected");
    if (old) old.classList.remove("selected");
    S.selectedId = id;
    var rows = out.querySelectorAll(".row");
    for (var i = 0; i < rows.length; i++) if (rows[i].getAttribute("data-id") === id) { rows[i].classList.add("selected"); return rows[i]; }
    return null;
  }

  // ---- order detail --------------------------------------------------------
  var listScroll = 0;
  // artboardId: the order whose artboard is the active CorelDRAW document.
  var artboardId = null, artBusy = null, artError = null, followOnLoad = true;
  function openArtboard(id) {
    if (artBusy === id) return;
    artBusy = id; artError = null; setOpenLabel(byId[id]);
    send("openArtboard", { orderId: id }).then(function (res) {
      if (artBusy === id) artBusy = null;
      if (res && res.artboard) artboardId = id;
      else artError = { id: id, text: (res && res.error) || "The drawing could not be opened." };
      if (S.detailId && byId[S.detailId]) setOpenLabel(byId[S.detailId]);
    });
  }
  // CorelDRAW switched to another document: show that order (unless a proof or plot file is being confirmed).
  function followArtboard(id) {
    artboardId = id || null;
    if (artError && artError.id === artboardId) artError = null;
    if (!loaded) return;
    var busy = P || !$("proofView").hidden || !$("sheetView").hidden || !$("devView").hidden || !$("setView").hidden;
    if (id && byId[id] && id !== S.detailId && !busy) { setTab("orders"); openDetail(id, null, true); }
    else if (S.detailId && byId[S.detailId] && !$("detailView").hidden) setOpenLabel(byId[S.detailId]);
  }
  function openDetail(id, piece, browse) {
    var o = byId[id];
    if (!o) return;
    if (!browse && !FILES) openArtboard(id);
    if ($("detailView").hidden) listScroll = $("outlet").scrollTop;
    S.detailId = id;
    var nums = (o.items || []).map(function (it) { return it.itemNumber; });
    S.pieces = piece && nums.indexOf(piece) >= 0 ? [piece] : nums;      // default: every piece selected
    markSelected(id);
    closePopovers(); cmdNote("");
    $("listView").hidden = true; $("detailView").hidden = false;
    if (proofFlash && proofFlash.id !== id) proofFlash = null;
    if (insFlash && insFlash.id !== id) insFlash = null;
    if (PIC && PIC.orderId && PIC.orderId !== id && !PIC.busy) { PIC = null; picSeq++; }   // a picture waits on its own order only
    dropMode = modeFor(o);
    seeChanged(o);
    renderDetail(o);
    $("dBody").scrollTop = 0;
    loadProofs(id); loadPlots(id); loadPictures(id); if (FILES) loadFiles(id);
    send("getOrder", { orderId: id }).then(function (res) {       // patch if the host has fresher data
      var fresh = res && res.order;
      if (fresh && chgBy[id]) fresh.changedInDeepCarve = null;     // already shown in the details and saved as seen
      if (!fresh || S.detailId !== id || JSON.stringify(fresh) === JSON.stringify(o)) return;
      byId[id] = fresh; all[all.indexOf(o)] = fresh; if (!P) dropMode = modeFor(fresh); renderDetail(fresh);
    });
    if (!FILES && !ACC.sample) loadInscription(id);
  }
  // ---- the order's inscription from DeepCarve (signed in; Place inscription) ----
  // insBy[orderId]: { inscription, has } as DeepCarve gives it, or { error }. A sample order keeps its own inscription.
  var insBy = {}, insBusy = null, insFlash = null;      // insFlash: { id, text, ok }, the last Place inscription result, shown under its button
  function insOf(o) { var x = o && insBy[o.orderId]; return (x && x.inscription) || (o && o.inscription) || {}; }
  function loadInscription(id) {
    send("getInscription", { orderId: id }).then(function (res) {
      if (!res || res.signedOut || res.locked) return;
      insBy[id] = res.error ? { error: res.error } : { inscription: res.inscription || {}, has: !!res.has };
      if (res.changed && res.changed.length) addChanged(id, res.changed);   // the same read found changes since this PC last looked
      if (S.detailId === id && byId[id] && !$("detailView").hidden) renderDetail(byId[id]);
    });
  }
  function placeInscription() {
    var o = byId[S.detailId]; if (!o || insBusy) return;
    var id = o.orderId; insBusy = id;
    var b = $("insPlaceBtn"); if (b) { b.disabled = true; b.textContent = "Placing"; }
    insFlash = null; var m = $("insMsg"); if (m) m.hidden = true;
    send("placeInscription", { orderId: id }).then(function (res) {
      insBusy = null;
      if (res && res.inscription) insBy[id] = { inscription: res.inscription, has: !!res.has };
      var bad = !res || !!res.error, text = bad ? (res && res.error) || "The inscription could not be placed." : res.message || "Inscription placed.";
      insFlash = { id: id, text: text, ok: !bad, skipped: !bad && res.placed === false };   // skipped: "Leave it" picked, nothing placed (gray)
      if (S.detailId === id && byId[id] && !$("detailView").hidden) renderDetail(byId[id]);
    });
  }
  // ---- Library tab: Import Monu-Cad (2026-12-08). The host picks the file, draws it (one undo step) and shows its
  // message box; the same words stay here (the lettering warning first). A cancelled pick leaves no words.
  var libBusy = false;
  function importMonuCad() {
    if (libBusy) return;
    libBusy = true;
    var b = $("libImport"), m = $("libMsg");
    b.disabled = true; b.textContent = "Importing";
    send("library.importMonuCad", {}).then(function (res) {
      libBusy = false; b.disabled = false; b.textContent = "Import Monu-Cad";
      var bad = !res || !!res.error, text = bad ? (res && res.error) || "The Monu-Cad file could not be imported." : res.message || "";
      m.textContent = text; m.hidden = !text; m.classList.toggle("bad", bad);
    });
  }
  // ---- Library tab: Import Flexi (owner, 2026-12-12), beside Import Monu-Cad and the same way round: the host picks
  // the file (.fs, .eps, .plt or .scv), draws it as one undo step and shows its message box; the words stay here.
  function importFlexi() {
    if (libBusy) return;
    libBusy = true;
    var b = $("libImportFlexi"), m = $("libMsg");
    b.disabled = true; b.textContent = "Importing";
    send("library.importFlexi", {}).then(function (res) {
      libBusy = false; b.disabled = false; b.textContent = "Import Flexi";
      var bad = !res || !!res.error, text = bad ? (res && res.error) || "The Flexi file could not be imported." : res.message || "";
      m.textContent = text; m.hidden = !text; m.classList.toggle("bad", bad);
    });
  }
  // ---- "Changed in DeepCarve": the order was changed on the site since this PC last opened it ----
  // chgBy[orderId]: the words shown in the order's details until OK (the host has already saved the order as seen).
  // The words come from reads that already happen: the order list (o.changedInDeepCarve) and the details read on open.
  var chgBy = {};
  function addChanged(id, words) {
    var have = chgBy[id] || [];
    arr(words).forEach(function (w) { if (w && have.indexOf(w) < 0) have.push(w); });
    if (!have.length) return;
    chgBy[id] = have;
    if (S.detailId === id && byId[id] && !$("detailView").hidden) renderDetail(byId[id]);
  }
  // the order is opened: its row loses the notice and the details show the words (the host is told: saved as seen)
  function seeChanged(o) {
    var cw = o && !FILES && o.changedInDeepCarve;
    if (!cw || !cw.length) return;
    var have = chgBy[o.orderId] || [];
    cw.forEach(function (w) { if (have.indexOf(w) < 0) have.push(w); });
    chgBy[o.orderId] = have;
    o.changedInDeepCarve = null;
    var rows = $("outlet").querySelectorAll(".row .chg");
    for (var i = 0; i < rows.length; i++) if (rows[i].parentNode.getAttribute("data-id") === o.orderId) rows[i].parentNode.removeChild(rows[i]);
    send("orderSeen", { orderId: o.orderId });
  }
  function changedEl(o) {
    var words = chgBy[o.orderId];
    if (!words || !words.length) return null;
    var box = el("div", "chgnote");
    var h = el("div", "chg-h"); h.appendChild(el("span", "dot")); h.appendChild(document.createTextNode("Changed in DeepCarve"));
    h.title = "Notices come from the order list and order details the add-on already reads (sign-in, Refresh, opening an order). " +
      "The status is compared too; a move to Design uploaded after a proof upload from this PC is not told. " +
      "Changes to notes, documents and prices do not raise a notice.";
    box.appendChild(h);
    box.appendChild(el("div", "chg-t", "Order " + o.orderId + " was changed in DeepCarve since this PC last looked:"));
    var ul = el("ul");
    words.forEach(function (w) { ul.appendChild(el("li", null, w)); });
    box.appendChild(ul);
    var ok = el("button", "btn-sec small", "OK"); ok.setAttribute("data-act", "chgOk");
    ok.title = "Hide this notice. The order is already saved as seen on this PC.";
    box.appendChild(ok);
    return box;
  }
  function closeDetail() {
    if ($("detailView").hidden) return;
    if (P && P.busy && !P.art) P = null;
    proofSeq++;                                  // a pending artwork request no longer applies
    if (PIC && !PIC.busy) { PIC = null; picSeq++; }   // a picture not answered yet is not kept
    S.detailId = null;
    $("detailView").hidden = true; $("listView").hidden = false; fitAll();
    $("outlet").scrollTop = listScroll;
    var r = markSelected(S.selectedId);
    if (r) r.focus({ preventScroll: true });
  }
  function renderDetail(o) {
    var body = $("dBody"), frag = document.createDocumentFragment();
    $("dId").textContent = o.orderId;
    var idx = -1; view.flat.some(function (x, i) { if (x.orderId === o.orderId) { idx = i; return true; } return false; });
    $("prevBtn").disabled = idx <= 0; $("nextBtn").disabled = idx < 0 || idx >= view.flat.length - 1;

    var head = el("div", "d-head");
    head.appendChild(el("div", "fam", o.familyLastName || "(no family name)"));
    head.appendChild(el("div", "org", o.organization || ""));
    var meta = el("div", "meta"); meta.appendChild(statusEl(eff(o)));
    var rd = fmtDate(o.receivedOn), pv = o.proofVersion || 0;
    meta.appendChild(el("span", null, (rd ? "Received " + rd + " · " : "") + (pv ? "Proof v" + pv : "No revisions")));
    meta.lastChild.title = verTip(pv);
    head.appendChild(meta); frag.appendChild(head);
    var chg = changedEl(o); if (chg) frag.appendChild(chg);
    // INTEGRATOR SLOT "timeTracker": the order's time tracker card (empty until a renderer is registered:
    // window.DeepCarveSlots.timeTracker = function (slotEl, ctx) {...}, ctx = { order }; see fillSlot)
    var tt = el("div", "slot-card"); tt.id = "timeTrackerSlot"; tt.setAttribute("data-slot", "timeTracker");
    frag.appendChild(tt); fillSlot("timeTracker", tt, { order: o });

    var ins = insOf(o), names = arr(ins.names), dates = arr(ins.dates), insRead = insBy[o.orderId];
    if (names.length || ins.other || (!FILES && !ACC.sample && insRead)) {
      var sec = el("div", "sec"); sec.appendChild(el("span", null, "Inscription"));
      var hasLines = names.length > 0 || !!ins.other;
      if (hasLines) { var cp = el("button", "link", "Copy"); cp.setAttribute("data-act", "copyIns"); sec.appendChild(cp); }
      frag.appendChild(sec);
      names.forEach(function (nm, i) {
        var p = el("div", "person"), n = el("span", "nm", nm); n.title = nm;
        p.appendChild(n); if (dates[i]) p.appendChild(el("span", "dt", dates[i]));
        frag.appendChild(p);
      });
      if (ins.other) frag.appendChild(el("div", "ins-other", ins.other));
      if (ins.dateFormat) frag.appendChild(el("div", "ins-fmt", "Dates: " + ins.dateFormat));
      if (!hasLines && insRead) frag.appendChild(el("div", "ins-none", insRead.error || "No inscription on this order in DeepCarve yet."));
      if (!FILES && (hasLines || (insRead && insRead.error))) {
        var ipr = el("div", "ins-place"), ipb = el("button", "btn-sec small", insBusy === o.orderId ? "Placing" : "Place inscription");
        ipb.id = "insPlaceBtn"; ipb.setAttribute("data-act", "placeIns"); ipb.disabled = insBusy === o.orderId;
        ipb.title = "Put this inscription into the drawing as DeepCarve lettering: the family name, each name and its dates, the wedding date and the epitaph, " +
          "in the shop's lettering fonts and letter heights (Settings > Lettering). It goes on the selected stone or panel, or the middle of the page when nothing is selected. " +
          "Read fresh from DeepCarve when clicked. Edit > Undo (Ctrl+Z) takes it off in one step.";
        ipr.appendChild(ipb); frag.appendChild(ipr);
        if (insFlash && insFlash.id === o.orderId) {      // the result under its button, not in the proof line far below
          var im = el("div", "note ins-msg" + (insFlash.skipped ? "" : insFlash.ok ? " ok" : " warn"), insFlash.text); im.id = "insMsg"; frag.appendChild(im);
        }
      }
    }

    var items = o.items || [];
    var ps = el("div", "sec"); ps.appendChild(el("span", null, "Pieces (" + items.length + ")"));
    if (items.length > 1) {
      var tg = el("button", "link", S.pieces.length === items.length ? "Clear" : "Select all");
      tg.id = "piecesToggle"; tg.setAttribute("data-act", "piecesToggle"); ps.appendChild(tg);
    }
    frag.appendChild(ps);
    items.forEach(function (it) {
      var on = S.pieces.indexOf(it.itemNumber) >= 0;
      var p = el("label", "piece" + (on ? " selected" : ""));
      p.setAttribute("data-piece", it.itemNumber);
      var l1 = el("div", "l1");
      if (items.length > 1) { var cb = el("input"); cb.type = "checkbox"; cb.checked = on; cb.setAttribute("aria-label", "Piece " + it.itemNumber); l1.appendChild(cb); }
      l1.appendChild(el("span", "sfx", "-" + it.itemNumber));
      l1.appendChild(el("span", "typ", it.pieceType || "Piece"));
      l1.appendChild(statusEl(it.proofStatus || o.status));
      if (dropMode !== "plot" && isSplit(o)) {
        var pb = el("button", "btn-sec small", "Proof"); pb.setAttribute("data-proof-piece", it.itemNumber);
        pb.title = FILES ? "Choose the proof file for this piece" : "Make a proof for this piece from the current selection"; l1.appendChild(pb);
      }
      var w = it.widthInches || it.width, h = it.heightInches || it.height, t = it.thicknessInches;
      var dims = [w, h, t].filter(function (v) { return !!v; }).join(" × ");      // a size DeepCarve did not give is left out
      var l2 = el("div", "l2", [dims ? dims + " in" : "", it.granite || ""].filter(Boolean).join(" · "));
      l2.title = l2.textContent;
      var extra = (it.finishing || "") + (it.productionStage && it.productionStage !== "Design" ? " · " + it.productionStage : "");
      var l3 = el("div", "l3", extra); l3.title = extra;
      p.appendChild(l1); p.appendChild(l2); if (extra) p.appendChild(l3);
      frag.appendChild(p);
    });
    proofSection(o, frag);
    body.textContent = ""; body.appendChild(frag);
    setOpenLabel(o);
  }
  function setOpenLabel(o) {
    var b = $("openBtn"), note = $("openNote"); if (!o) return;
    var open = artboardId === o.orderId, busy = artBusy === o.orderId, err = artError && artError.id === o.orderId ? artError.text : "";
    setMainLabel(o);
    if (FILES) {
      var of = filesBy[o.orderId];
      b.disabled = false; b.title = "Open the order's folder in Windows"; b.setAttribute("aria-label", "Open order folder");
      note.textContent = folderError[o.orderId] || (of ? (of.exists ? "Folder: " + fileName(of.folder) : "No folder yet: it is made with the first saved file.") : "");
      note.title = of ? of.folder : "";
    } else {
      b.disabled = busy;
      b.title = busy ? "Opening the drawing\u2026" : open ? "Show this order's drawing in CorelDRAW" : "Open this order's drawing in CorelDRAW";
      b.setAttribute("aria-label", open ? "Show drawing" : "Open drawing");
      b.classList.toggle("on", open);
      note.textContent = err || (busy ? "Opening the drawing\u2026" : open ? "Drawing open: " + o.orderId + ".cdr" + (lastAutosave[o.orderId] ? " \u00b7 autosaved " + lastAutosave[o.orderId] : "")
        : "Drawing not open");
      note.title = open ? "The order's one drawing, in its folder under Documents\\DeepCarve\\Orders" : "Open it with the drawing button at the top";
    }
    note.hidden = !note.textContent;
    var tg = $("piecesToggle"); if (tg) tg.textContent = S.pieces.length === (o.items || []).length ? "Clear" : "Select all";
  }
  // The navy button of the order: its main work, as the Proof / Plot switch says. A whole-order proof takes
  // the selected artwork; a split order and Plot need the one piece it is for (ticked, or the only piece).
  function onePiece(o) {
    var items = o.items || [];
    return items.length === 1 ? items[0].itemNumber : S.pieces.length === 1 ? S.pieces[0] : null;
  }
  function setMainLabel(o) {
    var b = $("mainBtn"); if (!b || !o) return;
    if (picShown(o)) {                           // a picture waits for its answer: saving it is the order's main work now
      // what the button does follows the answer (picUpdate calls this on every change)
      var oldWay = picOldWay(), other = PIC.use === PIC_OTHER, slot = picSlot(PIC.use, PIC.kind);
      b.textContent = PIC.busy ? "Saving" : oldWay ? "Use as proof" : "Save picture"; b.disabled = !!PIC.busy;
      b.title = oldWay ? "Open the proof screen with this picture, as before (it is not saved as a ceramic or etching picture)"
        : other ? "Save the picture with this order on this PC (not uploaded)"
        : "Save the picture with this order, then add it to the order's documents in DeepCarve" + (slot ? " (" + slot.slotName + ")" : "");
      return;
    }
    b.disabled = false;
    var plot = dropMode === "plot", sp = !plot && isSplit(o);
    b.textContent = FILES ? (pendingFile ? (plot ? "Use file as plot file" : "Use file as proof") : plot ? "Choose plot file" : "Choose proof file")
      : plot ? "Make plot file" : "Make proof";
    b.title = plot ? (FILES ? "Save a file as a plot file of the ticked piece" : "Save the artwork selected in CorelDRAW as a plot file of the ticked piece")
      : sp ? (FILES ? "Choose the proof file of the ticked piece" : "Make a proof of the ticked piece from the artwork selected in CorelDRAW")
      : FILES ? "Choose the proof file for this order" : "Make the proof from the artwork selected in CorelDRAW";
  }
  function mainAction() {
    var o = byId[S.detailId]; if (!o || P && P.busy) return;
    if (picShown(o)) { savePicture(); return; }
    if (dropMode !== "plot" && !isSplit(o)) { startProof(null); return; }
    var one = onePiece(o);
    if (one == null) {
      proofMsg(dropMode === "plot" ? "Tick the one piece this plot file is for, or drag the artwork into its box."
        : "Tick the one piece this proof is for, or use its Proof button.");
      return;
    }
    startProof(one);
  }
  function setPieces(nums) {
    var o = byId[S.detailId]; if (!o) return;
    S.pieces = nums;
    var ps = $("dBody").querySelectorAll(".piece");
    for (var i = 0; i < ps.length; i++) {
      var on = nums.indexOf(+ps[i].getAttribute("data-piece")) >= 0, cb = ps[i].querySelector("input");
      ps[i].classList.toggle("selected", on); if (cb) cb.checked = on;
    }
    setOpenLabel(o);
  }
  function stepOrder(d) {
    var i = -1; view.flat.some(function (x, k) { if (x.orderId === S.detailId) { i = k; return true; } return false; });
    var next = view.flat[i + d];
    if (i >= 0 && next) openDetail(next.orderId, null, true);      // browsing: the artboard stays as it is
  }
  // then(ok): told whether the text is on the clipboard (the clipboard can be blocked)
  function copy(text, btn, then) {
    var done = function (ok) {
      if (btn) { var t = btn.title; btn.title = ok ? "Copied" : "Could not copy"; setTimeout(function () { btn.title = t; }, 1200); }
      if (then) then(ok);
    };
    try { navigator.clipboard.writeText(text).then(function () { done(true); }, function () { done(false); }); } catch (e) { done(false); }
  }
  var COPY_FAILED = "Could not copy: the clipboard is not available. Select the text and press Ctrl+C.";
  function copyNote(ok) { if (!ok) proofMsg(COPY_FAILED, false, true); }      // on the order screen

  // ---- popovers ------------------------------------------------------------
  function closePopovers() {
    ["menuPop", "filterPop", "viewPop", "tipPop"].forEach(function (id) { $(id).hidden = true; });
    $("tipPop")._for = null;
    ["menuBtn", "filterBtn", "viewBtn"].forEach(function (id) { $(id).setAttribute("aria-expanded", "false"); });
  }
  function toggle(popId, btnId, build) {
    var open = $(popId).hidden;
    closePopovers();
    if (!open) return;
    if (build) build();
    $(popId).hidden = false; $(btnId).setAttribute("aria-expanded", "true");
  }
  function optRow(type, name, value, checked, label, count, status) {
    var l = el("label", "opt"), i = el("input");
    i.type = type; i.name = name; i.value = value; i.checked = checked;
    l.appendChild(i);
    if (status) { var d = el("span", "dot"); d.setAttribute("data-status", status); l.appendChild(d); }
    var n = el("span", "o-name", label); n.title = label; l.appendChild(n);
    if (count != null) l.appendChild(el("span", "o-count", String(count)));
    return l;
  }
  function buildFilter() {
    var p = $("filterPop"), c = (view.counts && view.counts.org) ? view.counts : queryOrders().counts;
    p.textContent = "";
    dropdown(p, "org", "Organization", "All organizations", S.orgs, c.org);
    dropdown(p, "type", "Piece type", "All piece types", S.types, c.type);
    p.appendChild(el("div", "p-label", "Status"));
    // the statuses the orders have (and any still ticked), in STATUS_ORDER's order; a word DeepCarve adds later goes last
    var shown = STATUS_ORDER.concat(Object.keys(c.status).filter(function (s) { return STATUS_ORDER.indexOf(s) < 0; }).sort());
    shown.forEach(function (s) {
      if (!(c.status[s] || 0) && S.statuses.indexOf(s) < 0) return;
      p.appendChild(optRow("checkbox", "status", s, S.statuses.indexOf(s) >= 0, stLabel(s), c.status[s] || 0, s));
    });
    var f = el("div", "p-foot"), r = el("button", "link", "Reset"); r.setAttribute("data-act", "clearFilters"); f.appendChild(r); p.appendChild(f);
  }
  var ddOpen = { org: false, type: false };
  function dropdown(p, name, label, allText, selected, counts) {
    var keys = Object.keys(counts).sort();
    p.appendChild(el("div", "p-label", label));
    var b = el("button", "dd"); b.setAttribute("data-dd", name); b.setAttribute("aria-expanded", ddOpen[name] ? "true" : "false");
    var text = !selected.length || selected.length === keys.length ? allText : selected.length === 1 ? selected[0] : selected.length + " selected";
    var t = el("span", "o-name", text); t.title = selected.join(", ") || allText; b.appendChild(t);
    b.insertAdjacentHTML("beforeend", '<svg viewBox="0 0 24 24" class="ic chev"><polyline points="6 9 12 15 18 9"/></svg>');
    p.appendChild(b);
    if (!ddOpen[name]) return;
    var box = el("div", "dd-list"), acts = el("div", "dd-acts");
    var a = el("button", "link", "Select all"); a.setAttribute("data-all", name);
    var n = el("button", "link", "Clear"); n.setAttribute("data-none", name);
    acts.appendChild(a); acts.appendChild(n); box.appendChild(acts);
    keys.forEach(function (k) { box.appendChild(optRow("checkbox", name, k, selected.indexOf(k) >= 0, k, counts[k])); });
    p.appendChild(box);
  }
  function buildView() {
    var p = $("viewPop"); p.textContent = "";
    p.appendChild(el("div", "p-label", "Tabs"));
    [["status", "By status"], ["organization", "By organization"], ["none", "No tabs"]].forEach(function (g) {
      p.appendChild(optRow("radio", "groupBy", g[0], S.groupBy === g[0], g[1]));
    });
    p.appendChild(el("div", "p-label", "Sort"));
    [["oldest", "Oldest received"], ["newest", "Newest received"], ["family", "Family name A–Z"], ["id", "Order ID"]].forEach(function (s) {
      p.appendChild(optRow("radio", "sort", s[0], S.sort === s[0], s[1]));
    });
  }

  // ---- actions -------------------------------------------------------------
  // ---- proofs --------------------------------------------------------------
  // One proof covers the whole order by default; an order is split into individual (per piece)
  // proofs only when the user chooses to. Artwork comes from the CorelDRAW selection: dragged onto
  // the order, or taken with the order's Make proof button.
  var SPLIT_KEY = "dc.proof.split.v1", FORMAT_KEY = "dc.proof.format.v1";
  var FORMATS = [["pdf", "PDF"], ["png", "PNG"], ["jpg", "JPG"]];      // SVG is for plot files only
  // Plot files: one or more per piece (line item); the artwork is dragged onto the piece it belongs to.
  var MODE_KEY = "dc.drop.mode.v1", PLOT_FORMAT_KEY = "dc.plot.format.v1";
  var PLOT_FORMATS = [["svg", "SVG"], ["pdf", "PDF"], ["dxf", "DXF"], ["plt", "PLT"], ["eps", "EPS"]];
  var dropMode = "proof", plotsBy = {}, proofSeq = 0;
  var modeBy = {}, extraSlots = {}, lastAutosave = {};
  function modeFor(o) { return modeBy[o.orderId] || (eff(o) === "Approved" ? "plot" : "proof"); }
  function fileName(p) { return String(p || "").split(/[\\/]/).pop(); }
  // newest saved plot file of each slot (1, 2, 3 ...) of a piece
  function plotsOf(o, n) {
    var m = {};
    (plotsBy[o.orderId] || []).forEach(function (p) { if (p.itemNumber === n && !m[p.slot || 1]) m[p.slot || 1] = p; });
    return m;
  }
  function slotCount(o, it) {
    var mx = Math.max(1, it.plotFilesRequired || 1, extraSlots[o.orderId + "-" + it.itemNumber] || 0);
    Object.keys(plotsOf(o, it.itemNumber)).forEach(function (k) { mx = Math.max(mx, +k); });
    return mx;
  }
  function itemOf(o, n) { return (o.items || []).filter(function (it) { return it.itemNumber === n; })[0]; }
  // one saved file: name, what it is, and what can be done with it
  // file name that never hides its extension: the stem shortens, the format stays
  function fnEl(cls, path) {
    var name = fileName(path) || "(no file)", dot = name.lastIndexOf("."), nm = el("span", cls);
    nm.appendChild(el("span", "fn-stem", dot > 0 ? name.slice(0, dot) : name));
    if (dot > 0) nm.appendChild(el("span", "fn-ext", name.slice(dot)));
    nm.title = path || ""; return nm;
  }
  // the format a file was saved in, as a tag: PDF, PNG, SVG, DXF ...
  function fmtEl(path, format) {
    var name = fileName(path), dot = name.lastIndexOf("."), f = String(format || (dot > 0 ? name.slice(dot + 1) : "") || "?").toUpperCase();
    var t = el("span", "fmt", f); t.title = "Saved as " + f; return t;
  }
  // tone: "ok" (green) or "warn" (amber) for the status word. The row can be dragged out of the page onto the
  // CorelDRAW drawing or into another program: the host drags the real file (dragOut).
  function fileRow(kind, id, label, path, meta, status, extraAct, tone) {
    var r = el("div", "file-row"), a = el("div", "fr1"), b = el("div", "fr2");
    dragFrom(r, { kind: kind, id: id });
    a.appendChild(el("span", "pv", label));
    a.appendChild(fmtEl(path));
    a.appendChild(fnEl("fn", path));
    a.appendChild(el("span", "ps" + (tone ? " st-" + tone : ""), status));
    b.appendChild(el("span", "fm", meta));
    (FILES ? [["open", "Open"], ["reveal", "Show in folder"]] : [["place", "Place in drawing"], ["reveal", "Show in folder"]]).forEach(function (x) {
      var l = el("button", "link", x[1]); l.setAttribute("data-file-act", x[0]); l.setAttribute("data-kind", kind); l.setAttribute("data-id", id); b.appendChild(l);
    });
    if (extraAct) b.appendChild(extraAct);
    r.appendChild(a); r.appendChild(b);
    return r;
  }
  // a row a file is dragged out from: { kind, id } (a saved proof or plot file) or { path } (DeepCarve Files: any listed file)
  function dragFrom(r, what) {
    if (what.path) r.setAttribute("data-drag-path", what.path);
    else { r.setAttribute("data-drag-kind", what.kind); r.setAttribute("data-drag-id", what.id); }
    r.setAttribute("draggable", "true");
    r.title = "Drag onto the CorelDRAW drawing, a folder or an email to use the file";
  }
  function plotSlots(o, frag) {
    (o.items || []).forEach(function (it) {
      var g = el("div", "pgroup"); g.setAttribute("data-piece", it.itemNumber);
      var h = el("div", "pg-head"); h.appendChild(el("span", "sfx", "-" + it.itemNumber)); h.appendChild(el("span", "typ", it.pieceType || "Piece"));
      var need = it.plotFilesRequired || 1, why = (it.services || []).filter(function (s) { return s !== "Sandblast"; }).join(", ");
      if (need > 1) { var nd = el("span", "pg-need", "Needs " + need + " plot files" + (why ? " \u00b7 " + why : "")); nd.title = "Set in DeepCarve for this piece type and service"; h.appendChild(nd); }
      g.appendChild(h);
      var saved = plotsOf(o, it.itemNumber), n = slotCount(o, it);
      for (var s = 1; s <= n; s++) {
        var p = saved[s], box = el("div", "slot" + (p ? " filled" : " empty"));
        box.setAttribute("data-piece", it.itemNumber); box.setAttribute("data-slot", s);
        if (p) {
          var rp = el("button", "link", "Replace"); rp.setAttribute("data-slot-use", s); rp.setAttribute("data-piece", it.itemNumber);
          rp.title = FILES ? "Choose a file to save as a new version of this plot file" : "Save the current selection as a new version of this plot file";
          var acts = document.createDocumentFragment(), pwhy = upWhy(p);
          acts.appendChild(rp);
          if (!p.uploaded && !p.sample)          // a plot file saved for a sample order is never uploaded
            acts.appendChild(uploadBtn("plot", p.plotId, "Add this plot file to the order's documents in DeepCarve (Cut File)"));
          var prow = fileRow("plot", p.plotId, "Plot file " + s, p.filePath, fmtStamp(p.createdAt), upText(p), acts,
                             p.uploaded ? "ok" : p.keptHereOnly ? "warn" : "");
          if (pwhy) prow.appendChild(el("div", "fr3", pwhy));
          box.appendChild(prow);
        } else {
          var t = el("div", "slot-t"); t.appendChild(el("span", "pv", "Plot file " + s));
          t.appendChild(el("span", "slot-s", FILES ? "Drag this piece's plot file here" : "Drag this piece's artwork here"));
          var ub = el("button", "btn-sec small", useLabel("Use selection")); ub.setAttribute("data-slot-use", s); ub.setAttribute("data-piece", it.itemNumber);
          ub.title = FILES ? "Save a file from this PC as this plot file" : "Save the artwork selected in CorelDRAW as this plot file";
          box.appendChild(t); box.appendChild(ub);
        }
        g.appendChild(box);
      }
      var add = el("button", "link pg-add", "+ Add plot file"); add.setAttribute("data-add-slot", it.itemNumber); g.appendChild(add);
      frag.appendChild(g);
    });
  }
  function loadPlots(id) {
    send("listPlots", { orderId: id }).then(function (res) {
      if (!res || res.error) { readFailed("plots", id, (res && res.error) || "The saved plot files could not be read."); return; }
      delete readErr["plots:" + id];
      plotsBy[id] = res.plots || [];
      if (dropMode === "plot" && S.detailId === id && !$("detailView").hidden && byId[id]) renderDetail(byId[id]);
    });
  }
  var split = {}, proofsBy = {}, P = null, proofFlash = null;
  try { split = JSON.parse(localStorage.getItem(SPLIT_KEY) || "{}") || {}; } catch (e) { split = {}; }
  function isSplit(o) { return !!split[o.orderId] && (o.items || []).length > 1; }
  function pieceName(o, n) {
    var it = itemOf(o, n);
    return "-" + n + " " + ((it && it.pieceType) || "Piece");
  }
  function localDate() { var n = new Date(); return n.getFullYear() + "-" + ("0" + (n.getMonth() + 1)).slice(-2) + "-" + ("0" + n.getDate()).slice(-2); }
  function fmtStamp(s) { var d = String(s || "").slice(0, 10); return fmtDate(d) || d; }
  // a list that could not be read: the message shows on the order, and the copy read before (if any) stays
  var readErr = {};
  function readFailed(what, id, text) {
    readErr[what + ":" + id] = text;
    if (S.detailId === id && !$("detailView").hidden && byId[id]) renderDetail(byId[id]);
  }
  function readErrEl(what, id) { var t = readErr[what + ":" + id]; return t ? el("p", "note proof-msg warn", t) : null; }
  function loadProofs(id) {
    send("listProofs", { orderId: id }).then(function (res) {
      if (!res || res.error) { readFailed("proofs", id, (res && res.error) || "The saved proofs could not be read."); return; }
      delete readErr["proofs:" + id];
      proofsBy[id] = res.proofs || [];
      if (S.detailId === id && !$("detailView").hidden && byId[id]) renderDetail(byId[id]);
    });
  }
  // ---- DeepCarve Files: files from Windows folders -----------------------------
  var filesBy = {}, folderError = {};
  // pendingFile: a file picked on the Files tab, waiting to be put on an order ({ path, name }).
  var pendingFile = null;
  function useLabel(corelText) { return !FILES ? corelText : pendingFile ? "Use this file" : "Choose file"; }
  function loadFiles(id) {
    send("orderFiles", { orderId: id }).then(function (res) {
      if (!res || res.error) { readFailed("files", id, (res && res.error) || "The order's folder could not be read."); return; }
      delete readErr["files:" + id];
      filesBy[id] = res;
      if (S.detailId === id && !$("detailView").hidden && byId[id]) renderDetail(byId[id]);
    });
  }
  function pathLinks(parent, path, name, canUse) {
    [["open", "Open"], ["reveal", "Show in folder"]].concat(canUse ? [["use", "Use for order"]] : []).forEach(function (x) {
      var l = el("button", "link", x[1]); l.setAttribute("data-path-act", x[0]); l.setAttribute("data-path", path); l.setAttribute("data-name", name);
      if (x[0] === "use") l.title = "Save this file as a proof, plot file or picture of an order";
      parent.appendChild(l);
    });
  }
  // everything kept in the order's folder: the artboard, proofs, plot files, anything added by hand
  function filesSection(o, frag) {
    var of = filesBy[o.orderId]; if (!of) return;
    var hs = el("div", "sec"); hs.appendChild(el("span", null, "Order folder (" + of.files.length + (of.more ? "+" : "") + ")")); frag.appendChild(hs);
    if (!of.files.length) { frag.appendChild(el("div", "drop-hint", of.exists ? "The order's folder is empty." : "No files yet. The folder is made when the first proof, plot file or 3D file is saved.")); return; }
    of.files.forEach(function (f) {
      var r = el("div", "file-row in-list"), a = el("div", "fr1"), b = el("div", "fr2");
      dragFrom(r, { path: f.path });
      a.appendChild(fmtEl(f.path, f.format)); a.appendChild(fnEl("fn", f.path));
      // owner, 2026-12-10: the order's 3D files (its 3D folder: Export 3D, Save STEP) are marked like proofs and plot files
      if (f.kind === "3d") { var k3 = el("span", "ps", "3D file"); k3.title = "A 3D file of this order (kept on this PC; not uploaded to DeepCarve yet)"; a.appendChild(k3); }
      b.appendChild(el("span", "fm", (f.rel ? f.rel + " \u00b7 " : "") + fmtSize(f.size) + " \u00b7 " + fmtStamp(f.modified)));
      pathLinks(b, f.path, f.name, false);
      r.appendChild(a); r.appendChild(b); frag.appendChild(r);
    });
    if (of.more) frag.appendChild(el("div", "drop-hint", of.more + " more files are not listed. Press Open order folder to see them all."));
  }
  function pathAct(what, path, name) {
    if (what === "use") {
      pendingFile = { path: path, name: name };
      var open = S.detailId && byId[S.detailId];
      setTab("orders", !!open);
      if (open) {
        $("detailView").hidden = false; $("listView").hidden = true; proofFlash = null; renderDetail(byId[S.detailId]);
        if (isPicName(name)) { startProof(null); return; }        // a picture: asked about at once (Ceramic, Etching or Other)
        var pd = $("pendingFile"); if (pd) pd.scrollIntoView({ block: "nearest" });
      }
      else cmdNote(name + " is ready to add. Open the order it belongs to.");
      return;
    }
    send(what === "open" ? "openPath" : "revealPath", { path: path }).then(function (res) {
      var text = res && res.error ? res.error : "";
      if (S.tab === "files") fNote(text); else if (!$("detailView").hidden) proofMsg(text);
    });
  }
  // ---- Files tab: a folder browser -------------------------------------------
  var F = { path: "", data: null, seq: 0 };
  function fNote(text) { var n = $("fNote"); n.textContent = text || ""; n.hidden = !text; }
  var FOLDER_IC = '<svg viewBox="0 0 24 24" class="ic" aria-hidden="true"><path d="M3 18V6h6l2 3h10v9z"/></svg>';
  function renderFiles(path) {
    if (path !== undefined) F.path = path;
    var seq = ++F.seq;
    send("listDir", { path: F.path }).then(function (res) {
      if (seq !== F.seq) return;
      if (!res || res.error) { fNote((res && res.error) || "The folder could not be opened."); F.path = F.data ? F.data.path : ""; if (!F.data) { $("fName").textContent = "Files"; $("fUp").disabled = true; } return; }
      var moved = !F.data || F.data.path !== res.path;
      F.data = res; F.path = res.path; if (moved) fNote("");
      var nm = $("fName"); nm.textContent = res.isOrders ? "Orders" : res.name; nm.title = res.path;
      $("fUp").disabled = !res.parent;
      var pl = $("fPlaces"); pl.textContent = "";
      (res.places || []).forEach(function (p) {
        var b = el("button", "link", p.name); b.setAttribute("data-place", p.path); b.title = p.path;
        if (p.path === res.path) b.setAttribute("aria-current", "true");
        pl.appendChild(b);
      });
      var out = $("fileList"), frag = document.createDocumentFragment(), top = moved ? 0 : out.scrollTop;
      (res.entries || []).forEach(function (f) {
        var r;
        if (f.dir) {
          r = el("div", "f-row dir"); r.setAttribute("data-dir", f.path); r.tabIndex = 0; r.setAttribute("role", "button");
          r.insertAdjacentHTML("beforeend", FOLDER_IC);
          var o = res.isOrders ? byId[f.name] : null;
          r.appendChild(el("span", "f-n", f.name)); r.title = f.path;
          if (f.drive) { /* a drive has no date */ }
          else if (o) {
            r.appendChild(el("span", "f-meta", o.familyLastName || ""));
            var ol = el("button", "link", "Open order"); ol.setAttribute("data-order", o.orderId); r.appendChild(ol);
          } else r.appendChild(el("span", "f-meta", fmtStamp(f.modified)));
        } else {
          r = el("div", "f-row file-row"); var a = el("div", "fr1"), b = el("div", "fr2"); dragFrom(r, { path: f.path });
          a.appendChild(fmtEl(f.path, f.format)); a.appendChild(fnEl("fn", f.path));
          b.appendChild(el("span", "fm", fmtSize(f.size) + " \u00b7 " + fmtStamp(f.modified)));
          pathLinks(b, f.path, f.name, !!(f.proof || f.plot || f.picture));
          r.appendChild(a); r.appendChild(b);
        }
        frag.appendChild(r);
      });
      if (!(res.entries || []).length) frag.appendChild(emptyEl("This folder is empty",
        res.isOrders ? "An order's folder appears here when its first proof or plot file is saved, or its drawing is opened in CorelDRAW." : null, []));
      $("fOpen").disabled = false;
      if (res.more) { var ml = el("div", "line"); ml.appendChild(el("span", null, res.more + " more items are not listed. Press Open in Windows to see them all.")); frag.appendChild(ml); }
      out.textContent = ""; out.appendChild(frag); out.scrollTop = top;
    });
  }

  function proofSection(o, frag) {
    var items = o.items || [], sp = isSplit(o), plot = dropMode === "plot";
    var sec = el("div", "sec sec-wrap"), seg = el("div", "seg"); seg.setAttribute("role", "group"); seg.setAttribute("aria-label", "Make a proof or plot files");
    [["proof", "Proof", "Make the customer proof of this order"], ["plot", "Plot", "Make the plot files of each piece"]].forEach(function (m) {
      var b = el("button", null, m[1]); b.setAttribute("data-act", "mode-" + m[0]); b.setAttribute("aria-pressed", dropMode === m[0] ? "true" : "false");
      b.title = m[2]; seg.appendChild(b);
    });
    sec.appendChild(seg);
    if (!plot && items.length > 1) {
      var tg = el("button", "link", sp ? "One proof for the order" : "One proof per piece");
      tg.title = sp ? "Make one proof that covers the ticked pieces" : "Make a separate proof for each piece";
      tg.setAttribute("data-act", "proofSplit"); sec.appendChild(tg);
    }
    var ap = el("button", "link", "+ Add picture"); ap.setAttribute("data-act", "picAdd");
    ap.title = "Add a ceramic or etching picture (or any photo) to this order. You can also drag a picture here or paste one (Ctrl+V).";
    ap.disabled = !!(PIC && PIC.busy); sec.appendChild(ap);
    frag.appendChild(sec);
    if (!FILES) frag.appendChild(picMakeRow());     // ceramic and etching files made from the CorelDRAW selection
    if (picShown(o)) frag.appendChild(picCard(o));
    if (FILES && pendingFile) {
      var pf = el("div", "pending"); pf.id = "pendingFile";
      pf.appendChild(el("span", "p-lead", "Ready to add")); var pn = el("span", "p-name", pendingFile.name); pn.title = pendingFile.path; pf.appendChild(pn);
      var pc = el("button", "link", "Cancel"); pc.setAttribute("data-act", "pendingCancel"); pf.appendChild(pc);
      frag.appendChild(pf);
    }
    if (plot) {
      var ph = el("div", "drop-hint", FILES ? "Drag each piece's plot file into its box." : "Drag each piece's artwork into its box.");
      ph.appendChild(helpEl(FILES ? "Plot files are SVG, PDF, DXF, PLT or EPS files from a Windows folder. Drag one into a piece's box, or use the box's button."
        : "Select the piece's artwork in CorelDRAW, then drag it into the piece's box or press the box's Use selection. Each piece can have several plot files: Add plot file makes another box."));
      frag.appendChild(ph);
    } else if (!sp) {
      var dz = el("div", "drop"); dz.id = "proofDrop";
      dz.appendChild(el("div", "drop-t", FILES ? "Drag the proof file here" : "Drag the finished artwork here"));
      dz.appendChild(el("div", "drop-s", (FILES ? "PDF, PNG or JPG \u00b7 " : "") + (items.length > 1 ? "One proof for the ticked pieces" : "One proof for this order")));
      frag.appendChild(dz);
    } else {
      var sh = el("div", "drop-hint", FILES ? "One proof per piece: drag a proof file onto its piece." : "One proof per piece: drag artwork onto its piece.");
      sh.appendChild(helpEl("Each piece gets a proof of its own. Drag onto the piece above, or press its Proof button. One proof for the order puts them back together."));
      frag.appendChild(sh);
    }
    var msg = el("div", "note proof-msg"); msg.id = "proofMsg"; msg.hidden = true;
    if (proofFlash && proofFlash.id === o.orderId) { msg.textContent = proofFlash.text; msg.className += proofFlash.ok ? " ok" : proofFlash.warn ? " warn" : ""; msg.hidden = false; }
    frag.appendChild(msg);
    var re = readErrEl(plot ? "plots" : "proofs", o.orderId); if (re) frag.appendChild(re);
    var fe = FILES && readErrEl("files", o.orderId);
    if (plot) { plotSlots(o, frag); picturesSection(o, frag); if (fe) frag.appendChild(fe); if (FILES) filesSection(o, frag); return; }
    var list = proofsBy[o.orderId] || [];
    if (list.length) { var hs = el("div", "sec"); hs.appendChild(el("span", null, "Saved proofs (" + list.length + ")")); frag.appendChild(hs); }
    list.forEach(function (p) {
      var what = p.wholeOrder ? "Whole order" : (p.itemNumbers || []).map(function (n) { return pieceName(o, n); }).join(", ");
      var up = null, why = upWhy(p);
      if (!p.uploaded && !p.sample)              // a proof saved for a sample order is never uploaded
        up = uploadBtn("proof", p.proofId, "Add this proof to the order's documents in DeepCarve (Design Proof)");
      var r = fileRow("proof", p.proofId, "Proof v" + p.version, p.filePath, what + " \u00b7 " + fmtStamp(p.createdAt), upText(p), up,
                      p.uploaded ? "ok" : p.keptHereOnly ? "warn" : "");
      r.className += " in-list"; if (p.notes) r.title = p.notes + "\n\n" + r.title;
      if (why) r.appendChild(el("div", "fr3", why));
      frag.appendChild(r);
    });
    picturesSection(o, frag);
    if (fe) frag.appendChild(fe);
    if (FILES) filesSection(o, frag);
  }
  // A saved proof or plot file and DeepCarve: status as words, and why it is not there yet. Proofs go into the
  // order's documents in DeepCarve as Design Proof, plot files as Cut File.
  // "Saved here only": DeepCarve does not take the file; it is kept in the local documents folder.
  // Ceramic and etching pictures use the same words; for them "Saved here only" also covers an upload that failed.
  function upText(p) { return p.uploaded ? "Uploaded to DeepCarve" : p.keptHereOnly ? "Saved here only" : "Saved, not uploaded"; }
  function upWhy(p) {
    if (p.uploaded) return "";
    if (p.sample) return "Saved for a sample order: it cannot be uploaded to DeepCarve.";
    return p.uploadError || (!ACC.connected ? (hasHost ? "Not signed in to DeepCarve." : "The preview has no DeepCarve connection.") : "");
  }
  // Upload on a saved proof, plot file or picture: one routine for the three. The upBusy keys are as they always were
  // (a proof by its id alone, "plot:" and "picture:" before the others' ids).
  var UPLOADS = {
    proof: { action: "uploadProof", idKey: "proofId", rec: "proof", attr: "data-upload", by: function () { return proofsBy; },
             failed: "The proof could not be uploaded.", done: "Uploaded to DeepCarve (Design Proof).", refused: "DeepCarve did not take the file." },
    plot: { action: "uploadPlot", idKey: "plotId", rec: "plot", attr: "data-upload-plot", by: function () { return plotsBy; },
            failed: "The plot file could not be uploaded.", done: "Uploaded to DeepCarve (Cut File).", refused: "DeepCarve did not take the file." },
    picture: { action: "uploadPicture", idKey: "pictureId", rec: "picture", attr: "data-upload-picture", by: function () { return picsBy; },
               failed: "The picture could not be uploaded.", done: "Uploaded to DeepCarve.", refused: "DeepCarve did not take the picture." }
  };
  function upKey(kind, id) { return kind === "proof" ? id : kind + ":" + id; }
  // the Upload link of a saved row (shown while the file is not in DeepCarve)
  function uploadBtn(kind, id, title) {
    var key = upKey(kind, id), b = el("button", "link", upBusy[key] ? "Uploading" : "Upload");
    b.setAttribute(UPLOADS[kind].attr, id); b.disabled = !!upBusy[key]; b.title = title;
    return b;
  }
  function uploadSaved(kind, id) {
    var u = UPLOADS[kind], oid = S.detailId, key = upKey(kind, id); if (!u || !oid || upBusy[key]) return;
    upBusy[key] = true;
    proofFlash = { id: oid, text: "Uploading to DeepCarve\u2026", ok: false };
    if (byId[oid]) renderDetail(byId[oid]);
    var ask = { orderId: oid }; ask[u.idKey] = id;
    send(u.action, ask).then(function (res) {
      delete upBusy[key];
      var up = res && res.upload, ok = !!(up && up.ok), here = !!(up && up.hereOnly);
      var text = res && res.error ? res.error : !up ? u.failed : ok ? (up.message || u.done)
        : (here ? "Saved here only: " : "Not uploaded: ") + (up.message || u.refused);
      var by = u.by();
      if (res && res[u.rec]) by[oid] = (by[oid] || []).map(function (p) { return p[u.idKey] === id ? res[u.rec] : p; });
      proofFlash = { id: oid, text: text, ok: ok, warn: here };     // the same color as the row's status
      if (S.detailId === oid && !$("detailView").hidden && byId[oid]) renderDetail(byId[oid]);
    });
  }
  // ---- ceramic and etching pictures (Proofs\PictureService.cs) ----------------
  // A photo or other picture brought into an order (dropped, pasted, Add picture, or Use for order on the Files tab) is
  // asked about first: Ceramic or Etching, then Production, Proof or Original ("Other / just save it": the old way).
  // Which slot of the order's Documents each answer goes into is the host's one table (PictureSlots.Table): the page
  // only gets the choices and the slot names from it (pictureSlots).
  var PIC_OTHER = "Other", PIC_PICK_KEY = "dc.picture.pick.v1";
  // formats: the host's list (PictureSlots.Formats), here too so a picture dropped before the host answers is still asked about
  var PICS = { slots: [], formats: ["jpg", "jpeg", "png", "tif", "tiff", "bmp", "gif", "webp", "heic"] };      // from the host
  var PIC = null, picSeq = 0, picsBy = {};    // PIC: the picture waiting for its answer
  function picExt(name) { var m = /\.([^.\\\/]+)$/.exec(String(name || "")); return m ? m[1].toLowerCase() : ""; }
  function isPicName(name) { var x = picExt(name); return !!x && PICS.formats.indexOf(x) >= 0; }
  function picSlot(use, kind) { return PICS.slots.filter(function (s) { return s.use === use && s.kind === kind; })[0] || null; }
  function picUses() { var u = []; PICS.slots.forEach(function (s) { if (u.indexOf(s.use) < 0) u.push(s.use); }); return u; }
  function picKinds() { var k = []; PICS.slots.forEach(function (s) { if (k.indexOf(s.kind) < 0) k.push(s.kind); }); return k; }
  function picLabel(p) { return p.use === PIC_OTHER || !p.kind ? "Picture" : p.use + " " + p.kind; }
  // the last answer, for this session only: it is shown again, but the question is always asked
  function lastPick() { try { return JSON.parse(sessionStorage.getItem(PIC_PICK_KEY) || "null") || {}; } catch (e) { return {}; } }
  function keepPick(use, kind) { try { sessionStorage.setItem(PIC_PICK_KEY, JSON.stringify({ use: use, kind: kind })); } catch (e) { /* ignore */ } }
  function loadPictureSlots() {
    send("pictureSlots", {}).then(function (r) {
      if (!r || r.error || !r.formats) return;
      PICS.slots = r.slots || []; if (r.formats.length) PICS.formats = r.formats;
      if (PIC && !PIC.busy && byId[S.detailId] && !$("detailView").hidden && picShown(byId[S.detailId])) renderDetail(byId[S.detailId]);
    });
  }
  function loadPictures(id) {
    send("listPictures", { orderId: id }).then(function (res) {
      if (!res || res.error) { readFailed("pictures", id, (res && res.error) || "The saved pictures could not be read."); return; }
      delete readErr["pictures:" + id];
      picsBy[id] = res.pictures || [];
      if (S.detailId === id && !$("detailView").hidden && byId[id]) renderDetail(byId[id]);
    });
  }
  function picShown(o) { return !!(PIC && o && (!PIC.orderId || PIC.orderId === o.orderId)); }
  // a picture brought in: the host checks it (and reads the path of a dropped file, or writes a pasted one to a file)
  // extra: { piece, slot, file } of a drop, { pending } of a file picked on the Files tab
  function picIn(action, payload, file, extra) {
    var o = byId[S.detailId]; if (!o || (PIC && PIC.busy)) return;
    extra = extra || {};
    proofMsg("Reading the picture…");
    if (!PICS.slots.length) loadPictureSlots();     // the choices did not come yet (or the first ask failed)
    var seq = ++picSeq, oid = o.orderId;
    send(action, payload, file).then(function (res) {
      if (seq !== picSeq) return;
      var live = S.detailId === oid && !$("detailView").hidden;
      if (res && res.cancelled) { if (live) proofMsg(""); return; }
      if (!res || res.error || !res.picture) { if (live) proofMsg((res && res.error) || "The picture could not be read."); else proofFlash = null; return; }
      if (extra.pending && pendingFile === extra.pending) pendingFile = null;     // the picked file is this picture now
      var p = res.picture, last = lastPick();
      PIC = { orderId: oid, path: p.path, name: p.name, size: p.size, format: p.format, preview: p.preview, pixelWidth: p.pixelWidth,
              pixelHeight: p.pixelHeight, pasted: !!p.pasted, piece: extra.piece, slot: extra.slot, file: extra.file || null,
              use: last.use || "", kind: last.kind || "" };
      proofFlash = null;
      if (!live || !byId[oid]) return;
      renderDetail(byId[oid]);
      var ask = $("picAsk"); if (ask) ask.scrollIntoView({ block: "nearest" });
      var u = $("picUse"); if (u) u.focus({ preventScroll: true });
    });
  }
  function picCancel() {
    if (!PIC || PIC.busy) return;
    PIC = null; picSeq++; proofFlash = null;
    if (byId[S.detailId] && !$("detailView").hidden) renderDetail(byId[S.detailId]);
  }
  // the question: two drop-downs, and where the picture goes
  function picCard(o) {
    var c = el("div", "pic-ask"); c.id = "picAsk";
    var h = el("div", "pa-head");
    h.appendChild(el("span", "p-lead", "New picture")); var nm = el("span", "p-name", PIC.name || ""); nm.title = PIC.pasted ? "Pasted" : PIC.path || ""; h.appendChild(nm);
    var cx = el("button", "link", "Cancel"); cx.setAttribute("data-act", "picCancel"); cx.disabled = !!PIC.busy; h.appendChild(cx);
    c.appendChild(h);
    var b = el("div", "pa-body");
    if (PIC.preview) { var img = el("img", "pa-thumb"); img.src = PIC.preview; img.alt = "The picture"; b.appendChild(img); }
    var fl = el("div", "pa-fields");
    var su = el("select"); su.id = "picUse"; su.setAttribute("data-pic", "use"); su.disabled = !!PIC.busy;
    [["", "Choose…"]].concat(picUses().map(function (u) { return [u, u]; })).concat([[PIC_OTHER, "Other / just save it"]]).forEach(function (x) {
      var op = el("option", null, x[1]); op.value = x[0]; op.selected = PIC.use === x[0]; if (!x[0]) op.disabled = true; su.appendChild(op);
    });
    fl.appendChild(field("What is it?", su, null, "Ceramic or Etching goes into the matching place in the order's documents in DeepCarve. Other / just save it keeps the picture with the order without uploading it" +
      (FILES ? " (in Proof, a PNG or JPG becomes the proof, as before)." : ".")));
    var sk = el("select"); sk.id = "picKind"; sk.setAttribute("data-pic", "kind"); sk.disabled = !!PIC.busy;
    [["", "Choose…"]].concat(picKinds().map(function (k) { return [k, k]; })).forEach(function (x) {
      var op = el("option", null, x[1]); op.value = x[0]; op.selected = PIC.kind === x[0]; if (!x[0]) op.disabled = true; sk.appendChild(op);
    });
    var kf = field("Which kind?", sk, null, "Ceramic: Original is the customer's photo, Production the print file (a PDF of the photo in its shape), " +
      "Proof a light PNG of it. Etching: Original is the color picture, Proof the black-and-white BMP the add-on makes (or a PhotoGrave proof added by hand), " +
      "Production the processed copy from PhotoGrave. " +
      "In CorelDRAW, Make ceramic files and Make etching BMP make these from the selection.");
    kf.id = "picKindField"; fl.appendChild(kf);
    b.appendChild(fl); c.appendChild(b);
    var d = el("div", "pa-dest"); d.id = "picDest"; c.appendChild(d);
    picUpdate(c, o);
    return c;
  }
  // after a choice: the kind is asked for Ceramic and Etching only; where it goes and the name it is saved as
  function picUpdate(card, o) {
    card = card || $("picAsk"); o = o || byId[S.detailId]; if (!card || !PIC || !o) return;
    var other = PIC.use === PIC_OTHER, kf = card.querySelector("#picKindField"), d = card.querySelector("#picDest");
    if (kf) kf.hidden = other;
    var ext = picExt(PIC.name) === "jpeg" ? "jpg" : picExt(PIC.name), slot = picSlot(PIC.use, PIC.kind), text;
    var oldWay = picOldWay();
    if (!PIC.use) text = "Choose what the picture is.";
    else if (oldWay) text = "Becomes the proof of this order, as before (Use as proof opens the proof screen).";
    else if (other) text = "Saved with the order on this PC only (the order's folder and the local documents folder), not uploaded.";
    else if (!PIC.kind) text = "Choose which kind.";
    else text = "Saves as " + o.orderId + " " + PIC.use + " " + PIC.kind + "." + ext + " (numbered when that name is taken), then " +
      (!ACC.connected ? (hasHost ? "stays on this PC (not signed in)." : "nothing more (preview).")
        : "goes into the order's documents in DeepCarve" + (slot ? " (" + slot.slotName + ")." : "."));
    if (d) d.textContent = text + (PIC.size ? "  ·  " + fmtSize(PIC.size) + (PIC.pixelWidth ? ", " + PIC.pixelWidth + " × " + PIC.pixelHeight + " px" : "") : "");
    setMainLabel(o);
  }
  // "Other / just save it" for a PNG or JPG in Proof (DeepCarve Files): the picture becomes the proof, the old way
  function picOldWay() {
    return !!PIC && PIC.use === PIC_OTHER && FILES && dropMode === "proof" && !PIC.pasted && /^(png|jpg|jpeg)$/.test(PIC.format || "");
  }
  function savePicture() {
    var o = byId[S.detailId]; if (!o || !picShown(o) || PIC.busy) return;
    if (!PIC.use) { proofMsg("Choose what the picture is: Ceramic, Etching, or Other / just save it."); var u = $("picUse"); if (u) u.focus(); return; }
    var other = PIC.use === PIC_OTHER;
    if (!other && !PIC.kind) { proofMsg("Choose which kind: Production, Proof or Original."); var k = $("picKind"); if (k) k.focus(); return; }
    keepPick(PIC.use, other ? lastPick().kind || "" : PIC.kind);
    var pic = PIC, oid = o.orderId;
    if (picOldWay()) {
      // Other / just save it, in Proof: the picture becomes the proof, the way it did before pictures were asked about
      PIC = null; proofMsg("");
      if (pic.file) startProof(pic.piece, pic.slot, pic.file, true);
      else { pendingFile = { path: pic.path, name: pic.name }; startProof(pic.piece, pic.slot, null, true); }
      return;
    }
    pic.busy = true; proofMsg("Saving the picture…"); renderDetail(o);
    send("savePicture", { orderId: oid, use: pic.use, kind: other ? null : pic.kind, path: pic.path, name: pic.name }).then(function (res) {
      pic.busy = false;
      var rec = res && res.picture, live = S.detailId === oid && !$("detailView").hidden;
      if (!res || res.error || !rec) {
        var err = (res && res.error) || "The picture could not be saved.";
        proofFlash = { id: oid, text: err, ok: false, warn: true };
        if (live && byId[oid]) renderDetail(byId[oid]);
        return;
      }
      if (PIC === pic) PIC = null;
      (picsBy[oid] = picsBy[oid] || []).unshift(rec);
      var up = res.upload, here = !!(up && up.hereOnly), where = hasHost ? " on this PC." : " (preview only).";
      var said = !rec.slotId ? " Not uploaded: Other pictures stay on this PC."
        : rec.uploaded ? " " + ((up && up.message) || "Uploaded to DeepCarve (" + rec.slotName + ").")
        : here ? " Saved here only: " + ((up && up.message) || "DeepCarve did not take the picture.")
        : " Not uploaded to DeepCarve" + (up && up.message ? ": " + up.message : ".");
      proofFlash = { id: oid, ok: !!rec.uploaded, warn: !!rec.slotId && !rec.uploaded, text: picLabel(rec) + " saved as " + fileName(rec.filePath) + where + said +
        (rec.localPath && !here ? " A copy is in the local documents folder." : "") };
      if (live && byId[oid]) renderDetail(byId[oid]);
      if (FILES) loadFiles(oid);
    });
  }
  // the order's saved pictures: status as word + color, Upload while it is not in DeepCarve
  function picturesSection(o, frag) {
    var re = readErrEl("pictures", o.orderId); if (re) frag.appendChild(re);
    var list = picsBy[o.orderId] || []; if (!list.length) return;
    var hs = el("div", "sec"); hs.appendChild(el("span", null, "Pictures (" + list.length + ")")); frag.appendChild(hs);
    list.forEach(function (p) {
      var key = "picture:" + p.pictureId, up = null, why = p.slotId ? upWhy(p) : "";
      if (p.slotId && !p.uploaded && !p.sample) {      // a picture saved for a sample order is never uploaded
        up = uploadBtn("picture", p.pictureId, "Add this picture to the order's documents in DeepCarve (" + p.slotName + ")");
        if (p.uploadTimedOut) {           // the last upload took too long: DeepCarve may already have it (asked before sending again)
          if (!upBusy[key]) up.textContent = "Upload again"; up.setAttribute("data-timed-out", "1");
          up.title = "The last upload took too long and was stopped. Check the order's documents in DeepCarve first: it may already be there.";
        }
      }
      var r = fileRow("picture", p.pictureId, picLabel(p), p.filePath, (p.slotName ? p.slotName + " · " : "Not uploaded · ") + fmtStamp(p.createdAt),
                      p.slotId ? upText(p) : "Saved on this PC", up, p.uploaded ? "ok" : p.keptHereOnly ? "warn" : "");
      r.className += " in-list";
      if (why) r.appendChild(el("div", "fr3", why));
      frag.appendChild(r);
    });
  }
  // ---- ceramic and etching files made from the CorelDRAW selection (Proofs\PictureMake.cs; the docker only) ----
  // Make ceramic files: the photo in its shape as a PDF (Production Ceramic) and a light PNG (Ceramic Design).
  // Make etching BMP: a black-and-white 1-bit BMP (the Etching proof) at the resolution chosen beside it (300 dpi unless
  // changed, remembered on this PC). Both are saved and uploaded like a saved picture ("Saved here only" + Upload).
  var ETCH_DPI_KEY = "dc.picture.etchDpi.v1", ETCH_DPIS = [150, 200, 300, 400, 600], picMaking = "";
  function etchDpi() { var v = 300; try { v = +(localStorage.getItem(ETCH_DPI_KEY) || 300); } catch (e) { /* ignore */ } return ETCH_DPIS.indexOf(v) >= 0 ? v : 300; }
  function picMakeRow() {
    var r = el("div", "sec sec-wrap pic-make"), off = !!picMaking || !!(PIC && PIC.busy);
    r.appendChild(el("span", null, "Selection"));
    var c = el("button", "link", picMaking === "ceramic" ? "Making ceramic files" : "Make ceramic files"); c.setAttribute("data-act", "picMakeCeramic");
    c.title = "Select the photo in its shape (a PowerClip) on the page first. Saves the print file as a PDF (Production Ceramic) and a light PNG of it " +
      "for the proof (Ceramic Design), then adds both to the order's documents in DeepCarve. The drawing is not changed.";
    var b = el("button", "link", picMaking === "etching" ? "Making etching BMP" : "Make etching BMP"); b.setAttribute("data-act", "picMakeEtch");
    // owner, 2026-12-09 (answer 1 "b"): this BMP is the Etching proof; a PhotoGrave proof can still be added by hand
    b.title = "Select the etching picture on the page first. Saves a black-and-white BMP (the design copy, Etching proof) and adds it to the order's documents in DeepCarve. " +
      "The processed copy from PhotoGrave goes in with + Add picture: Etching, Production. The drawing is not changed.";
    var s = el("select"); s.id = "picEtchDpi"; s.title = "Resolution of the etching BMP (300 dpi unless you change it)";
    s.setAttribute("aria-label", "Resolution of the etching BMP");
    ETCH_DPIS.forEach(function (d) { var op = el("option", null, d + " dpi"); op.value = String(d); op.selected = d === etchDpi(); s.appendChild(op); });
    c.disabled = b.disabled = s.disabled = off;
    r.appendChild(c); r.appendChild(b); r.appendChild(s);
    return r;
  }
  function picMake(kind) {
    var o = byId[S.detailId]; if (!o || picMaking || (PIC && PIC.busy)) return;
    var oid = o.orderId, ceramic = kind === "ceramic";
    picMaking = kind;
    proofFlash = { id: oid, text: ceramic ? "Making the ceramic files from the selection." : "Making the etching BMP from the selection.", ok: false };
    renderDetail(o);
    send(ceramic ? "makeCeramicFiles" : "makeEtchingBmp", ceramic ? { orderId: oid } : { orderId: oid, dpi: etchDpi() }).then(function (res) {
      picMaking = "";
      var live = S.detailId === oid && !$("detailView").hidden;
      if (!res || res.error || !res.pictures || !res.pictures.length) {
        proofFlash = { id: oid, text: (res && res.error) || "The files could not be made.", ok: false, warn: true };
      } else {
        var ups = res.uploads || [], all = true, parts = [];
        res.pictures.forEach(function (rec, i) {
          var up = ups[i] || null, ok = !!rec.uploaded;
          if (!ok) all = false;
          parts.push(fileName(rec.filePath) + " (" + rec.slotName + "): " + (ok ? "uploaded"
            : up && up.hereOnly ? "saved here only, " + (up.message || "DeepCarve did not take it.")
            : "saved, not uploaded" + (up && up.message ? ", " + up.message : ".")));
        });
        var list = picsBy[oid] = picsBy[oid] || [];
        res.pictures.slice().reverse().forEach(function (rec) { list.unshift(rec); });
        proofFlash = { id: oid, ok: all, warn: !all, text: "Saved " + parts.join("; ") + (/[.]$/.test(parts[parts.length - 1]) ? "" : ".") +
          (res.note ? " " + res.note : "") + (res.problem ? " Not saved: " + res.problem : "") };
      }
      if (live && byId[oid]) renderDetail(byId[oid]);
    });
  }
  // Ctrl+V on an order: a picture from the clipboard (a copied picture or a picture file copied in a Windows folder)
  function pastePicture(f) {
    if (!f) return;
    if (f.size > 100 * 1024 * 1024) { proofMsg("The pasted picture is too large (over 100 MB)."); return; }
    var rd = new FileReader();
    rd.onload = function () { picIn("checkPicture", { dataUrl: String(rd.result || ""), name: f.name || "Pasted picture.png" }, null, {}); };
    rd.onerror = function () { proofMsg("The pasted picture could not be read."); };
    rd.readAsDataURL(f);
  }
  var placing = false, dragOut = false;   // dragOut: a saved file is being dragged out of the page by the host
  function fileAct(kind, id, what) {
    var place = what === "place", oid = S.detailId;
    if (place) { if (placing) return; placing = true; }
    proofMsg(place ? "Placing the file in the drawing\u2026" : "");
    send(place ? "placeFile" : what === "open" ? "openFile" : "revealFile", { kind: kind, id: id }).then(function (res) {
      if (place) placing = false;
      if (place && res && res.orderId) artboardId = res.orderId;
      var bad = !!(res && res.error), text = bad ? res.error : place ? "Placed in the order's drawing." : "";
      if (S.detailId === oid && !$("detailView").hidden) proofMsg(text, !bad);
      else proofFlash = text ? { id: oid, text: text, ok: !bad } : null;
      if (byId[S.detailId] && !$("detailView").hidden) setOpenLabel(byId[S.detailId]);
    });
  }
  function proofMsg(text, ok, warn) {
    proofFlash = text ? { id: S.detailId, text: text, ok: !!ok, warn: !ok && !!warn } : null;
    var m = $("proofMsg"); if (!m) return;
    m.textContent = text || ""; m.hidden = !text; m.className = "note proof-msg" + (ok ? " ok" : warn ? " warn" : "");
    if (text) m.scrollIntoView({ block: "nearest" });
  }
  // piece: the item number the artwork was dropped on (plot files and split orders); null for an
  // order-level proof. The kind (proof or plot file) is the mode showing on the order.
  // file: a File dropped on the page (DeepCarve Files). Without one, DeepCarve Files uses the file
  // picked on the Files tab, or asks with the Windows Open dialog.
  // plain: a picture that was asked about and answered "Other / just save it" (not asked again).
  function startProof(piece, slot, file, plain) {
    var o = byId[S.detailId]; if (!o || P && P.busy) return;
    // a photo or other picture (dropped, or picked on the Files tab) is asked about first: Ceramic, Etching or Other
    var pend = !file && FILES && pendingFile;
    if (!plain && ((file && isPicName(file.name)) || (pend && isPicName(pend.name)))) {
      if (file) picIn("checkPicture", {}, file, { piece: piece, slot: slot, file: file });
      else picIn("checkPicture", { path: pend.path }, null, { piece: piece, slot: slot, pending: pend });
      return;
    }
    var plot = dropMode === "plot", sp = plot || isSplit(o), nums = (o.items || []).map(function (it) { return it.itemNumber; });
    if (plot && piece == null && nums.length === 1) piece = nums[0];
    if (plot && piece != null && itemOf(o, piece) && !slot) {
      // dropped on the piece, not on a box: its first empty plot file, or a new one
      var have = plotsOf(o, piece), cnt = slotCount(o, itemOf(o, piece));
      for (slot = 1; slot <= cnt && have[slot]; slot++) { /* next */ }
    }
    var items = sp ? (piece != null ? [piece] : []) : (nums.length > 1 ? S.pieces.slice() : nums);
    if (plot && !items.length) { proofMsg(FILES ? "Drop the file in the box of the piece it belongs to, or press that box's button." : "Drop the artwork in the box of the piece it belongs to, or press that box's Use selection."); return; }
    if (sp && !items.length) { proofMsg("This order is split into individual proofs. Drop the " + (FILES ? "file" : "artwork") + " on a piece, or use its Proof button."); return; }
    if (!items.length) { proofMsg("Tick at least one piece for this proof."); return; }
    proofMsg(FILES ? "Reading the file\u2026" : "Reading the artwork from CorelDRAW\u2026");
    P = { busy: true }; var seq = ++proofSeq;
    var kind = plot ? "plot" : "proof", picked = !file && pendingFile;
    var ask = !FILES ? send("getArtwork", { kind: kind })
      : file ? send("dropFile", { kind: kind }, file)
      : picked ? send("useFile", { kind: kind, path: picked.path })
      : send("pickFile", { kind: kind, plain: !!plain });
    ask.then(function (res) {
      if (proofFlash && proofFlash.id === o.orderId && /^Reading the /.test(proofFlash.text)) {
        proofFlash = null;
        var rm = $("proofMsg"); if (rm && S.detailId === o.orderId) { rm.textContent = ""; rm.hidden = true; }
      }
      if (seq === proofSeq) P = null; else return;
      if (S.detailId !== o.orderId || S.tab !== "orders" || $("detailView").hidden || !$("devView").hidden || !$("setView").hidden) return;
      if (res && res.cancelled) return;                          // the Open dialog was closed
      // a photo or other picture chosen with Choose file: asked about first, like a dropped one (Other brings it back here)
      if (res && res.picked) { picIn("checkPicture", { path: res.picked }, null, { piece: piece, slot: slot }); return; }
      if (!res || res.error || !res.artwork) { proofMsg((res && res.error) || (FILES ? "The file could not be read." : "Could not read the artwork from CorelDRAW.")); return; }
      if (picked && pendingFile === picked) pendingFile = null;   // the picked file is on its order now
      var key = plot ? PLOT_FORMAT_KEY : FORMAT_KEY, fmt = plot ? "svg" : "pdf";
      var def = fmt;
      try { fmt = localStorage.getItem(key) || fmt; } catch (e) { /* ignore */ }
      if (!(plot ? PLOT_FORMATS : FORMATS).some(function (f) { return f[0] === fmt; })) fmt = def;
      if (res.artwork.fromFile) fmt = res.artwork.format;        // a file keeps its own format
      var prev = plot ? 0 : (proofsBy[o.orderId] || []).filter(function (p) { return !sp || (p.itemNumbers || []).indexOf(items[0]) >= 0; })
        .reduce(function (m, p) { return Math.max(m, p.version || 0); }, sp ? 0 : (o.proofVersion || 0));
      P = { kind: plot ? "plot" : "proof", orderId: o.orderId, art: res.artwork, split: sp, items: items, slot: plot ? slot || 1 : 0, version: prev + 1, last: prev,
            notes: "", send: true, format: fmt, checks: res.checks && res.checks.length ? res.checks : null };
      proofMsg("");
      $("detailView").hidden = true; $("proofView").hidden = false;
      renderProof(); $("pBody").scrollTop = 0;
      refreshFooter();
      $("pBack").focus({ preventScroll: true });
    });
  }
  // the proof screen and the sheet closed, with nothing kept: a pending artwork request no longer applies
  function resetProofView() {
    $("proofView").hidden = true; $("sheetView").hidden = true; P = null; proofSeq++; $("printRoot").textContent = "";
  }
  function closeProof() {
    if ($("proofView").hidden && $("sheetView").hidden) return;
    var ib = $("pInfoBar"); if (ib && ib.getAttribute("aria-pressed") === "true") send("infoBar.hide", {});   // the preview goes with the proof screen
    $("proofView").hidden = true; $("sheetView").hidden = true; P = null; $("printRoot").textContent = "";
    if (S.detailId && byId[S.detailId]) { $("detailView").hidden = false; renderDetail(byId[S.detailId]); $("backBtn").focus({ preventScroll: true }); }
    else { $("listView").hidden = false; fitAll(); }
  }
  // Back / Esc on the confirm screen: typed notes are not thrown away without asking.
  function leaveProof() {
    if (!P || P.busy) return;
    readProof();
    if (P.notes && P.notes.trim() && !window.confirm("Discard this " + (P.kind === "plot" ? "plot file" : "proof") + "? The notes you typed will be lost.")) return;
    closeProof();
  }
  // a labelled form control; help: the longer explanation, behind a (?) icon
  function field(label, control, hint, help) {
    var f = el("div", "field"), head = el("div", "f-head"), l = el("label", "f-label", label);
    if (control.id) l.htmlFor = control.id;
    head.appendChild(l); if (help) head.appendChild(helpEl(help));
    f.appendChild(head); f.appendChild(control);
    if (hint) f.appendChild(el("span", "f-hint", hint));
    return f;
  }
  function sizeOf(it) { var d = [it.widthInches, it.heightInches, it.thicknessInches].filter(function (v) { return !!v; }).join(" \u00d7 "); return d ? d + " in" : ""; }
  function renderProof() {
    var o = byId[P.orderId], body = $("pBody"), frag = document.createDocumentFragment(), a = P.art, plot = P.kind === "plot";
    $("pTitle").textContent = plot ? "Plot file " + P.slot + " for " + o.orderId + "-" + P.items[0] : "Proof for " + o.orderId;
    var art = el("div", "art");
    if (a.dataUrl) { var img = el("img"); img.src = a.dataUrl; img.alt = plot ? "Artwork for the plot file" : "Artwork for the proof"; art.appendChild(img); }
    else { art.className = "art file"; art.appendChild(fmtEl(a.fileName, a.format)); art.appendChild(el("span", "art-name", a.fileName || "")); }
    frag.appendChild(art);
    frag.appendChild(el("div", "art-cap", a.fromFile
      ? (a.dataUrl ? a.fileName + " \u00b7 " : "") + fmtSize(a.sizeBytes) + (a.pixelWidth ? " \u00b7 " + a.pixelWidth + " \u00d7 " + a.pixelHeight + " px" : "")
      : a.count + (a.count === 1 ? " object" : " objects") + " selected \u00b7 " + a.widthInches + " \u00d7 " + a.heightInches + " in"));

    // what the checks found (thin lines, open shapes): save anyway, or Back to fix the drawing
    if (P.checks) {
      var pw = el("div", "pre-warn"), ph = el("div", "pre-head");
      ph.appendChild(el("strong", null, "Check the artwork"));
      ph.appendChild(helpEl("Found before the file is made. Press Back, fix the drawing and select it again, or press " + (plot ? "Save plot file anyway" : "Save proof anyway") + ".", "About these checks"));
      pw.appendChild(ph);
      P.checks.forEach(function (t) { pw.appendChild(el("p", "pre-line", t)); });
      frag.appendChild(pw);
    }
    var items = o.items || [];
    var sec = el("div", "sec"); sec.appendChild(el("span", null, plot ? "Piece to plot" : "Pieces in this proof")); frag.appendChild(sec);
    items.forEach(function (it) {
      if (plot) {
        if (it.itemNumber !== P.items[0]) return;
        var one = el("div", "opt pp one"); one.appendChild(el("span", "o-name", pieceName(o, it.itemNumber))); one.appendChild(el("span", "o-count", sizeOf(it)));
        frag.appendChild(one); return;
      }
      var row = el("label", "opt pp"), cb = el("input"); cb.type = "checkbox"; cb.name = "pp"; cb.value = it.itemNumber;
      cb.checked = P.items.indexOf(it.itemNumber) >= 0;
      row.appendChild(cb); row.appendChild(el("span", "o-name", pieceName(o, it.itemNumber)));
      row.appendChild(el("span", "o-count", sizeOf(it)));
      frag.appendChild(row);
    });

    var form = el("div", "form");
    if (!plot) {
      var ver = el("input"); ver.type = "number"; ver.min = "0"; ver.step = "1"; ver.id = "pVersion"; ver.value = P.version;
      form.appendChild(field("Proof version", ver, P.last ? "Last: v" + P.last : "No proof yet",
        "The version printed on the proof sheet and in its file name. It goes up by one each time a proof comes back for revision." +
        (P.split ? " Counted per piece, because this order has one proof per piece." : "")));
    }
    var sel = el("select"); sel.id = "pFormat";
    if (a.fromFile) { var fo = el("option", null, String(P.format).toUpperCase()); fo.value = P.format; fo.selected = true; sel.appendChild(fo); sel.disabled = true; }
    else (plot ? PLOT_FORMATS : FORMATS).forEach(function (f) { var op = el("option", null, f[1]); op.value = f[0]; op.selected = f[0] === P.format; sel.appendChild(op); });
    form.appendChild(field("File format", sel, null, a.fromFile ? "The file is saved as it is, in its own format." :
      plot ? "SVG keeps live fonts. PDF, DXF, PLT and EPS are plotter formats. The choice is remembered." : "PDF turns text into curves. PNG and JPG are pictures. The choice is remembered."));
    var sa = el("div", "save-as"); sa.id = "pSaveAs"; form.appendChild(sa);
    var ta = el("textarea"); ta.id = "pNotes"; ta.rows = 3; ta.value = P.notes; ta.placeholder = plot ? "Notes for whoever plots this piece" : "Notes to include with the proof";
    form.appendChild(field("Notes", ta, null, plot ? null : "Printed on the proof sheet under the artwork."));
    if (!plot) {
      var sendRow = el("label", "opt send"), sc = el("input"); sc.type = "checkbox"; sc.id = "pSend"; sc.checked = P.send;
      sendRow.appendChild(sc); sendRow.appendChild(el("span", "o-name", "Mark to send to the customer"));
      var sendWrap = el("div", "opt-row"); sendWrap.appendChild(sendRow);
      sendWrap.appendChild(helpEl("The proof email is not connected yet: nothing is sent. Ticked, the proof is only marked as one to send."));
      form.appendChild(sendWrap);
    }
    // where the file goes: always this PC, then the order's documents in DeepCarve (Design Proof / Cut File)
    var slot = plot ? "Cut File" : "Design Proof";
    var upNote = el("div", "note up-note", !ACC.connected
      ? (hasHost ? "Saved on this PC only (not signed in)" : "Preview: nothing is saved")
      : "Saved on this PC, then added to the order's documents in DeepCarve (" + slot + ")");
    upNote.appendChild(helpEl(!ACC.connected
      ? "Sign in to DeepCarve (Settings > DeepCarve account) to add " + (plot ? "plot files" : "proofs") + " to the order's documents."
      : plot ? "The saved plot file goes into the order's Documents in DeepCarve, under Cut File. DeepCarve takes PDF, SVG and DXF plot files up to 25 MB; an SVG goes up without its pictures. A file DeepCarve does not take stays on this PC (Saved here only)."
      : "The saved proof file itself (PDF, PNG or JPG) goes into the order's Documents in DeepCarve, under Design Proof, up to 25 MB."));
    form.appendChild(upNote);
    frag.appendChild(form);

    body.textContent = ""; body.appendChild(frag);
    // preview and print are for the customer proof only, and need a picture of the artwork
    $("pPreview").parentNode.hidden = plot || !a.dataUrl;
    fillSlot("infoBarPreview", $("pInfoBarSlot"), { proof: P, order: o });
    $("pNote").hidden = true; setSubmit();
  }
  function readProof() {
    if (!P || !P.art) return;
    var plot = P.kind === "plot";
    P.format = $("pFormat").value; P.notes = $("pNotes").value;
    if (!P.art.fromFile) try { localStorage.setItem(plot ? PLOT_FORMAT_KEY : FORMAT_KEY, P.format); } catch (e) { /* ignore */ }
    if (plot) return;
    P.items = [].filter.call($("pBody").querySelectorAll('input[name="pp"]'), function (c) { return c.checked; }).map(function (c) { return +c.value; });
    P.version = parseInt($("pVersion").value, 10);
    P.send = $("pSend").checked;
  }
  function proofProblem() {
    if (P.kind === "plot") return "";
    if (!P.items.length) return "Tick at least one piece for this proof.";
    if (!(P.version >= 0) || String(P.version) !== String(+$("pVersion").value)) return "Enter a whole version number, 0 or higher.";
    return "";
  }
  function setSubmit() {
    readProof();
    var bad = proofProblem(), b = $("pSubmit"), plot = P.kind === "plot";
    b.disabled = !!bad || !!P.busy;
    b.textContent = P.busy ? "Saving" : (plot ? "Save plot file" : "Save proof") + (P.checks ? " anyway" : "");
    $("pPreview").disabled = $("pPrint").disabled = !!bad || !!P.busy;
    var n = $("pNote"); n.textContent = bad; n.hidden = !bad;
    var sa = $("pSaveAs"), o = byId[P.orderId];
    if (sa && o) {
      var stem = plot ? P.orderId + "-" + P.items[0] + "-plot" + P.slot + "-(date and time)"
        : P.orderId + "-v" + (P.version >= 0 ? P.version : "?") + (!P.split && P.items.length === (o.items || []).length ? "" : "-item" + P.items.join("-"));
      sa.textContent = "Saves as " + stem + "." + P.format;
      sa.title = P.art.fromFile
        ? "Copies " + P.art.fileName + " into the order's " + (plot ? "plots" : "proofs") + " folder. The original stays where it is."
        : "Saved in the order's " + (plot ? "plots" : "proofs") + " folder. The order's drawing stays one .cdr.";
    }
  }
  function submitProof() {
    readProof(); if (proofProblem() || P.busy) return;
    var o = byId[P.orderId], sent = P, plot = P.kind === "plot";
    P.busy = true; setSubmit();
    var call = plot
      ? send("submitPlot", { orderId: P.orderId, itemNumber: P.items[0], slot: P.slot, notes: P.notes, format: P.format })
      : send("submitProof", { orderId: P.orderId, itemNumbers: P.items, wholeOrder: !P.split && P.items.length === (o.items || []).length,
                              version: P.version, notes: P.notes, send: P.send, format: P.format });
    call.then(function (res) {
      var live = P === sent, rec = res && (plot ? res.plot : res.proof);
      sent.busy = false;
      if (!res || res.error || !rec) {
        var err = (res && res.error) || (plot ? "The plot file could not be saved." : "The proof could not be saved.");
        if (live) { setSubmit(); var n = $("pNote"); n.textContent = err; n.hidden = false; }
        else proofFlash = { id: sent.orderId, ok: false, text: err };
        return;
      }
      var cur = byId[sent.orderId];
      // (not when the orders were replaced meanwhile: signed in or out)
      if (res.order && cur) { var i = all.indexOf(cur); byId[sent.orderId] = res.order; if (i >= 0) all[i] = res.order; }
      var where = hasHost ? " on this PC." : " (preview only).";
      if (plot) {
        (plotsBy[sent.orderId] = plotsBy[sent.orderId] || []).unshift(rec);
        var ek = sent.orderId + "-" + rec.itemNumber; extraSlots[ek] = Math.max(extraSlots[ek] || 0, rec.slot || 1);
        // saved either way; the upload into the order's documents (Cut File) is said in plain words
        var pup = res.upload, phere = !!(pup && pup.hereOnly), pSaid = rec.uploaded ? " " + ((pup && pup.message) || "Uploaded to DeepCarve (Cut File).")
          : phere ? " Saved here only: " + (pup.message || "DeepCarve does not take this kind of file.")
          : " Not uploaded to DeepCarve" + (pup && pup.message ? ": " + pup.message : ".");
        proofFlash = { id: sent.orderId, ok: !!rec.uploaded, warn: !rec.uploaded, text: "Plot file " + (rec.slot || 1) + " for " + pieceName(byId[sent.orderId] || res.order || o, rec.itemNumber) + " saved as " + fileName(rec.filePath) +
          where + pSaid + (rec.localPath && !phere ? " A copy is in the local documents folder." : "") };
      } else {
        (proofsBy[sent.orderId] = proofsBy[sent.orderId] || []).unshift(rec);
        // saved either way; the upload is said in plain words, with the reason when it did not go up
        var up = res.upload, here = !!(up && up.hereOnly), upSaid = rec.uploaded ? " " + ((up && up.message) || "Uploaded to DeepCarve (Design Proof).")
          : here ? " Saved here only: " + (up.message || "DeepCarve does not take this kind of file.")
          : " Not uploaded to DeepCarve" + (up && up.message ? ": " + up.message : ".");
        proofFlash = { id: sent.orderId, ok: !!rec.uploaded, warn: !rec.uploaded, text: "Proof v" + rec.version + " saved as " + fileName(rec.filePath) +
          where + upSaid + (rec.localPath && !here ? " A copy is in the local documents folder." : "") +
          (rec.send ? " The proof email is not connected yet: nothing was sent to the customer." : "") };
      }
      renderList();
      if (live) closeProof();
      else if (S.detailId === sent.orderId && !$("detailView").hidden) renderDetail(byId[sent.orderId]);
      if (FILES) loadFiles(sent.orderId);
      // a new proof on an order already in Confirmed or later: ask before offering a change request (round 7, batch cr)
      if (!plot && res.change && window.DCChange) offerChange(res.change);
    });
  }
  // Order change request after a new proof (owner answer 5): "Request Change" opens the shared window
  // (ui/common/change-request.js); the add-on sends it only when Settings turned sending on on this PC, else it copies it
  // and opens the order's Change Request page in DeepCarve (round 9, owner answer 7). Not now does nothing. An order that
  // left production (Ready to Ship, Ready to Deliver, Delivered) gets the plain refusal instead of the question.
  // kind: "ok" (green) or "error" (amber, as the other notes here); the word and the color stay with the note
  function changeNote(text, kind) {
    if (!text) return;
    var ok = kind === "ok", warn = kind === "error";
    if (S.tab === "orders" && !$("detailView").hidden && $("setView").hidden && $("devView").hidden) proofMsg(text, ok, warn); else cmdNote(text, ok ? "ok" : warn ? "warn" : "");
  }
  function offerChange(c) {
    // round 9: an order that left production takes no change request: the plain words, no question
    // round 9 review: the refusal is added to the proof's own saved and uploaded words (their color kept), never in their place
    if (c.refused) {
      if (proofFlash && proofFlash.id === c.order) {
        if (proofFlash.text.indexOf(c.refused) < 0) proofFlash.text += " " + c.refused;
        var pm = $("proofMsg");
        if (pm && S.detailId === c.order && !$("detailView").hidden) { pm.textContent = proofFlash.text; pm.hidden = false; }
        return;
      }
      changeNote(c.refused, "error"); return;
    }
    window.DCChange.ask("Proof v" + c.version + " is on order " + c.order + ". Send DeepCarve a change request?", "Request Change", "Not now")
      .then(function (yes) {
        if (!yes) return;
        window.DCChange.run({
          call: send,
          actions: { draft: "changeRequest.draft", send: "changeRequest.send", cancel: "changeRequest.cancel", open: "changeRequest.open" },
          first: { orderId: c.order, version: c.version, file: c.file },
          note: function (text, kind) { changeNote(text, kind); }
        });
      });
  }
  // The proof sheet: what the customer receives.
  function buildSheet() {
    readProof();
    var o = byId[P.orderId], s = document.createDocumentFragment();
    var top = el("div", "sh-top"), l = el("div"), r = el("div", "sh-right");
    l.appendChild(el("div", "sh-org", o.organization || "")); l.appendChild(el("div", "sh-fam", (o.familyLastName || "") + " \u00b7 Order " + o.orderId));
    r.appendChild(el("div", "sh-kind", "Proof")); r.appendChild(el("div", "sh-ver", "Version " + P.version));
    r.appendChild(el("div", "sh-date", fmtDate(localDate())));
    top.appendChild(l); top.appendChild(r); s.appendChild(top);
    var art = el("div", "sh-art"), img = el("img"); img.src = P.art.dataUrl; img.alt = "Design"; art.appendChild(img); s.appendChild(art);
    var ins = insOf(o), names = arr(ins.names), dates = arr(ins.dates);
    if (names.length || ins.other) {
      s.appendChild(el("div", "sh-h", "Inscription"));
      names.forEach(function (nm, i) { s.appendChild(el("div", "sh-line", nm + (dates[i] ? "   " + dates[i] : ""))); });
      if (ins.other) s.appendChild(el("div", "sh-line", ins.other));
    }
    s.appendChild(el("div", "sh-h", "Pieces in this proof"));
    var t = el("table", "sh-table"), hr = el("tr");
    ["No.", "Piece", "Size (in)", "Granite", "Finish"].forEach(function (h) { hr.appendChild(el("th", null, h)); }); t.appendChild(hr);
    (o.items || []).filter(function (it) { return P.items.indexOf(it.itemNumber) >= 0; }).forEach(function (it) {
      var tr = el("tr");
      [String(it.itemNumber), it.pieceType || "", [it.widthInches, it.heightInches, it.thicknessInches].filter(function (v) { return !!v; }).join(" \u00d7 "),
       it.granite || "", it.finishing || ""].forEach(function (v) { tr.appendChild(el("td", null, v)); });
      t.appendChild(tr);
    });
    s.appendChild(t);
    if (P.notes && P.notes.trim()) { s.appendChild(el("div", "sh-h", "Notes")); s.appendChild(el("div", "sh-notes", P.notes.trim())); }
    // the footer is the shop's approval footer (Settings > Proofs), the same sentence as on the proof info bar; left off when empty
    if (sheetFooter) {
      s.appendChild(el("div", "sh-h", "Approve or request changes"));
      s.appendChild(el("div", "sh-foot", sheetFooter));
    }
    return s;
  }
  // The proof sheet's footer, as the host reads it from the shop's settings (proofs.approval-footer). Until the answer
  // comes (or with an older host), the starting footer is used. done: called once it is known.
  var SHEET_FOOTER_START = "Approve through email or sign and return to your local dealer. Ask for changes with the buttons in the proof email.";
  var sheetFooter = SHEET_FOOTER_START;
  function refreshFooter(done) {
    send("proofFooter", {}).then(function (r) {
      if (r && !r.error && typeof r.footer === "string") sheetFooter = r.footer.replace(/\s+/g, " ").trim();
      if (done) done();
    });
  }
  function showSheet() {
    if (!P || proofProblem()) return;
    var sh = $("sheet"), was = sheetFooter; sh.textContent = ""; sh.appendChild(buildSheet());
    $("proofView").hidden = true; $("sheetView").hidden = false; sh.parentNode.scrollTop = 0;
    $("sBack").focus({ preventScroll: true });
    // changed in Settings since the proof was opened: shown again with the new footer
    refreshFooter(function () {
      if (sheetFooter !== was && P && !$("sheetView").hidden && !proofProblem()) { sh.textContent = ""; sh.appendChild(buildSheet()); }
    });
  }
  function closeSheet() {
    if ($("sheetView").hidden) return;
    $("sheetView").hidden = true; $("proofView").hidden = false; $("pPreview").focus({ preventScroll: true });
  }
  function printProof() {
    if (!P || proofProblem()) return;
    var sh = fillPrintRoot();
    var im = sh.querySelector("img"), go = function () { if (hasHost) send("printProof", {}); else window.print(); };
    if (im && !im.complete) { im.onload = go; im.onerror = go; } else go();
  }
  function fillPrintRoot() {
    var pr = $("printRoot"), sh = el("div", "sheet");
    pr.textContent = "";
    if (P && P.art && P.kind !== "plot" && !proofProblem()) { sh.appendChild(buildSheet()); pr.appendChild(sh); document.documentElement.classList.add("print-sheet"); }
    else document.documentElement.classList.remove("print-sheet");
    return sh;
  }
  function act(name) {
    if (name === "clearFilters") { S.orgs = []; S.statuses = []; S.types = []; S.shown = {}; save(); if (!$("filterPop").hidden) buildFilter(); renderList(); }
    else if (name === "clearSearch") { setQuery(""); }
    else if (name === "allOrgs") { S.allOrgs = true; renderList(); }
    else if (name === "refresh") { closePopovers(); load(true); }
    else if (name === "signIn") { signInOut("signIn"); }
    else if (name === "signOut") { signInOut("signOut"); }
    else if (name === "dev") { closePopovers(); showDev(true); }
    else if (name === "settings") { openSettings(null); }
    else if (name === "account") { openSettings("account"); }      // DeepCarve Files: More > Signed in / Signed out
    else if (name === "settings-tools") { closePopovers(); send("openSettingsDocker", {}); }
    else if (name === "openSettingsDocker") { closePopovers(); send("openSettingsDocker", {}); }
    else if (name === "help") { closePopovers(); send("openTools", { panel: "help" }); }
    else if (name === "openTools") { send("openTools", { panel: "fills" }); }
    else if (name === "openFiles") { closePopovers(); send("openFiles", {}); }
    else if (name === "useWorkspace") {
      $("setWsBtn").disabled = true;
      send("useWorkspace", {}).then(function (res) {
        var n = $("setWs");
        if (res && res.error) { n.textContent = res.error; $("setWsBtn").disabled = false; }
        else { n.textContent = "Switching to the DeepCarve workspace\u2026"; $("setWsBtn").hidden = true; }
      });
    }
    else if (name === "piecesToggle") {
      var po = byId[S.detailId], pn = po ? (po.items || []).map(function (it) { return it.itemNumber; }) : [];
      setPieces(S.pieces.length === pn.length ? [] : pn);
    }
    else if (name === "chgOk") {
      var co = byId[S.detailId]; if (!co) return;
      delete chgBy[co.orderId];                    // the words already read go
      if (co.changedInDeepCarve && co.changedInDeepCarve.length) seeChanged(co);   // words a Refresh brought while it was open: shown in a fresh box, not dropped
      renderDetail(co);
    }
    else if (name === "pendingCancel") { pendingFile = null; cmdNote(""); if (byId[S.detailId] && !$("detailView").hidden) renderDetail(byId[S.detailId]); }
    else if (name === "picCancel") picCancel();
    else if (name === "picAdd") { if (byId[S.detailId] && !(PIC && PIC.busy)) picIn("pickPicture", {}, null, {}); }
    else if (name === "picMakeCeramic" || name === "picMakeEtch") picMake(name === "picMakeCeramic" ? "ceramic" : "etching");
    else if (name === "mode-proof" || name === "mode-plot") {
      if (P && P.busy && !P.art) { P = null; proofSeq++; }
      dropMode = name === "mode-plot" ? "plot" : "proof";
      if (S.detailId) modeBy[S.detailId] = dropMode;
      proofFlash = null; if (byId[S.detailId]) renderDetail(byId[S.detailId]);
    }
    else if (name === "proofSplit") {
      var so = byId[S.detailId]; if (!so) return;
      if (split[so.orderId]) delete split[so.orderId]; else split[so.orderId] = 1;
      try { localStorage.setItem(SPLIT_KEY, JSON.stringify(split)); } catch (e) { /* ignore */ }
      proofFlash = null; renderDetail(so);
    }
    else if (name === "placeIns") placeInscription();
    else if (name === "copyIns") {
      var ins = insOf(byId[S.detailId]), names = arr(ins.names), dates = arr(ins.dates);
      copy(names.map(function (n, i) { return n + (dates[i] ? "\t" + dates[i] : ""); }).concat(ins.other ? [ins.other] : []).join("\n"), null, copyNote);
    }
    else if (name === "importMonuCad") importMonuCad();
    else if (name === "importFlexi") importFlexi();
    else if (name === "libHelp") { closePopovers(); send("openTools", { panel: "help/monu-cad" }); }
    else if (name === "libFlexiHelp") { closePopovers(); send("openTools", { panel: "help/flexi" }); }
    else if (name === "libFonts") { closePopovers(); send("openSettingsDocker", { section: "folders" }); }
  }
  function setQuery(q) {
    S.q = q; S.allOrgs = false; S.shown = {};
    if ($("q").value !== q) $("q").value = q;
    renderList(); $("outlet").scrollTop = 0;
  }
  function setTab(tab, keepDetail) {
    if (!$(modOf(tab))) tab = "orders";
    S.tab = tab; save(); showDev(false, true); showSettings(false, true);
    var tabs = $("tabs").children;
    for (var i = 0; i < tabs.length; i++) tabs[i].setAttribute("aria-selected", tabs[i].getAttribute("data-tab") === tab ? "true" : "false");
    hideModules(); $(modOf(tab)).hidden = false;
    closePopovers();
    if (!$("proofView").hidden || !$("sheetView").hidden) { $("sheetView").hidden = true; $("proofView").hidden = true; P = null; $("detailView").hidden = false; }
    if (tab === "orders") { if (!keepDetail) closeDetail(); fitAll(); }
    if (DCStageModel.isStage(tab)) DCStageTabs.show(DCStageModel.stageId(tab)); else DCStageTabs.hide();
    if (tab === "files") renderFiles();
    if (tab === "library" && libKit) libKit.show();
  }
  function backToModule() {
    if (!$(modOf(S.tab))) { setTab("orders"); return; }
    $(modOf(S.tab)).hidden = false;
    if (S.tab === "orders" && !$("listView").hidden) fitAll();
    if (DCStageModel.isStage(S.tab)) DCStageTabs.show(DCStageModel.stageId(S.tab));
    if (S.tab === "files") renderFiles();
  }
  // ---- this docker's Settings page ----------------------------------------------
  // Sections: design tool settings (a link to the DeepCarve Settings docker), account, window (DeepCarve Files),
  // drawings, plot files. Sections fold; the fold is remembered.
  // section: a section to open and scroll to ("account", "drawings", "window", "plotfiles" ...).
  var SET_FOLD_KEY = "dc.settings.fold.v1", setFold = {};
  try { setFold = JSON.parse(localStorage.getItem(SET_FOLD_KEY) || "{}") || {}; } catch (e) { setFold = {}; }
  function showSettings(on, quiet, section) {
    if (on) {
      hideModules(); DCStageTabs.hide();
      $("devView").hidden = true; $("setView").hidden = false; $("setNote").hidden = true; $("setTopNote").hidden = true;
      // the design tool settings, shop folder and granite library are in the DeepCarve Settings docker now (SettingsDocker):
      // this page keeps the account, order drawings and plot file rules, and a link to that docker
      $("setCorel").hidden = FILES; $("setFiles").hidden = !FILES; $("setMore").hidden = FILES;
      fillAccount();
      DCStageTabs.fillSettings();                // Stage tabs (ui/stage-tabs.js)
      send("getAccount", {}).then(applyConn);
      send("getSettings", {}).then(fillSettings);
      applyFolds();
      if (section) openSection(section);
      $("setBack").focus({ preventScroll: true });
    } else if (!$("setView").hidden) { $("setView").hidden = true; if (!quiet) backToModule(); }
  }
  // the page function the host uses ("settings" / "settings:granite" commands) and the cog in the top bar
  var OWN_SECTIONS = { account: 1, drawings: 1, autosave: 1, workspace: 1, artboard: 1, window: 1, plotfiles: 1, "plot-files": 1, rules: 1, more: 1,
                       stagetabs: 1, "stage-tabs": 1, stages: 1 };
  function openSettings(section) {
    closePopovers(); cmdNote("");
    // a design tool section ("granite", "lettering", "tools" ...) is in the DeepCarve Settings docker
    if (section && !FILES && hasHost && !OWN_SECTIONS[secKey(section)]) { send("openSettingsDocker", { section: secKey(section) }); return; }
    showSettings(true, false, section || null);
  }
  function secKey(name) { return String(name || "").toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, ""); }
  var SEC_ALIAS = { account: "account", autosave: "drawings", workspace: "drawings", artboard: "drawings", window: "window",
                    plotfiles: "plotfiles", "plot-files": "plotfiles", rules: "plotfiles", "stage-tabs": "stagetabs", stages: "stagetabs" };
  function findSection(name) {
    var k = secKey(name), body = $("setBody");
    k = SEC_ALIAS[k] || k;
    return body.querySelector('.set-sec[data-sec="' + k + '"]');
  }
  function openSection(name) {
    var s = findSection(name); if (!s) return;
    foldSection(s, false, true);
    setTimeout(function () { s.scrollIntoView({ block: "start" }); }, 0);
  }
  function foldSection(sec, closed, keep) {
    var h = sec.querySelector(".set-head");
    sec.classList.toggle("closed", !!closed);
    if (h) h.setAttribute("aria-expanded", closed ? "false" : "true");
    if (keep) { var k = sec.getAttribute("data-sec"); if (closed) setFold[k] = 1; else delete setFold[k]; try { localStorage.setItem(SET_FOLD_KEY, JSON.stringify(setFold)); } catch (e) { /* ignore */ } }
  }
  function applyFolds() {
    [].forEach.call($("setBody").querySelectorAll(".set-sec"), function (s) { foldSection(s, !!setFold[s.getAttribute("data-sec")], false); });
    filterSettings();
  }
  // the filter box: every word must be in the row's words (label, help, section name); matching sections open
  function filterSettings() {
    var q = ($("setQ").value || "").trim().toLowerCase(), words = q.split(/\s+/).filter(Boolean), any = false;
    $("setQClear").hidden = !q;
    [].forEach.call($("setBody").querySelectorAll(".set-sec"), function (sec) {
      if (sec.id && ((sec.id === "setCorel" || sec.id === "setMore") && FILES || sec.id === "setFiles" && !FILES)) return;
      var title = (sec.querySelector(".set-head") || {}).textContent || "", rows = sec.querySelectorAll(".set-row"), shown = 0;
      var titleHit = words.length && words.every(function (w) { return title.toLowerCase().indexOf(w) >= 0; });
      [].forEach.call(rows, function (r) {
        var hay = (title + " " + r.textContent + " " + (r.getAttribute("data-find") || "") + " " +
          [].map.call(r.querySelectorAll("[data-help]"), function (h) { return h.getAttribute("data-help"); }).join(" ")).toLowerCase();
        var hit = !words.length || titleHit || words.every(function (w) { return hay.indexOf(w) >= 0; });
        r.classList.toggle("set-miss", !hit); if (hit) shown++;
      });
      var show = !words.length || shown > 0;
      sec.hidden = !show; if (show) any = true;
      if (words.length) { sec.classList.toggle("closed", false); sec.querySelector(".set-head").setAttribute("aria-expanded", "true"); }
      else foldSection(sec, !!setFold[sec.getAttribute("data-sec")], false);
    });
    $("setNone").hidden = !words.length || any;
    $("setFold").textContent = allFolded() ? "Expand all" : "Collapse all";
  }
  function allFolded() {
    var secs = [].filter.call($("setBody").querySelectorAll(".set-sec"), function (s) { return !s.hidden; });
    return secs.length > 0 && secs.every(function (s) { return s.classList.contains("closed"); });
  }
  // a section: <section class="set-sec" data-sec> <button class="set-head"> title </button> <div class="set-content"> rows </div>
  var CHEV = '<svg viewBox="0 0 24 24" class="ic chev"><polyline points="6 9 12 15 18 9"/></svg>';
  function sectionEl(key, title, help) {
    var s = el("section", "set-sec"); s.setAttribute("data-sec", key);
    var h = el("button", "set-head"); h.setAttribute("aria-expanded", "true"); h.innerHTML = CHEV; h.appendChild(el("span", null, title));
    var c = el("div", "set-content");
    if (help) { var hr = el("div", "set-row set-intro"); hr.appendChild(el("span", "set-line", help)); c.appendChild(hr); }
    s.appendChild(h); s.appendChild(c);
    return s;
  }
  // A button of the DeepCarve toolbar in CorelDRAW was pressed.
  // kind (optional): "ok" or "warn" colors the note; without it the note is plain
  function cmdNote(text, kind) { var n = $("cmdNote"); if (n) { n.textContent = text || ""; n.hidden = !text; n.className = "note cmd-note" + (kind ? " " + kind : ""); } }

  // The company shop-settings sync: the add-on found the company's shared settings differ from this computer's.
  // "Sync settings?" — OK loads the company copy over this computer's (a backup is taken first); Cancel keeps this computer's.
  function companySyncAsk(p) {
    p = p || {};
    var whose = p.company ? (p.company + "'s") : "Your company's";
    var by = p.savedBy ? (" by " + p.savedBy) : "";
    var on = p.savedAt ? (" on " + String(p.savedAt).slice(0, 10)) : "";
    var text = "Sync settings?\n\n" +
      whose + " saved settings are different from this computer's" + by + on + ".\n\n" +
      "Load the company settings on this computer? Your current settings are backed up first, so this can be undone.\n\n" +
      "OK loads the company settings.  Cancel keeps this computer's.";
    if (window.confirm(text)) send("companySync.apply");
    else send("companySync.decline");
  }
  var pendingCmd = null;
  function runPendingCmd() {
    if (!pendingCmd || !loaded) return;                         // proof and plot need the orders
    var c = pendingCmd; pendingCmd = null; hostCommand(c);
  }
  function hostCommand(name) {
    cmdNote("");
    // "settings", "settings:granite", "settings.plot" ...: the one Settings page, on a section
    if (name === "docker-settings") { showSettings(true, false, null); return; }   // this docker's own Settings page (from the Settings docker)
    var sm = /^settings(?:[:.\/](.+))?$/.exec(String(name || ""));
    if (sm) { openSettings(sm[1] || null); return; }
    var hm = /^help(?:[:.\/](.+))?$/.exec(String(name || ""));
    if (hm) { send("openTools", { panel: hm[1] ? "help/" + hm[1] : "help" }); return; }
    if (name === "orders") { if (S.tab !== "orders" || !$("setView").hidden || !$("devView").hidden) setTab("orders"); return; }
    if (name !== "proof" && name !== "plot") return;
    if (P && P.busy) return;                                   // a proof or plot file is already being made
    // the order worked on: the one showing, else the one whose artboard is the open document
    if (!$("proofView").hidden || !$("sheetView").hidden) return;        // finishing the last one first
    var open = !$("detailView").hidden && byId[S.detailId], fresh = false;
    if (!open || S.tab !== "orders" || !$("setView").hidden || !$("devView").hidden) {
      setTab("orders", !!open);                                          // uncovers an open order, pieces kept
      if (!open) {
        if (artboardId && byId[artboardId]) { openDetail(artboardId, null, true); fresh = true; }
        else { cmdNote("Open the order this artwork belongs to, then " + (name === "plot" ? "press Plot file" : "press Proof (or choose DeepCarve > Make proof)") + " again."); return; }
      }
    }
    var id = S.detailId, go = function () { if (dropMode !== name) act("mode-" + name); startProof(null); };
    if (!(fresh && name === "plot")) { go(); return; }
    // the order was only just opened: its saved plot files decide which file this one is
    send("listPlots", { orderId: id }).then(function (res) {
      if (res && !res.error) plotsBy[id] = res.plots || [];
      if (S.detailId !== id || S.tab !== "orders" || $("detailView").hidden || !$("setView").hidden || !$("devView").hidden || (P && P.busy)) return;
      go();
    });
  }
  function fillWorkspace(ws) {
    var n = $("setWs"), b = $("setWsBtn"); if (!n || !b) return;
    if (!ws) { n.textContent = "DeepCarve workspace"; b.hidden = true; return; }
    n.textContent = ws.active ? "In use: DeepCarve workspace"
      : ws.available ? "In use: " + (ws.current || "Default") + " workspace"
      : "The DeepCarve workspace is not installed on this PC";
    b.hidden = !!ws.active || !ws.available; b.disabled = false;
  }
  function fillSettings(res) {
    if (res && "workspace" in res) fillWorkspace(res.workspace);
    var st = res && res.settings; if (!st) return;
    if (FILES) { showOnTop(st.keepOnTop !== false); fillLocalFolder(st); }
    else { $("setAuto").checked = !!st.autosave; $("setMin").value = st.autosaveMinutes; $("setMin").disabled = !st.autosave; }
    if (!res.plotRules) return;
    var box = $("setRules"); if (!box) return;
    box.textContent = "";
    res.plotRules.forEach(function (r) {
      var row = el("div", "rule"); row.appendChild(el("span", "r-what", r.pieceType + " \u00b7 " + r.service));
      row.appendChild(el("span", "r-n", r.plotFiles + " plot files")); box.appendChild(row);
    });
    if (!res.plotRules.length) box.appendChild(el("p", "note", "None yet: every piece needs one plot file."));
  }
  // ---- DeepCarve Files: the local documents folder (a copy of every proof and plot file, by order and piece) ----
  function fillLocalFolder(st) {
    var line = $("setLocal"); if (!line || !("localFolder" in st)) return;
    line.textContent = st.localFolder || ""; line.title = st.localFolder || "";
    var state = $("setLocalState"); state.textContent = "";
    var word = el("span", "st-word " + (st.localFolderOk ? "st-ok" : "st-warn"), st.localFolderOk ? "Ready" : "Can't save here");
    state.appendChild(word);
    state.appendChild(el("span", "st-from", st.localFolderFrom === "files" ? "Set here" : st.localFolderFrom === "corel" ? "The folder set in CorelDRAW's DeepCarve Settings" : "The default folder"));
    $("setLocalReset").hidden = st.localFolderFrom !== "files";
    if (!st.localFolderOk && st.localFolderNote) localNote(st.localFolderNote, false);
  }
  function localNote(text, ok) { var n = $("setLocalNote"); if (!n) return; n.textContent = text || ""; n.hidden = !text; n.className = "note" + (ok ? " ok" : text ? " warn" : ""); }
  var localBusy = false;
  function localFolderAct(what) {
    if (localBusy) return;
    localBusy = true; localNote("");
    var ask = what === "pick" ? send("chooseLocalFolder", {}) : what === "reset" ? send("setSettings", { localFolder: "" }) : send("openLocalFolder", {});
    ask.then(function (res) {
      localBusy = false;
      if (res && res.settings) fillLocalFolder(res.settings);
      if (!res || res.error) { localNote((res && res.error) || "The folder could not be changed."); return; }
      if (res.cancelled || what === "open") return;
      localNote("Saved. New proofs and plot files are also kept in " + res.settings.localFolder + ".", true);
    });
  }
  // ---- DeepCarve Files: keep the window on top (the top-bar pin and Settings > Window, one setting) ----
  var onTop = true, onTopBusy = false, toastTimer = null;
  function showOnTop(on) {
    onTop = !!on;
    var b = $("pinBtn"), c = $("setTop");
    if (c) c.checked = onTop;
    if (!b) return;
    b.setAttribute("aria-pressed", onTop ? "true" : "false");
    b.title = onTop ? "Kept on top. Click to let this window go behind other programs."
                    : "Goes behind other programs. Click to keep this window on top.";
  }
  // ---- DeepCarve Files: the top bar is the window's title bar (the program has no Windows title bar) ----
  // Drag the bar's blank part or the logo to move the window (Windows snap works: the host starts Windows' own move),
  // double-click it to maximize or go back; Minimize and Exit ask the host. Buttons in the bar keep their clicks.
  function windowBar() {
    var bar = document.querySelector(".topbar"), down = null;
    var onButton = function (t) { return !!closest(t, "button, a, input, select, textarea"); };
    bar.addEventListener("mousedown", function (e) {
      down = null;
      if (e.button !== 0 || onButton(e.target)) return;
      e.preventDefault();                          // no text selection, no picture drag
      down = { x: e.screenX, y: e.screenY };
    });
    // a move starts once the mouse has gone a few pixels with the button held, so a double-click stays a double-click
    document.addEventListener("mousemove", function (e) {
      if (!down) return;
      if (!(e.buttons & 1)) { down = null; return; }
      if (Math.abs(e.screenX - down.x) + Math.abs(e.screenY - down.y) < 4) return;
      down = null; closePopovers();
      send("window", { do: "drag" });
    });
    document.addEventListener("mouseup", function () { down = null; });
    bar.addEventListener("dblclick", function (e) { if (!onButton(e.target)) send("window", { do: "maximize" }); });
    $("minBtn").addEventListener("click", function () { closePopovers(); send("window", { do: "minimize" }); });
    $("exitBtn").addEventListener("click", function () { send("window", { do: "close" }); });
  }
  function toast(text) {
    var t = $("toast"); if (!t) return;
    t.textContent = text; t.hidden = false;
    clearTimeout(toastTimer); toastTimer = setTimeout(function () { t.hidden = true; }, 2600);
  }
  // want: true = on top. from: "pin" (toast) or "settings" (note under the checkbox).
  function setOnTop(want, from) {
    if (onTopBusy) { showOnTop(onTop); return; }
    onTopBusy = true; showOnTop(want);
    send("setSettings", { keepOnTop: want }).then(function (res) {
      onTopBusy = false;
      var ok = !!(res && res.settings);
      showOnTop(ok ? res.settings.keepOnTop !== false : !want);
      var text = ok ? (onTop ? "This window stays on top." : "This window can go behind other programs.")
        : (res && res.error) || "The setting could not be saved.";
      if (from === "settings") { var tn = $("setTopNote"); tn.textContent = ok ? "Saved. " + text : text; tn.hidden = false; }
      else { toast(text); if ($("setView") && !$("setView").hidden) $("setTopNote").hidden = true; }
    });
  }
  function saveSettings() {
    if (FILES) { setOnTop($("setTop").checked, "settings"); return; }
    var on = $("setAuto").checked, m = parseInt($("setMin").value, 10), ok = m >= 1 && m <= 120, note = $("setNote");
    if (on && !ok) { note.textContent = "Type a number of minutes from 1 to 120."; note.hidden = false; return; }
    var sp = { autosave: on }; if (ok) sp.autosaveMinutes = m;
    send("setSettings", sp).then(function (res) {
      note.textContent = res && res.settings ? (res.settings.autosave ? "Saved. Order drawings save every " + res.settings.autosaveMinutes + (res.settings.autosaveMinutes === 1 ? " minute." : " minutes.") : "Saved. Autosave is off.")
        : (res && res.error) || "The settings could not be saved.";
      note.hidden = false; if (res && res.settings) fillSettings({ settings: res.settings });
    });
  }
  function showDev(on, quiet) {
    if (on) { hideModules(); DCStageTabs.hide(); $("setView").hidden = true; $("devView").hidden = false; }
    else if (!$("devView").hidden) { $("devView").hidden = true; if (!quiet) backToModule(); }
  }
  // ---- the DeepCarve sign-in ---------------------------------------------------
  // info: { connected, account: { name, email }, site, sample } from the host; without it only the display is redrawn.
  function setConn(info) {
    if (info && typeof info === "object") {
      if (!ACC.known || ACC.connected !== !!info.connected) connSeq++;
      ACC.connected = !!info.connected; ACC.account = ACC.connected && info.account ? info.account : null;
      ACC.sample = typeof info.sample === "boolean" ? info.sample : !ACC.connected;
      ACC.known = true;
    }
    var c = $("conn"), who = ACC.account && (ACC.account.name || ACC.account.email);
    c.classList.toggle("on", ACC.connected);
    c.querySelector(".conn-text").textContent = ACC.connected ? "Signed in" : !hasHost ? "Preview" : ACC.known ? "Signed out" : "Connecting";
    c.title = ACC.connected ? "Signed in to DeepCarve" + (who ? " as " + who : "")
      : hasHost ? "Not signed in to DeepCarve. The orders shown are samples." : "Browser preview: sample orders, no DeepCarve connection.";
    // DeepCarve Files: the same word and color, first in the More menu (its top bar holds the window buttons)
    var m = $("menuAcct");
    if (m) {
      m.classList.toggle("on", ACC.connected);
      m.querySelector(".m-acct-text").textContent = c.querySelector(".conn-text").textContent;
      m.title = c.title.replace(/\.?$/, ".") + " Opens Settings > DeepCarve account.";
    }
    sampleNote(); fillAccount();
  }
  // The host says who is signed in. A change means another set of orders: they are loaded again.
  function applyConn(info) {
    if (!info || typeof info.connected !== "boolean") return;
    var first = !ACC.known, was = ACC.connected, who = ACC.account && ACC.account.email;
    setConn(info);
    if (first) { ordersMatchConn(); return; }    // the first word from the host: the orders are already being loaded
    if (was === ACC.connected && who === (ACC.account && ACC.account.email)) return;
    S.orgs = []; S.types = []; S.cat = "__all"; S.shown = {};              // the other set has other organizations
    if (ACC.connected) accNote = "";
    // the other set is not here yet: nothing of the old one stays listed, open or usable meanwhile
    loaded = false; loadFailed = false; loadError = ""; all = []; byId = {};
    resetProofView();
    S.detailId = null; S.selectedId = null; $("detailView").hidden = true; $("listView").hidden = false;
    save(); sampleNote(); renderList();          // skeleton until the reply
    followOnLoad = true;                         // the open artboard may be an order of the new set
    load();
  }
  // The orders on screen are the samples, read before the host knew of the sign-in: read the real ones.
  function ordersMatchConn() { if (loaded && !loadFailed && loadSample && ACC.connected) load(); }
  // Orders tab, signed out: say that these are samples, with the way to sign in (never a second primary button).
  function sampleNote() {
    var b = $("banner");
    if (!loaded || loadFailed || !ACC.sample) { b.hidden = true; return; }
    b.textContent = ""; b.className = "banner wrap";
    b.appendChild(el("span", null, "Sample orders. " + (accNote || "Sign in to DeepCarve to see your orders.")));
    var s = el("button", "btn-sec small", accBusy ? "Signing in" : "Sign in"); s.setAttribute("data-act", "signIn"); s.disabled = accBusy; b.appendChild(s);
    b.hidden = false;
  }
  // Settings > DeepCarve account
  function fillAccount() {
    var w = $("accWho"); if (!w) return;
    var who = ACC.account && (ACC.account.name || ACC.account.email);
    w.textContent = ACC.connected ? "Signed in" + (who ? " as " + who : "")
      : hasHost ? "Signed out: the orders shown are samples"
      : "Browser preview: sample orders";
    $("accIn").hidden = ACC.connected; $("accOut").hidden = !ACC.connected;
    $("accIn").disabled = $("accOut").disabled = accBusy;
    $("accIn").textContent = accBusy ? "Signing in" : "Sign in";
    var n = $("accNote"); n.textContent = accNote; n.hidden = !accNote;
  }
  // what: "signIn" (DeepCarve's own sign-in page opens in a window of the host) or "signOut"
  function signInOut(what) {
    if (accBusy) return;
    accBusy = true; accNote = ""; setConn();
    send(what, {}).then(function (res) {
      accBusy = false;
      accNote = res && res.error ? res.error : "";
      if (res && typeof res.connected === "boolean") applyConn(res);
      setConn();
    });
  }
  var loadSeq = 0;
  var loadSample = null, connSeq = 0;            // whether the last orders read were the samples; counts sign-in changes
  // again: read the orders from DeepCarve again (Refresh), not from the copy the host keeps for two minutes
  function load(again) {
    var seq = ++loadSeq, conn = connSeq;
    return send(again ? "refreshOrders" : "searchOrders", { q: "" }).then(function (res) {
      if (seq !== loadSeq) return;               // drop stale replies
      // the samples, asked for just before the host read the sign-in: the real orders are read instead
      if (res && res.sample === true && conn !== connSeq && ACC.connected) { load(); return; }
      loaded = true; setTimeout(runPendingCmd, 0); loadFailed = !res || !!res.error || !res.orders;
      loadError = res && res.error ? String(res.error) : "";
      if (!loadFailed) {
        all = res.orders; byId = {}; all.forEach(function (o) { byId[o.orderId] = o; });
        if (typeof res.sample === "boolean") ACC.sample = res.sample;
        loadSample = res.sample === true;
        // filters kept from the other set of orders (samples / real) name organizations and item types that are not here
        var hasOrg = {}, hasType = {};
        all.forEach(function (o) { hasOrg[o.organization] = 1; typesOf(o).forEach(function (t) { hasType[t] = 1; }); });
        var nOrg = S.orgs.length, nType = S.types.length;
        S.orgs = S.orgs.filter(function (k) { return hasOrg[k]; });
        S.types = S.types.filter(function (k) { return hasType[k]; });
        if (S.orgs.length !== nOrg || S.types.length !== nType) { S.shown = {}; save(); }
        if (S.detailId && !byId[S.detailId]) {    // signed in or out: the order that was open is not in this set
          resetProofView();
          S.detailId = null; S.selectedId = null; $("detailView").hidden = true; $("listView").hidden = false;
        }
      }
      sampleNote();
      var top = $("outlet").scrollTop;
      renderList(); $("outlet").scrollTop = top;
      // the Files tab was drawn before the orders arrived: its order folders now get their family names
      if (FILES && S.tab === "files" && F.data && F.data.isOrders && $("setView").hidden && $("devView").hidden) renderFiles();
      // an order whose artboard is already the open document is shown straight away
      if (followOnLoad && !loadFailed) {
        followOnLoad = false;
        if (artboardId && byId[artboardId] && !S.detailId && $("detailView").hidden) followArtboard(artboardId);
      }
    });
  }

  // ---- events --------------------------------------------------------------
  function focusables() { return Array.prototype.slice.call($("outlet").querySelectorAll(".row")); }
  function moveFocus(d) {
    var f = focusables(), i = f.indexOf(document.activeElement);
    var n = f[Math.max(0, Math.min(f.length - 1, i < 0 ? 0 : i + d))];
    if (n) { n.focus(); n.scrollIntoView({ block: "nearest" }); }
  }

  function init() {
    restore();
    // each program shows its own tabs: Files only in DeepCarve Files, Library and Tools only in CorelDRAW
    [].forEach.call(document.querySelectorAll(".files-only"), function (n) { n.hidden = !FILES; });
    [].forEach.call(document.querySelectorAll(".corel-only"), function (n) { n.hidden = FILES; });
    if (FILES ? (S.tab === "library" || S.tab === "tools") : S.tab === "files") S.tab = "orders";
    if (FILES) document.title = "DeepCarve Files";
    setConn(false);
    renderList();                                 // skeleton

    $("tabs").addEventListener("click", function (e) { var t = closest(e.target, "[data-tab]"); if (t) setTab(t.getAttribute("data-tab")); });
    // this PC's stage tabs (Settings > Stage tabs): put in after Orders once read; the tab open last time comes back
    DCStageTabs.init({ openOrder: function (number) {
        var want = String(number || "").trim().toLowerCase(); if (!want) return false;
        var o = all.filter(function (x) { return [x.orderId, x.orderNumber, x.number].some(function (v) { return v != null && String(v).trim().toLowerCase() === want; }); })[0];
        if (!o) return false;
        setTab("orders"); openDetail(o.orderId, null, true); return true;
      }, send: send, setTab: setTab, currentTab: function () { return S.tab; }, openSettings: openSettings, files: FILES, hasHost: hasHost });
    DCStageTabs.load().then(function () {
      if (wantStage && DCStageTabs.ids().indexOf(DCStageModel.stageId(wantStage)) >= 0 && S.tab === "orders" && $("detailView").hidden
          && $("setView").hidden && $("devView").hidden) setTab(wantStage);
      wantStage = null;
    });

    var timer = null, q = $("q");
    q.addEventListener("input", function () { clearTimeout(timer); timer = setTimeout(function () { setQuery(q.value); }, 150); });
    q.addEventListener("keydown", function (e) {
      if (e.key === "Enter") { clearTimeout(timer); setQuery(q.value); if (view.searching && view.flat[0]) openDetail(view.flat[0].orderId, S.pendingPiece); }
      else if (e.key === "ArrowDown") { e.preventDefault(); moveFocus(0); }
      else if (e.key === "Escape") { e.stopPropagation(); if (q.value) setQuery(""); else q.blur(); }
    });
    $("qClear").addEventListener("click", function () { setQuery(""); q.focus(); });
    window.addEventListener("resize", fitAll);
    if (document.fonts) {
      if (document.fonts.ready) document.fonts.ready.then(fitAll);
      if (document.fonts.addEventListener) document.fonts.addEventListener("loadingdone", fitAll);
    }
    $("cats").addEventListener("wheel", function (e) {      // a tab strip that overflows scrolls sideways
      if (this.scrollWidth > this.clientWidth && e.deltaY && !e.deltaX) { this.scrollLeft += e.deltaY; e.preventDefault(); }
    });
    $("cats").addEventListener("click", function (e) {
      var c = closest(e.target, "[data-cat]"); if (!c) return;
      var had = this.contains(document.activeElement);
      S.cat = c.getAttribute("data-cat"); S.shown = {}; save(); renderList(); $("outlet").scrollTop = 0;
      var sel = had && this.querySelector('[aria-selected="true"]');
      if (sel) sel.focus({ preventScroll: true });
    });

    $("menuBtn").addEventListener("click", function (e) {
      e.stopPropagation(); toggle("menuPop", "menuBtn");
      // DeepCarve Files: More is not the last button of the bar; the menu opens under it
      if (FILES && !$("menuPop").hidden) {
        var r = $("menuBtn").getBoundingClientRect();
        $("menuPop").style.right = Math.max(8, Math.round(document.documentElement.clientWidth - r.right)) + "px";
      }
    });
    if (FILES) windowBar();
    $("filterBtn").addEventListener("click", function (e) { e.stopPropagation(); toggle("filterPop", "filterBtn", buildFilter); });
    $("viewBtn").addEventListener("click", function (e) { e.stopPropagation(); toggle("viewPop", "viewBtn", buildView); });
    var listFor = function (name) { return name === "org" ? S.orgs : name === "type" ? S.types : S.statuses; };
    var rebuildFilter = function () {
      var top = $("filterPop").scrollTop, inner = $("filterPop").querySelector(".dd-list"), it = inner ? inner.scrollTop : 0;
      buildFilter(); $("filterPop").scrollTop = top;
      inner = $("filterPop").querySelector(".dd-list"); if (inner) inner.scrollTop = it;
    };
    $("filterPop").addEventListener("change", function (e) {
      var list = listFor(e.target.name), i = list.indexOf(e.target.value);
      if (e.target.checked && i < 0) list.push(e.target.value); else if (!e.target.checked && i >= 0) list.splice(i, 1);
      S.shown = {}; save(); renderList();
      if (e.target.name !== "status") rebuildFilter();       // keep the dropdown summary in step
    });
    $("filterPop").addEventListener("click", function (e) {
      var dd = closest(e.target, "[data-dd]"), al = closest(e.target, "[data-all]"), no = closest(e.target, "[data-none]");
      if (!dd && !al && !no) return;
      e.stopPropagation();                                   // the popover is rebuilt; keep it open
      if (dd) { var k = dd.getAttribute("data-dd"); ddOpen[k] = !ddOpen[k]; buildFilter(); return; }
      var name = (al || no).getAttribute(al ? "data-all" : "data-none"), list = listFor(name);
      list.length = 0;
      if (al) Array.prototype.push.apply(list, facets[name]);
      S.shown = {}; save(); renderList(); rebuildFilter();
    });
    $("viewPop").addEventListener("change", function (e) { S[e.target.name] = e.target.value; if (e.target.name === "groupBy") S.cat = "__all"; S.shown = {}; save(); renderList(); });

    document.addEventListener("click", function (e) {
      var hb = closest(e.target, "[data-help]");
      if (hb) { e.preventDefault(); e.stopPropagation(); showTip(hb); return; }
      var a = closest(e.target, "[data-act]");
      if (a) { act(a.getAttribute("data-act")); return; }
      if (!closest(e.target, ".popover")) closePopovers();
    });

    $("outlet").addEventListener("click", function (e) {
      var m = closest(e.target, "[data-more]");
      if (m) { var k = m.getAttribute("data-more"), ch = FLAT_CHUNK; S.shown[k] = (S.shown[k] || ch) + ch;
               var top = $("outlet").scrollTop; renderList(); $("outlet").scrollTop = top; return; }
      var r = closest(e.target, ".row");
      if (r) openDetail(r.getAttribute("data-id"), view.searching ? S.pendingPiece : null);
    });
    $("outlet").addEventListener("keydown", function (e) {
      var a = document.activeElement;
      if (e.key === "ArrowDown") { e.preventDefault(); moveFocus(1); }
      else if (e.key === "ArrowUp") { e.preventDefault(); moveFocus(-1); }
      else if (e.key === "PageDown") { e.preventDefault(); moveFocus(10); }
      else if (e.key === "PageUp") { e.preventDefault(); moveFocus(-10); }
      else if (e.key === "Home") { e.preventDefault(); moveFocus(-1e6); }
      else if (e.key === "End") { e.preventDefault(); moveFocus(1e6); }
      else if (e.key === "Enter" && a && a !== $("outlet")) { e.preventDefault(); a.click(); }
      else if ((e.ctrlKey || e.metaKey) && e.key === "c" && a && a.classList.contains("row")) copy(a.getAttribute("data-id"), null, function (ok) { if (!ok) cmdNote(COPY_FAILED); });
    });

    $("backBtn").addEventListener("click", closeDetail);
    $("pBack").addEventListener("click", leaveProof);
    window.addEventListener("beforeprint", fillPrintRoot);
    $("sBack").addEventListener("click", closeSheet);
    $("pSubmit").addEventListener("click", submitProof);
    $("pPreview").addEventListener("click", showSheet);
    $("pPrint").addEventListener("click", printProof);
    $("sPrint").addEventListener("click", printProof);
    $("pBody").addEventListener("input", setSubmit);
    $("pBody").addEventListener("change", setSubmit);
    $("dBody").addEventListener("click", function (e) {
      var o = byId[S.detailId], su = closest(e.target, "[data-slot-use]"), ad = closest(e.target, "[data-add-slot]"), fa = closest(e.target, "[data-file-act]");
      var pa = closest(e.target, "[data-path-act]"), ul = closest(e.target, "[data-upload]");
      if (ul) { e.preventDefault(); uploadSaved("proof", ul.getAttribute("data-upload")); return; }
      var upl = closest(e.target, "[data-upload-plot]");
      if (upl) { e.preventDefault(); uploadSaved("plot", upl.getAttribute("data-upload-plot")); return; }
      var upi = closest(e.target, "[data-upload-picture]");
      if (upi) {
        e.preventDefault();
        if (upi.getAttribute("data-timed-out") && !window.confirm("The last upload of this picture took too long and was stopped. DeepCarve may already have it.\n\n" +
          "Check the order's documents in DeepCarve first. Upload it again anyway?")) return;
        uploadSaved("picture", upi.getAttribute("data-upload-picture")); return;
      }
      if (pa) { e.preventDefault(); pathAct(pa.getAttribute("data-path-act"), pa.getAttribute("data-path"), pa.getAttribute("data-name")); return; }
      if (su) { e.preventDefault(); startProof(+su.getAttribute("data-piece"), +su.getAttribute("data-slot-use")); return; }
      if (ad && o) {
        e.preventDefault();
        var n = +ad.getAttribute("data-add-slot"), it = itemOf(o, n); if (!it) return;
        extraSlots[o.orderId + "-" + n] = slotCount(o, it) + 1; renderDetail(o); return;
      }
      if (fa) { e.preventDefault(); fileAct(fa.getAttribute("data-kind"), fa.getAttribute("data-id"), fa.getAttribute("data-file-act")); return; }
      var pb = closest(e.target, "[data-proof-piece]"); if (!pb) return;
      e.preventDefault(); e.stopPropagation(); startProof(+pb.getAttribute("data-proof-piece"));
    });
    // the picture question: each choice is kept for this session and the card says where the picture goes
    $("dBody").addEventListener("change", function (e) {
      if (e.target && e.target.id === "picEtchDpi") { try { localStorage.setItem(ETCH_DPI_KEY, e.target.value); } catch (x) { /* ignore */ } return; }
      var w = e.target && e.target.getAttribute && e.target.getAttribute("data-pic"); if (!w || !PIC || PIC.busy) return;
      PIC[w] = e.target.value;
      keepPick(PIC.use, PIC.kind);
      picUpdate();
    });
    // Artwork dragged from the CorelDRAW page (or anything else) onto the order starts a proof from
    // the current selection: the payload of the drag itself is not used. Only a picture file from a Windows
    // folder (a ceramic or etching photo) is used itself: it is asked about first (picIn).
    // A saved file dragged OUT of the page (onto the CorelDRAW drawing, a folder, an email): WebView2 cannot drag a
    // file itself, so the page's drag is cancelled and the host starts a real Windows drag with the file (dragOut).
    document.addEventListener("dragstart", function (e) {
      var src = closest(e.target, "[data-drag-kind]") || closest(e.target, "[data-drag-path]"); if (!src) return;
      e.preventDefault();
      if (dragOut) return;
      var inFiles = !!closest(src, "#fileList"), inStage = !!closest(src, "#mod-stage"), path = src.getAttribute("data-drag-path");
      var say = function (text, warn) { if (inStage) DCStageTabs.note(text, warn); else if (inFiles) fNote(text); else proofMsg(text, false, warn); };
      if (!hasHost) { say("Dragging a file out works in the DeepCarve Orders docker in CorelDRAW and in DeepCarve Files, not in the browser preview."); return; }
      dragOut = true; document.documentElement.classList.add("dragging-out");
      // a stage tab's file: { kind: "stagefile", tabId, order, bucket, fileId }, downloaded by the host first
      var what = path ? { path: path } : src.getAttribute("data-drag-kind") === "stagefile" ? DCStageTabs.dragPayload(src)
               : { kind: src.getAttribute("data-drag-kind"), id: src.getAttribute("data-drag-id") };
      send("dragOut", what).then(function (res) {
        setTimeout(function () { dragOut = false; document.documentElement.classList.remove("dragging-out"); }, 300);
        if (!res || res.error) { say((res && res.error) || "The file could not be dragged."); return; }
        if (res.note) say(res.note + (res.downloaded ? " It was downloaded from DeepCarve into the local documents folder." : ""), true);
        else if (res.downloaded) say("Downloaded from DeepCarve into the local documents folder: " + fileName(res.file) + ".", true);
        else if (inStage) say("");
      });
    }, true);
    var dv = $("detailView"), dragDepth = 0;
    var dragTarget = function (e) {
      var o = byId[S.detailId]; if (!o) return null;
      if (dropMode === "plot") return closest(e.target, ".slot") || closest(e.target, ".pgroup") || closest(e.target, ".piece");
      return isSplit(o) ? closest(e.target, ".piece") : dv;
    };
    var clearDrag = function () { dragDepth = 0; dv.classList.remove("dragging"); [].forEach.call(dv.querySelectorAll(".drag-over"), function (n) { n.classList.remove("drag-over"); }); };
    dv.addEventListener("dragenter", function (e) { e.preventDefault(); if (dragOut) return; dragDepth++; dv.classList.add("dragging"); });
    dv.addEventListener("dragover", function (e) {
      e.preventDefault(); if (e.dataTransfer) e.dataTransfer.dropEffect = dragOut ? "none" : "copy";
      if (dragOut) return;                          // the page's own file, on its way out: not a drop here
      var t = dragTarget(e), cur = dv.querySelector(".drag-over");
      if (cur && cur !== t) cur.classList.remove("drag-over");
      if (t && t !== dv) t.classList.add("drag-over");
    });
    dv.addEventListener("dragleave", function () { if (--dragDepth <= 0) clearDrag(); });
    dv.addEventListener("drop", function (e) {
      e.preventDefault();
      if (dragOut) { clearDrag(); return; }         // a file of this page dropped back on it: nothing to do
      var t = dragTarget(e), piece = t && t !== dv ? +t.getAttribute("data-piece") : null;
      var slot = t && t !== dv && t.getAttribute("data-slot") ? +t.getAttribute("data-slot") : 0;
      clearDrag();
      var dropped = e.dataTransfer && e.dataTransfer.files ? e.dataTransfer.files : [];
      // a photo or other picture from a Windows folder (both apps): asked about first (startProof sends it to picIn)
      var pics = [].filter.call(dropped, function (f) { return isPicName(f.name); });
      if (pics.length > 1) { proofMsg("Drag one picture at a time."); return; }
      if (pics.length === 1 && dropped.length === 1) { startProof(piece, slot, pics[0]); return; }
      if (FILES) {                                  // the dropped file itself is the artwork
        if (!dropped.length) proofMsg("Drag a file from a Windows folder, or press Choose file.");
        else if (dropped.length > 1) proofMsg("Drag one file at a time.");
        else startProof(piece, slot, dropped[0]);
        return;
      }
      setTimeout(function () { startProof(piece, slot); }, 200);      // let CorelDRAW finish its drag first
    });
    // A drop anywhere else in the docker must never navigate the page away.
    window.addEventListener("dragover", function (e) { e.preventDefault(); if (dragOut && e.dataTransfer) e.dataTransfer.dropEffect = "none"; });
    window.addEventListener("drop", function (e) { e.preventDefault(); });
    // Ctrl+V on an open order (not while typing): a picture from the clipboard is asked about like a dropped one
    document.addEventListener("paste", function (e) {
      if (S.tab !== "orders" || $("detailView").hidden || !$("setView").hidden || !$("devView").hidden || !byId[S.detailId]) return;
      var ae = document.activeElement || {};
      if (ae.tagName === "TEXTAREA" || ae.isContentEditable || (ae.tagName === "INPUT" && ae.type !== "checkbox")) return;
      var cd = e.clipboardData; if (!cd || (PIC && PIC.busy)) return;
      var f = [].filter.call(cd.files || [], function (x) { return isPicName(x.name); })[0] || null;
      if (!f && cd.items) [].some.call(cd.items, function (it) {
        if (it.kind === "file" && /^image\//.test(it.type) && it.type !== "image/svg+xml") f = it.getAsFile();
        return !!f;
      });
      if (!f) return;
      e.preventDefault();
      pastePicture(f);
    });
    $("devBack").addEventListener("click", function () { showDev(false); });
    $("setBack").addEventListener("click", function () { showSettings(false); });
    $("setTop").addEventListener("change", saveSettings);
    if (FILES) {
      $("setLocalPick").addEventListener("click", function () { localFolderAct("pick"); });
      $("setLocalOpen").addEventListener("click", function () { localFolderAct("open"); });
      $("setLocalReset").addEventListener("click", function () { localFolderAct("reset"); });
    }
    if (FILES) $("pinBtn").addEventListener("click", function () { setOnTop(!onTop, "pin"); });
    // the design time card on the order detail
    document.addEventListener("click", function (e) {
      var b = closest(e.target, "button[data-tt]"); if (!b || !closest(b, "#timeTrackerSlot")) return;
      ttAct(b.getAttribute("data-tt"));
    });
    document.addEventListener("keydown", function (e) {
      if (e.key !== "Enter" || !e.target || (e.target.id !== "ttMin" && e.target.id !== "ttNote")) return;
      e.preventDefault(); ttAct("add");
    });
    // the Settings page: fold a section, find a setting
    $("setBody").addEventListener("click", function (e) {
      var h = closest(e.target, ".set-head");
      if (h) { var sec = closest(h, ".set-sec"); foldSection(sec, !sec.classList.contains("closed"), true); $("setFold").textContent = allFolded() ? "Expand all" : "Collapse all"; return; }
    });
    var sq = $("setQ"), sqTimer = null;
    sq.addEventListener("input", function () { clearTimeout(sqTimer); sqTimer = setTimeout(filterSettings, 120); });
    sq.addEventListener("keydown", function (e) { if (e.key === "Escape" && sq.value) { e.stopPropagation(); sq.value = ""; filterSettings(); } });
    $("setQClear").addEventListener("click", function () { sq.value = ""; filterSettings(); sq.focus(); });
    $("setFold").addEventListener("click", function () {
      var close = !allFolded();
      [].forEach.call($("setBody").querySelectorAll(".set-sec"), function (sec) { if (!sec.hidden) foldSection(sec, close, true); });
      $("setFold").textContent = close ? "Expand all" : "Collapse all";
    });
    // Files tab
    $("fUp").addEventListener("click", function () { if (F.data && F.data.parent) renderFiles(F.data.parent); });
    $("fOpen").addEventListener("click", function () { if (F.data) pathAct("open", F.data.path, F.data.name); });
    $("fPlaces").addEventListener("click", function (e) { var p = closest(e.target, "[data-place]"); if (p) renderFiles(p.getAttribute("data-place")); });
    $("fileList").addEventListener("click", function (e) {
      var ord = closest(e.target, "[data-order]"), act = closest(e.target, "[data-path-act]"), dir = closest(e.target, "[data-dir]");
      if (ord) { e.stopPropagation(); var oid = ord.getAttribute("data-order"); if (byId[oid]) { setTab("orders"); openDetail(oid); } return; }
      if (act) { pathAct(act.getAttribute("data-path-act"), act.getAttribute("data-path"), act.getAttribute("data-name")); return; }
      if (dir) renderFiles(dir.getAttribute("data-dir"));
    });
    $("fileList").addEventListener("keydown", function (e) {
      if (e.key !== "Enter" && e.key !== " ") return;
      if (e.target && e.target.classList && e.target.classList.contains("dir")) { e.preventDefault(); renderFiles(e.target.getAttribute("data-dir")); }
    });
    $("setAuto").addEventListener("change", saveSettings);
    $("setMin").addEventListener("change", saveSettings);
    $("prevBtn").addEventListener("click", function () { stepOrder(-1); });
    $("nextBtn").addEventListener("click", function () { stepOrder(1); });
    $("copyBtn").addEventListener("click", function () { copy(S.detailId, $("copyBtn"), copyNote); });
    $("dBody").addEventListener("change", function (e) {
      var p = closest(e.target, ".piece"); if (!p) return;
      var n = +p.getAttribute("data-piece"), next = S.pieces.filter(function (x) { return x !== n; });
      if (e.target.checked) next.push(n);
      setPieces(next.sort(function (a, b) { return a - b; }));
    });
    $("openBtn").addEventListener("click", function () {
      var o = byId[S.detailId]; if (!o) return;
      if (FILES) {
        send("openFolder", { orderId: o.orderId }).then(function (res) {
          folderError[o.orderId] = res && res.error ? res.error : "";
          loadFiles(o.orderId); if (S.detailId === o.orderId) setOpenLabel(o);
        });
        return;
      }
      openArtboard(o.orderId);
    });
    $("mainBtn").addEventListener("click", mainAction);

    document.addEventListener("keydown", function (e) {
      var ae = document.activeElement || {}, inText = ae.tagName === "TEXTAREA" || (ae.tagName === "INPUT" && ae.type !== "checkbox");
      if (e.key === "Escape") {
        if (!$("menuPop").hidden || !$("filterPop").hidden || !$("viewPop").hidden || !$("tipPop").hidden) closePopovers();
        else if (!$("devView").hidden) showDev(false);
        else if (!$("setView").hidden) { if (inText) document.activeElement.blur(); else showSettings(false); }
        else if (!$("sheetView").hidden) closeSheet();
        else if (!$("proofView").hidden) { if (inText) document.activeElement.blur(); else leaveProof(); }
        else if (S.tab === "orders" && !$("detailView").hidden && picShown(byId[S.detailId]) && !PIC.busy) picCancel();
        else if (S.tab === "orders" && !$("detailView").hidden) closeDetail();
        else if (S.tab === "orders" && S.q) setQuery("");
      } else if (S.tab === "orders" && !$("detailView").hidden && $("setView").hidden && $("devView").hidden && !inText) {
        if (e.altKey && e.key === "ArrowLeft") { e.preventDefault(); closeDetail(); }
        else if (e.altKey && e.key === "ArrowUp") { e.preventDefault(); stepOrder(-1); }
        else if (e.altKey && e.key === "ArrowDown") { e.preventDefault(); stepOrder(1); }
        else if ((e.ctrlKey || e.metaKey) && e.key === "c" && !String(window.getSelection()))
          copy(S.pieces.length ? S.pieces.map(function (n) { return S.detailId + "-" + n; }).join("\n") : S.detailId, null, copyNote);
      } else if (S.tab === "orders" && $("devView").hidden && $("setView").hidden && ((e.key === "/" && !inText) || ((e.ctrlKey || e.metaKey) && e.key === "k"))) {
        e.preventDefault(); $("q").focus(); $("q").select();
      }
    });

    setTab(S.tab);
    loadPictureSlots();                          // the picture choices (Ceramic / Etching ...) and the formats asked about
    // DeepCarve Files: the pin shows the saved setting at once ("ready" can wait on the sign-in check, offline up to ~30 s);
    // not while a click on it is being saved
    if (FILES) send("getKeepOnTop", {}).then(function (r) { if (!onTopBusy && r && typeof r.keepOnTop === "boolean") showOnTop(r.keepOnTop); });
    send("ready", {}).then(function (res) {
      if (res && typeof res.connected === "boolean") { setConn(res); ordersMatchConn(); }
      // DeepCarve Files: the pin shows the saved setting (the preview reads it from its own stand-in)
      if (FILES) {
        if (res && typeof res.keepOnTop === "boolean") { if (!onTopBusy) showOnTop(res.keepOnTop); }
        else send("getSettings", {}).then(function (r) { if (!onTopBusy && r && r.settings) showOnTop(r.settings.keepOnTop !== false); });
      }
      // a toolbar button pressed while this page was still loading
      if (hasHost) send("takeCommand", {}).then(function (c) { if (c && c.name) { pendingCmd = c.name; runPendingCmd(); } });
      if (res && res.artboardOrderId) { artboardId = res.artboardOrderId; if (loaded && !loadFailed && followOnLoad) { followOnLoad = false; followArtboard(artboardId); } }
    });

    if (hasHost) { load(); return; }
    // the browser preview: the sample orders (?stress=N: N made-up orders, ui/preview-mock.js)
    fetch("sample-orders.json").then(function (r) { return r.json(); }).then(function (d) {
      return previewMock().then(function () {
        var n = +(/[?&]stress=(\d+)/.exec(location.search) || [])[1];
        window.__DC_SAMPLE = n && window.DCMock ? window.DCMock.stress(d, n) : d;
      });
    }).catch(function () { window.__DC_SAMPLE = []; }).then(load);
  }

  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init); else init();
})();
