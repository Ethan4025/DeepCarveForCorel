/* DeepCarve Settings docker: Virtual Display (owner, 2026-12-12: Add to Display in the 3D Proof sends a monument to the
   shop's Virtual Display library; the add-on signs in with a SHOP KEY the shop makes in its Virtual Display account and
   pastes here once). Its own tab, before Updates. Loaded before settings.js (settings.html); settings.js calls
   DCSettings.display(kit) once and draws { special: "displayKey" } with rows(ctx).
   Host (Docker\SettingsDocker.cs, Proof3D\DisplayLibrary.cs):
     display.key {} -> { set, hint ("dcd_ab12cd34…": the start of the key, as the Virtual Display lists its keys), site }
     display.setKey { key } -> the same, or { error } (not a key)
     display.clearKey {} -> the same
     display.testKey {} -> { ok, count, message } or { error } (GET /api/library with the saved key; also right after Save key)
   The key is typed into a password box and sent once; it is never shown again, only its start. */
(function () {
  "use strict";
  var NS = window.DCSettings = window.DCSettings || {};
  var FIND = " virtual display key shop key add to display library monument yard showroom sign in token";

  NS.display = function (k) {
    var el = k.el, btn = k.btn, send = k.send, baseRow = k.baseRow, nameEl = k.nameEl;
    var ST = null, note = "", bad = false, busy = false;

    function ask() {
      send("display.key", {}).then(function (r) {
        if (r && !r.error) { ST = r; redraw(); }
      });
    }

    function fill(box) {
      box.textContent = "";
      var st = ST || { set: false };
      var line = el("p", "sd-note", st.set
        ? "A key is saved on this PC (" + (st.hint || "dcd_…") + "). Add to Display in the 3D Proof sends monuments to your library" + (st.site ? " on " + st.site : "") + "."
        : "No key yet. In your Virtual Display account, open My details > DeepCarve for CorelDRAW > Make a key, copy the key, and paste it here.");
      line.id = "dspState";
      box.appendChild(line);
      // a build with no Virtual Display (pinned to its own hosts): only the words
      if (st.off) { line.textContent = st.offWords || "Add to Display is part of the full DeepCarve."; return; }
      var acts = el("div", "sd-acts");
      var input = el("input", "sd-in wide");
      input.type = "password"; input.id = "dspKey"; input.autocomplete = "off"; input.spellcheck = false;
      input.placeholder = st.set ? "Paste a new key to replace it" : "Paste your Virtual Display key (dcd_...)";
      input.setAttribute("aria-label", "Virtual Display key");
      input.style.flex = "1 1 14em"; input.style.minWidth = "10em";
      acts.appendChild(input);
      var save = btn("btn-navy inline", busy ? "Saving..." : "Save key", { id: "dspSave", title: "Keep this key on this PC, encrypted for your Windows sign-in" });
      save.disabled = busy;
      acts.appendChild(save);
      if (st.set) {
        var tk = btn("btn-sec small", busy ? "Testing..." : "Test key", { id: "dspTest", title: "Ask the Virtual Display whether this key works" });
        tk.disabled = busy;
        acts.appendChild(tk);
        var rm = btn("btn-sec small", "Remove key", { id: "dspClear", title: "Forget the key on this PC (it still works elsewhere until you remove it in your Virtual Display account, My details)" });
        rm.disabled = busy;
        acts.appendChild(rm);
      }
      box.appendChild(acts);
      if (note) box.appendChild(el("p", "sd-note" + (bad ? " bad" : ""), note));

      function saveNow() {
        var v = String(input.value || "").trim();
        if (!v) { note = "Paste the key first."; bad = true; redraw(); return; }
        busy = true; note = ""; redraw();
        send("display.setKey", { key: v }).then(function (r) {
          busy = false;
          if (!r || r.error) { note = (r && r.error) || "The key could not be saved."; bad = true; }
          else { ST = r; note = "Key saved."; bad = false; test(); return; }
          redraw();
        });
      }
      if (st.set) tk.addEventListener("click", test);
      save.addEventListener("click", saveNow);
      input.addEventListener("keydown", function (e) { if (e.key === "Enter") { e.preventDefault(); saveNow(); } });
      if (st.set) rm.addEventListener("click", function () {
        if (!window.confirm("Remove the Virtual Display key from this PC?\n\nAdd to Display stops working here until a key is pasted again.")) return;
        busy = true; note = ""; redraw();
        send("display.clearKey", {}).then(function (r) {
          busy = false;
          if (!r || r.error) { note = (r && r.error) || "The key could not be removed."; bad = true; }
          else { ST = r; note = "Key removed."; bad = false; }
          redraw();
        });
      });
    }

    // GET /api/library with the saved key (display.testKey): good, or the Display's own words
    function test() {
      busy = true; redraw();
      send("display.testKey", {}).then(function (r) {
        busy = false;
        if (!r || r.error) { note = (r && r.error) || "The key could not be tested."; bad = true; }
        else { note = (note === "Key saved." ? "Key saved. " : "") + (r.message || "The key works."); bad = false; }
        redraw();
      });
    }

    function redraw() { var box = document.getElementById("dspBox"); if (box) fill(box); }

    function rows(ctx) {
      var r = baseRow(ctx, null, "block", "key paste save remove" + FIND);
      r.appendChild(nameEl("Virtual Display key", null,
        "Add to Display (in the 3D Proof) sends a monument to your Virtual Display library, where you place it later in Edit yard > Add monument > From my library. "
        + "DeepCarve signs in with a key you make in your Virtual Display account (My details > DeepCarve for CorelDRAW > Make a key). It is kept on this PC only, encrypted for your Windows sign-in, and never shared with the shop's other settings.", ctx, null));
      var box = el("div"); box.id = "dspBox"; box.style.flexBasis = "100%";
      fill(box);
      r.appendChild(box);
      ask();
      return [r];
    }

    return { rows: rows };
  };
})();
