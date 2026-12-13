/* DeepCarve Settings docker (settings.html, Docker\SettingsDocker.cs), design B: tabs by what is being set up.
   - Host bridge: window.chrome.webview, the main docker's shape: { id, action, payload } -> { id, payload }; payload.error is
     a message for the user. Host news: { type: "section", payload: { section } } (open a tab; null = shown again).
   - toolSettings.list gives { settings: [{ key, section, sub, label, help, kind, unit, min, max, default, value, perPc,
     isDefault, readOnly, folderState?, folderNote?, folderPath? ... }], sections, shop: { folder, state, text, file },
     engraving: { types, paints, finishes }, shopSetup?: { backupDate, backupNote } }.
   - Where a setting is shown is decided HERE (LAYOUT below: tab > group > rows). A setting the layout does not name still
     shows: in its tab's "More settings" group (by the host's section), so nothing is ever left out.
   - Kinds: number, flag, text, choice, folder (a path + Choose folder), list (one per line), colorRules (the Engraving by
     fill color table). Changes are saved as they are made; Reset puts the starting value back.
   - A row shows a short label, its box, unit and Reset; what it does is behind a small round "?" (one open at a time, Esc
     closes it). The host's longer label and whole help are still searched by the find box.
   - Shop setup file (.dcsetup): settings.shopSetup.save {} -> { cancelled } | { path, file, count, date, leftOut };
     settings.shopSetup.load {} -> { cancelled } | { token, file, date, count, changes?, shopWide?, notes? };
     settings.shopSetup.apply { token } -> { applied, date, backupDate, backup, note? }; settings.shopSetup.undo {} -> { restored, note? }.
   - Parts in files of their own (window.DCSettings, loaded before this file): settings-layout.js (LAYOUT), settings-ebc.js
     (the color table), settings-shop-setup.js (the shop setup file rows) and settings-updates.js (the Updates tab:
     updates.status, updates.checkNow, updates.set { checkOnStart }, updates.install, updates.cancel; toolSettings.list also gives updates). */
(function () {
  "use strict";

  var $ = function (id) { return document.getElementById(id); };
  var el = DCPage.el, closest = DCPage.closest;   // ui/common/page-kit.js (loaded before this file)
  var hasHost = !!(window.chrome && window.chrome.webview);
  var TAB_KEY = "dc.settings.docker.tab.v1";
  var L = null, GRAN = null, reqSeq = 0, pending = {}, want = null, curTab = "shop";
  try { curTab = localStorage.getItem(TAB_KEY) || "shop"; } catch (e) { curTab = "shop"; }

  // ---- host ---------------------------------------------------------------------------------------
  function send(action, payload) {
    var id = "s" + (++reqSeq);
    return new Promise(function (resolve) {
      if (!hasHost) { resolve({ error: "Settings are changed inside CorelDRAW." }); return; }
      pending[id] = resolve;
      window.chrome.webview.postMessage(JSON.stringify({ id: id, action: action, payload: payload || {} }));
    });
  }
  // Changes are locked (no active DeepCarve subscription; the host answers locked: true): one note at the top with
  // Sign in (the DeepCarve Orders docker's sign-in). The settings still show; "" hides the note.
  function lockedNote(text) {
    DCPage.lockedNote(text, function () { send("signIn", {}); });   // ui/common/page-kit.js
  }
  if (hasHost) {
    window.chrome.webview.addEventListener("message", function (e) {
      var msg = e.data;
      try { if (typeof msg === "string") msg = JSON.parse(msg); } catch (_) { return; }
      if (msg && msg.id && pending[msg.id]) {
        var r = pending[msg.id]; delete pending[msg.id];
        if (msg.payload && msg.payload.locked) lockedNote(msg.payload.error);   // no active DeepCarve subscription
        r(msg.payload || {}); return;
      }
      if (msg && msg.type === "section") { var s = msg.payload && msg.payload.section; if (s) openSection(s); else load(); }
    });
  }

  // ---- the layout: tabs by what is being set up ---------------------------------------------------
  // LAYOUT (tab > group > rows), HIDDEN, SECTION_TAB and ALIAS are in ui/settings-layout.js; the Shop setup file rows are
  // in ui/settings-shop-setup.js and the Engraving by fill color table in ui/settings-ebc.js (all loaded before this file).
  var NS = window.DCSettings, LAYOUT = NS.LAYOUT, HIDDEN = NS.HIDDEN, SECTION_TAB = NS.SECTION_TAB, ALIAS = NS.ALIAS;

  // ---- helpers ------------------------------------------------------------------------------------
  // el(tag, cls, text) and closest(node, sel) are set at the top, from ui/common/page-kit.js (shared with app.js)
  function btn(cls, text, attrs) {
    var b = el("button", cls, text); b.type = "button";
    if (attrs) Object.keys(attrs).forEach(function (k) { b.setAttribute(k, attrs[k]); });
    return b;
  }
  function fmtNum(v) { var n = +v; return isFinite(n) ? String(+n.toFixed(4)) : String(v == null ? "" : v); }
  function same(a, b) { return typeof a === "number" || typeof b === "number" ? Math.abs((+a) - (+b)) < 1e-9 : String(a) === String(b); }
  function settingDef(key) { return ((L && L.settings) || []).filter(function (s) { return s.key === key; })[0]; }
  function shopState() { var st = L && L.shop && L.shop.state; return st === "shared" || st === "offline" ? st : "local"; }
  function cssKey(k) { return String(k).replace(/["\\]/g, ""); }
  function rowOf(key) { return document.querySelector('.sd-row[data-keys~="' + cssKey(key) + '"]'); }
  function ctlOf(key) { return document.querySelector('[data-ts="' + cssKey(key) + '"]'); }
  function cap(s) { s = String(s || ""); return s.charAt(0).toUpperCase() + s.slice(1); }
  // the first one or two sentences of a help text (at most about 220 letters), for the "?" line
  function shortHelp(t) {
    t = String(t || "").replace(/\s+/g, " ").trim(); if (!t) return "";
    var parts = t.match(/.+?(?:[.!?]+(?=\s|$)|$)/g) || [t], s = parts[0].trim();
    if (parts[1] && (s + " " + parts[1].trim()).length <= 220) s += " " + parts[1].trim();
    if (s.length > 240) { s = s.slice(0, 236); s = s.slice(0, s.lastIndexOf(" ") > 120 ? s.lastIndexOf(" ") : s.length) + " ..."; }
    return s;
  }
  // "0.1 to 24 in", for the short error under a row
  function rangeShort(s) {
    if (s.min == null || s.max == null) return "";
    var u = s.unit === "on/off" ? "" : s.unit === "%" ? " %" : s.unit ? " " + s.unit : "";
    return fmtNum(s.min) + " to " + fmtNum(s.max) + u;
  }
  function rangeText(s) {
    if (s.min == null || s.max == null) return "";
    var u = s.unit === "%" ? " percent" : s.unit === "on/off" ? "" : s.unit ? " " + s.unit : "";
    return "from " + fmtNum(s.min) + " to " + fmtNum(s.max) + u;
  }

  // ---- loading ------------------------------------------------------------------------------------
  var loadSeq = 0;
  function load() {
    var seq = ++loadSeq;
    return Promise.all([send("toolSettings.list", {}), send("granite.libraries", {})]).then(function (r) {
      if (seq !== loadSeq) return;
      var list = r[0], gran = r[1];
      $("wait").hidden = true;
      if (!list || list.error) {
        var w = $("wait"); w.hidden = false; w.textContent = (list && list.error) || "The settings could not be read.";
        return;
      }
      L = list; GRAN = gran && !gran.error ? gran : null;
      // the shop's own engraving types when the list was read (the other types are built in)
      var x = settingDef("lettering.engrave-extras"); L._extrasAtLoad = (x && x.value) || [];
      render();
      if (want) { var s = want; want = null; openSection(s); }
    });
  }

  var SHOP_TAG = { shared: "Shared", offline: "Can't reach", local: "This PC" };
  function fillShopTag() {
    var t = $("shopTag"), st = shopState();
    t.textContent = SHOP_TAG[st]; t.setAttribute("data-state", st);
    t.title = (L && L.shop && L.shop.text) || "Only on this PC";
  }

  // ---- placing every setting: the layout first, then the host's section ---------------------------
  function place() {
    var all = (L && L.settings) || [], byKey = {}, used = {};
    all = all.filter(function (s) { return !HIDDEN.test(s.key); });
    all.forEach(function (s) { byKey[s.key] = s; });
    function mark(k) { if (byKey[k]) used[k] = 1; }
    LAYOUT.forEach(function (t) { t.groups.forEach(function (g) { g.rows.forEach(function (r) {
      if (typeof r === "string") mark(r); else if (r.key) mark(r.key); else if (r.pair) r.pair.forEach(mark);
    }); }); });
    var model = LAYOUT.map(function (t) {
      return { id: t.id, name: t.name, title: t.title, groups: t.groups.map(function (g) {
        var rows = [];
        g.rows.forEach(function (r) {
          if (typeof r === "string") { if (byKey[r]) rows.push({ s: byKey[r] }); return; }
          if (r.sub != null) { rows.push({ sub: r.sub }); return; }
          if (r.pair) {
            var a = byKey[r.pair[0]], b = byKey[r.pair[1]];
            if (a && b) rows.push({ pair: [a, b], label: r.label, sep: r.sep, help: r.help });
            else { if (a) rows.push({ s: a }); if (b) rows.push({ s: b }); }
            return;
          }
          if (r.prefix) {
            // except: a longer prefix left for a later group's own catch-all (round 11: shapebuilder.quote- goes to Quote)
            all.forEach(function (s) { if (!used[s.key] && s.key.indexOf(r.prefix) === 0 && !(r.except && s.key.indexOf(r.except) === 0)) { used[s.key] = 1; rows.push({ s: s }); } });
            return;
          }
          if (r.key) { if (byKey[r.key]) rows.push({ s: byKey[r.key], label: r.label, help: r.help, find: r.find, unit: r.unit, when: r.when, special: r.special, toggle: r.toggle }); return; }
          if (r.special) rows.push({ special: r.special, def: r });
        });
        // a sub-heading with no rows under it is dropped
        rows = rows.filter(function (x, i) { return x.sub == null || (rows[i + 1] && rows[i + 1].sub == null); });
        return { id: g.id, title: g.title, help: g.help, scope: g.scope, strip: g.strip, rows: rows };
      }) };
    });
    // the rest: "More settings" in the tab of their section, under the host's sub-heading
    var more = {};
    all.forEach(function (s) {
      if (used[s.key] || s.key === "shop.folder" || s.key === "shop.copy-to-shop") return;
      var tab = SECTION_TAB[s.section] || "plot";
      (more[tab] = more[tab] || []).push(s);
    });
    model.forEach(function (t) {
      var list = more[t.id]; if (!list) return;
      var rows = [], lastSub = null;
      list.forEach(function (s) { var sb = s.sub || ""; if (sb !== lastSub && sb) rows.push({ sub: sb }); lastSub = sb; rows.push({ s: s }); });
      t.groups.push({ id: "more", title: "More settings", help: "Settings that have no other place here yet.", rows: rows });
    });
    return model;
  }

  // ---- drawing ------------------------------------------------------------------------------------
  function render() {
    fillShopTag();
    var outlet = $("body"), keepScroll = outlet.scrollTop, tabs = $("tabs");
    [].slice.call(outlet.querySelectorAll(".sd-panel")).forEach(function (n) { n.parentNode.removeChild(n); });
    tabs.textContent = "";
    var model = place();
    if (!model.some(function (t) { return t.id === curTab; })) curTab = model[0].id;
    var frag = document.createDocumentFragment();
    model.forEach(function (t) {
      var b = btn(null, null, { role: "tab", "data-tab": t.id, "aria-selected": t.id === curTab ? "true" : "false", title: t.title });
      b.appendChild(el("span", "t-name", t.name));
      var n = el("span", "t-n"); n.hidden = true; b.appendChild(n);
      tabs.appendChild(b);
      frag.appendChild(panelEl(t));
    });
    outlet.insertBefore(frag, $("none"));
    applyWhen();
    filter();
    outlet.scrollTop = keepScroll;
  }

  function panelEl(t) {
    var p = el("section", "sd-panel" + (t.id === curTab ? " on" : "")); p.setAttribute("data-panel", t.id); p.setAttribute("role", "tabpanel");
    var h = el("div", "sd-phead"), h2 = el("h2", null, t.title);
    var go = btn("link sd-open", "Open tab", { "data-tab-go": t.id }); h2.appendChild(go);
    h.appendChild(h2); p.appendChild(h);
    t.groups.forEach(function (g) { var ge = groupEl(t, g); if (ge) p.appendChild(ge); });
    return p;
  }

  var SCOPE = {
    shop: ["Whole shop", "shop", "Saved in the shop settings folder when one is set, so every PC matches. Until then it stays on this PC."],
    pc: ["This PC", "", "Saved on this PC only."],
    fixed: ["Cannot be changed here", "", "Built in."]
  };
  function scopeTag(scope) {
    var d = SCOPE[scope]; if (!d) return null;
    var t = el("span", "sd-tag" + (d[1] ? " " + d[1] : ""), d[0]); t.title = d[2]; return t;
  }
  function rowScope(s) { return s.perPc ? "pc" : "shop"; }

  function groupEl(t, g) {
    if (!g.rows.length) return null;
    // the group's tag: worked out from its settings when it has some. A mixed group takes the scope most of its rows
    // have, and only the rows that differ get a tag of their own (rowTag), so the group stays calm.
    var scopes = {};
    function count(s) { var k = rowScope(s); scopes[k] = (scopes[k] || 0) + 1; }
    g.rows.forEach(function (r) { if (r.s) count(r.s); if (r.pair) count(r.pair[0]); });
    var keys = Object.keys(scopes).sort(function (a, b) { return scopes[b] - scopes[a] || (a === "shop" ? -1 : 1); });
    var scope = keys.length ? keys[0] : g.scope || null;
    var ctx = { tab: t, group: g, scope: scope, sub: "" };
    var ge = el("div", "sd-grp"); ge.id = "g-" + t.id + "-" + g.id; ge.setAttribute("data-group", g.id);
    var gh = el("div", "sd-ghead"), h3 = el("h3", null, g.title); gh.appendChild(h3);
    var gq = g.help ? helpBtn(g.help, g.title) : null; if (gq) h3.appendChild(gq);
    var tag = scopeTag(scope); if (tag) gh.appendChild(tag);
    ge.appendChild(gh);
    if (gq) ge.appendChild(gq._panel);
    g.rows.forEach(function (r) {
      if (r.sub != null) { ctx.sub = r.sub; if (r.sub) ge.appendChild(el("p", "sd-sub", r.sub)); return; }
      var row = null;
      if (r.special && !r.s) row = specialEl(r.special, r.def || {}, ctx);
      else if (r.pair) row = pairRow(r, ctx);
      else if (r.s && r.s.kind === "colorRules") row = ebcRow(r.s, ctx);
      else if (r.s) row = settingRow(r.s, r, ctx);
      if (!row) return;
      [].concat(row).forEach(function (x) { placeHelp(x); ge.appendChild(x); });
    });
    return ge;
  }

  function crumb(ctx) {
    return [ctx.tab.name, ctx.group.title, ctx.sub].filter(Boolean).join(" › ");
  }
  function findText(parts) { return parts.join(" ").replace(/[.\-_]/g, " ").toLowerCase(); }
  function baseRow(ctx, keys, extra, find) {
    var r = el("div", "sd-row" + (extra ? " " + extra : ""));
    if (keys && keys.length) r.setAttribute("data-keys", keys.join(" "));
    r.setAttribute("data-s", findText([find || "", ctx.tab.title, ctx.tab.name, ctx.group.title, ctx.sub || ""]));
    var c = el("span", "sd-crumb", crumb(ctx)); r.appendChild(c);
    return r;
  }

  // ---- one setting -------------------------------------------------------------------------------
  function defaultOf(s) {
    if (s.kind === "flag") return typeof s["default"] === "boolean" ? s["default"] : s["default"] != null ? s["default"] !== 0 : null;
    if (s.kind === "list" || s.kind === "colorRules") return [];
    if (s.kind === "folder") return "";
    if (s.kind === "text" || s.kind === "choice" || s.kind === "font") {
      var d = s.defaultText != null ? s.defaultText : s.defaultValue;
      return d != null ? String(d) : s.options && s.options.length ? String(s.options[0]) : null;
    }
    return s["default"] != null ? s["default"] : null;
  }
  function isDefaultValue(s, v) {
    if (s.follows && s.isDefault != null) return !!s.isDefault;     // "same as the stencil": the host knows
    if (s.isDefault != null && (s.kind === "folder" || s.kind === "list" || s.kind === "colorRules" || isFolder(s))) return !!s.isDefault;
    if (s.kind === "list" || s.kind === "colorRules") return !(v && v.length);
    var d = defaultOf(s);
    return d == null ? false : same(v, d);
  }
  function hasStart(s) { return s.kind === "folder" || isFolder(s) || s.kind === "list" || s.kind === "colorRules" || defaultOf(s) != null; }
  function isFolder(s) { return s.kind === "folder" || (s.kind === "text" && /\.folder$/.test(s.key)); }
  function isNumber(s) { return !s.kind || s.kind === "number"; }
  function startText(s) {
    var d = defaultOf(s);
    if (isFolder(s)) return "the usual folder";
    if (s.kind === "list") return Array.isArray(s["default"]) && s["default"].length ? s["default"].join(", ") + (s.unit ? " " + s.unit : "") : "none";
    if (s.kind === "flag") return d ? "on" : "off";
    if (d === "" || d == null) return "empty";
    return fmtNum(d) + (s.unit && isNumber(s) ? " " + s.unit : "");
  }
  function labelOf(s, r, ctx) {
    var t = (r && r.label) || s.label || s.key;
    if (!(r && r.label)) {
      if (ctx.sub && t.toLowerCase().indexOf(ctx.sub.toLowerCase() + ":") === 0) t = cap(t.slice(ctx.sub.length + 1).trim());
      if (ctx.group.strip && ctx.group.strip.test(t)) t = cap(t.replace(ctx.group.strip, ""));
    }
    return t;
  }
  // the text behind a row's "?" button: the layout's own (may be "" for none), else the first one or two sentences of
  // the host's help (the whole help is still found by the find box)
  function helpOf(s, r) {
    if (r && r.help != null) return r.help;
    var h = shortHelp(s.help);
    if (s.follows) h = (h ? h + " " : "") + "Reset makes it follow the stencil stroke width again.";
    return h;
  }
  function rowTag(s, ctx) {
    var sc = rowScope(s);
    if (ctx.scope === sc) return null;
    return scopeTag(sc);
  }
  // A row's name: the short label, then (when there is something to explain) a small round "?" button. The help it
  // opens is a line across the whole row (placeHelp puts it in place), so the row itself stays one calm line.
  function nameEl(label, s, help, ctx, forId) {
    var nm = el("div", "sd-name"), lab = el(forId ? "label" : "span", "sd-label", label);
    if (forId) lab.htmlFor = forId;
    if (s && s.label && s.label !== label) lab.title = s.label;
    var tag = s ? rowTag(s, ctx) : null; if (tag) lab.appendChild(tag);
    nm.appendChild(lab);
    if (help) nm.appendChild(helpBtn(help, label));
    return nm;
  }
  var helpSeq = 0;
  function helpBtn(text, name) {
    var id = "h-" + (++helpSeq);
    var b = btn("sd-q", "?", { "aria-expanded": "false", "aria-controls": id, "aria-label": "What is " + name + "?", title: "What is this?" });
    var p = el("p", "sd-help", text); p.id = id; p.hidden = true;
    b._panel = p;
    return b;
  }
  // a row's help line: under the label in a row whose box is below it, else under the row's first line
  function placeHelp(row) {
    [].forEach.call(row.querySelectorAll(".sd-q"), function (b) {
      var p = b._panel; if (!p || p.parentNode) return;
      var at = row.classList.contains("block") ? closest(b, ".sd-name").nextSibling
             : row.querySelector(":scope > .sd-err, :scope > .sd-note, :scope > .sd-warn, :scope > .sd-status");
      row.insertBefore(p, at || null);
    });
  }
  function closeHelp(except) {
    [].forEach.call(document.querySelectorAll('.sd-q[aria-expanded="true"]'), function (b) {
      if (b === except) return;
      b.setAttribute("aria-expanded", "false"); var p = $(b.getAttribute("aria-controls")); if (p) p.hidden = true;
    });
  }
  function toggleHelp(b) {
    var open = b.getAttribute("aria-expanded") !== "true", p = $(b.getAttribute("aria-controls"));
    closeHelp(b);
    b.setAttribute("aria-expanded", open ? "true" : "false"); if (p) p.hidden = !open;
  }
  function resetBtn(keys, s) {
    var b = btn("link sd-reset", "Reset", { "data-reset": keys.join(" ") });
    b.title = s && s.follows ? "Back to the starting value: same as the stencil stroke width"
            : s ? "Back to the starting value: " + startText(s) : "Back to the starting values";
    return b;
  }
  function endEl(keys, s, canReset) {
    var e = el("span", "sd-end");
    if (canReset) e.appendChild(resetBtn(keys, s));
    e.appendChild(el("span", "set-ok"));
    return e;
  }
  function errEl() { var p = el("p", "sd-err"); p.hidden = true; return p; }
  function ctlId(key) { return "ts-" + key.replace(/[^a-z0-9]+/gi, "-"); }

  // a two-way choice shown as a toggle of two buttons (the layout row's toggle: [[value, words], ...]). The value lives in
  // a hidden select that keeps data-ts, so saving, Reset and showValue work as for any choice; a click sets it and
  // raises its change event. Returns the wrapper; the select is wrapper._sel.
  function toggleCtl(s, pairs) {
    var wrap = el("div", "sd-tog"), sel = el("select"); sel.hidden = true;
    wrap.setAttribute("role", "group");
    var cur = String(s.value == null ? "" : s.value);
    // an older saved Shape Builder unit ("ft-in", "feet", "'") is read as Ft - Inch, the way the add-on reads it
    // (ShapeBuilderTools.Unit), so the side the Shape Builder uses shows pressed
    if (s.key === "shapebuilder.unit") { var lu = cur.trim().toLowerCase(); cur = lu.charAt(0) === "f" || lu === "'" ? "ft" : "in"; }
    pairs.forEach(function (p) { var op = el("option", null, p[1]); op.value = p[0]; op.selected = p[0] === cur; sel.appendChild(op); });
    // a saved value that is neither side is kept as it is: no button shows pressed and either one can be clicked
    if (cur && !pairs.some(function (p) { return p[0] === cur; })) { var ox = el("option", null, cur); ox.value = cur; ox.selected = true; sel.appendChild(ox); }
    var buttons = pairs.map(function (p) {
      var b = btn("", p[1]); b.type = "button";
      b.addEventListener("click", function () {
        if (sel.disabled || sel.value === p[0]) return;
        sel.value = p[0]; sync(); sel.dispatchEvent(new Event("change", { bubbles: true }));
      });
      wrap.appendChild(b); return b;
    });
    function sync() { buttons.forEach(function (b, i) { b.setAttribute("aria-pressed", String(pairs[i][0] === sel.value)); }); }
    sel._sync = sync; wrap.appendChild(sel); sync();
    if (s.readOnly) buttons.forEach(function (b) { b.disabled = true; });
    wrap._sel = sel; wrap._buttons = buttons;
    return wrap;
  }

  function control(s, r) {
    var ctl, id = ctlId(s.key);
    if (s.kind === "choice" && r && r.toggle && r.toggle.length === 2) {
      var tog = toggleCtl(s, r.toggle), sel = tog._sel;
      sel.id = id; sel.setAttribute("data-ts", s.key);
      if (s.readOnly) sel.disabled = true;
      // the row's name is plain text, never a <label> pointing at a button: a click on the name would press that button and
      // change the setting (round 6 review). The group is named for screen readers in settingRow (aria-label).
      tog._isToggle = true; tog.id = id + "-tog";
      return tog;
    }
    if (s.kind === "flag") { ctl = el("input"); ctl.type = "checkbox"; ctl.checked = !!s.value; }
    else if (s.kind === "list") {
      ctl = el("textarea", "sd-in wide"); ctl.rows = 3; ctl.placeholder = "One per line"; ctl.value = (s.value || []).join("\n");
      ctl.title = "One per line. Saved when you leave the box.";
    } else if (s.kind === "choice" && s.options && s.options.length) {
      ctl = el("select", "sd-in");
      var opts = s.options.map(String), cur = String(s.value == null ? "" : s.value);
      if (cur && opts.indexOf(cur) < 0) opts.unshift(cur);
      opts.forEach(function (o) { var op = el("option", null, o); op.value = o; op.selected = o === cur; ctl.appendChild(op); });
    } else if (s.kind === "font") {
      // owner, 2026-12-08: "allow the user to select from the available fonts using a drop down". One shared list of the
      // fonts installed on this PC (as CorelDRAW lists them), read the first time a font box is used; typing searches it.
      ctl = el("input", "sd-in wide"); ctl.type = "text"; ctl.setAttribute("list", "sd-fonts"); ctl.autocomplete = "off";
      ctl.spellcheck = false; ctl.value = s.value || ""; ctl.setAttribute("data-font", "1");
      ctl.title = "Pick a font installed on this computer. Type to search; empty the box to see every font.";
    } else {
      ctl = el("input", "sd-in"); ctl.type = "text";
      if (s.kind === "text" || s.kind === "folder") {
        ctl.classList.add("wide"); ctl.value = s.value || ""; ctl.spellcheck = false;
        if (isFolder(s)) {
          ctl.title = s.value || s.folderPath || "";
          ctl.placeholder = s.folderPath ? "Usual folder: " + s.folderPath : s.kind === "folder" ? "Empty: the usual folder" : "C:\\Folder";
        }
      } else {
        ctl.inputMode = "decimal"; ctl.autocomplete = "off";
        ctl.value = fmtNum(s.value);
        if (s.min != null && s.max != null) ctl.title = "Allowed: " + rangeText(s) + ".";
      }
    }
    ctl.id = id; ctl.setAttribute("data-ts", s.key);
    if (s.maxLength && ctl.tagName === "INPUT" && ctl.type === "text") ctl.maxLength = s.maxLength;
    if (s.readOnly && ctl.tagName !== "SELECT") ctl.readOnly = true;
    if (s.readOnly && (ctl.tagName === "SELECT" || ctl.type === "checkbox")) ctl.disabled = true;
    return ctl;
  }

  var FOLDER_STATE = {
    ready: ["Ready", "ok", "DeepCarve can read and save in this folder."],
    missing: ["Not found", "bad", "Check the name, and that the drive is connected."],
    cantsave: ["Can't save here", "bad", "Choose another folder, or ask for permission to save there."],
    readonly: ["Read only", "", "Only read: nothing is saved here."]
  };
  function folderStateEl(s) {
    var st = String(s.folderState || "").toLowerCase().replace(/[^a-z]/g, "");
    if (!st && s.readOnly) st = "readonly";
    var d = FOLDER_STATE[st]; if (!d) return null;
    var t = el("span", "sd-state " + d[1], d[0]); t.title = s.folderNote || d[2];
    return t;
  }

  function settingRow(s, r, ctx) {
    var label = labelOf(s, r, ctx), help = helpOf(s, r), unit = (r && r.unit) || s.unit;
    var find = [label, s.label || "", s.key, help, s.help || "", s.filesKeeps || "", (r && r.find) || "", s.unit || "", unit || "", (s.options || []).join(" ")].join(" ");
    var ctl = control(s, r), canReset = hasStart(s) && !s.readOnly, row;
    if (s.kind === "flag") {
      row = baseRow(ctx, [s.key], "chk", find);
      var lab = el("label", "sd-chk"); lab.appendChild(ctl);
      lab.appendChild(nameEl(label, s, help, ctx, null));
      row.appendChild(lab);
      row.appendChild(endEl([s.key], s, canReset));
    } else if (isFolder(s)) {
      row = baseRow(ctx, [s.key], "block folder", find + " folder path choose");
      row.appendChild(nameEl(label, s, help, ctx, ctl.id));
      var v = el("div", "sd-val"); v.appendChild(ctl); row.appendChild(v);
      var acts = el("div", "sd-acts"), st = folderStateEl(s);
      if (st) acts.appendChild(st);
      if (!s.readOnly) {
        var ch = btn("btn-sec small", "Choose folder", { "data-choose": s.key });
        ch.title = "Pick a folder on this PC, another drive or a network location"; acts.appendChild(ch);
      }
      acts.appendChild(el("span", "spacer"));
      acts.appendChild(endEl([s.key], s, canReset));
      row.appendChild(acts);
      if (st && /^(missing|cantsave)$/.test(String(s.folderState || "").toLowerCase().replace(/[^a-z]/g, ""))) {
        ctl.classList.add("bad");
        // short, in shop words; the host's whole note is on the pointer
        var fd = FOLDER_STATE[String(s.folderState || "").toLowerCase().replace(/[^a-z]/g, "")];
        var fe = el("p", "sd-err", fd[2]);
        if (s.folderNote) fe.title = s.folderNote;
        fe.setAttribute("data-fixed", "1"); row.appendChild(fe);
      } else if (s.folderNote && st && !/^ready$/i.test(s.folderState || "")) { var fe2 = el("p", "sd-err", s.folderNote); fe2.setAttribute("data-fixed", "1"); row.appendChild(fe2); }
    } else {
      var block = s.kind === "text" || s.kind === "font" || s.kind === "list" ||
        (s.kind === "choice" && (s.options || []).some(function (o) { return String(o).length > 16; }));
      row = baseRow(ctx, [s.key], block ? "block" : s.kind === "choice" ? "choice" : "", find);
      row.appendChild(nameEl(label, s, help, ctx, ctl._isToggle ? null : ctl.id));
      if (ctl._isToggle) ctl.setAttribute("aria-label", label);
      var val = el("div", "sd-val");
      val.appendChild(ctl);
      if (unit && isNumber(s)) val.appendChild(el("span", "unit", unit));
      if (!block) val.appendChild(endEl([s.key], s, canReset));
      row.appendChild(val);
      if (block) { var a2 = el("div", "sd-acts"); if (s.kind === "list" && s.unit) a2.appendChild(el("span", "unit", s.unit)); a2.appendChild(el("span", "spacer")); a2.appendChild(endEl([s.key], s, canReset)); row.appendChild(a2); }
    }
    if (r && r.when) { row.setAttribute("data-when", r.when[0]); row.setAttribute("data-is", String(r.when[1])); }
    row.appendChild(errEl());
    if (s.key === "lettering.engrave-extras") extrasNote(row, s);
    if (r && r.special === "filesNote") filesNote(row, s);
    if (s.follows) followsNote(row, s);
    if (s.kind === "font") { var fn = el("p", "sd-note bad"); fn.setAttribute("data-fontnote", s.key); fn.hidden = true; row.appendChild(fn); fontNote(s.key, fn); }
    updateReset(row);
    return row;
  }

  function pairRow(r, ctx) {
    var a = r.pair[0], b = r.pair[1], keys = [a.key, b.key];
    var help = r.help || "";
    var row = baseRow(ctx, keys, "pair", [r.label, a.label, b.label, a.key, b.key, help, "least most", a.help || "", b.help || ""].join(" "));
    row.setAttribute("data-sep", r.sep || "to");
    var nm = nameEl(r.label, null, help, ctx, ctlId(a.key));
    var tag = rowTag(a, ctx); if (tag) nm.firstChild.appendChild(tag);
    nm.firstChild.title = a.label + " / " + b.label;
    row.appendChild(nm);
    var val = el("div", "sd-val"), ca = control(a), cb = control(b);
    ca.classList.add("sm"); cb.classList.add("sm");
    ca.setAttribute("aria-label", a.label); cb.setAttribute("aria-label", b.label);
    val.appendChild(ca); val.appendChild(el("span", "unit", r.sep || "to")); val.appendChild(cb);
    if (a.unit) val.appendChild(el("span", "unit", a.unit));
    var e = el("span", "sd-end"), rs = resetBtn(keys, null);
    rs.title = "Back to the starting values: " + startText(a) + " " + (r.sep || "to") + " " + startText(b);
    e.appendChild(rs); e.appendChild(el("span", "set-ok"));
    val.appendChild(e);
    row.appendChild(val);
    row.appendChild(errEl());
    updateReset(row);
    return row;
  }

  function extrasNote(row, s) {
    var n = el("p", "sd-warn");
    n.textContent = s.perPc ? "Kept on this PC only." : (s.wholeShopNote || "Whole shop: a change here changes the list on every PC.");
    row.insertBefore(n, row.querySelector(".sd-err"));
  }
  function filesNote(row, s) {
    s = s || {};
    var at = row.querySelector(".sd-err");
    if (s.filesFolderWord) {
      var w = el("p", "sd-note"), st = String(s.filesFolderState || "").toLowerCase().replace(/[^a-z]/g, "");
      var ok = /^ready$/i.test(s.filesFolderWord) || st === "ready";
      w.appendChild(document.createTextNode("DeepCarve Files: "));
      var tag = el("span", "sd-state " + (ok ? "ok" : "bad"), s.filesFolderWord);
      if (s.filesFolder) tag.title = s.filesFolder;
      w.appendChild(tag);
      if (!ok && s.filesFolderNote) w.appendChild(document.createTextNode(" " + s.filesFolderNote));
      row.insertBefore(w, at);
    }
    // what DeepCarve Files keeps for itself is in the row's "?"; only a folder of its own is said here
    if (s.filesOwnFolder) { var n = el("p", "sd-note", "DeepCarve Files uses its own folder: " + s.filesOwnFolder); n.title = s.filesOwnFolder; row.insertBefore(n, at); }
  }
  function followsNote(row, s) {
    var n = el("p", "sd-note");
    n.textContent = s.following ? "Same as the stencil stroke width." : "Set apart from the stencil stroke width.";
    row.insertBefore(n, row.querySelector(".sd-err"));
  }

  function updateReset(row) {
    if (!row) return;
    var rs = row.querySelector(".sd-reset"); if (!rs) return;
    var keys = (row.getAttribute("data-keys") || "").split(" ").filter(Boolean);
    var atStart = keys.length > 0 && keys.every(function (k) { var s = settingDef(k); return !s || isDefaultValue(s, s.value); });
    rs.disabled = atStart;
    if (atStart) rs.setAttribute("aria-label", "Reset (already the starting value)"); else rs.removeAttribute("aria-label");
  }
  var footTimer = null;
  function flashOk(row, text, label) {
    var ok = row && row.querySelector(".set-ok");
    if (ok) {
      ok.textContent = text || "Saved"; ok.classList.add("on");
      clearTimeout(ok._t);
      ok._t = setTimeout(function () { ok.classList.remove("on"); ok._t = setTimeout(function () { ok.textContent = ""; }, 250); }, 1600);
    }
    var f = $("saved"); if (!f) return;
    f.textContent = ""; var b = el("b", null, text || "Saved"); f.appendChild(b);
    if (label) f.appendChild(document.createTextNode(": " + label));
    clearTimeout(footTimer); footTimer = setTimeout(function () { f.textContent = "Changes are saved as you make them."; }, 2200);
  }
  function rowError(row, text, key) {
    if (!row) return;
    var e = row.querySelector(".sd-err:not([data-fixed])"); if (e) { e.textContent = text || ""; e.hidden = !text; }
    [].forEach.call(row.querySelectorAll("[data-ts]"), function (c) { c.classList.toggle("bad", !!text && (!key || c.getAttribute("data-ts") === key)); });
  }
  function rowLabel(row) { var l = row && row.querySelector(".sd-label"); return l ? l.childNodes[0] && l.childNodes[0].nodeValue : ""; }
  function showValue(row, s, v, isDef) {
    s.value = v; if (isDef != null) s.isDefault = isDef; else if (s.kind === "list") s.isDefault = !(v && v.length);
    var c = ctlOf(s.key);
    if (c) {
      if (c.type === "checkbox") c.checked = !!v;
      else if (s.kind === "list") c.value = (v || []).join("\n");
      else if (s.kind === "text" || s.kind === "choice" || s.kind === "folder" || s.kind === "font") c.value = String(v == null ? "" : v);
      else c.value = fmtNum(v);
      if (c._sync) c._sync();   // a toggle's buttons follow its select
      if (s.kind === "font") fontNote(s.key);
      if (isFolder(s)) c.title = String(v || s.folderPath || "");
    }
    updateReset(row);
    applyWhen();
  }
  // the start of a message under a row: nothing (the row's label is right above it), or which box of a pair row
  function checkLabel(row, key) {
    if (row && row.classList.contains("pair")) {
      var keys = (row.getAttribute("data-keys") || "").split(" "), first = keys[0] === key;
      return row.getAttribute("data-sep") === "to" ? (first ? "Least: " : "Most: ") : (first ? "First box: " : "Second box: ");
    }
    return "";
  }
  // short messages: "Must be 1 to 120 in." / "Type a number like 1.5." (the one rule for typed sizes and numbers,
  // ui\common\length.js, owner Q4 / B36: whole numbers and decimals only; an inch mark only on an inch setting)
  function readNumber(s, text) {
    var t = String(text == null ? "" : text).trim();
    if (!(s && s.unit === "in") && /["”″]$/.test(t)) return null;
    return DCLength.parse(t);
  }
  function checkNumber(s, text, label) {
    var v = readNumber(s, text);
    var lab = label || "", r = rangeShort(s);
    if (v == null) return { error: lab + DCLength.MESSAGE };
    if (s.min != null && v < s.min || s.max != null && v > s.max) return { error: lab + (lab ? "must" : "Must") + " be " + r + "." };
    return { value: v };
  }
  function saveSetting(ctl) {
    var key = ctl.getAttribute("data-ts"), s = settingDef(key), row = closest(ctl, ".sd-row"); if (!s || !row) return;
    var v;
    if (ctl.type === "checkbox") v = ctl.checked;
    else if (s.kind === "list") v = String(ctl.value || "").split(/\r?\n/).map(function (x) { return x.trim(); }).filter(Boolean);
    else if (s.kind === "text" || s.kind === "choice" || s.kind === "folder") v = ctl.value;
    else if (s.kind === "font") {
      // the font's name as CorelDRAW lists it (a match without case takes the list's own spelling)
      v = String(ctl.value || "").trim();
      if (!v) { rowError(row, "Pick a font from the list.", key); return; }
      if (FONTS) { var lv = v.toLowerCase(), hit = FONTS.filter(function (f) { return f.toLowerCase() === lv; })[0]; if (hit) { v = hit; ctl.value = hit; } }
    }
    else {
      var chk = checkNumber(s, ctl.value, checkLabel(row, key));
      if (chk.error) { rowError(row, chk.error, key); return; }
      v = chk.value;
      // a "least to most" pair: the first number can't be more than the second
      if (row.classList.contains("pair") && row.getAttribute("data-sep") === "to") {
        var pk = (row.getAttribute("data-keys") || "").split(" "), other = ctlOf(pk[0] === key ? pk[1] : pk[0]);
        var ov = other ? readNumber(settingDef(other.getAttribute("data-ts")), other.value) : null;
        if (ov != null && (pk[0] === key ? v > ov : v < ov)) { rowError(row, "The first number can't be more than the second.", key); return; }
      }
    }
    send("toolSettings.set", { key: key, value: v }).then(function (res) {
      if (!res || res.error) { rowError(row, (res && res.error) || "The setting could not be saved.", key); if (ctl.type === "checkbox") ctl.checked = !ctl.checked; return; }
      rowError(row, ""); showValue(row, s, res.value, res.isDefault); flashOk(row, "Saved", rowLabel(row));
      if (key === "lettering.engrave-extras") redrawEbcAll();
      if (isFolder(s) || s.follows) load();        // the folder's state word (or "same as the stencil") is worked out again
    });
  }
  // ---- installed fonts (owner, 2026-12-08) -------------------------------------------------------------
  // The settings of kind "font" pick from one shared <datalist id="sd-fonts">, filled once from the host's fonts.list the
  // first time a font box is focused or clicked. A saved font not in the list is kept (never cleared) and its row says
  // "Not installed on this PC".
  var FONTS = null, fontsAsked = null;
  function fontList() {
    var dl = $("sd-fonts");
    if (!dl) { dl = el("datalist"); dl.id = "sd-fonts"; document.body.appendChild(dl); }
    return dl;
  }
  function loadFonts() {
    if (FONTS || fontsAsked) return fontsAsked;
    fontsAsked = send("fonts.list", {}).then(function (res) {
      var list = res && Array.isArray(res.list) ? res.list.map(String) : null;
      if (!list || !list.length) { fontsAsked = null; return; }   // asked again next time (CorelDRAW not ready)
      FONTS = list;
      var dl = fontList(), frag = document.createDocumentFragment();
      list.forEach(function (f) { var o = el("option"); o.value = f; frag.appendChild(o); });
      dl.textContent = ""; dl.appendChild(frag);
      [].forEach.call(document.querySelectorAll("[data-fontnote]"), function (n) { fontNote(n.getAttribute("data-fontnote")); });
    });
    return fontsAsked;
  }
  function fontNote(key, node) {
    var n = node || document.querySelector('[data-fontnote="' + key + '"]'), s = settingDef(key); if (!n || !s) return;
    var v = String(s.value == null ? "" : s.value).trim().toLowerCase();
    var missing = !!(FONTS && v && !FONTS.some(function (f) { return f.toLowerCase() === v; }));
    n.textContent = missing ? "Not installed on this PC" : ""; n.hidden = !missing;
  }
  ["focusin", "mousedown"].forEach(function (ev) {
    document.addEventListener(ev, function (e) { var t = e.target; if (t && t.getAttribute && t.getAttribute("data-font")) { fontList(); loadFonts(); } });
  });

  function resetKeys(keys) {
    var row = rowOf(keys[0]); if (!row) return;
    var s0 = settingDef(keys[0]);
    if (s0 && s0.kind === "colorRules" && !window.confirm("Remove every row of the color table?\n\nThis changes it for the whole shop.")) return;
    if (s0 && s0.key === "lettering.engrave-extras" && s0.value && s0.value.length &&
        !window.confirm("Remove all of the shop's own engraving types?" + (s0.perPc ? "" : "\n\nThis changes the list on every PC of the shop."))) return;
    var chain = Promise.resolve(true);
    keys.forEach(function (key) {
      chain = chain.then(function (ok) {
        if (!ok) return false;
        var s = settingDef(key); if (!s) return true;
        return send("toolSettings.reset", { key: key }).then(function (res) {
          if (!res || res.error) { rowError(row, (res && res.error) || "The setting could not be reset.", key); return false; }
          if (s.kind === "colorRules") { s.value = res.value || []; s.isDefault = true; redrawEbc(row, s); return true; }
          showValue(row, s, res.value, res.isDefault);
          return true;
        });
      });
    });
    chain.then(function (ok) {
      if (!ok) return;
      rowError(row, ""); flashOk(row, "Reset", rowLabel(row));
      if (s0 && s0.key === "lettering.engrave-extras") redrawEbcAll();
      if (s0 && (isFolder(s0) || s0.follows)) load();
    });
  }
  function chooseFolder(key) {
    var s = settingDef(key), row = rowOf(key); if (!s || !row) return;
    send("chooseFolder", { title: s.label || "Choose a folder", current: s.value || s.folderPath || "" }).then(function (res) {
      if (!res || res.cancelled) return;
      if (res.error) { rowError(row, res.error); return; }
      var c = ctlOf(key); c.value = res.path; saveSetting(c);
    });
  }
  // live check while typing: a number out of range says the allowed range at once
  function liveCheck(ctl) {
    var key = ctl.getAttribute("data-ts"), s = settingDef(key), row = closest(ctl, ".sd-row");
    if (!s || !row || !isNumber(s) || ctl.type === "checkbox") return;
    var chk = checkNumber(s, ctl.value, checkLabel(row, key));
    rowError(row, chk.error ? chk.error : "", key);
  }

  // conditional rows: shown when the setting they depend on is on, or has the value named
  function applyWhen() {
    [].forEach.call(document.querySelectorAll(".sd-row[data-when]"), function (r) {
      var s = settingDef(r.getAttribute("data-when")), want = r.getAttribute("data-is");
      var v = s ? s.value : null, on;
      if (want === "true" || want === "false") on = (!!v && v !== 0) === (want === "true");
      else on = String(v) === want;
      r.classList.toggle("off", !on);
    });
  }

  // ---- special rows -------------------------------------------------------------------------------
  function specialEl(kind, def, ctx) {
    switch (kind) {
      case "shopFolder": return shopFolderRows(ctx);
      case "shopPush": return shopPushRow(ctx);
      case "shopSetup": return shopSetupRows(ctx);
      case "finishGrays": return swatchRow(ctx, "Finish grays", "The grays a drawing in grayscale uses for each finish. They are fixed so every proof reads the same way.",
        ((L && L.engraving && L.engraving.finishes) || []).map(function (f) { return [grayHex(f.k), f.name + " K" + f.k]; }),
        "finish grays gray k lettering cut polished steeled dusted sawn rock pitch starburst white");
      case "paints": return swatchRow(ctx, "Paint colors", "Put on with the Paint tool. Give a paint color an engraving type in the color table above.",
        ((L && L.engraving && L.engraving.paints) || []).map(function (p) { return [p.hex, p.name, p.leaf]; }),
        "paint colors lithichrome metallic leaf gold silver copper");
      case "graniteLibrary": return graniteLibraryRow(ctx);
      case "graniteSwitches": return graniteSwitchRows(ctx);
      case "link": return linkRow(ctx, def);
      case "updates": return UPDATES.rows(ctx);   // About and updates (owner, 2026-12-09): ui/settings-updates.js
      case "displayKey": return DISPLAY.rows(ctx);  // Virtual Display key (owner, 2026-12-12): ui/settings-display.js
    }
    return null;
  }
  // a setting that lives somewhere else: a short label, and a link at the end of the row ("where it lives" is on the
  // link's pointer and in the find text)
  function linkRow(ctx, def) {
    // a developer's row (devOnly: a setting key): only drawn while that switch is on, and hidden again when it is turned off
    if (def.devOnly) { var ds = settingDef(def.devOnly); if (!ds || !ds.value || ds.value === "0") return null; }
    var r = baseRow(ctx, null, "link-row", (def.label || "") + " " + def.text + " " + (def.find || "") + " " + def.link);
    r.appendChild(nameEl(def.label || def.text, null, "", ctx, null));
    var v = el("div", "sd-val"), a = btn("link sd-go", def.link + " ›", { "data-go-act": def.act });
    a.title = def.text; a.setAttribute("aria-label", (def.label ? def.label + ": " : "") + def.text);
    v.appendChild(a); r.appendChild(v);
    if (def.devOnly) { r.setAttribute("data-when", def.devOnly); r.setAttribute("data-is", "true"); }
    return r;
  }
  function grayHex(k) { var v = Math.round(255 * (100 - k) / 100), h = (v < 16 ? "0" : "") + v.toString(16); return "#" + h + h + h; }
  function swatchRow(ctx, label, hint, items, find) {
    var r = baseRow(ctx, null, "block", label + " " + hint + " " + find + " " + items.map(function (x) { return x[1]; }).join(" "));
    r.appendChild(nameEl(label, null, hint, ctx, null));
    var grid = el("div", "sw-grid");
    items.forEach(function (x) {
      var i = el("span", "sw-item"), sw = el("span", "swatch" + (x[2] ? " leaf" : ""));
      sw.style.backgroundColor = x[0] || "#888"; i.appendChild(sw); i.appendChild(el("span", null, x[1])); i.title = x[1];
      grid.appendChild(i);
    });
    r.appendChild(grid);
    return r;
  }

  // Shop settings folder (this PC) and where the settings are now
  function shopFolderRows(ctx) {
    var shop = (L && L.shop) || { folder: "", state: "local", text: "Only on this PC" };
    var r = baseRow(ctx, null, "block folder", "shop settings folder shared network share drive everyone this pc can't reach clear " + (shop.text || ""));
    r.id = "shopRow";
    r.appendChild(nameEl("Folder", null, "A folder every PC of the shop can open, often on a network drive. Empty: the settings stay on this PC.", ctx, "shopFolder"));
    var v = el("div", "sd-val"), inp = el("input", "sd-in wide"); inp.type = "text"; inp.id = "shopFolder"; inp.spellcheck = false;
    inp.placeholder = "Empty: only on this PC (for example S:\\DeepCarve)"; inp.value = shop.folder || "";
    inp.title = shop.file ? "Settings file: " + shop.file : "A whole path every PC can reach, like S:\\DeepCarve or \\\\server\\shop\\DeepCarve";
    v.appendChild(inp); r.appendChild(v);
    var acts = el("div", "sd-acts"), st = shopState();
    // the state word only when it says more than the group's This PC tag (Shared, Can't reach)
    if (st !== "local") { var tag = el("span", "shop-tag", SHOP_TAG[st]); tag.setAttribute("data-state", st); tag.title = shop.text || ""; acts.appendChild(tag); }
    acts.appendChild(btn("btn-sec small", "Choose folder", { id: "shopChoose", title: "Pick a folder on this PC, another drive or a network location" }));
    var clr = btn("link sd-reset", "Clear", { id: "shopClear", title: "This PC goes back to its own settings" }); clr.disabled = !shop.folder;
    acts.appendChild(el("span", "spacer")); acts.appendChild(clr); acts.appendChild(el("span", "set-ok"));
    r.appendChild(acts);
    // the sentence only when the folder is shared or can't be reached (the tag already says This PC)
    if (st !== "local" && shop.text) r.appendChild(el("p", "sd-status " + st, shop.text));
    r.appendChild(errEl());
    return r;
  }
  function shopPushRow(ctx) {
    var r = baseRow(ctx, null, "block", "copy push this pc settings to the shop folder start the shop from this pc");
    r.appendChild(nameEl("Start the shop", null,
      "Copies this PC's settings into the shop folder, only where the shop has no value yet. A value the shop already has is never replaced.", ctx, null));
    var acts = el("div", "sd-acts"), push = btn("btn-sec small", "Copy this PC's settings to the shop", { id: "shopPush" });
    push.disabled = shopState() !== "shared";
    if (push.disabled) push.title = "Set a shop settings folder that can be reached first";
    acts.appendChild(push); r.appendChild(acts);
    var pn = el("p", "sd-note"); pn.id = "shopNote"; pn.hidden = !shopNote; pn.textContent = shopNote || ""; r.appendChild(pn);
    return r;
  }
  var shopBusy = false, shopNote = null;
  function saveShopFolder(value) {
    if (shopBusy) return;
    var inp = $("shopFolder"), row = $("shopRow"), wantF = String(value == null ? inp.value : value).trim();
    if (L && L.shop && wantF === (L.shop.folder || "")) { rowError(row, ""); return; }
    shopBusy = true; inp.disabled = true;
    send("toolSettings.set", { key: "shop.folder", value: wantF }).then(function (res) {
      shopBusy = false; inp.disabled = false;
      if (!res || res.error) { rowError(row, (res && res.error) || "The folder could not be saved."); inp.classList.add("bad"); return; }
      load();                                  // the values shown now come from the new place
    });
  }
  function pushShop() {
    var b = $("shopPush"); if (!b || b.disabled) return;
    if (!window.confirm("Copy this PC's settings to the shop folder?\n\nOnly settings the shop has no value for yet are copied. Settings the shop already has are not changed.")) return;
    b.disabled = true;
    send("toolSettings.set", { key: "shop.copy-to-shop", value: true }).then(function (res) {
      var text = !res || res.error ? (res && res.error) || "The settings could not be copied." : res.note || "Copied to the shop.";
      shopNote = text;
      if (res && !res.error) { load(); return; }
      var n = $("shopNote"); if (n) { n.textContent = text; n.hidden = false; n.classList.add("bad"); } b.disabled = false;
    });
  }

  // ---- Shop setup file (.dcsetup): ui/settings-shop-setup.js --------------------------------------
  // the helpers the moved parts share with this file (list() is the toolSettings.list answer read last)
  var KIT = { $: $, el: el, closest: closest, btn: btn, send: send, load: load, render: render, list: function () { return L; },
              settingDef: settingDef, rowOf: rowOf, shopState: shopState, baseRow: baseRow, nameEl: nameEl, errEl: errEl,
              endEl: endEl, findText: findText, updateReset: updateReset, rowError: rowError, flashOk: flashOk,
              filterIfSearching: filterIfSearching };
  var SHOP_SETUP = NS.shopSetup(KIT), shopSetupRows = SHOP_SETUP.shopSetupRows;
  // About and updates (owner, 2026-12-09): ui/settings-updates.js
  var UPDATES = NS.updates(KIT);
  // Virtual Display key for Add to Display (owner, 2026-12-12): ui/settings-display.js
  var DISPLAY = NS.display(KIT);

  // ---- Granite: library folders and the questions -------------------------------------------------
  var GRANITE_SWITCH = {
    "fills.ask-empty": ["Ask before the whole page", "When nothing is selected. Off: the granite tools use the whole page without asking.", "nothing is selected ask before using the whole page"],
    "fills.ask-grey-on-save": ["Offer to save in grayscale", "Much smaller files: granite pictures are swapped for grays."],
    "fills.restore-after-save": ["Bring granite back after saving", "After a grayscale save, the granite pictures come back on screen.", "on screen"],
    "fills.ask-restore-on-open": ["Offer granite back on open", "When a drawing saved in grayscale opens.", "offer to bring the granite back when a drawing opens"],
    "fills.warn-forget": ["Ask before Forget granite", "Off: Forget granite takes it off the shapes without asking.", "forgetting the granite on shapes"]
  };
  var gnote = null;
  function graniteLibraryRow(ctx) {
    var r = baseRow(ctx, null, "block", "granite libraries library folders path read only saves here not found add a granite add swatches new granite swatch reload library textures");
    if (!GRAN) { r.appendChild(el("p", "sd-err", "The granite library could not be read.")); return r; }
    r.appendChild(nameEl("Library folders (" + (GRAN.count || 0) + " granites)", null, "", ctx, null));
    var box = el("div", "sd-box");
    (GRAN.folders || []).forEach(function (f) {
      var fr = el("div", "lib-row"); fr.title = f.path || "";
      fr.appendChild(el("span", "lib-path", (f.label ? f.label + ": " : "") + (f.path || "")));
      if (f.found) fr.appendChild(el("span", "lib-n", String(f.count)));
      fr.appendChild(el("span", "lib-tag" + (!f.found ? " gone" : f.readOnly ? "" : " save"), !f.found ? "Not found" : f.readOnly ? "Read only" : "Saves here"));
      box.appendChild(fr);
    });
    r.appendChild(box);
    var acts = el("div", "sd-acts");
    var add = btn("btn-sec small", "Add a granite", { "data-gact": "new" });
    add.title = "First press: a drawing with six boxes to fill with the stone's pictures. Second press (with that drawing open): names and saves the granite.";
    acts.appendChild(add);
    acts.appendChild(btn("btn-sec small", "Reload library", { "data-gact": "reload", title: "Read the granite folders again" }));
    acts.appendChild(btn("link", "Folders", { "data-go-act": "tab:shop/folders", title: "The DeepCarve folder is set on the Shop tab" }));
    r.appendChild(acts);
    var gn = el("p", "sd-note"); gn.hidden = !gnote; gn.textContent = gnote || ""; r.appendChild(gn);
    return r;
  }
  function graniteSwitchRows(ctx) {
    if (!GRAN) { var r0 = baseRow(ctx, null, "", "granite questions"); r0.appendChild(el("p", "sd-err", "The granite options could not be read.")); return r0; }
    return (GRAN.switches || []).map(function (sw) {
      var d = GRANITE_SWITCH[sw.key] || [cap(sw.key.replace(/^fills\./, "").replace(/-/g, " ")), ""];
      var r = baseRow(ctx, null, "chk", "granite " + d[0] + " " + d[1] + " " + (d[2] || "") + " " + sw.key);
      r.setAttribute("data-gkey", sw.key);
      var lab = el("label", "sd-chk"), cb = el("input"); cb.type = "checkbox"; cb.checked = !!sw.on; cb.setAttribute("data-gswitch", sw.key);
      lab.appendChild(cb); lab.appendChild(nameEl(d[0], null, d[1], ctx, null)); r.appendChild(lab);
      var e = el("span", "sd-end"), rs = btn("link sd-reset", "Reset", { "data-greset": sw.key, title: "Back to the starting value: on" });
      rs.disabled = !!sw.on; e.appendChild(rs); e.appendChild(el("span", "set-ok")); r.appendChild(e);
      r.appendChild(errEl());
      return r;
    });
  }
  function graniteAct(b) {
    var what = b.getAttribute("data-gact");
    b.disabled = true;
    if (what === "reload") {
      send("granite.libraries", { reload: true }).then(function (res) {
        b.disabled = false;
        if (!res || res.error) { gnote = (res && res.error) || "The granite library could not be read."; render(); return; }
        GRAN = res; gnote = "Granite library read again: " + (res.count || 0) + " granites."; render();
      });
    } else send("granite.newGranite", {}).then(function (res) {
      b.disabled = false;
      gnote = res && res.error ? res.error : "Fill the six boxes in the granite drawing, then press Add a granite again to save it. Already saved? The library above counts it.";
      load();
    });
  }
  function graniteSwitch(key, on, cb) {
    var row = document.querySelector('.sd-row[data-gkey="' + cssKey(key) + '"]');
    send("granite.switch", { key: key, on: on }).then(function (res) {
      if (!res || res.error) { if (cb) cb.checked = !on; rowError(row, (res && res.error) || "The setting could not be saved."); return; }
      var sw = ((GRAN && GRAN.switches) || []).filter(function (x) { return x.key === key; })[0]; if (sw) sw.on = on;
      var c = row && row.querySelector("[data-gswitch]"); if (c) c.checked = on;
      var rs = row && row.querySelector("[data-greset]"); if (rs) rs.disabled = on;
      rowError(row, ""); flashOk(row, cb ? "Saved" : "Reset", (GRANITE_SWITCH[key] || [key])[0]);
    });
  }

  // ---- Engraving by fill color: ui/settings-ebc.js -------------------------------------------------
  var EBC = NS.ebc(KIT), ebcRow = EBC.ebcRow, redrawEbc = EBC.redrawEbc, redrawEbcAll = EBC.redrawEbcAll,
      ebcClick = EBC.ebcClick, ebcChange = EBC.ebcChange;

  // ---- tabs, search -------------------------------------------------------------------------------
  // what is typed is cleaned the same way as the text searched (findText): . - _ count as spaces, so "bas-relief" finds
  function words() { return String($("q").value || "").toLowerCase().replace(/[.\-_]/g, " ").trim().split(/\s+/).filter(Boolean); }
  function filter() {
    closeHelp(null);
    var w = words(), on = w.length > 0, total = 0, outlet = $("body");
    $("qClear").hidden = !on;
    document.body.classList.toggle("searching", on);
    [].forEach.call(outlet.querySelectorAll(".sd-panel"), function (p) {
      var n = 0;
      [].forEach.call(p.querySelectorAll(".sd-grp"), function (g) {
        var gn = 0;
        [].forEach.call(g.querySelectorAll(".sd-row"), function (r) {
          var hay = r.getAttribute("data-s") || "";
          var hit = !on || w.every(function (x) { return hay.indexOf(x) >= 0; });
          r.classList.toggle("miss", !hit); if (hit) gn++;
        });
        g.classList.toggle("nomatch", on && !gn); n += gn;
      });
      p.classList.toggle("nomatch", on && !n); total += n;
      var tb = $("tabs").querySelector('[data-tab="' + p.getAttribute("data-panel") + '"]');
      if (tb) {
        var badge = tb.querySelector(".t-n"); badge.hidden = !on || !n; badge.textContent = String(n);
        tb.classList.toggle("none", on && !n);
        tb.setAttribute("aria-label", tb.title + (on ? ": " + n + " found" : ""));
      }
    });
    $("none").hidden = !on || total > 0;
    if (on) outlet.scrollTop = 0;
  }
  function filterIfSearching() { if (words().length) filter(); }
  function showTab(id, groupId) {
    if (words().length) { $("q").value = ""; filter(); }
    curTab = id;
    try { localStorage.setItem(TAB_KEY, id); } catch (e) { /* ignore */ }
    [].forEach.call(document.querySelectorAll(".sd-panel"), function (p) { p.classList.toggle("on", p.getAttribute("data-panel") === id); });
    [].forEach.call($("tabs").querySelectorAll("[data-tab]"), function (b) { b.setAttribute("aria-selected", b.getAttribute("data-tab") === id ? "true" : "false"); });
    var outlet = $("body"), g = groupId ? $("g-" + id + "-" + groupId) : null;
    if (g) setTimeout(function () { outlet.scrollTop = Math.max(0, g.offsetTop - outlet.offsetTop - 4); }, 0);
    else outlet.scrollTop = 0;
  }
  function openSection(name) {
    var id = String(name || "").toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "");
    var target = ALIAS[id] || id, parts = target.split("/");
    if (!L) { want = id; return; }
    if (!LAYOUT.some(function (t) { return t.id === parts[0]; })) return;
    showTab(parts[0], parts[1]);
  }
  function goAct(a) {
    if (a === "dockerSettings") send("openDockerSettings", {});
    else if (a === "graniteTab") send("openTools", { panel: "fills" });
    else if (a === "letteringTab") send("openTools", { panel: "lettering" });
    else if (a === "windowTests") send("windowTests", {});
    else if (a.indexOf("tab:") === 0) { var p = a.slice(4).split("/"); showTab(p[0], p[1]); }
  }

  // ---- events -------------------------------------------------------------------------------------
  document.addEventListener("click", function (e) {
    var t = e.target;
    var tab = closest(t, "[data-tab]"); if (tab) { showTab(tab.getAttribute("data-tab")); return; }
    var tg = closest(t, "[data-tab-go]"); if (tg) { showTab(tg.getAttribute("data-tab-go")); return; }
    var ga = closest(t, "[data-go-act]"); if (ga) { goAct(ga.getAttribute("data-go-act")); return; }
    var b = closest(t, "button"); if (!b || b.disabled) return;
    // a "?" button (inside a check box's label too: it never ticks the box)
    if (b.classList.contains("sd-q")) { e.preventDefault(); toggleHelp(b); return; }
    if (b.hasAttribute("data-reset")) { resetKeys(b.getAttribute("data-reset").split(" ")); return; }
    if (b.hasAttribute("data-greset")) { graniteSwitch(b.getAttribute("data-greset"), true, null); return; }
    if (b.hasAttribute("data-choose")) { chooseFolder(b.getAttribute("data-choose")); return; }
    if (b.hasAttribute("data-gact")) { graniteAct(b); return; }
    switch (b.id) {
      case "shopClear": $("shopFolder").value = ""; saveShopFolder(""); return;
      case "shopChoose":
        send("chooseFolder", { title: "Shop settings folder", current: $("shopFolder").value || "" }).then(function (res) {
          if (res && res.path) { $("shopFolder").value = res.path; saveShopFolder(res.path); }
          else if (res && res.error) rowError($("shopRow"), res.error);
        });
        return;
      case "shopPush": pushShop(); return;
      case "setupSave": SHOP_SETUP.setupSave(); return;
      case "setupLoad": SHOP_SETUP.setupLoad(); return;
      case "setupApply": SHOP_SETUP.setupApply(); return;
      case "setupCancel": SHOP_SETUP.setupCancel(); return;
      case "setupUndo": SHOP_SETUP.setupUndo(); return;
      case "updCheck": UPDATES.checkNow(); return;
      case "updInstall": UPDATES.install(); return;      // Settings > Updates (2026-12-09): the same Update as the prompt
      case "updCancel": UPDATES.cancel(); return;
      case "updNotes": UPDATES.toggleNotes(); return;
      case "helpBtn": send("openTools", { panel: "help/settings" }); return;
      case "qClear": $("q").value = ""; filter(); $("q").focus(); return;
    }
    ebcClick(b);
  });
  document.addEventListener("change", function (e) {
    var t = e.target;
    if (ebcChange(t)) return;
    if (t.id === "shopFolder") { saveShopFolder(); return; }
    if (t.id === "updOnStart") { UPDATES.setOnStart(t.checked); return; }
    if (t.hasAttribute("data-gswitch")) { graniteSwitch(t.getAttribute("data-gswitch"), t.checked, t); return; }
    if (t.hasAttribute("data-ts")) saveSetting(t);
  });
  document.addEventListener("input", function (e) {
    var t = e.target;
    if (t.id === "ebcPick") { $("ebcHex").value = t.value.toUpperCase(); return; }
    if (t.hasAttribute && t.hasAttribute("data-ts")) liveCheck(t);
  });
  document.addEventListener("keydown", function (e) {
    var t = e.target;
    if (e.key === "Escape") {
      // an open "?" line closes first (focus goes back to its button), then the find box clears
      var openQ = document.querySelector('.sd-q[aria-expanded="true"]');
      if (openQ) { closeHelp(null); if (t.id !== "q") openQ.focus(); e.preventDefault(); return; }
      if (t.id === "q" && t.value) { t.value = ""; filter(); }
      return;
    }
    if (e.key === "Enter" && t.tagName === "INPUT" && (t.hasAttribute("data-ts") || t.id === "shopFolder")) { e.preventDefault(); t.blur(); }
    if (e.key === "Enter" && t.tagName === "INPUT" && closest(t, "#ebcEdit")) { e.preventDefault(); var sv = $("ebcSave"); if (sv) sv.click(); }
    // arrow keys move between the tabs
    if ((e.key === "ArrowRight" || e.key === "ArrowLeft") && t.getAttribute && t.getAttribute("role") === "tab") {
      var all = [].slice.call($("tabs").querySelectorAll("[data-tab]")), i = all.indexOf(t);
      var nx = all[(i + (e.key === "ArrowRight" ? 1 : all.length - 1)) % all.length];
      if (nx) { nx.focus(); showTab(nx.getAttribute("data-tab")); }
    }
  });
  var qTimer = null;
  $("q").addEventListener("input", function () { clearTimeout(qTimer); qTimer = setTimeout(filter, 120); });

  // ---- start --------------------------------------------------------------------------------------
  if (!hasHost) { $("wait").textContent = "DeepCarve Settings opens inside CorelDRAW: Window > Dockers > DeepCarve Settings."; return; }
  send("ready", {}).then(function (res) { if (res && res.section) want = res.section; load(); });
})();
