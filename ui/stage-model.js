/* Stage tabs (owner, 2026-12-09): the page's rules, without the page. Loaded before stage-tabs.js and app.js in
   index.html (window.DCStageModel), and by ui/stage-selftest.js in node (module.exports). No DOM, no host messages.
   A stage tab lists the line items at one step of DeepCarve's production Kanban (Production\StageBridge.cs answers
   "stageList"), with the files of the tab's buckets (document types) of each order. */
(function (root) {
  "use strict";

  // the page's fixed tabs; a stage tab is "st:<id>" (its id in stage-tabs.json)
  var FIXED = ["orders", "files", "library", "tools"];
  var STAGE = "st:";

  function isStage(tab) { return typeof tab === "string" && tab.indexOf(STAGE) === 0; }
  function stageId(tab) { return isStage(tab) ? tab.slice(STAGE.length) : null; }
  function tabOf(id) { return STAGE + id; }

  // The tab to show for a remembered one: the Proofs and Plot tabs were removed (2026-12-09) and a stage tab that is no
  // longer in Settings is gone, so those open Orders; a stage tab still there (its id in ids) stays.
  function restoreTab(tab, ids) {
    if (isStage(tab)) return (ids || []).indexOf(stageId(tab)) >= 0 ? tab : "orders";
    return FIXED.indexOf(tab) >= 0 ? tab : "orders";
  }

  // What dropping a file on a line item does: no bucket, the one bucket (asked once to confirm), or a choice.
  function dropDecision(buckets) {
    var list = (buckets || []).map(function (b) { return typeof b === "string" ? b : b && b.name; }).filter(Boolean);
    if (!list.length) return { kind: "none" };
    if (list.length === 1) return { kind: "direct", bucket: list[0] };
    return { kind: "ask", buckets: list };
  }

  // the days of a row: "3 days at this step" (tooltip) and "3d" (the row)
  function daysText(row) {
    if (!row || row.days == null || isNaN(+row.days)) return { short: "", long: "" };
    var d = +row.days;
    return { short: d + "d", long: d + (d === 1 ? " day " : " days ") + (row.daysFrom || "") };
  }

  // One row of a stage tab, ready to draw: the line item, its second line, its files by bucket (in the tab's order),
  // and the buckets this order has none of. id and version are the stage entry's own (Next sends them back).
  function rowModel(row, buckets) {
    var r = row || {}, files = r.files || [];
    var byBucket = {};
    files.forEach(function (g) { if (g && g.bucket) byBucket[g.bucket.toLowerCase()] = g.files || []; });
    var missing = (r.missing || []).map(function (m) { return String(m).toLowerCase(); });
    var line2 = [r.color, r.type, r.org].filter(function (x) { return x && String(x).trim(); }).join(" · ");
    return {
      id: r.id, version: r.version == null ? null : r.version, lineItem: r.lineItem || "", order: r.order || "", family: r.family || "", line2: line2,
      blocked: !!r.blocked, days: daysText(r), docsError: r.docsError || "",
      buckets: (buckets || []).map(function (b) {
        var name = typeof b === "string" ? b : b.name, k = String(name || "").toLowerCase();
        return { bucket: name, files: byBucket[k] || [], missing: missing.indexOf(k) >= 0 };
      })
    };
  }

  // A short, stable key of a list answer: the page draws the rows again only when it changed (no flicker on each refresh).
  function listKey(res) {
    if (!res || !res.ok) return "x:" + (res && res.code) + ":" + (res && res.error);
    return JSON.stringify([res.step && res.step.id, res.canAdvance, (res.rows || []).map(function (r) {
      return [r.id, r.version, r.blocked, r.days, r.docsError || "", (r.files || []).map(function (g) {
        return [g.bucket, (g.files || []).map(function (f) { return f.id + "/" + (f.size || "") + "/" + (f.createdAt || ""); })];
      }), r.missing || []];
    })]);
  }

  // "updated 12 s ago"
  function ago(seconds) {
    var s = Math.max(0, Math.round(seconds || 0));
    if (s < 5) return "updated just now";
    if (s < 60) return "updated " + s + " s ago";
    var m = Math.floor(s / 60);
    if (m < 60) return "updated " + m + " min ago";
    return "updated " + Math.floor(m / 60) + " h ago";
  }

  // The plain message for an answer that lists nothing: { title, text, act, actLabel } (act: "signin", "retry",
  // "settings"); null when there are rows to show.
  function messageFor(res, ctx) {
    ctx = ctx || {};
    var site = (res && res.site) || ctx.site || "deepcarve.online";
    if (!res) return { title: "Reading the stage", text: "", act: null };
    if (!res.ok && res.code === "no-kanban" && res.server === "deepcarve")
      return { title: "No production Kanban on deepcarve.online yet", text: "Stage tabs need the production Kanban. For now it is on DeepCarve beta: choose \"DeepCarve beta\" under \"Production stages from\" in Settings > Stage tabs, then sign in to beta.", act: "settings", actLabel: "Stage tab settings" };
    if (res.ok) {
      if ((res.rows || []).length) return null;
      return { title: "Nothing at " + ((res.step && res.step.name) || ctx.stepName || "this step") + " right now", text: "Line items show here when they reach this step.", act: null };
    }
    switch (res.code) {
      case "signed-out":
        return { title: "Sign in to " + site, text: "The production stages come from " + site + ", which needs its own sign-in.", act: "signin", actLabel: "Sign in" };
      case "no-kanban":
        return { title: "No production Kanban here yet", text: res.error || "DeepCarve (deepcarve.online) does not have the production Kanban yet. Choose DeepCarve beta in Settings > Stage tabs.", act: "settings", actLabel: "Stage tab settings" };
      case "no-step":
        return { title: "Step not found", text: res.error || "This tab's step is not on " + site + ".", act: "settings", actLabel: "Stage tab settings" };
      case "no-tab":
        return { title: "This tab is not in Settings any more", text: res.error || "", act: "settings", actLabel: "Stage tab settings" };
      case "network":
      case "timeout":
        return { title: "Could not reach " + site, text: res.error || "Check the internet connection.", act: "retry", actLabel: "Retry" };
      default:
        return { title: "The stage could not be read", text: res.error || "", act: "retry", actLabel: "Retry" };
    }
  }

  // The Next button's confirm question. No step is named after "to": each line item follows its own workflow, so only
  // DeepCarve knows its next step (the step after this one on the Kanban may not be it).
  function nextQuestion(row, step, site) {
    var q = "Move " + (row && row.lineItem || "this line item") + " from " + (step && step.name || "this step") + " to its next step" + (site ? " on " + site : "") + "?";
    if (step && step.requireSignoff) q += "\n\nThis step needs a sign-off: if DeepCarve refuses to move it from here, move it on the Kanban in DeepCarve.";
    return q;
  }

  // What the page sends with Next (the host's "stageAdvance"): the server of the list shown, the tab, and the stage
  // entry's own id and version as listed (the host sends POST .../api/production/execution/{id}/next { version }).
  // Null when the list or the row cannot be moved from here.
  function advanceArgs(res, row, tabId) {
    if (!res || !res.ok || !res.canAdvance || !row || row.id == null || row.id === "") return null;
    return { server: res.server, tabId: tabId, lineItemId: row.id, version: row.version == null ? null : row.version };
  }

  var CONFLICT = "This item was changed by someone else. The list was refreshed; try again.";
  // What the page does with the host's answer to Next: { moved, text, warn, refresh, reload }. A conflict (the item was
  // changed by someone else) says so plainly; any other refusal shows the host's words (what DeepCarve said) and
  // points to the Kanban. The list is read again either way; "switched" reads the tabs again instead.
  function advanceOutcome(a, row) {
    var name = (a && a.lineItem) || (row && row.lineItem) || "The line item";
    if (a && a.ok) return { moved: true, text: name + " moved to its next step.", warn: false, refresh: true, reload: false };
    var code = a && a.code;
    if (code === "conflict") return { moved: false, text: CONFLICT, warn: true, refresh: true, reload: false };
    if (code === "switched") return { moved: false, text: a.error || "The stage tabs were switched to the other site in Settings. Nothing was done.", warn: true, refresh: false, reload: true };
    var text = (a && a.error) || name + " was not moved.";
    if (code === "refused" && !/Kanban/.test(text)) text += " Move it on the Kanban in DeepCarve.";
    return { moved: false, text: text, warn: true, refresh: true, reload: false };
  }

  // The question before a dropped file is uploaded: names the file, the bucket, the order and the site it goes to.
  function uploadQuestion(fileName, bucket, order, site) {
    return "Upload " + fileName + " to " + bucket + " for order " + order + (site ? " on " + site : "") + "?";
  }

  // The settings editor's rows after the server was switched: a step id belongs to the server it was chosen on, so on
  // the other server only the step name is kept (the tab finds its step there by name).
  function switchServer(rows, server) {
    (rows || []).forEach(function (t) {
      if (t && t.stepId && t.stepServer !== server) { t.stepId = null; t.stepServer = null; }
    });
    return rows;
  }

  // A file's size in plain words.
  function sizeText(bytes) {
    var b = +bytes; if (!b || b < 0) return "";
    if (b < 1024) return b + " B";
    if (b < 1024 * 1024) return Math.round(b / 1024) + " KB";
    return (Math.round(b / 104857.6) / 10) + " MB";
  }

  // The settings the page sends to setStageTabs, from the editor's rows (the host cleans them again).
  function settingsOut(server, refresh, rows) {
    return {
      version: 1, server: server === "beta" ? "beta" : "deepcarve",
      refreshSeconds: Math.max(15, Math.min(900, Math.round(+refresh || 60))),
      tabs: (rows || []).filter(function (t) { return t && String(t.name || "").trim(); }).map(function (t) {
        return { id: t.id || "", name: String(t.name).trim(), stepId: t.stepId || null, stepServer: t.stepId ? t.stepServer || null : null, stepName: t.stepName || null,
                 buckets: (t.buckets || []).map(function (b) { return typeof b === "string" ? { name: b } : { name: b.name, key: b.key || null }; }) };
      })
    };
  }

  var api = { FIXED: FIXED, isStage: isStage, stageId: stageId, tabOf: tabOf, restoreTab: restoreTab, dropDecision: dropDecision,
              daysText: daysText, rowModel: rowModel, listKey: listKey, ago: ago, messageFor: messageFor, nextQuestion: nextQuestion,
              sizeText: sizeText, settingsOut: settingsOut, uploadQuestion: uploadQuestion, switchServer: switchServer,
              advanceArgs: advanceArgs, advanceOutcome: advanceOutcome, CONFLICT: CONFLICT };
  if (typeof module === "object" && module.exports) module.exports = api;
  if (root) root.DCStageModel = api;
})(typeof window !== "undefined" ? window : null);
