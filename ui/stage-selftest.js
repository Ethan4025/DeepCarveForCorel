/* The self-test of the stage tabs' page rules (ui/stage-model.js). Run: node ui/stage-selftest.js
   Prints "Stage tabs page OK" and exits 0, or lists what failed and exits 1. Also checks that index.html has the stage
   section and no Proofs or Plot tab, and that app.js no longer draws the removed lists. */
"use strict";
var fs = require("fs"), path = require("path");
var M = require("./stage-model.js");
var fails = [];
function check(ok, what) { if (!ok) fails.push(what); }

// tabs
check(M.isStage("st:t-1") && !M.isStage("orders") && !M.isStage(null), "isStage");
check(M.stageId("st:t-1") === "t-1" && M.stageId("orders") === null && M.tabOf("t-9") === "st:t-9", "stage ids");
check(M.restoreTab("proofs", ["t-1"]) === "orders", "the Proofs tab opens Orders");
check(M.restoreTab("plot", ["t-1"]) === "orders", "the Plot tab opens Orders");
check(M.restoreTab("st:t-1", ["t-1"]) === "st:t-1", "a stage tab still there stays");
check(M.restoreTab("st:gone", ["t-1"]) === "orders", "a removed stage tab opens Orders");
check(M.restoreTab("files", []) === "files" && M.restoreTab("library", []) === "library" && M.restoreTab("x", []) === "orders", "fixed tabs");

// drop
check(M.dropDecision([]).kind === "none", "drop: no bucket");
var d1 = M.dropDecision([{ name: "Cut File" }]);
check(d1.kind === "direct" && d1.bucket === "Cut File", "drop: one bucket");
var d2 = M.dropDecision([{ name: "Cut File" }, "CAM File"]);
check(d2.kind === "ask" && d2.buckets.join("|") === "Cut File|CAM File", "drop: a choice");

// rows
var row = { id: "501", lineItem: "2189-26-0002-2", order: "2189-26-0002", family: "JONES", color: "Georgia Gray", type: "Upright 24 × 6 × 36 in", org: "Smith",
  blocked: true, days: 1, daysFrom: "at this step",
  files: [{ bucket: "cut file", files: [{ id: "f1", name: "a.dxf" }] }], missing: ["CAM File"] };
var m = M.rowModel(row, [{ name: "Cut File" }, { name: "CAM File" }, { name: "Etching" }]);
check(m.lineItem === "2189-26-0002-2" && m.blocked && m.line2 === "Georgia Gray · Upright 24 × 6 × 36 in · Smith", "row: lines");
check(m.buckets.length === 3 && m.buckets[0].files.length === 1 && !m.buckets[0].missing, "row: files by bucket, case ignored");
check(m.buckets[1].missing && m.buckets[1].files.length === 0 && !m.buckets[2].missing, "row: missing bucket");
check(m.days.short === "1d" && m.days.long === "1 day at this step", "row: days");
check(M.daysText({ days: 3, daysFrom: "since the last change" }).long === "3 days since the last change" && M.daysText({}).short === "", "days text");
check(M.rowModel({}, []).line2 === "" && M.rowModel(null, null).buckets.length === 0, "row: empty");

// list key changes only when the list does
var res = { ok: true, step: { id: "18" }, canAdvance: false, rows: [row] };
var k1 = M.listKey(res);
check(k1 === M.listKey(JSON.parse(JSON.stringify(res))), "list key: same list");
var res2 = JSON.parse(JSON.stringify(res)); res2.rows[0].files[0].files.push({ id: "f2" });
check(k1 !== M.listKey(res2), "list key: a new file");
check(M.listKey({ ok: false, code: "network" }) !== M.listKey({ ok: false, code: "signed-out" }), "list key: errors");

// messages
check(M.messageFor({ ok: true, rows: [row] }) === null, "message: rows");
var e = M.messageFor({ ok: true, rows: [], step: { name: "Plotting" } });
check(e.title === "Nothing at Plotting right now" && !e.act, "message: empty");
check(M.messageFor({ ok: false, code: "signed-out", site: "beta.deepcarve.online" }).act === "signin", "message: signed out");
var nk = M.messageFor({ ok: false, code: "no-kanban" });
check(nk.act === "settings" && /Choose DeepCarve beta in Settings > Stage tabs\./.test(nk.text), "message: no Kanban");
check(M.messageFor({ ok: false, code: "no-step" }).act === "settings", "message: step not found");
check(M.messageFor({ ok: false, code: "network" }).act === "retry", "message: network");
check(M.messageFor({ ok: false, code: "odd", error: "x" }).act === "retry", "message: other");

// Next question
var q = M.nextQuestion({ lineItem: "A-1" }, { name: "Plotting" }, "beta.deepcarve.online");
check(q === "Move A-1 from Plotting to its next step on beta.deepcarve.online?", "next question: names no step DeepCarve did not give");
check(/sign-off/.test(M.nextQuestion({ lineItem: "A-1" }, { name: "Etching", requireSignoff: true })), "next question: sign-off");
check(M.uploadQuestion("cut.dxf", "Cut File", "2188-26-0009", "beta.deepcarve.online") === "Upload cut.dxf to Cut File for order 2188-26-0009 on beta.deepcarve.online?", "upload question names the site");
var sw = M.switchServer([{ stepId: "18", stepServer: "beta", stepName: "Plotting" }, { stepId: "4", stepServer: "deepcarve", stepName: "Etching" }, { stepId: "7", stepName: "Old" }], "deepcarve");
check(sw[0].stepId === null && sw[0].stepName === "Plotting" && sw[1].stepId === "4" && sw[2].stepId === null, "switching server keeps step names, drops the other server's ids");
var nkp = M.messageFor({ ok: false, code: "no-kanban", server: "deepcarve" });
check(nkp.act === "settings" && /DeepCarve beta/.test(nkp.text), "message: no Kanban on DeepCarve points to beta");

// misc
check(M.ago(2) === "updated just now" && M.ago(30) === "updated 30 s ago" && M.ago(125) === "updated 2 min ago" && M.ago(7300) === "updated 2 h ago", "ago");
check(M.sizeText(500) === "500 B" && M.sizeText(2048) === "2 KB" && M.sizeText(5 * 1048576) === "5 MB" && M.sizeText(0) === "", "sizes");
var out = M.settingsOut("BETA?", 3, [{ id: "t-1", name: " Etching ", stepId: "25", stepServer: "beta", stepName: "Etching", buckets: ["Production Etching", { name: "CAM File", key: "cam" }] }, { name: "  " }]);
check(out.server === "deepcarve" && out.refreshSeconds === 15 && out.tabs.length === 1 && out.tabs[0].name === "Etching", "settings out: cleaned");
check(out.tabs[0].buckets[0].name === "Production Etching" && out.tabs[0].buckets[1].key === "cam", "settings out: buckets");
check(out.tabs[0].stepServer === "beta", "settings out: a step id goes with its server");
check(M.settingsOut("beta", 99999, []).server === "beta" && M.settingsOut("beta", 99999, []).refreshSeconds === 900, "settings out: beta, at most 900 s");

// the page
var html = fs.readFileSync(path.join(__dirname, "index.html"), "utf8");
var app = fs.readFileSync(path.join(__dirname, "app.js"), "utf8");
check(!/data-tab="proofs"/.test(html) && !/data-tab="plot"/.test(html), "page: no Proofs or Plot tab");
check(!/id="mod-proofs"/.test(html) && !/id="mod-plot"/.test(html), "page: no Proofs or Plot section");
check(/id="mod-stage"/.test(html) && /id="stList"/.test(html) && /id="stSet"/.test(html) && /data-sec="stagetabs"/.test(html), "page: stage section and settings");
var iModel = html.indexOf('src="stage-model.js"'), iTabs = html.indexOf('src="stage-tabs.js"'), iApp = html.indexOf('src="app.js"');
check(iModel > 0 && iModel < iTabs && iTabs < iApp, "page: scripts in order");
check(!/renderProofList|renderPlotList|proofList|plotList/.test(app), "app.js: the removed lists are gone");
["stName", "stStep", "stServer", "stAgo", "stRefresh", "stChips", "stMsg", "stEmpty", "stList", "stSet"].forEach(function (id) {
  check(html.indexOf('id="' + id + '"') >= 0, "page: #" + id);
});

if (fails.length) { console.log("Stage tabs page FAILED:\n  " + fails.join("\n  ")); process.exit(1); }
console.log("Stage tabs page OK");
