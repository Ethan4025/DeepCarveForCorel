/* DeepCarve Orders page (ui/app.js): the two slot fillers of the order screens, moved out of app.js on 2026-12-07 with
   no change to what they do (tech debt F44):
     window.DeepCarveSlots.timeTracker     the order's design time card (Orders\OrderTimer.cs, through timer.*)
     window.DeepCarveSlots.infoBarPreview  the Info bar button on the proof screen (Proofs\ProofInfoBar.cs)
   Loaded before app.js (index.html). app.js calls DCOrders.slots(kit) once, where this code used to be, with the helpers
   it uses, and gets back ttAct (the card's buttons) and ttUpdate (a pushed { type: "timer" } update). COPY_FAILED is
   asked for when it is needed, because app.js sets it further down. */
(function () {
  "use strict";
  var NS = window.DCOrders = window.DCOrders || {};

  NS.slots = function (k) {
  var $ = k.$, el = k.el, closest = k.closest, send = k.send, helpEl = k.helpEl, fmtStamp = k.fmtStamp, copy = k.copy,
      COPY_FAILED = k.copyFailed, FILES = k.files, hasHost = k.hasHost;
  window.DeepCarveSlots = window.DeepCarveSlots || {};

  // ---- the order's design time (Orders\OrderTimer.cs, through timer.*; updates come as { type: "timer" }) ----
  // First design and Revisions are counted while work is done on the order's drawing; Added is time typed in with a note.
  var TT = { orderId: null, data: null, form: false, sent: null };
  var TT_WORD = { running: "Timing", waiting: "Waiting", paused: "Paused", idle: "Paused", away: "Paused", plot: "Not timed",
                  notActive: "Not timing", none: "Not timing", off: "Off" };
  function ttFmt(m) {
    m = Math.round(+m || 0); var neg = m < 0; m = Math.abs(m);
    var h = Math.floor(m / 60), r = m % 60;
    return (neg ? "-" : "") + (h ? h + " h " + (r < 10 ? "0" : "") + r + " min" : r + " min");
  }
  function ttCard() { var c = $("timeTrackerSlot"); return c && TT.orderId && c.getAttribute("data-order") === TT.orderId ? c : null; }
  function ttLoad(orderId) {
    send("timer.get", { orderId: orderId }).then(function (res) {
      if (orderId !== TT.orderId) return;
      TT.data = res && !res.error ? res : { error: (res && res.error) || "The design time could not be read." };
      ttDraw();
    });
  }
  function ttDraw() {
    var c = ttCard(); if (!c) return;
    var d = TT.data || {}, frag = document.createDocumentFragment();
    var head = el("div", "tt-head");
    head.appendChild(el("span", "tt-title", "Design time"));
    if (d.state) {
      var st = el("span", "status tt-state"), dot = el("span", "dot"); dot.setAttribute("data-tt-state", d.state);
      st.appendChild(dot); st.appendChild(document.createTextNode(TT_WORD[d.state] || "Timing"));
      st.title = d.stateText || ""; head.appendChild(st);
    }
    if (d.manyRevisions) {
      // many revised proofs: word + color, the limit is a setting (DeepCarve Settings > Proofs & time)
      var mr = el("span", "status tt-many"), mdot = el("span", "dot"); mdot.setAttribute("data-status", "Need to Revise");
      mr.appendChild(mdot); mr.appendChild(document.createTextNode(d.revisionCount + " revisions"));
      mr.title = "This order has had " + d.revisionCount + " revised proofs after the first one (flagged from " + (d.manyAt || 4) + ", set in DeepCarve Settings under Proofs & time).";
      head.appendChild(mr);
    }
    head.appendChild(helpEl("Counted only while work is done on this order's drawing: it starts after the first changes, not when the drawing opens, and pauses after " +
      (d.idleMinutes || 5) + " min with no work. Time before the first proof is First design; after it, Revisions, listed per proof round (revision 1 after the first proof, revision 2 after the second...). Plot work is not counted. Add time puts in time spent elsewhere, with a note. Send to DeepCarve puts the times on the order as a note.", "About design time"));
    frag.appendChild(head);
    if (d.error) { frag.appendChild(el("p", "note", d.error)); c.textContent = ""; c.appendChild(frag); c.hidden = false; return; }
    var t = d.text || {};
    var grid = el("div", "tt-grid");
    [["First design", t.firstDesign || ttFmt(d.firstDesignMin)], ["Revisions", t.revisions || ttFmt(d.revisionsMin)],
     ["Added", t.added || ttFmt(d.addedMin)], ["Total", t.total || ttFmt(d.totalMin)]].forEach(function (x, i) {
      var cell = el("div", "tt-cell" + (i === 3 ? " total" : ""));
      cell.appendChild(el("span", "tt-k", x[0])); cell.appendChild(el("span", "tt-v", x[1]));
      grid.appendChild(cell);
    });
    frag.appendChild(grid);
    // time per proof round, once there has been a proof
    var rounds = (d.rounds || []).filter(function (r) { return r.round !== 0; });
    if (rounds.length) {
      var rl = el("div", "tt-entries tt-rounds");
      rl.title = d.proofCount ? d.proofCount + (d.proofCount === 1 ? " proof" : " proofs") + " saved on this PC" : "";
      (d.rounds || []).forEach(function (r) {
        var row = el("div", "tt-entry");
        row.appendChild(el("span", "tt-v", r.text || ttFmt(r.min)));
        row.appendChild(el("span", "tt-en", r.label + (r.round > 0 && r.round === d.currentRound ? " (now)" : "")));
        rl.appendChild(row);
      });
      frag.appendChild(rl);
    }
    if (d.stateText && d.state !== "running") frag.appendChild(el("p", "note tt-why", d.stateText));

    var acts = el("div", "tt-acts");
    if (d.active && d.state !== "off") {
      var pr = el("button", "btn-sec small", d.state === "paused" ? "Resume" : "Pause");
      pr.setAttribute("data-tt", d.state === "paused" ? "resume" : "pause");
      pr.title = d.state === "paused" ? "Start timing this order again" : "Stop timing until you press Resume";
      acts.appendChild(pr);
    }
    var ad = el("button", "btn-sec small", "Add time"); ad.setAttribute("data-tt", "form");
    ad.title = "Add time spent away from the drawing (a call, a site visit), or minus minutes to correct. A note is needed.";
    acts.appendChild(ad);
    var sd = el("button", "btn-sec small", "Send to DeepCarve"); sd.setAttribute("data-tt", "send");
    sd.title = "Put the time on the order as a note in DeepCarve" + (d.sentAt ? " (last sent " + fmtStamp(d.sentAt) + ")" : "");
    acts.appendChild(sd);
    frag.appendChild(acts);

    if (TT.form) {
      var f = el("div", "tt-form");
      var mi = el("input"); mi.type = "number"; mi.step = "1"; mi.id = "ttMin"; mi.placeholder = "Minutes"; mi.className = "ts-input";
      mi.title = "Minutes to add. Minus minutes take time off.";
      var no = el("input"); no.type = "text"; no.id = "ttNote"; no.placeholder = "What was it for?"; no.maxLength = 500; no.className = "ts-input wide";
      var sv = el("button", "btn-sec small", "Add"); sv.setAttribute("data-tt", "add");
      var cn = el("button", "link", "Cancel"); cn.setAttribute("data-tt", "cancel");
      f.appendChild(mi); f.appendChild(no); f.appendChild(sv); f.appendChild(cn);
      frag.appendChild(f);
    }
    var note = el("p", "note tt-note"); note.id = "ttMsg"; note.hidden = !TT.msg; note.textContent = TT.msg || ""; frag.appendChild(note);
    if (TT.sent) {
      var cp = el("div", "tt-copy");
      cp.appendChild(el("span", "tt-copy-text", TT.sent));
      var cb = el("button", "btn-sec small", "Copy"); cb.setAttribute("data-tt", "copy"); cb.title = "Copy the note to paste it on the order in DeepCarve";
      cp.appendChild(cb); frag.appendChild(cp);
    }
    var list = (d.entries || []).slice(0, 6);
    if (list.length) {
      var ul = el("div", "tt-entries");
      list.forEach(function (e) {
        var r = el("div", "tt-entry");
        r.appendChild(el("span", "tt-v", (e.minutes > 0 ? "+" : "") + ttFmt(e.minutes)));
        r.appendChild(el("span", "tt-en", e.note || ""));
        r.title = fmtStamp(e.at) + (e.kind === "correction" ? " · correction" : "");
        ul.appendChild(r);
      });
      frag.appendChild(ul);
    }
    c.textContent = ""; c.appendChild(frag); c.hidden = false;
    if (TT.form) { var m = $("ttMin"); if (m && document.activeElement !== $("ttNote")) m.focus({ preventScroll: true }); }
  }
  function ttMsg(text) { TT.msg = text || ""; var n = $("ttMsg"); if (n) { n.textContent = TT.msg; n.hidden = !TT.msg; } }
  function ttAct(what) {
    var id = TT.orderId; if (!id) return;
    var take = function (res) {
      if (id !== TT.orderId) return;
      if (!res || res.error) { ttMsg((res && res.error) || "That did not work."); return; }
      if (res.orderId === id || res.firstDesignMin != null) TT.data = res; else ttLoad(id);
      ttDraw();
    };
    if (what === "pause" || what === "resume") { ttMsg(""); send("timer." + what, {}).then(function (res) { take(res); ttLoad(id); }); }
    else if (what === "form") { TT.form = !TT.form; ttMsg(""); ttDraw(); }
    else if (what === "cancel") { TT.form = false; ttMsg(""); ttDraw(); }
    else if (what === "add") {
      var m = Number(String(($("ttMin") || {}).value || "").replace(",", ".")), note = String(($("ttNote") || {}).value || "").trim();
      if (!isFinite(m) || m === 0) { ttMsg("Enter the minutes to add (minus minutes take time off)."); return; }
      if (!note) { ttMsg("Add a note that says what the time was for."); return; }
      send("timer.add", { orderId: id, minutes: m, note: note }).then(function (res) {
        if (res && !res.error) { TT.form = false; TT.msg = "Added " + ttFmt(m) + "."; }
        take(res);
      });
    } else if (what === "send") {
      ttMsg("Sending\u2026");
      send("timer.sendToDeepCarve", { orderId: id }).then(function (res) {
        if (id !== TT.orderId) return;
        if (res && res.ok) { TT.sent = null; ttMsg("Sent to DeepCarve as a note on the order."); ttLoad(id); return; }
        // not sent (signed out, or DeepCarve does not take notes from here yet): the text to paste by hand
        TT.sent = res && res.text || null;
        TT.msg = (res && (res.message || res.error)) || "The note could not be sent.";
        if (TT.sent && !/copy/i.test(TT.msg)) TT.msg += " Copy it and paste it in the order's notes in DeepCarve.";
        ttDraw();
      });
    } else if (what === "copy") { if (TT.sent) copy(TT.sent, closest(document.activeElement, "button"), function (ok) { if (id === TT.orderId) ttMsg(ok ? "Copied." : COPY_FAILED()); }); }
  }
  // the card on the order detail
  window.DeepCarveSlots.timeTracker = function (node, ctx) {
    var o = ctx && ctx.order; if (!o || FILES) return;
    if (TT.orderId !== o.orderId) { TT.orderId = o.orderId; TT.data = null; TT.form = false; TT.msg = ""; TT.sent = null; }
    node.setAttribute("data-order", o.orderId);
    node.appendChild(el("p", "note", "Reading the design time\u2026"));
    setTimeout(function () { if (TT.data) ttDraw(); ttLoad(o.orderId); }, 0);
  };
  // a pushed update (always about the order in front)
  function ttUpdate(p) {
    if (!p || !TT.orderId) return;
    if (p.orderId && p.orderId === TT.orderId) { TT.data = p; if (!TT.form) ttDraw(); }
    else if (TT.data && TT.data.active) ttLoad(TT.orderId);                // this order is no longer the one in front
  }

  // ---- the proof info bar preview (Proofs\ProofInfoBar.cs): beside Preview and Print on the proof screen ----
  window.DeepCarveSlots.infoBarPreview = function (node, ctx) {
    if (!hasHost || FILES || !ctx || !ctx.proof || ctx.proof.kind === "plot" || (ctx.proof.art && ctx.proof.art.fromFile)) return;
    var b = el("button", "btn-sec", "Info bar"); b.id = "pInfoBar"; b.type = "button";
    b.title = "Show or hide the proof's info bar around the artwork in CorelDRAW (order, family, pieces, granite, engraving types, version, designer)";
    b.addEventListener("click", function () {
      b.disabled = true;
      send("infoBar.preview", { orderId: ctx.proof.orderId }).then(function (res) {
        b.disabled = false;
        var n = $("pNote");
        var text = !res || res.error ? (res && res.error) || "The info bar could not be shown."
          : res.showing ? (res.note || (res.enabled === false ? "Shown in CorelDRAW. The info bar is off for saved proofs: turn it on in DeepCarve Settings > Proofs & time." : "Shown in CorelDRAW. Press Info bar again to hide it."))
          : "Info bar hidden.";
        b.setAttribute("aria-pressed", res && res.showing ? "true" : "false");
        n.textContent = text; n.hidden = false;
      });
    });
    node.appendChild(b);
  };

  return { ttAct: ttAct, ttUpdate: ttUpdate };
  };
})();
