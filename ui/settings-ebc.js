/* DeepCarve Settings docker: the Engraving by fill color table and its row editor (Engraving tab). Moved out of
   settings.js (2026-12-07); loaded before it (settings.html). settings.js calls DCSettings.ebc(kit) once with its shared
   helpers (kit.list() is the toolSettings.list answer read last) and gets back ebcRow, redrawEbc, redrawEbcAll, ebcClick
   and ebcChange. */
(function () {
  "use strict";
  var NS = window.DCSettings = window.DCSettings || {};

  NS.ebc = function (k) {
    var $ = k.$, el = k.el, closest = k.closest, btn = k.btn, send = k.send, settingDef = k.settingDef, rowOf = k.rowOf,
        baseRow = k.baseRow, nameEl = k.nameEl, errEl = k.errEl, endEl = k.endEl, findText = k.findText,
        updateReset = k.updateReset, rowError = k.rowError, flashOk = k.flashOk, filterIfSearching = k.filterIfSearching;

    // ---- Engraving by fill color --------------------------------------------------------------------
    // s.value: [{ color: { kind: finish|paint|cmyk|rgb, ... }, label, swatch, type }]. The table is saved whole on each change.
    var E = { editing: -1, kind: "finish" };
    function ebcFind(s) {
      return "engraving by fill color colour table rule add row save row edit remove apply now selection page skin cut v sunk u sunk paint gray finish cmyk hex " +
        (s.value || []).map(function (x) { return x.label + " " + x.type; }).join(" ");
    }
    function ebcRow(s, ctx) {
      var r = baseRow(ctx, [s.key], "block ebc-host", ebcFind(s) + " " + (s.help || ""));
      r.appendChild(nameEl("Color table", s, "One row per color; the first row that matches wins. DeepCarve also applies it when the finish picker, the Paint tool or the lettering tools fill shapes.", ctx, null));
      var box = el("div", "ebc-wrap"); r.appendChild(box);
      r.appendChild(errEl());
      drawEbc(box, s);
      return r;
    }
    function redrawEbc(row, s) {
      var box = row.querySelector(".ebc-wrap"); if (box) drawEbc(box, s);
      updateReset(row);
      row.setAttribute("data-s", findText([ebcFind(s), s.help || "", "Engraving", "Engraving and finishes", "Engraving by fill color"]));
    }
    function redrawEbcAll() { var s = settingDef("engraving.by-color"), row = ebcRowEl(); if (s && row) redrawEbc(row, s); }
    function extrasNow() { var x = settingDef("lettering.engrave-extras"); return (x && x.value) || []; }
    function builtInTypes() {
      var L = k.list();
      var all = (L &&L.engraving && L.engraving.types) || ["Skin cut", "U sunk", "V sunk"];
      var start = (L && L._extrasAtLoad) || [];
      return all.filter(function (t) { return start.indexOf(t) < 0; });
    }
    function typeSelect(cur, attr) {
      var sel = el("select", "sd-in"), built = builtInTypes(), own = extrasNow().filter(function (t) { return built.indexOf(t) < 0; });
      var known = built.concat(own);
      if (cur && known.indexOf(cur) < 0) { var o0 = el("option", null, cur); o0.value = cur; o0.selected = true; sel.appendChild(o0); }
      built.forEach(function (t) { var o = el("option", null, t); o.value = t; o.selected = t === cur; sel.appendChild(o); });
      if (own.length) {
        var sep = el("option", "sep", "— the shop's own —"); sep.disabled = true; sep.value = ""; sel.appendChild(sep);
        own.forEach(function (t) { var o = el("option", null, t); o.value = t; o.selected = t === cur; sel.appendChild(o); });
      }
      if (attr) sel.setAttribute(attr[0], attr[1]);
      return sel;
    }
    function drawEbc(box, s) {
      box.textContent = "";
      var rows = s.value || [];
      var table = el("div", "ebc");
      if (!rows.length) table.appendChild(el("div", "ebc-empty", "No rows yet."));
      rows.forEach(function (x, i) {
        var tr = el("div", "ebc-row" + (E.editing === i ? " editing" : "")); tr.setAttribute("data-i", String(i));
        var sw = el("span", "swatch" + (x.color && x.color.kind === "paint" && /leaf$/i.test(x.color.name || "") ? " leaf" : "")); sw.style.backgroundColor = x.swatch || "#888";
        tr.appendChild(sw);
        var lab = el("span", "ebc-color", x.label); lab.title = x.label; tr.appendChild(lab);
        tr.appendChild(el("span", "ebc-arrow", "gets"));
        var sel = typeSelect(x.type, ["data-ebc-type", String(i)]); sel.setAttribute("aria-label", "Engraving type for " + x.label); sel.title = "Engraving type; changes at once";
        tr.appendChild(sel);
        var lk = el("span", "ebc-links");
        lk.appendChild(btn("link", "Edit", { "data-ebc-edit": String(i) }));
        lk.appendChild(btn("link", "Remove", { "data-ebc-remove": String(i), title: "Remove this row" }));
        tr.appendChild(lk);
        table.appendChild(tr);
      });
      box.appendChild(table);
      box.appendChild(editorEl(s));
      var ap = el("div", "ebc-apply");
      var apl = el("span", "unit", "Apply now to"); apl.title = "Sets the type on shapes already drawn. One undo step; a type set by hand is never changed."; ap.appendChild(apl);
      var a1 = btn("btn-sec small", "The selection", { "data-ebc-apply": "selection" });
      var a2 = btn("btn-sec small", "This page", { "data-ebc-apply": "page" });
      a1.disabled = a2.disabled = !rows.length;
      ap.appendChild(a1); ap.appendChild(a2);
      ap.appendChild(el("span", "spacer"));
      ap.appendChild(endEl([s.key], s, true));
      var rs = ap.querySelector(".sd-reset"); if (rs) rs.title = "Removes every row. Asks first.";
      box.appendChild(ap);
      var note = el("p", "sd-note ebc-note"); note.hidden = true; box.appendChild(note);
    }
    function editorEl(s) {
      var rows = s.value || [], editing = E.editing >= 0 && E.editing < rows.length ? rows[E.editing] : null;
      var c = editing ? editing.color || {} : { kind: E.kind };
      var kind = c.kind === "hex" ? "rgb" : (c.kind || "finish");
      var L = k.list(), eng = (L && L.engraving) || {};
      var ed = el("div", "ebc-edit"); ed.id = "ebcEdit";
      ed.appendChild(el("p", "e-title", editing ? "Change the row for " + editing.label : "Add a row"));
      var l1 = el("div", "ebc-line"); l1.appendChild(el("span", "f-label", "Color is a"));
      var ks = el("select", "sd-in"); ks.id = "ebcKind"; ks.setAttribute("aria-label", "Kind of color");
      [["finish", "Finish gray"], ["paint", "Paint color"], ["cmyk", "CMYK color"], ["rgb", "Any color (#hex)"]].forEach(function (k) {
        var o = el("option", null, k[1]); o.value = k[0]; o.selected = k[0] === kind; ks.appendChild(o);
      });
      l1.appendChild(ks); ed.appendChild(l1);
      var l2 = el("div", "ebc-line"); l2.id = "ebcVal";
      if (kind === "finish") {
        l2.appendChild(el("span", "f-label", "Finish gray"));
        var fs = el("select", "sd-in"); fs.id = "ebcFinish"; fs.setAttribute("aria-label", "Finish gray");
        (eng.finishes || []).forEach(function (f) { var o = el("option", null, f.name + " K" + f.k); o.value = String(f.k); o.selected = c.k === f.k; fs.appendChild(o); });
        l2.appendChild(fs);
      } else if (kind === "paint") {
        l2.appendChild(el("span", "f-label", "Paint"));
        var ps = el("select", "sd-in"); ps.id = "ebcPaint"; ps.setAttribute("aria-label", "Paint color");
        (eng.paints || []).forEach(function (p) { var o = el("option", null, p.name + (p.leaf ? "" : p.kind === "Metallic" ? " (metallic)" : "")); o.value = p.name; o.selected = c.name === p.name; ps.appendChild(o); });
        l2.appendChild(ps);
      } else if (kind === "cmyk") {
        l2.appendChild(el("span", "f-label", "CMYK (0 to 100)"));
        ["c", "m", "y", "k"].forEach(function (ch) {
          l2.appendChild(el("span", "cm", ch.toUpperCase()));
          var n = el("input", "sd-in num"); n.type = "text"; n.inputMode = "numeric"; n.id = "ebc" + ch.toUpperCase();
          n.value = c[ch] != null ? c[ch] : (ch === "k" ? 100 : 0); n.setAttribute("aria-label", ch.toUpperCase());
          l2.appendChild(n);
        });
      } else {
        l2.appendChild(el("span", "f-label", "Color"));
        var hx = el("input", "sd-in hex"); hx.type = "text"; hx.id = "ebcHex"; hx.placeholder = "#RRGGBB"; hx.spellcheck = false; hx.value = c.hex || "#1386C5"; hx.setAttribute("aria-label", "Color as #RRGGBB");
        var pick = el("input"); pick.type = "color"; pick.id = "ebcPick"; pick.value = /^#[0-9a-f]{6}$/i.test(hx.value) ? hx.value : "#1386c5"; pick.title = "Pick a color";
        l2.appendChild(hx); l2.appendChild(pick);
      }
      ed.appendChild(l2);
      var l3 = el("div", "ebc-line"); l3.appendChild(el("span", "f-label", "Engraving type"));
      var ts = typeSelect(editing ? editing.type : (E.lastType || "V sunk")); ts.id = "ebcType"; ts.setAttribute("aria-label", "Engraving type");
      l3.appendChild(ts); ed.appendChild(l3);
      var acts = el("div", "sd-acts");
      acts.appendChild(btn("btn-sec small", editing ? "Save row" : "Add row", { id: "ebcSave" }));
      if (editing) acts.appendChild(btn("link", "Cancel", { id: "ebcCancel" }));
      ed.appendChild(acts);
      return ed;
    }
    function readEditor() {
      var kind = $("ebcKind").value, color = { kind: kind };
      if (kind === "finish") { var f = $("ebcFinish"); color.k = +f.value; color.name = ((f.options[f.selectedIndex] || {}).text || "").replace(/\s+K\d+$/, ""); }
      else if (kind === "paint") color.name = $("ebcPaint").value;
      else if (kind === "cmyk") {
        var bad = false;
        ["c", "m", "y", "k"].forEach(function (ch) { var t = $("ebc" + ch.toUpperCase()).value, v = Math.round(+t); if (t === "" || !isFinite(v) || v < 0 || v > 100) bad = true; color[ch] = v; });
        if (bad) return { error: "C, M, Y and K must each be from 0 to 100." };
      } else {
        var h = String($("ebcHex").value || "").trim(); if (h && h[0] !== "#") h = "#" + h;
        if (!/^#([0-9a-f]{3}|[0-9a-f]{6})$/i.test(h)) return { error: "Type the color as #RRGGBB, for example #1386C5." };
        color.hex = h.toUpperCase();
      }
      var type = $("ebcType").value;
      if (!type) return { error: "Choose an engraving type." };
      return { color: color, type: type };
    }
    function ebcRowEl() { return rowOf("engraving.by-color"); }
    function ebcSave(rows, okText) {
      var s = settingDef("engraving.by-color"), row = ebcRowEl(); if (!s || !row) return Promise.resolve(false);
      var payload = rows.map(function (x) { return { color: x.color, type: x.type }; });
      return send("toolSettings.set", { key: s.key, value: payload }).then(function (res) {
        if (!res || res.error) { rowError(row, (res && res.error) || "The color table could not be saved."); return false; }
        rowError(row, ""); s.value = res.value || []; s.isDefault = res.isDefault; E.editing = -1;
        redrawEbc(row, s); flashOk(row, okText || "Saved", "Color table"); filterIfSearching();
        return true;
      });
    }
    function ebcClick(t) {
      var s = settingDef("engraving.by-color"); if (!s) return false;
      var rows = (s.value || []).slice(), row = ebcRowEl();
      if (t.id === "ebcSave") {
        var r = readEditor();
        if (r.error) { rowError(row, r.error); return true; }
        E.lastType = r.type;
        if (E.editing >= 0 && E.editing < rows.length) rows[E.editing] = r; else rows.push(r);
        ebcSave(rows, E.editing >= 0 ? "Saved" : "Added");
        return true;
      }
      if (t.id === "ebcCancel") { E.editing = -1; redrawEbc(row, s); rowError(row, ""); return true; }
      if (t.hasAttribute("data-ebc-edit")) { E.editing = +t.getAttribute("data-ebc-edit"); redrawEbc(row, s); var ks = $("ebcKind"); if (ks) ks.focus(); return true; }
      if (t.hasAttribute("data-ebc-remove")) {
        var i = +t.getAttribute("data-ebc-remove"); rows.splice(i, 1);
        if (E.editing === i) E.editing = -1; else if (E.editing > i) E.editing--;
        ebcSave(rows, "Removed");
        return true;
      }
      if (t.hasAttribute("data-ebc-apply")) {
        var page = t.getAttribute("data-ebc-apply") === "page", note = row.querySelector(".ebc-note");
        t.disabled = true;
        send("engraveByColor.apply", { page: page }).then(function (res) {
          t.disabled = false;
          if (note) { note.textContent = !res ? "This did not work." : res.error || res.note || "Done."; note.hidden = false; note.classList.toggle("bad", !!(res && res.error)); }
        });
        return true;
      }
      return false;
    }
    function ebcChange(t) {
      var s = settingDef("engraving.by-color"); if (!s) return false;
      if (t.id === "ebcKind") {
        E.kind = t.value;
        var keepType = $("ebcType") ? $("ebcType").value : null, tmpS = { value: s.value };
        if (E.editing >= 0) {
          tmpS.value = (s.value || []).slice();
          var cur = Object.assign({}, tmpS.value[E.editing]); cur.color = { kind: t.value }; tmpS.value[E.editing] = cur;
        }
        var old = $("ebcEdit"), fresh = editorEl(tmpS); old.parentNode.replaceChild(fresh, old);
        if (keepType && $("ebcType")) $("ebcType").value = keepType;
        $("ebcKind").focus();
        return true;
      }
      if (t.id === "ebcPick") { $("ebcHex").value = t.value.toUpperCase(); return true; }
      if (t.id === "ebcHex") { var v = String(t.value || "").trim(); if (v && v[0] !== "#") v = "#" + v; if (/^#[0-9a-f]{6}$/i.test(v)) $("ebcPick").value = v.toLowerCase(); return true; }
      if (t.hasAttribute("data-ebc-type")) {
        var i = +t.getAttribute("data-ebc-type"), list = (s.value || []).slice();
        if (!list[i] || !t.value) return true;
        list[i] = { color: list[i].color, type: t.value, label: list[i].label, swatch: list[i].swatch };
        ebcSave(list);
        return true;
      }
      return closest(t, "#ebcEdit") != null;           // other editor boxes are read when the row is saved
    }

    return { ebcRow: ebcRow, redrawEbc: redrawEbc, redrawEbcAll: redrawEbcAll, ebcClick: ebcClick, ebcChange: ebcChange };
  };
})();
