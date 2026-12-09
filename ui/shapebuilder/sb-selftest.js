/* DeepCarve Shape Builder: self-tests of the assembly placement (sb-place.js), run under node by tools\check-build.ps1:
 *   node ui\shapebuilder\sb-selftest.js
 * Prints one line per problem and nothing when every case passes (the build check counts on that). Exit code 1 on a problem.
 * Round 14 (owner, 2026-12-08): dies on a base, sub-base under the base, typed left-right place and setback. */
'use strict';
const path = require('path');
require(path.join(__dirname, 'sb-place.js'));
const S = globalThis.SBPlace;
const bad = [];
const near = (a, b) => Math.abs(a - b) < 1e-6;
const check = (ok, what) => { if (!ok) bad.push(what); };
const pc = (l, w, h) => ({ dims: { length: l, width: w, height: h } });
const same = (o, want, what) => check(['x', 'y', 'z'].every(k => near(o[k], want[k])), what + ': got ' + JSON.stringify(o) + ', expected ' + JSON.stringify(want));

// no stack: exactly the root at the origin
{
  const r = pc(24, 6, 30), p = S.placeAll(r);
  check(JSON.stringify(p) === JSON.stringify({ main: { x: 0, y: 0, z: 0 } }), 'no stack: ' + JSON.stringify(p));
}
// one die on a base: centred, sitting on the base's top
{
  const r = pc(24, 6, 30); S.addPiece(r, 'base', pc(36, 14, 8)); const p = S.placeAll(r);
  check(r.place && r.place.on === 'p2', 'one die on a base: the die was not put on the new base');
  same(p.main, { x: 0, y: 8, z: 0 }, 'one die on a base');
  same(p.p2, { x: 0, y: 0, z: 0 }, 'the base on the ground');
}
// two and three dies: even gaps, centred as a group
{
  const r = pc(20, 6, 30); S.addPiece(r, 'base', pc(60, 14, 8)); S.addPiece(r, 'die', pc(20, 6, 30));
  let p = S.placeAll(r); const g2 = (60 - 40) / 3;
  same(p.main, { x: -30 + g2 + 10, y: 8, z: 0 }, 'two dies: the first');
  same(p.p3, { x: -30 + 2 * g2 + 30, y: 8, z: 0 }, 'two dies: the second');
  check(near(p.main.x + p.p3.x, 0), 'two dies are not centred as a group');
  S.addPiece(r, 'die', pc(10, 6, 30)); p = S.placeAll(r); const g3 = (60 - 50) / 4;
  check(near(p.main.x, -30 + g3 + 10), 'three dies: the first is at ' + p.main.x);
  check(near(p.p3.x, -30 + 2 * g3 + 20 + 10), 'three dies: the second is at ' + p.p3.x);
  check(near(p.p4.x, -30 + 3 * g3 + 40 + 5), 'three dies: the third is at ' + p.p4.x);
  check(!p.main.wide && !p.p4.wide, 'three dies that fit are marked too wide');
}
// dies wider than the base: touching, centred, marked
{
  const r = pc(30, 6, 30); S.addPiece(r, 'base', pc(40, 14, 8)); S.addPiece(r, 'die', pc(20, 6, 30));
  const p = S.placeAll(r);
  check(near(p.main.x, -25 + 15) && near(p.p3.x, -25 + 30 + 10), 'dies wider than the base: not touching and centred: ' + JSON.stringify(p));
  check(p.main.wide === true && p.p3.wide === true, 'dies wider than the base are not marked');
}
// typed left-right place and setback; no setback gives the support's z
{
  const r = pc(24, 6, 30); S.addPiece(r, 'base', pc(36, 14, 8));
  r.place.x = 4; r.place.setback = 2;
  let p = S.placeAll(r);
  same(p.main, { x: 4, y: 8, z: 7 - 2 - 3 }, 'typed x and setback');
  r.place.setback = null; p = S.placeAll(r);
  check(near(p.main.z, p.p2.z), 'no setback: z is not the support\'s');
}
// sub-base -> base -> die
{
  const r = pc(24, 6, 30); S.addPiece(r, 'base', pc(36, 14, 8)); S.addPiece(r, 'subbase', pc(44, 18, 6));
  const p = S.placeAll(r);
  check(r.stack[0].place.on === 'p3', 'a new sub-base does not go under the base');
  same(p.p3, { x: 0, y: 0, z: 0 }, 'the sub-base');
  same(p.p2, { x: 0, y: 6, z: 0 }, 'the base on the sub-base');
  same(p.main, { x: 0, y: 14, z: 0 }, 'the die on the base on the sub-base');
}
// a loop or a missing support falls back to the ground
{
  const r = pc(24, 6, 30); S.addPiece(r, 'base', pc(36, 14, 8)); S.addPiece(r, 'subbase', pc(44, 18, 6));
  r.stack[1].place.on = 'p2';               // the sub-base on the base that sits on it: a loop (and not allowed)
  let p = S.placeAll(r);
  same(p.p3, { x: 0, y: 0, z: 0 }, 'a loop: the sub-base');
  r.place.on = 'p9'; p = S.placeAll(r);
  // on the ground beside the sub-base (round 14 review: pieces on the ground stand side by side, not inside each other)
  check(near(p.main.y, 0) && near(p.main.z, 0), 'a missing support: not on the ground: ' + JSON.stringify(p.main));
  check(Math.abs(p.main.x - p.p3.x) >= (24 + 44) / 2 - 1e-6, 'a missing support: the die stands inside the sub-base: ' + JSON.stringify(p));
  // a loop the role rules alone would not catch (roles changed by hand)
  const q = pc(24, 6, 30); S.addPiece(q, 'base', pc(36, 14, 8)); S.addPiece(q, 'base', pc(36, 14, 8));
  q.stack[0].role = 'die'; q.stack[1].role = 'base'; q.stack[0].place.on = 'p3'; q.stack[1].place.on = 'p2'; q.stack[1].role = 'subbase';
  q.stack[0].role = 'base';                 // p2 base on p3 sub-base; p3 sub-base "on" p2: not allowed, so on the ground
  p = S.placeAll(q);
  check(isFinite(p.p2.y) && isFinite(p.p3.y) && near(p.p3.y, 0), 'a loop by hand: ' + JSON.stringify(p));
}
// pieces on the ground stand side by side (round 14 review): a die added with no base is beside the first, not inside it
{
  const r = pc(24, 6, 30); S.addPiece(r, 'die', pc(20, 6, 30)); const p = S.placeAll(r);
  check(near(p.main.y, 0) && near(p.p2.y, 0), 'two dies on the ground: not on the ground');
  check(near(p.p2.x - p.main.x, 12 + 10 + S.GROUND_GAP), 'two dies on the ground: not side by side: ' + JSON.stringify(p));
  check(near((p.main.x - 12) + (p.p2.x + 10), 0), 'two dies on the ground: not centred as a group: ' + JSON.stringify(p));
  r.stack[0].place.x = 40; const q = S.placeAll(r);
  check(near(q.p2.x, 40), 'a typed left-right offset on the ground: ' + JSON.stringify(q));
  // a second base on the ground beside the first
  const b = pc(24, 6, 30); S.addPiece(b, 'base', pc(36, 14, 8)); S.addPiece(b, 'base', pc(36, 14, 8)); const pb = S.placeAll(b);
  check(Math.abs(pb.p2.x - pb.p3.x) >= 36 - 1e-6, 'two bases on the ground overlap: ' + JSON.stringify(pb));
}
// a uid is never handed out again after an undo brought back an older nextUid (round 14 review)
{
  const r = pc(24, 6, 30); const was = JSON.stringify(r); S.addPiece(r, 'die', pc(20, 6, 30)); const high = r.nextUid;
  const back = JSON.parse(was);              // undo: the stone as it was, with no nextUid
  check(S.addPiece(back, 'base', pc(36, 14, 8), high) === 'p3', 'an undo let a uid be used again');
}
// export ids
{
  check(S.partId('main', 'main') === 'main' && S.partId('main', 'wingL') === 'wingL', 'the root\'s part ids changed');
  check(S.partId('p2', 'main') === 'p2' && S.partId('p2', 'wingL') === 'p2-wingL', 'added part ids: ' + S.partId('p2', 'main') + ', ' + S.partId('p2', 'wingL'));
  check(S.key('p2', 'main.front') === 'p2.front' && S.key('p2', 'main.a_x1') === 'p2.a_x1' && S.key('main', 'main.front') === 'main.front', 'face keys');
  check(S.key('p2', 'wingL.front~top') === 'p2-wingL.front~top', 'a wing part\'s key');
}
// removing the last added piece takes stack, place and nextUid off, so a single stone is saved as before
{
  const r = pc(24, 6, 30), before = JSON.stringify(r);
  const u = S.addPiece(r, 'base', pc(36, 14, 8)); const u2 = S.addPiece(r, 'die', pc(20, 6, 30));
  check(S.removePiece(r, u2) && r.stack.length === 1, 'removing a die');
  check(S.removePiece(r, u), 'removing the base');
  check(!('stack' in r) && !('place' in r) && !('nextUid' in r), 'the last piece removed: stack, place or nextUid is left');
  check(JSON.stringify(r) === before, 'the last piece removed: the saved piece is not as before');
  check(!S.removePiece(r, 'main'), 'the root can be removed');
  // a uid is never used again after a delete
  const r2 = pc(24, 6, 30); const a = S.addPiece(r2, 'base', pc(36, 14, 8)); S.addPiece(r2, 'die', pc(20, 6, 30)); S.removePiece(r2, 'p3');
  check(S.addPiece(r2, 'die', pc(20, 6, 30)) === 'p4' && a === 'p2', 'a uid was used twice');
}

// owner, 2026-12-08: the face designs on the builder's own 3D view use the 3D Proof's mapping (proof3d/p3-map.js), loaded by
// shapebuilder.html after three.js and before the builder; sb-corel.js puts them on (SBX.art3D), sb-app.js calls it after a 3D build
{
  const fs = require('fs'), ui = path.dirname(__dirname);
  const html = fs.readFileSync(path.join(ui, 'shapebuilder.html'), 'utf8');
  const at = n => html.indexOf('<script src="' + n + '"');
  check(at('proof3d/p3-map.js') > at('shapebuilder/vendor/three.min.js') && at('shapebuilder/vendor/three.min.js') >= 0 && at('proof3d/p3-map.js') < at('shapebuilder/sb-app.js'),
    'shapebuilder.html loads proof3d/p3-map.js after three.js and before sb-app.js');
  for (const m of html.matchAll(/<script src="([^"]+)"/g)) check(fs.existsSync(path.join(ui, m[1])), 'shapebuilder.html names a missing script: ' + m[1]);
  const M = require(path.join(ui, 'proof3d', 'p3-map.js'));
  check(['facetData', 'faceKey', 'keyInfo', 'dress'].every(k => typeof M[k] === 'function'), 'p3-map.js gives facetData, faceKey, keyInfo and dress');
  const corel = fs.readFileSync(path.join(__dirname, 'sb-corel.js'), 'utf8'), app = fs.readFileSync(path.join(__dirname, 'sb-app.js'), 'utf8');
  check(/window\.SBX = \{[^}]*\bart3D\b/.test(corel) && /SBX\.art3D\(\)/.test(app) && /get T3\(\)/.test(app) && /get VIEW\(\)/.test(app),
    'the 3D view puts the face designs on after each build (SBX.art3D, SBCore.T3 and VIEW)');
  check(/'faceArt'/.test(corel) && /window\.__p3/.test(corel), "faceArt is asked, never in the 3D Proof's hidden copy");
}

// ---- round 17 (owner, 2026-12-08): the builder itself, loaded in node with the page, three.js and the add-on stubbed out ----
// (sb-data, sb-place, sb-flatten and sb-3d are the real files; anything a browser or the add-on would give is a do-nothing stand-in)
function loadBuilder() {
  const fs = require('fs'), vm = require('vm');
  const stub = () => new Proxy(function () {}, {
    get: (t, k) => k === Symbol.toPrimitive ? (() => '') : k === 'then' ? undefined : k === Symbol.iterator ? function* () {} : stub(),
    apply: () => stub(), construct: () => stub() });
  const win = { console: { log() {}, info() {}, warn() {}, error() {} }, MutationObserver: function () { return stub(); }, ResizeObserver: function () { return stub(); },
    addEventListener() {}, matchMedia: () => stub(), getComputedStyle: () => stub(), setTimeout: () => 0, clearTimeout() {},
    requestAnimationFrame: f => { try { f(); } catch (e) { /* the page's own parts are stand-ins */ } },
    SBRules: { create: () => stub() }, SBHost: stub(), SBX: stub(), document: stub(), THREE: stub(), localStorage: stub(), navigator: stub() };
  win.window = win; win.globalThis = win;
  const ctx = vm.createContext(win);
  for (const f of ['sb-data.js', 'sb-place.js', 'sb-flatten.js', 'sb-3d.js']) vm.runInContext(fs.readFileSync(path.join(__dirname, f), 'utf8'), ctx, { filename: f });
  const real = win.SB; win.SB = new Proxy(real, { get: (t, k) => (k in t ? t[k] : stub()) });
  vm.runInContext(fs.readFileSync(path.join(__dirname, 'sb-app.js'), 'utf8'), ctx, { filename: 'sb-app.js' });
  return win.SBCore;
}
let B = null;
try { B = loadBuilder(); } catch (e) { check(false, 'the builder did not load in node: ' + e.message); }
if (B && B.LAST) {
  // 1. sizing: the typed Length is the widest point and the Height the tallest, whatever the sides (French Curve top, 28 x 24)
  const box = pts => { const xs = pts.map(p => p.x), ys = pts.map(p => p.y); return [Math.max(...xs) - Math.min(...xs), Math.max(...ys) - Math.min(...ys)]; };
  // review, owner 2026-12-08: amounts so big the joints would cross (20 each side) and a typed negative amount still keep 28
  for (const [side, amt] of [['taperOut', 20], ['convex', 20], ['taperIn', -4]]) {
    const P = B.newPiece('tablet'); P.top = 'top:french'; P.sym = true; P.leftType = P.rightType = 'side:' + side; P.leftAmt = P.rightAmt = amt;
    P.dims.length = 28; P.dims.height = 24; B.P = P; B.refresh(true);
    const [w] = box(B.LAST.parts[0].front.poly);
    check(Math.abs(w - 28) <= 0.01, `sizing: ${side} sides, amount ${amt}: the outline is ${w.toFixed(3)} wide, not 28`);
  }
  for (const side of ['taperOut', 'convex', 'concave', 'taperIn', 'straight']) for (const amt of [1, 4]) {
    const P = B.newPiece('tablet'); P.top = 'top:french'; P.sym = true; P.leftType = P.rightType = 'side:' + side; P.leftAmt = P.rightAmt = amt;
    P.dims.length = 28; P.dims.height = 24; B.P = P; B.refresh(true);
    const fr = B.LAST.parts[0].front, [w, hh] = box(fr.poly);
    check(Math.abs(w - 28) <= 0.01 && Math.abs(hh - 24) <= 0.01, `sizing: ${side} sides, amount ${amt}: the outline is ${w.toFixed(3)} x ${hh.toFixed(3)}, not 28 x 24`);
    if (side === 'taperOut' && amt === 4) {
      const bx = fr.pieces.filter(p => p.tag === 'bottom').flatMap(p => p.p).map(p => p.x);
      check(Math.abs(Math.max(...bx) - Math.min(...bx) - 20) <= 0.01, 'sizing: tapered out by 4 on 28: the bottom is not 20 wide');
    }
  }
  // 2. a project of three pieces (tablet on a base on a sub-base): every piece's faces, keys unique, each with its piece
  const R = B.newPiece('tablet'); B.P = R; B.refresh(true);
  const SBP = globalThis.SBPlace || require(path.join(__dirname, 'sb-place.js'));
  SBP.addPiece(B.ROOT, 'base', B.newPiece('base')); SBP.addPiece(B.ROOT, 'subbase', B.newPiece('base')); B.refresh(true);
  check(B.LAST.all.length === 3, 'project: three pieces are not built: ' + B.LAST.all.length);
  const all = B.facesSVGAll(), keys = all.facets.map(f => f.key);
  let per = 0; B.LAST.all.forEach(a => { per += B.facesSVG(a.e, a.parts, { part: 'x' }).facets.length; });
  check(new Set(keys).size === keys.length, 'project: two faces share a key: ' + keys.join(' '));
  check(all.facets.every(f => f.piece && f.pieceName && f.localKey), 'project: a face does not say its piece');
  check(all.facets.length === per && per > 0, `project: ${all.facets.length} faces, the pieces have ${per}`);
  check(B.projectName() === 'Tablet + Base + Sub-base', 'project name: ' + B.projectName());
  check(/<svg[\s\S]*Tablet[\s\S]*Base[\s\S]*Sub-base[\s\S]*<\/svg>$/.test(all.svg) && all.name === B.projectName(), 'project: the preview is not one sheet with a block per piece');
  // 3. the Engravable switch: a face switched off is not imported (either button), still in the 3D list, and saved with its piece
  const front = all.facets.find(f => f.piece === 'main' && f.localKey === 'main.front' && f.ok);
  check(!!front, 'engravable: the tablet front is not an engravable face');
  if (front) {
    B.ROOT.engraveOff = { 'main.front': true }; B.refresh(true);
    const ex = B.facesSVG(B.LAST.e, B.LAST.parts), f2 = ex.facets.find(f => f.key === 'main.front');
    check(f2 && f2.engraveOff && !f2.engrave, 'engravable: the switched-off face is not marked off');
    check(!B.importable(ex.facets, false).some(f => f.key === 'main.front') && !B.importable(ex.facets, true).some(f => f.key === 'main.front'),
      'engravable: a switched-off face is still in an import list');
    check(B.importable(ex.facets, true).some(f => f.key === 'p2.front'), 'engravable: the base front left the import list');
    const base = ex.facets.find(f => f.key === 'p2.front');
    check(base && !base.engraveOff, 'engravable: the switch of one piece reached another');
    const saved = JSON.parse(JSON.stringify(B.ROOT));
    B.loadAsset({ itemType: 'tablet', piece: saved, types: [] });
    check(B.ROOT.engraveOff && B.ROOT.engraveOff['main.front'] === true, 'engravable: the switch is not kept when the piece is saved and opened again');
    const back = B.facesSVG(B.LAST.e, B.LAST.parts).facets.find(f => f.key === 'main.front');
    check(back && back.engraveOff, 'engravable: the face is not off after opening the piece again');
  }
}
// owner, 2026-12-08: Export 3D on the builder's 3D view writes the 3D Proof's AR files (p3-export, p3-glb, p3-usdz loaded
// after p3-map), sends them in pieces ('chunk') and has the add-on save them ('export3d'); designs left off are said ('log')
{
  const fs = require('fs'), ui = path.dirname(__dirname);
  const html = fs.readFileSync(path.join(ui, 'shapebuilder.html'), 'utf8'), at = n => html.indexOf('<script src="' + n + '"');
  check(['proof3d/p3-export.js', 'proof3d/p3-glb.js', 'proof3d/p3-usdz.js'].every(n => at(n) > at('proof3d/p3-map.js') && at(n) < at('shapebuilder/sb-app.js')),
    'shapebuilder.html loads p3-export.js, p3-glb.js and p3-usdz.js after p3-map.js and before sb-app.js');
  check(/id="exp3d"/.test(html) && /id="art3dNote"/.test(html), 'shapebuilder.html has the Export 3D button and the 3D note line');
  const corel = fs.readFileSync(path.join(__dirname, 'sb-corel.js'), 'utf8');
  check(/'export3d'/.test(corel) && /'chunk'/.test(corel) && /call\('log'/.test(corel) && /engrave: !f\.engraveOff/.test(corel),
    "sb-corel.js sends chunk, export3d and log, and each face's engrave flag");
}

bad.forEach(b => console.log('sb-selftest: ' + b));
if (bad.length) process.exitCode = 1;
