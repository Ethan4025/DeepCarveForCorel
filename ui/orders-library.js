/* DeepCarve Orders page (ui/app.js): the Library tab's shop library (round 3 of the templates build, owner 2026-12-09).
   Monument templates and emblems kept in the shop library folder, shown as cards; the host does the work
   (Docker\LibraryBridge.cs):
     library.list {kind}                          -> { folder, reachable, message, admin, folders[], items[] }
     library.thumb {kind, folder, number}         -> { png }   (a data text, asked per card as it comes into view)
     library.suggest {kind}                       -> { number, folder, shopOnly, selected }   (for the save form)
     library.save {kind, number, name, folder, tags, replace?} -> { ok, message } | { ask } | { error }
     library.place {kind, folder, number, height?}  library.replaceEmblem {folder, number}  library.resize {width, height}
     library.delete {kind, folder, number}        (moves the design to the Deleted folder; DeepCarve admins only)
   The Online library (library-contract.md, 2026-12-13), the other source of the switch at the top:
     library.onlineList {kind, q, folder}             -> { linked, read, message, folder, folders[{path, name, depth, count}], items[], total }
                                                     (the host searches and files them by their tags, Tools\DesignLibrary\TagSearch.cs)
     library.onlinePlace {kind, id, height?}      -> { ok, message } | { error }   (ONE design, brought in when Place is clicked)
     library.save also takes { online, audience: "org" | "children" } ("Also put it in our online library").
   Loaded before app.js (index.html). app.js calls DCOrders.library(kit) once and calls show() when the tab opens.
   Everything shown is set as text (never as HTML). The page itself talks to no website, except that an online card's
   picture is the preview address the online library's list gives (pictures only, never a design file). */
(function () {
  "use strict";
  var NS = window.DCOrders = window.DCOrders || {};

  NS.library = function (k) {
    var $ = k.$, el = k.el, closest = k.closest, send = k.send;
    var KIND_WORD = { monument: "template", emblem: "emblem" };
    var L = {
      kind: "monument",
      folder: { monument: "", emblem: "" },   // "" = All
      data: { monument: null, emblem: null }, // the last list answer of each kind
      loading: { monument: false, emblem: false },
      pick: null,                             // the card open in the details
      thumbs: {},                             // key -> data text, or false when there is none
      busy: false,
      saveKind: null,
      source: "pc"                            // "pc" (the shop library folder) or "online"
    };
    // the online library: its answers, folder and card picked per kind (the search box is shared with This PC)
    var O = {
      data: { monument: null, emblem: null },
      folder: { monument: "", emblem: "" },
      loading: { monument: false, emblem: false },
      seq: { monument: 0, emblem: 0 },
      pick: null,                             // { kind, id }
      timer: 0
    };
    var MAX_CARDS = 120, shown = MAX_CARDS;
    var root = $("mod-library");
    if (!root || !$("libGrid")) return { show: function () {} };

    function key(it) { return it.kind + "|" + it.folder + "|" + it.number; }
    function inches(v) { v = +v || 0; return (Math.round(v * 100) / 100) + " in"; }
    function note(text, bad) {
      var n = $("libNote");
      n.textContent = text || ""; n.hidden = !text; n.classList.toggle("bad", !!bad);
    }
    function failed(res, fallback) { return !res ? fallback : res.error || (res.locked ? "Locked: sign in to DeepCarve first." : fallback); }

    // ---- the list ------------------------------------------------------------------------------
    function load(kind, then) {
      if (L.loading[kind]) return;
      L.loading[kind] = true;
      if (kind === L.kind) render();
      send("library.list", { kind: kind }).then(function (res) {
        L.loading[kind] = false;
        L.data[kind] = res && !res.error ? res : { reachable: false, message: (res && res.error) || "The shop library could not be read.", folders: [], items: [] };
        var f = L.folder[kind];
        if (f && (L.data[kind].folders || []).indexOf(f) < 0) L.folder[kind] = "";
        if (L.pick && L.pick.kind === kind && !find(L.pick)) L.pick = null;
        if (kind === L.kind) render();
        if (then) then();
      });
    }
    function find(it) {
      var d = L.data[it.kind];
      if (!d || !d.items) return null;
      for (var i = 0; i < d.items.length; i++) if (key(d.items[i]) === key(it)) return d.items[i];
      return null;
    }
    function matches(it, q) {
      if (!q) return true;
      var text = [it.number, it.name, (it.tags || []).join(" "), it.folder].join(" ").toLowerCase();
      return q.split(/\s+/).every(function (w) { return !w || text.indexOf(w) >= 0; });
    }
    function visible() {
      var d = L.data[L.kind], f = L.folder[L.kind], q = ($("libQ").value || "").trim().toLowerCase();
      return ((d && d.items) || []).filter(function (it) { return (!f || it.folder === f) && matches(it, q); });
    }

    function render() {
      var pressed = root.querySelectorAll("[data-lib='kind']");
      for (var i = 0; i < pressed.length; i++) pressed[i].setAttribute("aria-pressed", pressed[i].getAttribute("data-kind") === L.kind ? "true" : "false");
      var srcs = root.querySelectorAll("[data-lib='source']");
      for (var s = 0; s < srcs.length; s++) srcs[s].setAttribute("aria-pressed", srcs[s].getAttribute("data-source") === L.source ? "true" : "false");
      $("libFolders").classList.toggle("lib-tree", L.source === "online");
      $("libQ").placeholder = L.source === "online" ? "Search, for example: cross with roses" : "Search number, name or tags";
      if (L.source === "online") { renderOnline(); return; }
      var d = L.data[L.kind], where = $("libWhere");
      where.classList.remove("bad");
      if (!d) where.textContent = L.loading[L.kind] ? "Reading the shop library..." : "";
      else if (!d.reachable) { where.textContent = d.message || ("Can't reach the shop library folder: " + (d.folder || "") + "."); where.classList.add("bad"); }
      else where.textContent = "Shop library: " + d.folder;
      renderFolders(d);
      renderGrid(d);
      renderDetail();
    }

    function renderFolders(d) {
      var box = $("libFolders"); box.textContent = "";
      if (!d || !d.reachable) return;
      var counts = {}, items = d.items || [];
      items.forEach(function (it) { counts[it.folder] = (counts[it.folder] || 0) + 1; });
      var cur = L.folder[L.kind];
      function chip(name, label, n) {
        var b = el("button", "lib-chip" + (cur === name ? " on" : ""));
        b.type = "button"; b.setAttribute("data-lib", "folder"); b.setAttribute("data-folder", name);
        b.setAttribute("aria-pressed", cur === name ? "true" : "false");
        b.appendChild(document.createTextNode(label));
        b.appendChild(el("span", "lib-chip-n", String(n || 0)));
        box.appendChild(b);
      }
      chip("", "All", items.length);
      (d.folders || []).forEach(function (f) { chip(f, f, counts[f]); });
    }

    function renderGrid(d) {
      var grid = $("libGrid"); grid.textContent = "";
      if (!d || !d.reachable) return;
      var list = visible();
      if (!list.length) {
        var none = (d.items || []).length
          ? "Nothing matches. Clear the search or pick another folder."
          : "No " + (L.kind === "emblem" ? "emblems" : "templates") + " yet. Select art in CorelDRAW and use Save selection as " + KIND_WORD[L.kind] + " below.";
        grid.appendChild(el("p", "lib-none", none));
        return;
      }
      list.slice(0, shown).forEach(function (it) { grid.appendChild(card(it)); });
      if (list.length > shown) {
        var more = el("button", "link lib-more", "Show more (" + (list.length - shown) + ")");
        more.type = "button"; more.setAttribute("data-lib", "more");
        grid.appendChild(more);
      }
      watchThumbs();
    }

    function card(it) {
      var b = el("button", "lib-card" + (L.pick && key(L.pick) === key(it) ? " on" : ""));
      b.type = "button"; b.setAttribute("data-lib", "card"); b.setAttribute("data-key", key(it));
      b.title = it.number + (it.name ? " " + it.name : "") + (it.tags && it.tags.length ? "\nTags: " + it.tags.join(", ") : "");
      var pic = el("span", "lib-pic");
      thumbInto(pic, it);
      b.appendChild(pic);
      b.appendChild(el("span", "lib-num", it.number));
      if (it.name) b.appendChild(el("span", "lib-name", it.name));
      if (it.shopOnly) b.appendChild(el("span", "lib-shop", "Shop only"));
      return b;
    }

    // ---- thumbnails: asked as the card comes into view, a few at a time, kept by the page ---------
    var waiting = [], inFlight = 0, seen = null;
    function thumbInto(pic, it) {
      var t = L.thumbs[key(it)];
      pic.textContent = "";
      if (t) { var img = el("img"); img.alt = ""; img.src = t; pic.appendChild(img); }
      else if (t === false || !it.thumb) pic.appendChild(el("span", "lib-nopic", "No picture"));
      else pic.setAttribute("data-thumb", key(it));
    }
    function watchThumbs() {
      var pics = $("libGrid").querySelectorAll("[data-thumb]");
      if (!pics.length) return;
      if (!("IntersectionObserver" in window)) { for (var i = 0; i < pics.length; i++) ask(pics[i].getAttribute("data-thumb")); return; }
      if (!seen) seen = new IntersectionObserver(function (entries) {
        entries.forEach(function (e) {
          if (!e.isIntersecting) return;
          seen.unobserve(e.target);
          ask(e.target.getAttribute("data-thumb"));
        });
      }, { root: root, rootMargin: "200px" });
      for (var j = 0; j < pics.length; j++) seen.observe(pics[j]);
    }
    function ask(k2) {
      if (!k2 || L.thumbs[k2] !== undefined || waiting.indexOf(k2) >= 0) return;
      waiting.push(k2); pump();
    }
    function pump() {
      while (inFlight < 4 && waiting.length) {
        var k2 = waiting.shift(), parts = k2.split("|");
        inFlight++;
        (function (k3, p) {
          send("library.thumb", { kind: p[0], folder: p[1], number: p.slice(2).join("|") }).then(function (res) {
            inFlight--;
            L.thumbs[k3] = res && res.png ? res.png : false;
            var spots = root.querySelectorAll("[data-thumb]");
            for (var i = 0; i < spots.length; i++) {
              if (spots[i].getAttribute("data-thumb") !== k3) continue;
              spots[i].removeAttribute("data-thumb");
              thumbInto(spots[i], { kind: p[0], folder: p[1], number: p.slice(2).join("|"), thumb: true });
            }
            pump();
          });
        })(k2, parts);
      }
    }

    // ---- the details of the card picked ---------------------------------------------------------
    var SOURCE = { drawn: "Drawn in CorelDRAW", monucad: "Monu-Cad", shapebuilder: "Shape Builder stone" };
    var ROLE = { family: "Family name", names: "Names", dates: "Dates", epitaph: "Epitaph", other: "Other lettering", monucad: "Monu-Cad lettering" };
    function renderDetail() {
      var box = $("libDetail"), it = L.pick && find(L.pick);
      box.textContent = "";
      if (!it || it.kind !== L.kind) { box.hidden = true; return; }
      box.hidden = false;
      var head = el("div", "lib-d-head");
      var pic = el("span", "lib-pic big"); thumbInto(pic, it); head.appendChild(pic);
      var words = el("div", "lib-d-words");
      words.appendChild(el("div", "lib-d-num", it.number));
      if (it.name) words.appendChild(el("div", "lib-d-name", it.name));
      words.appendChild(el("div", "lib-d-meta", (it.kind === "emblem" ? "Emblems" : "Monuments") + " > " + it.folder + (it.version > 1 ? ", version " + it.version : "")));
      if (it.shopOnly) words.appendChild(el("div", "lib-shop", "Shop only: never synced"));
      head.appendChild(words);
      var x = el("button", "link lib-d-close", "Close"); x.type = "button"; x.setAttribute("data-lib", "close");
      head.appendChild(x);
      box.appendChild(head);

      var rows = [];
      if (it.width && it.height) rows.push(["Size", inches(it.width) + " x " + inches(it.height)]);
      if (it.main) rows.push(["Main piece", inches(it.main.w) + " x " + inches(it.main.h)]);
      if (it.pieces) rows.push(["Pieces", String(it.pieces)]);
      if (it.kind !== "emblem" && it.emblems) rows.push(["Emblems", String(it.emblems)]);
      (it.lettering || []).forEach(function (l) { rows.push([ROLE[l.role] || "Lettering", l.words || ""]); });
      if (it.tags && it.tags.length) rows.push(["Tags", it.tags.join(", ")]);
      rows.push(["Came from", (SOURCE[it.source] || "Drawn in CorelDRAW") + (it.sourceFile ? " (" + it.sourceFile + ")" : "")]);
      if (it.saved) rows.push(["Saved", String(it.saved).slice(0, 10)]);
      var dl = el("dl", "lib-d-rows");
      rows.forEach(function (r) { dl.appendChild(el("dt", null, r[0])); dl.appendChild(el("dd", null, r[1])); });
      box.appendChild(dl);

      var acts = el("div", "lib-d-acts");
      if (it.kind === "emblem") {
        // owner, 2026-12-09: placing an emblem asks for its height (0 keeps the size it was drawn)
        var hf = el("label", "field lib-d-height");
        hf.appendChild(el("span", "f-label", "Height (in)"));
        var hi = el("input"); hi.type = "number"; hi.id = "libPlaceH"; hi.min = "0"; hi.max = "400"; hi.step = "0.125";
        hi.value = it.height > 0.01 ? String(Math.round(it.height * 1000) / 1000) : "0";
        hi.title = "How tall the emblem comes in. 0 keeps the size it was drawn.";
        hf.appendChild(hi); acts.appendChild(hf);
      }
      var place = el("button", "btn-navy", "Place"); place.type = "button"; place.setAttribute("data-lib", "place");
      place.title = "Brings it onto the page in front, centered and selected, as one undo step. The granite is gray until you pick one.";
      acts.appendChild(place);
      if (it.kind === "emblem") {
        var rep = el("button", "btn-sec", "Replace selected emblem"); rep.type = "button"; rep.setAttribute("data-lib", "replace");
        rep.title = "Swaps the emblem selected in CorelDRAW for this one, at the same spot and height. Ctrl+Z puts the old one back.";
        acts.appendChild(rep);
      }
      var d = L.data[L.kind];
      if (d && d.admin) {
        var del = el("button", "btn-sec lib-del", "Delete"); del.type = "button"; del.setAttribute("data-lib", "delete");
        del.title = "Moves it to the Deleted folder of the shop library. DeepCarve admins only.";
        acts.appendChild(del);
      }
      box.appendChild(acts);
    }

    // ---- the online library ------------------------------------------------------------------------
    var PLURAL = { monument: "templates", emblem: "emblems" };
    function loadOnline(kind) {
      var seq = ++O.seq[kind];
      O.loading[kind] = true;
      if (kind === L.kind && L.source === "online") render();
      send("library.onlineList", { kind: kind, q: ($("libQ").value || "").trim(), folder: O.folder[kind] }).then(function (res) {
        if (seq !== O.seq[kind]) return;         // a newer search was sent meanwhile
        O.loading[kind] = false;
        O.data[kind] = res && !res.error ? res
          : { linked: true, read: false, message: (res && res.error) || "The online library could not be read.", folders: [], items: [], total: 0 };
        if (typeof O.data[kind].folder === "string") O.folder[kind] = O.data[kind].folder;
        if (O.pick && O.pick.kind === kind && !findOnline(O.pick)) O.pick = null;
        if (kind === L.kind && L.source === "online") render();
      });
    }
    function findOnline(p) {
      var d = p && O.data[p.kind];
      if (!d || !d.items) return null;
      for (var i = 0; i < d.items.length; i++) if (d.items[i].id === p.id) return d.items[i];
      return null;
    }
    function searchOnline() {
      clearTimeout(O.timer);
      O.timer = setTimeout(function () { loadOnline(L.kind); }, 200);
    }

    function renderOnline() {
      var d = O.data[L.kind], where = $("libWhere");
      where.classList.remove("bad");
      if (!d) where.textContent = O.loading[L.kind] ? "Reading the online library..." : "";
      else if (!d.linked || !d.read) where.textContent = d.message || "";
      else {
        var n = (d.items || []).length;
        where.textContent = d.message || ("Online library: " + d.total + " " + PLURAL[L.kind] + (n !== d.total ? ", " + n + " shown" : "") +
          ". Each design comes in one at a time when you place it.");
      }
      renderTree(d);
      renderOnlineGrid(d);
      renderOnlineDetail();
    }

    // folders: the top ones, and the ones inside the folder picked (and inside each folder above it)
    function renderTree(d) {
      var box = $("libFolders"); box.textContent = "";
      if (!d || !d.read || !(d.folders || []).length) return;
      var cur = O.folder[L.kind] || "";
      function chip(path, label, n, depth) {
        var b = el("button", "lib-chip" + (cur === path ? " on" : ""));
        b.type = "button"; b.setAttribute("data-lib", "ofolder"); b.setAttribute("data-folder", path);
        b.setAttribute("aria-pressed", cur === path ? "true" : "false");
        if (depth) b.style.marginLeft = (depth * 14) + "px";
        b.title = label;
        b.appendChild(el("span", "lib-chip-t", label));
        b.appendChild(el("span", "lib-chip-n", String(n || 0)));
        box.appendChild(b);
      }
      chip("", "All", d.total, 0);
      d.folders.forEach(function (f) {
        var up = f.path.lastIndexOf("/") < 0 ? "" : f.path.slice(0, f.path.lastIndexOf("/"));
        if (f.depth > 0 && !(cur === up || cur.indexOf(up + "/") === 0)) return;
        chip(f.path, f.name, f.count, f.depth);
      });
    }

    function renderOnlineGrid(d) {
      var grid = $("libGrid"); grid.textContent = "";
      if (!d || !d.read) return;
      var list = d.items || [];
      if (!list.length) {
        grid.appendChild(el("p", "lib-none", d.total ? "Nothing matches. Clear the search or pick another folder." : "No " + PLURAL[L.kind] + " in your online library yet."));
        return;
      }
      list.slice(0, shown).forEach(function (it) {
        var b = el("button", "lib-card" + (O.pick && O.pick.id === it.id ? " on" : ""));
        b.type = "button"; b.setAttribute("data-lib", "ocard"); b.setAttribute("data-id", it.id);
        b.title = it.name + (it.number ? " (" + it.number + ")" : "") + (it.tags && it.tags.length ? "\nTags: " + it.tags.join(", ") : "");
        var pic = el("span", "lib-pic"); preview(pic, it); b.appendChild(pic);
        b.appendChild(el("span", "lib-num", it.number || it.name));
        if (it.number && it.name) b.appendChild(el("span", "lib-name", it.name));
        grid.appendChild(b);
      });
      if (list.length > shown) {
        var more = el("button", "link lib-more", "Show more (" + (list.length - shown) + ")");
        more.type = "button"; more.setAttribute("data-lib", "more");
        grid.appendChild(more);
      }
    }
    function preview(pic, it) {
      pic.textContent = "";
      if (!it.preview) { pic.appendChild(el("span", "lib-nopic", "No picture")); return; }
      var img = el("img"); img.alt = ""; img.loading = "lazy"; img.referrerPolicy = "no-referrer";
      img.onerror = function () { pic.textContent = ""; pic.appendChild(el("span", "lib-nopic", "No picture")); };
      img.src = it.preview;
      pic.appendChild(img);
    }

    function renderOnlineDetail() {
      var box = $("libDetail"), it = O.pick && O.pick.kind === L.kind && findOnline(O.pick);
      box.textContent = "";
      if (!it) { box.hidden = true; return; }
      box.hidden = false;
      var head = el("div", "lib-d-head");
      var pic = el("span", "lib-pic big"); preview(pic, it); head.appendChild(pic);
      var words = el("div", "lib-d-words");
      words.appendChild(el("div", "lib-d-num", it.number || it.name));
      if (it.number && it.name) words.appendChild(el("div", "lib-d-name", it.name));
      words.appendChild(el("div", "lib-d-meta", "Online library"));
      head.appendChild(words);
      var x = el("button", "link lib-d-close", "Close"); x.type = "button"; x.setAttribute("data-lib", "oclose");
      head.appendChild(x);
      box.appendChild(head);
      var rows = [];
      if (it.width && it.height) rows.push(["Size", inches(it.width) + " x " + inches(it.height)]);
      if (it.tags && it.tags.length) rows.push(["Tags", it.tags.join(", ")]);
      var dl = el("dl", "lib-d-rows");
      rows.forEach(function (r) { dl.appendChild(el("dt", null, r[0])); dl.appendChild(el("dd", null, r[1])); });
      if (rows.length) box.appendChild(dl);
      var acts = el("div", "lib-d-acts");
      if (it.kind === "emblem") {
        var hf = el("label", "field lib-d-height");
        hf.appendChild(el("span", "f-label", "Height (in)"));
        var hi = el("input"); hi.type = "number"; hi.id = "libPlaceH"; hi.min = "0"; hi.max = "400"; hi.step = "0.125";
        hi.value = it.height > 0.01 ? String(Math.round(it.height * 1000) / 1000) : "0";
        hi.title = "How tall the emblem comes in. 0 keeps the size it was drawn.";
        hf.appendChild(hi); acts.appendChild(hf);
      }
      var place = el("button", "btn-navy", "Place"); place.type = "button"; place.setAttribute("data-lib", "oplace");
      place.title = "Brings this one design in from the online library onto the page in front, centered and selected, as one undo step. " +
        "This PC keeps it, encrypted, until it has not been used for 60 days.";
      acts.appendChild(place);
      box.appendChild(acts);
    }

    function placeOnline(button) {
      var it = O.pick && findOnline(O.pick); if (!it) return;
      var p = { kind: it.kind, id: it.id };
      if (it.kind === "emblem") {
        var h = parseFloat(($("libPlaceH") || {}).value);
        if (isNaN(h) || h < 0 || h > 400) { note("Type a height from 0 to 400 in (0 keeps the size it was drawn).", true); return; }
        p.height = h;
      }
      run("library.onlinePlace", p, button, "Bringing in", function (res) {
        if (!finish(res, "The design could not be placed.")) loadOnline(it.kind);
      });
    }

    // the save form's "Also put it in our online library" (only when this PC's company is linked; never a Shop only design)
    function onlineBox(kind, shopOnly) {
      var d = L.data[kind], linked = !!(d && d.linked), box = $("libOnlineSend");
      box.checked = false;
      box.disabled = !linked || !!shopOnly;
      $("libAudience").value = "org";
      $("libAudienceRow").hidden = true;
      var off = $("libOnlineOff");
      off.textContent = !linked ? "The online library is available once your company is linked." : shopOnly ? "Shop only designs stay in this shop." : "";
      off.hidden = !off.textContent;
    }

    // ---- the actions ------------------------------------------------------------------------------
    function run(action, payload, button, busyWord, after) {
      if (L.busy) return;
      L.busy = true;
      var old = button ? button.textContent : null;
      if (button) { button.disabled = true; if (busyWord) button.textContent = busyWord; }
      send(action, payload).then(function (res) {
        L.busy = false;
        if (button) { button.disabled = false; if (busyWord) button.textContent = old; }
        after(res || { error: "No answer from CorelDRAW." });
      });
    }
    function finish(res, fallback) {
      if (!res || res.error || res.locked) { note(failed(res, fallback), true); return false; }
      if (res.message) note(res.message, false);
      else note("", false);
      return true;
    }

    function place(button) {
      var it = L.pick && find(L.pick); if (!it) return;
      var p = { kind: it.kind, folder: it.folder, number: it.number };
      if (it.kind === "emblem") {
        var h = parseFloat(($("libPlaceH") || {}).value);
        if (isNaN(h) || h < 0 || h > 400) { note("Type a height from 0 to 400 in (0 keeps the size it was drawn).", true); return; }
        p.height = h;
      }
      run("library.place", p, button, "Placing", function (res) {
        if (!finish(res, "The design could not be placed.")) load(it.kind);
      });
    }
    function replaceEmblem(button) {
      var it = L.pick && find(L.pick); if (!it) return;
      run("library.replaceEmblem", { folder: it.folder, number: it.number }, button, "Replacing", function (res) {
        finish(res, "The emblem could not be replaced.");
      });
    }
    function remove(button) {
      var it = L.pick && find(L.pick); if (!it) return;
      if (!window.confirm("Move " + KIND_WORD[it.kind] + " " + it.number + " to the Deleted folder of the shop library?\n\n" +
                          "Nothing is erased: move it back in Explorer to bring it back.")) return;
      run("library.delete", { kind: it.kind, folder: it.folder, number: it.number }, button, "Deleting", function (res) {
        if (finish(res, "The design could not be deleted.")) { L.pick = null; load(it.kind); }
      });
    }
    function resize(button) {
      var w = parseFloat($("libW").value), h = parseFloat($("libH").value);
      if (isNaN(w) || isNaN(h) || w < 0.5 || h < 0.5 || w > 400 || h > 400) { note("Type a width and height from 0.5 to 400 in.", true); return; }
      run("library.resize", { width: w, height: h }, button, "Resizing", function (res) { finish(res, "The template could not be resized."); });
    }

    // ---- Save the selection (the form) -----------------------------------------------------------
    function saveForm(kind) {
      L.saveKind = kind;
      var form = $("libSave");
      $("libSaveTitle").textContent = kind === "emblem" ? "Save selection as emblem" : "Save selection as template";
      $("libNum").value = ""; $("libName").value = ""; $("libTags").value = "";
      $("libShopOnly").hidden = true;
      $("libOnlineSend").checked = false; $("libAudienceRow").hidden = true;
      form.hidden = false;
      function fill() {
        var d = L.data[kind], sel = $("libFolder");
        onlineBox(kind, false);
        sel.textContent = "";
        ((d && d.folders) || []).forEach(function (f) { var o = el("option", null, f); o.value = f; sel.appendChild(o); });
        if (L.folder[kind]) sel.value = L.folder[kind];
        if (d && !d.reachable) note(d.message || "Can't reach the shop library folder.", true);
        send("library.suggest", { kind: kind }).then(function (res) {
          if (L.saveKind !== kind || form.hidden) return;
          if (!res || res.error) { if (res && res.error) note(res.error, true); return; }
          if (!$("libNum").value) $("libNum").value = res.number || "";
          if (res.folder && ((d && d.folders) || []).indexOf(res.folder) >= 0) sel.value = res.folder;
          $("libShopOnly").hidden = !res.shopOnly;
          if (res.shopOnly) onlineBox(kind, true);
          if (!res.selected) note(kind === "emblem" ? "Select the emblem in CorelDRAW first." : "Select the whole stone (its pieces, lettering and art) in CorelDRAW first.", false);
        });
        $("libNum").focus();
      }
      if (L.data[kind]) fill(); else load(kind, fill);
    }
    function saveSubmit(replace) {
      var kind = L.saveKind; if (!kind) return;
      var p = { kind: kind, number: $("libNum").value.trim(), name: $("libName").value.trim(), folder: $("libFolder").value, tags: $("libTags").value };
      if (!p.number) { note("Type a design number. It becomes the file name in the shop library.", true); $("libNum").focus(); return; }
      if (!p.folder) { note("Pick a folder. Make one in Explorer when there is none.", true); return; }
      if (replace) p.replace = true;
      if ($("libOnlineSend").checked && !$("libOnlineSend").disabled) { p.online = true; p.audience = $("libAudience").value === "children" ? "children" : "org"; }
      run("library.save", p, $("libSaveBtn"), "Saving", function (res) {
        if (res && res.ask) { if (window.confirm(res.ask)) saveSubmit(true); return; }
        if (!finish(res, "The design could not be saved.")) return;
        if (res.cancelled) return;
        $("libSave").hidden = true; L.saveKind = null;
        // the new design is shown: its kind, its folder, its card picked
        L.source = "pc"; L.kind = kind; L.folder[kind] = p.folder; L.pick = { kind: kind, folder: p.folder, number: p.number };
        delete L.thumbs[key(L.pick)];
        load(kind);
      });
    }

    // ---- wiring -------------------------------------------------------------------------------------
    root.addEventListener("click", function (e) {
      var b = closest(e.target, "[data-lib]");
      if (!b || !root.contains(b)) return;
      var what = b.getAttribute("data-lib");
      if (what === "kind") {
        L.kind = b.getAttribute("data-kind"); shown = MAX_CARDS;
        if (L.source === "online") loadOnline(L.kind); else if (!L.data[L.kind]) load(L.kind);
        render();
      }
      else if (what === "source") {
        L.source = b.getAttribute("data-source") === "online" ? "online" : "pc"; shown = MAX_CARDS;
        if (L.source === "online") loadOnline(L.kind); else if (!L.data[L.kind]) load(L.kind);
        render();
      }
      else if (what === "refresh") { if (L.source === "online") loadOnline(L.kind); else { L.thumbs = {}; load(L.kind); } }
      else if (what === "ofolder") { O.folder[L.kind] = b.getAttribute("data-folder") || ""; shown = MAX_CARDS; loadOnline(L.kind); }
      else if (what === "ocard") {
        O.pick = { kind: L.kind, id: b.getAttribute("data-id") };
        render();
        var obox = $("libDetail"); if (obox.scrollIntoView) obox.scrollIntoView({ block: "nearest" });
      }
      else if (what === "oclose") { O.pick = null; render(); }
      else if (what === "oplace") placeOnline(b);
      else if (what === "folder") { L.folder[L.kind] = b.getAttribute("data-folder") || ""; shown = MAX_CARDS; render(); }
      else if (what === "more") { shown += MAX_CARDS; render(); }
      else if (what === "card") {
        var parts = (b.getAttribute("data-key") || "").split("|");
        L.pick = { kind: parts[0], folder: parts[1], number: parts.slice(2).join("|") };
        render();
        var dbox = $("libDetail"); if (dbox.scrollIntoView) dbox.scrollIntoView({ block: "nearest" });
      }
      else if (what === "close") { L.pick = null; render(); }
      else if (what === "place") place(b);
      else if (what === "replace") replaceEmblem(b);
      else if (what === "delete") remove(b);
      else if (what === "resize") resize(b);
      else if (what === "saveForm") saveForm(b.getAttribute("data-kind"));
      else if (what === "saveCancel") { $("libSave").hidden = true; L.saveKind = null; }
      else if (what === "help") send("openTools", { panel: "help/library" });
    });
    $("libSave").addEventListener("submit", function (e) { e.preventDefault(); saveSubmit(false); });
    $("libQ").addEventListener("input", function () { shown = MAX_CARDS; if (L.source === "online") searchOnline(); else render(); });
    $("libOnlineSend").addEventListener("change", function () { $("libAudienceRow").hidden = !this.checked; });

    return {
      // the tab was opened: the list is read the first time (Refresh reads it again). The shop library's list is read
      // either way: the save form needs its folders and whether this PC's company is linked.
      show: function () {
        if (!L.data[L.kind]) load(L.kind);
        if (L.source === "online" && !O.data[L.kind]) loadOnline(L.kind);
        render();
      }
    };
  };
})();
