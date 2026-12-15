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
  // owner, 2026-12-09: the face designs carved in (p3-carve.js, read by p3-map.js dress)
  check(at('proof3d/p3-carve.js') > 0 && at('proof3d/p3-carve.js') < at('proof3d/p3-map.js'), 'shapebuilder.html loads proof3d/p3-carve.js before p3-map.js');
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
// (owner, 2026-12-09: the harness is sb-nodekit.js, shared with toolsexport3d-sample.js)
const kit = require('./sb-nodekit.js');
function loadBuilder() { return kit.loadBuilder().C; }
let B = null;
try { B = loadBuilder(); } catch (e) { check(false, 'the builder did not load in node: ' + e.message); }
if (B && B.LAST) {
  // Phase 1 (owner, 2026-12-12): the editor's dimension frame turns the 0..1 node box into real inches, so points and the
  // box size can be typed. The stored shape is unchanged; this is only how the editor shows and reads sizes.
  {
    const F = B.edFrame;
    let fr = F('edge', { w: 2, h: 2 }, null);
    check(fr.abs === true && fr.w === 2 && fr.h === 2, 'edFrame: a 2x2 edge box is not 2 x 2 inches');
    fr = F('edge', { w: 2, h: 3 }, null);
    check(Math.abs(1 * fr.w - 2) < 1e-9 && Math.abs(0.5 * fr.h - 1.5) < 1e-9, 'edFrame: a point at (1, 0.5) on a 2x3 edge is not 2" across, 1.5" down');
    // the Bevel Front: w is the set-in typed, h is a rule resolved against the preview height
    fr = F('edge', { w: 2, h: { from: 'height', minus: 1.5, label: 'Nosing' } }, { w: 3, h: 8 });
    check(fr.abs === true && fr.w === 2 && fr.yRule === true && Math.abs(fr.h - 6.5) < 1e-9, 'edFrame: a ruled nosing does not resolve to height - 1.5 at the preview (6.5)');
    // a relative kind (top) is dimensioned against the editor preview size, not the type
    fr = F('top', null, { w: 36, h: 8 });
    check(fr.abs === false && fr.w === 36 && fr.h === 8, 'edFrame: a top is not dimensioned against its preview size');
    // typing an inch and reading it back is a round trip: inch / frame.w = the normalized x
    check(Math.abs((3 / F('edge', { w: 6, h: 6 }, null).w) - 0.5) < 1e-9, 'edFrame: 3" on a 6" box is not the halfway point');
    // a custom edge saved from the editor keeps the box size (def) it was given
    const t = B.decodeType(B.encodeType({ kind: 'edge', name: 'Test Bevel', def: { w: 2.5, h: 1.75 }, nodes: [{ x: 1, y: 0 }, { x: 0, y: 1 }] }));
    check(t && t.def && Math.abs(t.def.w - 2.5) < 1e-9 && Math.abs(t.def.h - 1.75) < 1e-9, 'edge type: a typed box size (def) does not survive encode/decode');
  }
  // Phase 2 (owner, 2026-12-12): the "Start from" gallery offers the node-editable shapes of a kind to seed a new drawing
  {
    const te = B.edTemplates;
    const edges = te('edge'), ids = edges.map(t => t.id);
    check(edges.length > 3 && edges.every(t => t.kind === 'edge' && t.nodes && t.nodes.length > 1), 'edTemplates(edge): not all are node-editable edges');
    check(ids.includes('edge:bevel') && ids.includes('edge:bevelfront'), 'edTemplates(edge): missing the built-in bevels');
    const tops = te('top');
    check(tops.some(t => t.id === 'top:serp') && tops.every(t => t.kind === 'top'), 'edTemplates(top): missing serp or wrong kind');
    // a gen-only end profile (no nodes) is not offered as a node template
    check(te('profile').every(t => t.nodes && t.nodes.length > 1), 'edTemplates(profile): a gen-only profile leaked in');
  }
  // owner, 2026-12-12 ("make the tops easy to edit to create an apex, ridge, mountain"): one-click top slope styles.
  // Apex/Ridge/Mountain all use Peak; the front outline is what differs. Flat/Peak/Round/Slant set the side profile.
  {
    const ED = B.ED, was = [ED.kind, ED.nodes, ED.crown, ED.other, ED.prof, ED.open, ED.slot, ED.sel];
    ED.kind = 'top'; ED.slot = null; ED.open = true; ED.sel = -1;
    ED.nodes = B.clone(B.typeOf('top:apex', 'top').nodes); B.edLoadTop(null); ED.prof = 'front'; ED.crown = false; ED.other = null;
    B.edSetSlope('peak');
    check(ED.crown === true && B.edSlopeStyle() === 'peak' && B.edSide() && B.edSide().length === 3, 'top slope: Peak did not set a sharp crown');
    B.edSetSlope('round');
    check(B.edSlopeStyle() === 'round' && ED.crown === true && B.edSide(), 'top slope: Round did not round the crown');
    B.edSetSlope('slant');
    check(B.edSlopeStyle() === 'slant' && ED.crown === true && B.edSide(), 'top slope: Slant did not set a back-to-front slope');
    B.edSetSlope('flat');
    check(ED.crown === false && B.edSlopeStyle() === 'flat' && B.edSide() === null, 'top slope: Flat did not turn the crown off');
    [ED.kind, ED.nodes, ED.crown, ED.other, ED.prof, ED.open, ED.slot, ED.sel] = was;
  }
  // owner, 2026-12-10: the edge, border and model builder, step 1
  {
    // the Bevel Front on a base: set 2" in on top, down the front to a 1.5" nosing; both can be typed
    const P = B.newPiece('base'); P.dims.length = 48; P.dims.width = 14; P.dims.height = 8;
    P.edges = { 'main.front~top': { type: 'edge:bevelfront', size: '', finish: 'polished' } }; B.P = P; B.refresh(true);
    const pc = tag => B.LAST.parts[0].prof.pieces.find(p => p.tag === tag), near = (p, x, y) => Math.abs(p.x - x) < 1e-6 && Math.abs(p.y - y) < 1e-6;
    let bv = pc('e_front~top'), fr = pc('front');
    check(bv && near(bv.p[0], 2, 8) && near(bv.p[bv.p.length - 1], 0, 1.5), 'bevel front: not from 2" in on top to a 1.5" nosing');
    check(fr && near(fr.p[0], 0, 1.5) && near(fr.p[fr.p.length - 1], 0, 0), 'bevel front: the nosing is not the 1.5" left of the front');
    P.edges['main.front~top'].size = '3'; P.edges['main.front~top'].minus = 2; P.dims.height = 10; B.refresh(true);
    bv = pc('e_front~top');
    check(bv && near(bv.p[0], 3, 10) && near(bv.p[bv.p.length - 1], 0, 2), 'bevel front: a typed set-in of 3 and nosing of 2 on a 10" base are not kept');
    // a plain bevel is as before
    P.edges['main.front~top'] = { type: 'edge:bevel', size: '2', finish: 'polished' }; B.refresh(true); bv = pc('e_front~top');
    check(bv && near(bv.p[0], 2, 10) && near(bv.p[bv.p.length - 1], 0, 8), 'bevel: a 2" bevel is no longer 2 x 2');
    // ridge and apex tops: the front stops at the shoulder, the top rises to the Height, and its line shows from the front
    for (const top of ['top:ridge', 'top:apex']) {
      const T = B.newPiece('tablet'); T.top = top; T.rise = 4; T.dims.length = 36; T.dims.height = 24; B.P = T; B.refresh(true);
      const fo = B.LAST.parts[0].front, ys = fo.poly.map(p => p.y), cr = fo.crown;
      check(Math.abs(Math.max(...ys) - 20) < 1e-6, top + ': the front face does not stop at the shoulder (20)');
      check(cr && cr.R === 4 && cr.sil[0].s === 0 && Math.max(...cr.sil.map(q => q.s)) === 1, top + ': no crown over the top');
      const zl = (fo.zlines || []).flat(); check(zl.length && Math.abs(Math.max(...zl.map(p => p.y)) - 24) < 1e-6, top + ': its line does not reach the Height (24)');
      check((top === 'top:apex') === (cr && cr.sil.filter(q => q.s === 1).length === 1), top + ': an apex has one high point, a ridge a run of them');
    }
    // owner, 2026-12-10 ("the new tops are not exporting their faces and is not then allowing engraving"): the top used to be
    // laid flat as the level strip at the shoulder, a face the stone does not have. Each slope and each end of a ridge or apex
    // top is its own face now, at its true size, under its own key; they take the Top's finish and the Top's engraving rules
    {
      const M = require(path.join(path.dirname(__dirname), 'proof3d', 'p3-map.js')), near = (a, b) => Math.abs(a - b) < 1e-6;
      const area = pl => Math.abs(pl.reduce((t, p, i) => { const q = pl[(i + 1) % pl.length]; return t + p.x * q.y - q.x * p.y; }, 0)) / 2;
      const faces = set => { const T = B.newPiece('tablet'); T.rise = 4; T.dims.length = 36; T.dims.height = 24; T.dims.width = 8; set(T); B.P = T; B.refresh(true); return B.facesSVG(B.LAST.e, B.LAST.parts).facets; };
      const sig = fs => fs.map(f => [f.key, f.name, f.w, f.h, f.ok, f.engrave, f.finish, f.items.map(o => o.sh.poly.map(p => p.x.toFixed(4) + ',' + p.y.toFixed(4)).join(' ')).join('|')].join(';')).join('#');
      // a level top is as it was: one Top strip, six faces
      const flat = faces(T => { T.top = 'top:flat'; });
      check(flat.map(f => f.key).join() === 'main.front,main.back,main.bottom,main.right,main.top,main.left' && near(flat[4].w, 36) && near(flat[4].h, 8), 'a level-top tablet no longer has its six faces: ' + flat.map(f => f.key + ' ' + f.w + 'x' + f.h).join());
      const flatPol = faces(T => { T.top = 'top:flat'; T.faces = { 'main.top': { finish: 'polished', billing: 'finishing' } }; });
      const SL = Math.hypot(4, 4);                                   // up the slope: the rise (4) and half the 8" width
      for (const [top, runIn] of [['top:ridge', 7.2], ['top:apex', 18]]) {
        const fs = faces(T => { T.top = top; }), by = k => fs.find(f => f.key === 'main.' + k);
        check(fs.map(f => f.key).join() === 'main.front,main.back,main.bottom,main.right,main.t_front,main.t_back,main.t_left,main.t_right,main.left', top + ': its faces are ' + fs.map(f => f.key).join());
        if (!['t_front', 't_back', 't_left', 't_right'].every(by)) continue;
        check(new Set(fs.map(f => f.id)).size === fs.length && new Set(fs.map(f => f.fileName)).size === fs.length, top + ': two faces share a page id or a file name');
        // the front and the back: the rectangle up to the shoulder, engraved as on any tablet
        for (const k of ['front', 'back']) { const f = by(k), g = flat.find(x => x.key === 'main.' + k); check(f && near(f.w, 36) && near(f.h, 20) && f.ok === g.ok && f.engrave === g.engrave && f.engraveOff === g.engraveOff && f.finish === g.finish, top + ': the ' + k + ' is not the face up to the shoulder, engraved as on a level-top tablet'); }
        check(/data-face="Top Front Slope"/.test(by('t_front').file) && by('t_front').name === 'Top Front Slope' && by('t_back').name === 'Top Back Slope' && by('t_left').name === 'Top Left Slope' && by('t_right').name === 'Top Right Slope', top + ': the slopes are not named');
        // true size: a slope is as tall as it is long up the slope (5.66"), not as it looks from the front (4")
        for (const k of ['t_front', 't_back']) {
          const f = by(k); check(f && f.shapes.length === 1 && near(f.w, 36) && near(f.h, SL), top + ': the ' + f.name + ' is ' + f.w + ' x ' + f.h + ', not 36 x ' + SL.toFixed(2));
          check(near(area(f.items[0].sh.poly), (36 + (36 - 2 * runIn)) / 2 * SL), top + ': the ' + f.name + ' is not its true shape (area ' + area(f.items[0].sh.poly) + ')');
        }
        // each end: as wide as the stone, as tall as the hip is long; its point over the ridge
        for (const k of ['t_left', 't_right']) {
          const f = by(k), hl = Math.hypot(runIn, 4), pl = f.items[0].sh.poly, tip = pl.find(p => near(p.y, hl));
          check(f.shapes.length === 1 && near(f.w, 8) && near(f.h, hl) && near(area(pl), 8 * hl / 2), top + ': the ' + f.name + ' is ' + f.w + ' x ' + f.h + ', not 8 x ' + hl.toFixed(2));
          check(tip && near(tip.x, 4) && pl.filter(p => near(p.y, 0)).length === 2, top + ': the ' + f.name + ' does not stand on its low edge with its point up');
        }
        // where a point of a face page is on the stone (the 3D Proof's own mapping): on the slope, and lengths are kept
        for (const k of ['t_front', 't_back', 't_left', 't_right']) {
          const f = by(k), fd = M.facetData(f), pl = f.items[0].sh.poly, W3 = pl.map(p => M.pointOnStone(fd, p.x, p.y));
          check(fd.items.every(o => o.kind !== 'none') && W3.every(w => w && w[1] > 20 - 1e-6 && w[1] < 24 + 1e-6 && Math.abs(w[0]) < 18 + 1e-6 && Math.abs(w[2]) < 4 + 1e-6), top + ': the ' + f.name + ' cannot carry a design on the stone');
          let worst = 0; pl.forEach((p, i) => pl.forEach((q, j) => { if (j > i && W3[i] && W3[j]) worst = Math.max(worst, Math.abs(Math.hypot(p.x - q.x, p.y - q.y) - Math.hypot(W3[i][0] - W3[j][0], W3[i][1] - W3[j][1], W3[i][2] - W3[j][2]))); }));
          check(worst < 1e-6, top + ': the ' + f.name + ' is not laid flat at true size (off by ' + worst + ')');
        }
        // seen from outside: the front slope's left is the stone's left, the back slope's left is the stone's right; both ridge up
        const pf = M.pointOnStone(M.facetData(by('t_front')), 0, 0), pb = M.pointOnStone(M.facetData(by('t_back')), 0, 0), pr = M.pointOnStone(M.facetData(by('t_front')), 18, SL);
        check(pf && near(pf[0], -18) && near(pf[1], 20) && near(pf[2], 4) && pb && near(pb[0], 18) && near(pb[2], -4) && pr && near(pr[1], 24) && near(pr[2], 0), top + ': the slopes are not laid out as seen from outside');
        // one finish for the whole top: Rock Pitch (the standard) locks every slope, a polished top can be engraved as a level polished top can
        check(['t_front', 't_back', 't_left', 't_right'].every(k => by(k).finish === 'rock' && by(k).ok === false && /Rock Pitch/.test(by(k).why)), top + ': a Rock Pitch top is not locked on every slope');
        const pol = faces(T => { T.top = top; T.faces = { 'main.top': { finish: 'polished', billing: 'finishing' } }; }), want = flatPol.find(f => f.key === 'main.top');
        check(pol.filter(f => /\.t_/.test(f.key)).length === 4 && pol.filter(f => /\.t_/.test(f.key)).every(f => f.finish === 'polished' && f.look === 'polished' && f.ok === want.ok && f.why === want.why), top + ': a polished top is not engraved as a level polished top is');
        // a slope checked under Engravable gets its page: the choice is kept under the slope's own key
        const T2 = B.P; B.setFaceOff(T2, 'main.t_front', false, false); B.refresh(true);
        const on = B.facesSVG(B.LAST.e, B.LAST.parts).facets.find(f => f.key === 'main.t_front');
        check(on && on.engraveOff === false && on.engrave === on.ok && Object.keys(B.P.faces).every(k => !/\.t_/.test(k)), top + ': a slope cannot be checked for engraving, or it got a finish of its own');
        // the CorelDRAW drawing: the stone to its full Height with the top on it, the line where the top meets the front
        const fr = B.exportDesign().parts[0].front, ln = fr.bands.find(b => b.kind === 'band' && b.key === 'main.top');
        check(near(fr.width, 36) && near(fr.height, 24), top + ': CorelDRAW is sent a stone ' + fr.width + ' x ' + fr.height + ', not 36 x 24');
        check(ln && ln.w === 0 && JSON.stringify(ln.inner) === '[[0,20],[36,20]]', top + ': CorelDRAW is not sent the line where the top meets the front');
        const o = B.LAST.parts[0].front; check(near(Math.max(...o.crown.whole.map(p => p.y)), 24) && near(Math.max(...o.poly.map(p => p.y)), 20) && near(area(o.crown.whole), 36 * 20 + area(o.crown.poly)), top + ': the outline seen from the front is not the front face with the top on it');
      }
      // the same stone twice gives the same faces
      check(sig(faces(T => { T.top = 'top:ridge'; })) === sig(faces(T => { T.top = 'top:ridge'; })), 'ridge top: the same stone is laid flat differently the second time');
      // an edge between the front and the top: the front slope starts behind it, so it is shorter; the ends follow
      {
        const fs = faces(T => { T.top = 'top:ridge'; T.edges = { 'main.front~top': { type: 'edge:bevel', size: '1', finish: 'polished' } }; }), by = k => fs.find(f => f.key === 'main.' + k);
        check(by('e_front~top') && near(by('t_front').h, Math.hypot(4, 3)) && near(by('t_back').h, SL) && near(by('t_left').w, 7) && near(by('t_right').w, 7), 'ridge top with a bevel: the slopes do not start at the edge');
      }
      // with wings the top sits on the middle part (it was put on a wing); the wings' own level tops stay the Top
      {
        const fs = faces(T => { T.top = 'top:ridge'; T.wings.on = true; }), by = k => fs.find(f => f.key === 'main.' + k), cr = B.LAST.parts[0].front.crown;
        check(cr && near(cr.xa, 8) && near(cr.xb, 28) && near(cr.y0, 20), 'ridge top with wings: the top is not on the middle part: ' + JSON.stringify(cr && [cr.xa, cr.xb, cr.y0]));
        check(by('t_front') && near(by('t_front').w, 20) && near(by('t_front').h, SL) && by('top') && by('top').shapes.length === 2, 'ridge top with wings: the faces are ' + fs.map(f => f.key + ' ' + f.w + 'x' + f.h).join());
      }
      // a custom top with a curved line (many points), and one that does not come down to the shoulder: nothing throws, every
      // face is laid flat, a slope is still one flat face
      {
        const N2 = (x, y, hi, ho) => ({ x, y, s: false, hi: hi ? { dx: hi[0], dy: hi[1] } : null, ho: ho ? { dx: ho[0], dy: ho[1] } : null });
        const types = [{ id: 'job:t-curve', kind: 'top', name: 'Curved crown', crown: true, nodes: [N2(0, 0, null, [0.2, 0.6]), N2(0.5, 1, [-0.2, 0], [0.2, 0]), N2(1, 0, [-0.2, 0.6], null)] },
          { id: 'job:t-gable', kind: 'top', name: 'Gable crown', crown: true, nodes: [N2(0, 0.5), N2(0.3, 1), N2(1, 1)] }];
        for (const t of types) {
          let fs = null, err = '';
          try { B.loadAsset({ itemType: 'tablet', piece: { top: t.id, rise: 4, dims: { length: 36, width: 8, height: 24 } }, types: [t] }); B.refresh(true); fs = B.facesSVG(B.LAST.e, B.LAST.parts).facets; } catch (e) { err = e.message; }
          check(fs && !err, t.name + ': the faces could not be made: ' + err);
          if (!fs) continue;
          const by = k => fs.find(f => f.key === 'main.' + k), cr = B.LAST.parts[0].front.crown;
          check(cr && ['t_front', 't_back', 't_left', 't_right'].every(k => by(k) && by(k).w > 0.5 && by(k).h > 0.5 && by(k).items.every(o => o.sh.poly.length >= 3 && o.sh.poly.every(p => isFinite(p.x) && isFinite(p.y)))), t.name + ': not every slope and end is laid flat: ' + fs.map(f => f.key).join());
          check(by('t_front').shapes.length === 1 && near(by('t_front').w, 36) && near(by('t_front').h, SL) && !by('t_front').meta, t.name + ': the front slope is not one flat face 36 x ' + SL.toFixed(2));
          if (t.id === 'job:t-curve') {
            check(cr.sil.length > 12 && by('t_front').items[0].sh.poly.length > 12, t.name + ': the curved line was not kept');
            check(by('t_left').meta && by('t_left').meta.flat > by('t_left').meta.straight + 0.01 && near(by('t_left').h, by('t_left').meta.flat), t.name + ': a curved end is not as long as it is along its curve');
          } else {
            // the left end stops 2" over the shoulder: its hip and an upright end; the right end is all upright (a gable)
            check(by('t_left').shapes.length === 2 && by('t_right').shapes.length === 1 && near(by('t_right').w, 8) && near(by('t_right').h, 4) && near(area(by('t_right').items[0].sh.poly), 16), t.name + ': the upright ends are not laid flat');
          }
          check(/<svg /.test(by('t_left').file) && B.exportDesign().parts[0].front.height === 24, t.name + ': no face page or drawing');
        }
      }
      // review 2026-12-10: an edge on the side arrises only (none on the top's own arris) cuts the two corners of the top; the
      // whole slope was set back by that edge's depth (Top Front Slope 36 x 5.00, ends 7 wide). The slopes keep their size
      for (const top of ['top:ridge', 'top:apex']) for (const [ek, type, size] of [['main.front~left', 'edge:bevel', '1'], ['main.front~left', 'edge:margin', '2'], ['main.back~left', 'edge:round', '1']]) {
        const fs = faces(T => { T.top = top; T.faces = { 'main.top': { finish: 'polished', billing: 'finishing' } }; T.edges = { [ek]: { type, size, finish: 'polished' } }; }), by = k => fs.find(f => f.key === 'main.' + k);
        check(by('e_' + ek.slice(5)) && near(by('t_front').w, 36) && near(by('t_front').h, SL) && near(by('t_back').h, SL) && near(by('t_left').w, 8) && near(by('t_right').w, 8),
          top + ' with ' + type + ' on ' + ek + ' only: the slopes are ' + ['t_front', 't_back', 't_left', 't_right'].map(k => by(k).w + ' x ' + by(k).h).join(', ') + ', not their full size');
      }
      // review 2026-12-10: a Notch cuts the top in two. The crown was put on one piece and laid out once per piece: every
      // slope page held the same shape twice and half the top had nothing. Each piece carries its own length of the crown,
      // cut upright at the notch
      {
        const notch = [{ uid: 'a1', def: 'notch', variant: 'center', finish: 'steeled', qty: 1, face: null, dx: 0, dy: 0 }];
        const fs = faces(T => { T.top = 'top:ridge'; T.additions = notch; }), by = k => fs.find(f => f.key === 'main.' + k), cr = B.LAST.parts[0].front.crown;
        const crp = (cr && cr.parts) || [];
        check(cr && near(cr.xa, 0) && near(cr.xb, 36) && crp.length === 2 && crp.map(c => c.xa + '-' + c.xb).sort().join() === '0-15,21-36', 'ridge top with a notch: the crown is not on both pieces of the top: ' + JSON.stringify(cr && [cr.xa, cr.xb, crp.map(c => [c.xa, c.xb])]));
        for (const k of ['t_front', 't_back']) {
          const f = by(k), xs = f.shapes.map(s => s.poly.map(p => p.x)).map(a => [Math.min(...a), Math.max(...a)]).sort((a, b) => a[0] - b[0]);
          // each: 15" at the foot, 7.8" at the ridge (the hip takes 7.2"), as long as the slope
          check(f.shapes.length === 2 && f.items.every(o => near(area(o.sh.poly), (15 + 7.8) / 2 * SL)) && near(f.h, SL), 'ridge top with a notch: the ' + f.name + ' is not the two lengths of the slope');
          check(xs.length === 2 && xs[0][1] < xs[1][0] + 1e-6, 'ridge top with a notch: the ' + f.name + ' has the same shape twice');
        }
        // each end: its hip, and the upright cut at the notch (8 wide, 4 high at the ridge)
        for (const k of ['t_left', 't_right']) check(by(k).shapes.length === 2 && near(by(k).items.reduce((t, o) => t + area(o.sh.poly), 0), 8 * Math.hypot(7.2, 4) / 2 + 16), 'ridge top with a notch: the ' + by(k).name + ' is not a hip and the cut at the notch');
        const fr = B.exportDesign().parts[0].front; check(fr.bands.filter(b => b.kind === 'band' && b.key === 'main.top' && b.w === 0).length === 2 && near(fr.height, 24), 'ridge top with a notch: CorelDRAW is not sent the top line of each piece');
        const level = faces(T => { T.top = 'top:flat'; T.additions = notch; }).find(f => f.key === 'main.top');
        check(level && level.shapes.length === 2 && near(level.h, 8), 'a level top with a notch changed');
      }
      // review 2026-12-10: a new tablet's Top is Rock Pitch, so every slope of a new ridge or apex top is Locked. The reason
      // names the Top and says what to do; any other Rock Pitch face keeps the short reason
      {
        const fs = faces(T => { T.top = 'top:apex'; }), sl = fs.filter(f => /\.t_/.test(f.key));
        check(sl.length === 4 && sl.every(f => f.ok === false && /Rock Pitch is never engraved/.test(f.why) && /the Top is Rock Pitch/.test(f.why) && /another finish/.test(f.why)), 'apex top: a locked slope does not say that the Top is Rock Pitch and what to do: ' + (sl[0] && sl[0].why));
        check(fs.find(f => f.key === 'main.left').why === 'Rock Pitch is never engraved', 'a Rock Pitch end face got the slope\'s reason');
      }
    }
    // owner, 2026-12-10 ("wouldn't it need a front and side profile?"): a top that slopes to the front and back has two
    // drawn lines, the front profile and the side profile, and is the lower of the two everywhere
    {
      const M = require(path.join(path.dirname(__dirname), 'proof3d', 'p3-map.js')), near = (a, b, t) => Math.abs(a - b) < (t || 1e-6);
      const area = pl => Math.abs(pl.reduce((t, p, i) => { const q = pl[(i + 1) % pl.length]; return t + p.x * q.y - q.x * p.y; }, 0)) / 2;
      const N2 = (x, y, hi, ho) => ({ x, y, s: false, hi: hi ? { dx: hi[0], dy: hi[1] } : null, ho: ho ? { dx: ho[0], dy: ho[1] } : null });
      const TRI = [N2(0, 0), N2(0.5, 1), N2(1, 0)], RIDGE = [N2(0, 0), N2(0.2, 1), N2(0.8, 1), N2(1, 0)];
      const mk = (id, nodes, side) => Object.assign({ id, kind: 'top', name: id, crown: true, nodes }, side ? { side } : {});
      const facesOf = (t, piece) => { B.loadAsset({ itemType: 'tablet', piece: Object.assign({ top: t.id, rise: 4, dims: { length: 36, width: 8, height: 24 } }, piece || {}), types: [t] }); B.refresh(true); return B.facesSVG(B.LAST.e, B.LAST.parts).facets; };
      const sig = fs => fs.map(f => [f.key, f.w, f.h, f.items.map(o => o.sh.poly.map(p => p.x.toFixed(6) + ',' + p.y.toFixed(6)).join(' ')).join('|')].join(';')).join('#');
      const tops = fs => fs.filter(f => /\.t_/.test(f.key)), total = fs => tops(fs).reduce((t, f) => t + f.items.reduce((u, o) => u + area(o.sh.poly), 0), 0);
      // every face page is at true size: a flat one by its own mapping, an unrolled one piece by piece
      const trueSize = (fs, what) => tops(fs).forEach(f => f.items.forEach(o => {
        const sh = o.sh, qs = o.src && o.src.quads;
        if (qs) { let worst = 0; qs.forEach(q => [[0, 1], [1, 2], [2, 0], [0, 3], [2, 3]].forEach(([i, j]) => { worst = Math.max(worst, Math.abs(Math.hypot(q.p2[i].x - q.p2[j].x, q.p2[i].y - q.p2[j].y) - Math.hypot(q.p3[i][0] - q.p3[j][0], q.p3[i][1] - q.p3[j][1], q.p3[i][2] - q.p3[j][2]))); })); check(worst < 1e-6, what + ': the ' + f.name + ' is not unrolled at true size (off by ' + worst + ')'); }
        else { const pl = o.src.poly, W3 = typeof o.src.cap === 'function' ? pl.map(p => o.src.cap(p)) : []; let worst = sh.poly.length === pl.length ? 0 : 1; pl.forEach((p, i) => pl.forEach((q, j) => { if (j > i && W3[i] && W3[j]) worst = Math.max(worst, Math.abs(Math.hypot(p.x - q.x, p.y - q.y) - Math.hypot(W3[i][0] - W3[j][0], W3[i][1] - W3[j][1], W3[i][2] - W3[j][2]))); })); check(W3.length === pl.length && W3.every(Boolean) && worst < 1e-6, what + ': the ' + f.name + ' is not laid flat at true size (off by ' + worst + ')'); }
      }));
      // the standard Ridge and Apex carry the side profile as data; it goes with the type wherever the type goes
      for (const id of ['top:ridge', 'top:apex']) {
        const t = B.typeOf(id, 'top'), en = B.encodeType(t), de = B.decodeType(Object.assign({}, en, { id: 'x' }));
        check(t.crown === true && Array.isArray(t.side) && t.side.length === 3 && t.side[1].x === 0.5 && t.side[1].y === 1, id + ': no side profile in the data');
        check(en.crown === true && en.side && en.side.length === 3 && de && de.crown === true && de.side && de.side.length === 3 && de.side[1].x === 0.5 && de.side[1].y === 1, id + ': the side profile is lost when the type is written and read');
        const T = B.newPiece('tablet'); T.top = id; B.P = T; B.refresh(true);
        const u = B.usedTypes().find(x => x.id === id), cr = B.LAST.parts[0].front.crown;
        check(u && u.crown === true && u.side && u.side.length === 3, id + ': the type kept with the stone has no side profile');
        check(cr && cr.side && cr.side.length === 3 && cr.side[1].x === 0.5 && cr.side[1].s === 1, id + ': the stone does not read the side profile');
      }
      check(B.decodeType({ id: 'x', kind: 'side', name: 's', nodes: [N2(0, 0), N2(0, 1)], side: TRI }).side === null && B.decodeType({ id: 'x', kind: 'top', name: 's', nodes: TRI, side: [N2(0, 0)] }).side === null, 'decodeType: a side profile on a shape that is not a top, or one point of it, is kept');
      // a triangle side is the straight fall a crown had before: the same faces, point for point, as a crown with no side
      for (const [nm, nodes] of [['apex', TRI], ['ridge', RIDGE]]) {
        const a = sig(facesOf(mk('job:sd-old-' + nm, nodes))), b = sig(facesOf(mk('job:sd-tri-' + nm, nodes, TRI)));
        check(a === b && /main\.t_front/.test(a) && !/t_flat/.test(a), nm + ': a triangle side profile does not give the faces the straight fall gave');
      }
      // an edge on the front arris only: the ridge stays in the middle of the thickness, with or without the side profile
      {
        const fs = facesOf(mk('job:sd-bev', RIDGE, TRI), { edges: { 'main.front~top': { type: 'edge:bevel', size: '1', finish: 'polished' } } }), by = k => fs.find(f => f.key === 'main.' + k);
        check(near(by('t_front').h, Math.hypot(4, 3)) && near(by('t_back').h, Math.hypot(4, 4)), 'ridge with a side profile and a bevel: the ridge moved off the middle');
      }
      // an off-centre side peak (a quarter back from the front edge): an off-centre apex. Each slope is still one flat face
      {
        const fs = facesOf(mk('job:sd-off', TRI, [N2(0, 0), N2(0.25, 1), N2(1, 0)])), by = k => fs.find(f => f.key === 'main.' + k), sf = Math.hypot(4, 2), sb = Math.hypot(4, 6), hl = Math.hypot(18, 4);
        check(tops(fs).map(f => f.key).join() === 'main.t_front,main.t_back,main.t_left,main.t_right', 'off-centre apex: its faces are ' + tops(fs).map(f => f.key).join());
        check(by('t_front').shapes.length === 1 && !by('t_front').meta && near(by('t_front').w, 36) && near(by('t_front').h, sf) && near(by('t_back').h, sb) && near(area(by('t_front').items[0].sh.poly), 18 * sf) && near(area(by('t_back').items[0].sh.poly), 18 * sb), 'off-centre apex: the slopes are ' + by('t_front').w + ' x ' + by('t_front').h + ' and ' + by('t_back').w + ' x ' + by('t_back').h);
        check(near(by('t_left').w, 8) && near(by('t_left').h, hl) && near(area(by('t_left').items[0].sh.poly), 4 * hl) && near(area(by('t_right').items[0].sh.poly), 4 * hl), 'off-centre apex: the ends are not 8 wide and ' + hl.toFixed(2) + ' long');
        const pk = M.pointOnStone(M.facetData(by('t_front')), 18, sf), pb = M.pointOnStone(M.facetData(by('t_back')), 18, sb);
        check(pk && near(pk[0], 0) && near(pk[1], 24) && near(pk[2], 2) && pb && near(pb[1], 24) && near(pb[2], 2), 'off-centre apex: the peak is not 2" in front of the middle: ' + JSON.stringify(pk));
        trueSize(fs, 'off-centre apex');
      }
      // a side with a flat strip in the middle: a flat-topped ridge. The level strip is its own face (Top Flat)
      {
        const FLAT = [N2(0, 0), N2(0.25, 1), N2(0.75, 1), N2(1, 0)], fs = facesOf(mk('job:sd-flat', RIDGE, FLAT)), by = k => fs.find(f => f.key === 'main.' + k), sl = Math.hypot(4, 2), hl = Math.hypot(7.2, 4);
        check(tops(fs).map(f => f.key).join() === 'main.t_front,main.t_back,main.t_left,main.t_right,main.t_flat', 'flat-topped ridge: its faces are ' + tops(fs).map(f => f.key).join());
        const fl = by('t_flat');
        check(fl && fl.name === 'Top Flat' && fl.shapes.length === 1 && near(fl.w, 21.6) && near(fl.h, 4) && near(area(fl.items[0].sh.poly), 86.4) && fl.finish === by('t_front').finish && B.topKeyOf('main.t_flat') === 'main.top', 'flat-topped ridge: the level strip is not a face 21.6 x 4 with the Top\'s finish: ' + (fl && fl.w + ' x ' + fl.h));
        check(near(by('t_front').h, sl) && near(area(by('t_front').items[0].sh.poly), (36 + 21.6) / 2 * sl) && near(by('t_left').w, 8) && near(by('t_left').h, hl) && near(area(by('t_left').items[0].sh.poly), (8 + 4) / 2 * hl), 'flat-topped ridge: the slopes and ends are not their true shapes');
        check(near(total(fs), 2 * (36 + 21.6) / 2 * sl + 2 * (8 + 4) / 2 * hl + 86.4), 'flat-topped ridge: the faces do not add up to the top (' + total(fs).toFixed(3) + ')');
        trueSize(fs, 'flat-topped ridge');
        // an apex front under the same side: two long slopes to the ends that meet in a ridge running front to back, no level strip
        const ap = facesOf(mk('job:sd-flat-apex', TRI, FLAT)), ay = k => ap.find(f => f.key === 'main.' + k), al = Math.hypot(18, 4);
        check(!ay('t_flat') && near(ay('t_left').w, 8) && near(ay('t_left').h, al) && near(area(ay('t_left').items[0].sh.poly), (8 + 4) / 2 * al) && near(area(ay('t_front').items[0].sh.poly), 18 * sl), 'apex front under a flat-topped side: the faces are ' + tops(ap).map(f => f.key + ' ' + f.w + 'x' + f.h).join());
        trueSize(ap, 'apex front under a flat-topped side');
      }
      // a curved side: a rounded top. The slopes are unrolled: as tall on the page as the curve is long, every piece at true size
      {
        const ROUND = [N2(0, 0, null, [0, 0.55]), N2(0.5, 1, [-0.28, 0], [0.28, 0]), N2(1, 0, [0, 0.55], null)], fs = facesOf(mk('job:sd-round', RIDGE, ROUND)), by = k => fs.find(f => f.key === 'main.' + k), cr = B.LAST.parts[0].front.crown;
        const fr = by('t_front');
        check(cr.side.length > 12 && fr && fr.shapes.length === 1 && fr.meta && fr.meta.flat > fr.meta.straight + 0.05 && near(fr.h, fr.meta.flat) && near(fr.w, 36) && fr.items[0].src.quads && fr.items[0].src.quads.length > 12, 'rounded top: the front slope is not unrolled along the curve: ' + (fr && fr.w + ' x ' + fr.h + ' ' + JSON.stringify(fr.meta)));
        check(near(by('t_back').h, fr.h) && M.facetData(fr).items.every(o => o.kind === 'quads') && by('t_left') && by('t_right') && !by('t_flat'), 'rounded top: the back slope or the ends are missing');
        const qa = fr.items[0].src.quads.reduce((t, q) => t + area([q.p2[0], q.p2[1], q.p2[2]]) + area([q.p2[0], q.p2[2], q.p2[3]]), 0);
        check(near(qa, area(fr.items[0].sh.poly), 1e-4), 'rounded top: the pieces of the front slope do not cover its page (' + qa.toFixed(4) + ' of ' + area(fr.items[0].sh.poly).toFixed(4) + ')');
        const top3 = M.pointOnStone(M.facetData(fr), 18, fr.h - 1e-7); check(top3 && near(top3[1], 24, 1e-4) && near(top3[2], 0, 1e-3), 'rounded top: the top of the front slope page is not the ridge: ' + JSON.stringify(top3));
        trueSize(fs, 'rounded top');
      }
      // any two lines give faces and never throw: a dip in the side (filled level), a side that stops over the shoulder (it
      // stands upright there), a level step in it, under a straight, a curved and a gable front line; with a notch too
      {
        const sides = [['a dip', [N2(0, 0), N2(0.3, 1), N2(0.5, 0.4), N2(0.7, 1), N2(1, 0)]], ['over the shoulder', [N2(0, 0.5), N2(0.5, 1), N2(1, 0.25)]], ['a level step', [N2(0, 0), N2(0.2, 0.5), N2(0.4, 0.5), N2(0.5, 1), N2(1, 0)]], ['upright', [N2(0, 1), N2(1, 1)]], ['nothing', [N2(0, 0), N2(1, 0)]]];
        const fronts = [['ridge', RIDGE], ['curve', [N2(0, 0, null, [0.2, 0.6]), N2(0.5, 1, [-0.2, 0], [0.2, 0]), N2(1, 0, [-0.2, 0.6], null)]], ['gable', [N2(0, 0.5), N2(0.3, 1), N2(1, 1)]], ['a step', [N2(0, 0), N2(0.3, 0.5), N2(0.6, 0.5), N2(0.6, 1), N2(1, 1)]]];
        const notch = [{ uid: 'a1', def: 'notch', variant: 'center', finish: 'steeled', qty: 1, face: null, dx: 0, dy: 0 }];
        let k = 0;
        for (const [sn, side] of sides) for (const [fn, nodes] of fronts) for (const add of [null, notch]) {
          const what = 'front ' + fn + ', side ' + sn + (add ? ', a notch' : ''); let fs = null, err = '';
          try { fs = facesOf(mk('job:sd-any' + (++k), nodes, side), add ? { additions: add } : null); } catch (e) { err = e.message; }
          check(fs && !err, what + ': the faces could not be made: ' + err); if (!fs) continue;
          check(tops(fs).length >= 1 && tops(fs).every(f => f.w > 0.01 && f.h > 0.01 && f.items.length && f.items.every(o => o.sh.poly.length >= 3 && o.sh.poly.every(p => isFinite(p.x) && isFinite(p.y)))) && !fs.some(f => f.key === 'main.top'), what + ': a face of the top is empty or the level Top came back: ' + fs.map(f => f.key + ' ' + f.w + 'x' + f.h).join());
          trueSize(fs, what);
        }
        // the dip is filled level: the same faces as the side drawn level across it
        const a = sig(facesOf(mk('job:sd-dip', RIDGE, sides[0][1]))), b = sig(facesOf(mk('job:sd-dip2', RIDGE, [N2(0, 0), N2(0.3, 1), N2(0.7, 1), N2(1, 0)])));
        check(a === b, 'a dip in the side profile is not filled level');
      }
      // the point editor's two profiles (its state without the page): the switch, which line is drawn, and what is saved.
      // The stone follows both while they are drawn (the '__edit' type)
      {
        const T = B.newPiece('tablet'); T.top = 'top:apex'; T.rise = 4; T.dims.length = 36; T.dims.width = 8; T.dims.height = 24; B.P = T; B.refresh(true);
        const ED = B.ED, crown = () => { B.refresh(true); return B.LAST.parts[0].front.crown; };
        ED.kind = 'top'; ED.slot = 'top'; ED.nodes = B.clone(B.typeOf('top:apex', 'top').nodes); ED.sel = -1; ED.name = ''; B.edLoadTop(B.typeOf('top:apex', 'top')); ED.open = true;
        check(ED.crown === true && ED.prof === 'front' && ED.other && ED.other.length === 3 && crown() && crown().side.length === 3, 'editor: an apex top does not open with the switch on and its side profile');
        B.edSetProfile('side');
        check(ED.prof === 'side' && ED.nodes.length === 3 && ED.nodes[1].x === 0.5 && ED.sym === true && B.edFront().length === 3 && B.edSide() === ED.nodes, 'editor: Side profile does not put the side line under the pen');
        ED.nodes[1].x = 0.25; let cr = crown();
        check(cr && near(cr.side[1].x, 0.25) && cr.sil.length === 3 && near(cr.sil[1].x, 0.5), 'editor: the stone does not follow the side profile while it is drawn');
        B.edSetProfile('front'); ED.nodes.splice(1, 1, { x: 0.2, y: 1, hi: null, ho: null, smooth: false }, { x: 0.8, y: 1, hi: null, ho: null, smooth: false }); cr = crown();
        check(ED.prof === 'front' && cr && cr.sil.length === 4 && near(cr.side[1].x, 0.25) && B.LAST.e.top === '__edit', 'editor: the stone does not follow the front profile, or the side profile was lost on the way back');
        const sv = B.edTopFields(), rt = B.decodeType(Object.assign(B.encodeType(Object.assign({ kind: 'top', name: 'Made here' }, sv)), { id: 'x' }));
        check(sv.crown === true && sv.nodes.length === 4 && sv.side.length === 3 && sv.side[1].x === 0.25 && sv.nodes !== ED.nodes && rt && rt.crown && rt.side[1].x === 0.25 && rt.nodes.length === 4, 'editor: a saved type does not keep both profiles');
        // the switch off: an ordinary top pushed straight through (no slopes), and nothing of the side is saved; on again: the side comes back
        B.edSetProfile('side'); B.edSetCrown(false);
        check(ED.prof === 'front' && ED.crown === false && ED.nodes.length === 4 && B.edSide() === null && !crown() && B.edTopFields().crown === false && B.edTopFields().side === null, 'editor: the switch off does not give an ordinary top');
        B.edSetProfile('side'); check(ED.prof === 'front', 'editor: the side profile can be drawn with the switch off');
        B.edSetCrown(true); cr = crown();
        check(ED.crown === true && cr && near(cr.side[1].x, 0.25), 'editor: the switch on again does not bring the side profile back');
        // a top that never had one starts with the plain triangle; a shape that is not a top has no switch
        ED.nodes = B.clone(B.typeOf('top:oval', 'top').nodes); B.edLoadTop(B.typeOf('top:oval', 'top'));
        check(ED.crown === false && ED.other === null && !crown(), 'editor: an oval top opens with the switch on');
        B.edSetCrown(true); cr = crown();
        check(cr && cr.side.length === 3 && near(cr.side[1].x, 0.5) && cr.sil.length > 12, 'editor: the switch on an oval top does not start a triangle side profile');
        ED.kind = 'side'; B.edSetCrown(true); check(B.edTopFields().crown === undefined && B.edTopFields().side === undefined, 'editor: a side shape got the top\'s switch');
        ED.kind = 'top'; ED.open = false; ED.slot = null; ED.crown = false; ED.other = null; ED.prof = 'front'; B.refresh(true);
        // drawn from the Library (no slot): the top shows on the stone in the view, the piece itself is not changed
        ED.nodes = B.clone(B.typeOf('top:ridge', 'top').nodes); B.edLoadTop(B.typeOf('top:ridge', 'top')); ED.open = true; cr = crown();
        check(cr && cr.sil.length === 4 && B.P.top === 'top:apex', 'editor: a top drawn from the Library does not show on the stone, or the piece was changed');
        ED.open = false; ED.crown = false; ED.other = null; B.refresh(true);
        check(B.LAST.e.top === 'top:apex', 'editor: the stone does not go back to its own top when the editor closes');
      }
      // the end view: upright to the shoulder, then the side profile (it was a full rectangle to the Height)
      {
        facesOf(mk('job:sd-end', RIDGE, [N2(0, 0), N2(0.25, 1), N2(1, 0)]));
        const en = B.crownEnd(B.LAST.parts[0]), tp = en && en.pieces.find(p => p.tag === 'top'), pk = tp && tp.p.find(p => near(p.y, 24));
        check(en && near(area(en.poly), 8 * 20 + 8 * 4 / 2) && pk && near(pk.x, 2) && near(tp.p[0].x, 8) && near(tp.p[0].y, 20) && near(tp.p[tp.p.length - 1].x, 0), 'end view: the outline is not the side profile on the stone: ' + JSON.stringify(en && en.poly));
        const T = B.newPiece('tablet'); B.P = T; B.refresh(true); check(B.crownEnd(B.LAST.parts[0]) === null, 'end view: a serp top got a side profile');
      }
      // Update on a standard shape (Admin): only the side profile differs from the shipped Ridge, so only that is kept
      {
        const b = B.typeOf('top:ridge', 'top'), side = [{ x: 0, y: 0, hi: null, ho: null, smooth: false }, { x: 0.3, y: 1, hi: null, ho: null, smooth: false }, { x: 1, y: 0, hi: null, ho: null, smooth: false }];
        const rec = B.stdShapeRec('top:ridge', Object.assign({}, b, { side }), true, null);
        check(rec && rec.side && rec.side.length === 3 && rec.side[1].x === 0.3 && rec.points === false && !rec.nodes && !('crown' in rec), 'standard Ridge: an edited side profile is not what is kept: ' + JSON.stringify(rec));
        const m = rec && B.stdMerge(b, rec);
        check(m && m.crown === true && m.side[1].x === 0.3 && m.nodes.length === 4 && m.changed === true, 'standard Ridge: the kept side profile is not read back');
        check(B.stdShapeRec('top:ridge', Object.assign({}, b), true, null) === null, 'standard Ridge: saved unchanged, something is kept');
        const off = B.stdShapeRec('top:ridge', Object.assign({}, b, { crown: false, side: null }), true, null), mo = off && B.stdMerge(b, off);
        check(off && off.crown === false && off.side === null && mo && mo.crown === false && mo.side === null, 'standard Ridge: the switch off is not kept');
      }
      // a stone put in CorelDRAW before tops had a side profile opens with the standard Ridge, not as a changed copy of it
      {
        const old = Object.assign(B.encodeType(B.typeOf('top:ridge', 'top')), { id: 'top:ridge', std: true, geo: '' }); delete old.side;
        B.loadAsset({ itemType: 'tablet', piece: { top: 'top:ridge', rise: 4 }, types: [old] });
        check(B.P.top === 'top:ridge', 'an older stone with a Ridge top opens with a copy of the top: ' + B.P.top);
        const ch = Object.assign(B.encodeType(B.typeOf('top:ridge', 'top')), { id: 'top:ridge', std: true, geo: '' }); ch.side[1].x = 0.3;
        B.loadAsset({ itemType: 'tablet', piece: { top: 'top:ridge', rise: 4 }, types: [ch] }); B.refresh(true);
        check(/^job:std-/.test(B.P.top) && near(B.LAST.parts[0].front.crown.side[1].x, 0.3), 'a stone built with another side profile does not keep its own');
      }
      // review 2026-12-10: both lines count as they are drawn. The top guide (y 1) is the full Rise in both drawings, the
      // top is the lower of the two lines, and it is as high as the lower of their two high points (each line used to be
      // stretched to the full Rise on its own). The Height stays what was typed, as with an ordinary top
      {
        let n = 0; const front = (nodes, side) => { facesOf(mk('job:ad-' + (++n), nodes, side)); return B.LAST.parts[0].front; };
        const xs = l => l.map(q => q.x.toFixed(4) + ':' + q.s.toFixed(4)).join(' '), hi = f => Math.max(...f.crown.line.map(p => p.y));
        let f = front(RIDGE, TRI);
        check(near(f.crown.R, 4) && near(f.crown.y0, 20) && near(hi(f), 24) && xs(f.crown.sil) === '0.0000:0.0000 0.2000:1.0000 0.8000:1.0000 1.0000:0.0000' && xs(f.crown.side) === '0.0000:0.0000 0.5000:1.0000 1.0000:0.0000', 'as drawn: the standard ridge changed: ' + f.crown.R + ' ' + xs(f.crown.sil));
        f = front(RIDGE, [N2(0, 0), N2(0.5, 0.5), N2(1, 0)]);
        check(near(f.crown.R, 2) && near(f.crown.y0, 22) && near(f.shoulder, 22) && near(hi(f), 24), 'as drawn: a side profile drawn to half the top guide does not give a top of half the Rise: ' + f.crown.R + ' on ' + f.crown.y0);
        check(xs(f.crown.sil) === '0.0000:0.0000 0.1000:1.0000 0.9000:1.0000 1.0000:0.0000', 'as drawn: the front line is not cut off level where the side profile ends: ' + xs(f.crown.sil));
        f = front(RIDGE, [N2(0, 0.2), N2(0.5, 0.6), N2(1, 0.2)]);
        check(near(f.crown.R, 2.4) && near(f.crown.y0, 21.6) && xs(f.crown.side) === '0.0000:0.3333 0.5000:1.0000 1.0000:0.3333', 'as drawn: a side profile from 0.2 to 0.6: ' + f.crown.R + ' ' + xs(f.crown.side));
        f = front([N2(0, 0), N2(0.2, 0.5), N2(0.8, 0.5), N2(1, 0)], TRI);
        check(near(f.crown.R, 2) && near(f.crown.y0, 22) && xs(f.crown.side) === '0.0000:0.0000 0.2500:1.0000 0.7500:1.0000 1.0000:0.0000', 'as drawn: a front line drawn to half does not cut the side profile off level: ' + xs(f.crown.side));
        check(B.facesSVG(B.LAST.e, B.LAST.parts).facets.some(o => o.key === 'main.t_flat'), 'as drawn: the level strip where the side profile is cut off is not a Top Flat');
        // a line drawn above the top guide: the other line still ends it
        f = front([N2(0, 0), N2(0.5, 1.5), N2(1, 0)], TRI);
        check(near(f.crown.R, 4) && near(f.crown.y0, 20) && xs(f.crown.sil) === '0.0000:0.0000 0.3333:1.0000 0.6667:1.0000 1.0000:0.0000', 'as drawn: a front line above the top guide: ' + f.crown.R + ' ' + xs(f.crown.sil));
        // a side profile that is not drawn yet starts as a triangle as high as the front line, so the two come to a point
        { const ED = B.ED, was = [ED.kind, ED.nodes, ED.crown, ED.other, ED.prof];
          ED.kind = 'top'; ED.nodes = [0, 0.6, 0].map((y, i) => ({ x: i / 2, y, hi: null, ho: null, smooth: false })); B.edLoadTop(null); B.edSetCrown(true);
          check(ED.other && ED.other.length === 3 && near(ED.other[1].x, 0.5) && near(ED.other[1].y, 0.6) && near(B.edTopFields().side[1].y, 0.6), 'editor: the switch on a front line drawn to 0.6 starts a side profile to ' + (ED.other && ED.other[1].y));
          [ED.kind, ED.nodes, ED.crown, ED.other, ED.prof] = was; }
        // the Shoulder size typed in the view gives that shoulder
        f = front(RIDGE, [N2(0, 0), N2(0.5, 0.5), N2(1, 0)]); check(near(f.crown.M, 0.5), 'as drawn: the crown does not say how high it is against the Rise');
      }
      // review 2026-12-10: dragging a point of a Ridge or Apex top in the view (the Points switch) makes the roof taller, as
      // it does a Gable top; the side profile follows the front line's high point. The walls were made taller instead:
      // the peak dragged up 2" moved the shoulder up 2"
      for (const top of ['top:apex', 'top:ridge', 'top:gable']) {
        const T = B.newPiece('tablet'); T.top = top; T.rise = 4; T.dims.length = 36; T.dims.height = 24; T.dims.width = 8; T.pt = true; B.P = T; B.refresh(true);
        B.ptLoad('top'); B.ED.nodes.forEach(q => { if (q.y > 0.99) q.y = 1.5; }); B.ptLive(); B.refresh(true);
        // (t: what the change is saved as when the point is let go)
        const f = B.LAST.parts[0].front, t = B.edTopFields();
        check(near(T.dims.height, 26) && near(f.shoulder, 20) && near(T.rise, 4), top + ', a point dragged up 2" in the view: the stone is ' + T.dims.height + ' tall on a shoulder at ' + f.shoulder + ', rise ' + T.rise);
        if (top !== 'top:gable') check(!!f.crown && near(f.crown.R, 6) && near(f.crown.y0, 20) && t.crown === true && t.side && near(Math.max(...t.side.map(q => q.y)), 1.5) && near(Math.max(...t.nodes.map(q => q.y)), 1.5), top + ', a point dragged up 2" in the view: the roof is ' + (f.crown && f.crown.R) + ' high, or the side profile did not follow');
        B.ED.inplace = false; B.ED.slot = null;
      }
      // owner decision 2026-12-10: picking a top that slopes to the front and back on a stone whose Top is still the standard
      // Rock Pitch makes the Top Polished, so its slopes can be engraved; a finish the user chose stays; other tops change nothing
      {
        const fresh = () => { const T = B.newPiece('tablet'); B.P = T; B.refresh(true); return T; };
        let T = fresh(); check(T.faces['main.top'].finish === 'rock', 'a new tablet\'s Top is no longer Rock Pitch');
        B.pickTop('top:oval'); B.refresh(true); check(T.top === 'top:oval' && T.faces['main.top'].finish === 'rock' && T.faces['main.top'].billing === 'granite', 'picking an oval top changed the Top\'s finish');
        B.pickTop('top:ridge'); B.refresh(true);
        check(T.top === 'top:ridge' && T.faces['main.top'].finish === 'polished' && T.faces['main.top'].billing === 'finishing', 'picking a ridge top on a Rock Pitch top did not make the Top Polished: ' + JSON.stringify(T.faces['main.top']));
        const sl = B.facesSVG(B.LAST.e, B.LAST.parts).facets.filter(f => /\.t_/.test(f.key));
        check(sl.length === 4 && sl.every(f => f.finish === 'polished' && !/Rock Pitch/.test(f.why || '')), 'ridge top picked: its slopes are still locked as Rock Pitch');
        B.pickTop('top:apex'); check(T.faces['main.top'].finish === 'polished', 'picking another such top changed the finish again');
        // review 2026-12-10: back on a top that does not slope that way, the Top has the finish it had (the Polished Top,
        // billed as finishing, stayed on the quote); a finish the user picked in between stays
        B.pickTop('top:serp'); B.refresh(true);
        check(T.faces['main.top'].finish === 'rock' && T.faces['main.top'].billing === 'granite' && !T.topAuto && !B.LAST.q.lines.some(l => l.key === 'main.top'), 'back on a serp top the Top is still ' + JSON.stringify(T.faces['main.top']) + ', or still on the quote');
        B.pickTop('top:ridge'); B.refresh(true); B.setFace('main.top', { finish: 'polished' }); B.pickTop('top:serp');
        check(T.faces['main.top'].finish === 'polished' && T.faces['main.top'].billing === 'finishing', 'a Polished top the user picked was taken back: ' + JSON.stringify(T.faces['main.top']));
        T = fresh(); B.pickTop('top:ridge'); B.refresh(true); B.setFace('main.top', { finish: 'steeled' }); B.pickTop('top:oval');
        check(T.faces['main.top'].finish === 'steeled', 'a finish the user picked on the sloping top was changed on leaving it');
        T = fresh(); B.pickTop('top:serp'); check(T.faces['main.top'].finish === 'rock', 'a serp top picked on a new tablet changed the Top');
        T = fresh(); T.faces['main.top'] = { finish: 'steeled', billing: 'finishing' }; B.pickTop('top:apex'); check(T.faces['main.top'].finish === 'steeled', 'a finish the user chose for the Top was changed');
        T = fresh(); T.faces['main.top'] = { finish: 'rock', billing: 'finishing' }; B.pickTop('top:apex'); check(T.faces['main.top'].finish === 'rock', 'a Rock Pitch top the user is billed for was changed');
        // Use in the Library is a pick too; a base (its Top is polished already) is left alone
        T = fresh(); let err = ''; try { B.applyShape(B.typeOf('top:apex', 'top')); } catch (e) { err = e.message; }
        check(!err && T.top === 'top:apex' && T.faces['main.top'].finish === 'polished', 'Use in the Library: the Top was not made Polished ' + err);
        const Q = B.newPiece('base'); B.P = Q; B.refresh(true); const was = JSON.stringify(Q.faces['main.top']); B.topPicked('top:apex'); check(JSON.stringify(Q.faces['main.top']) === was, 'a base\'s Top was changed');
      }
    }
    // borders: a repeat run along the outline. The ends of each side stay put, nothing goes outside the stone's own line
    for (const [bt, where] of [['border:scallop', 'top'], ['border:scallop', 'all']]) {
      const T = B.newPiece('tablet'); T.top = 'top:oval'; T.dims.length = 36; T.dims.height = 24; B.P = T; B.refresh(true);
      const o0 = B.LAST.parts[0].front, ends = o => o.pieces.map(p => p.tag + ' ' + p.p[0].x.toFixed(4) + ',' + p.p[0].y.toFixed(4)).join('|');
      const area = o => Math.abs(o.poly.reduce((t, p, i) => { const q = o.poly[(i + 1) % o.poly.length]; return t + p.x * q.y - q.x * p.y; }, 0)) / 2;
      T.border = { type: bt, where, pitch: '', depth: '' }; B.refresh(true);
      const o = B.LAST.parts[0].front, xs = o.poly.map(p => p.x), ys = o.poly.map(p => p.y);
      check(ends(o) === ends(o0), bt + ' ' + where + ': the ends of the sides moved');
      check(o.poly.length > o0.poly.length + 20 && area(o) < area(o0) - 1 && area(o) > area(o0) * 0.85, bt + ' ' + where + ': the outline is not cut in a little all along');
      check(Math.min(...xs) > -1e-6 && Math.max(...xs) < 36 + 1e-6 && Math.max(...ys) < 24 + 1e-6, bt + ' ' + where + ': the border goes outside the Length or Height');
      check(o.border && o.border.run > (where === 'all' ? 60 : 30) && !o.border.band, bt + ' ' + where + ': no length for the quote, or a band it does not have');
      const sides = o.pieces.filter(p => p.tag === 'left' || p.tag === 'right');
      check((where === 'all') === sides.some(p => p.p.length > 4), bt + ' ' + where + ': the sides are ' + (where === 'all' ? 'not ' : '') + 'cut');
      // (owner, 2026-12-10: Scalloped has a bevelled margin, a band of the face's drawing; with the margin set to 0 it has none)
      const bs = () => B.exportDesign().parts[0].front.bands.filter(b => /\.b_/.test(b.key));
      // owner, 2026-12-14: the scallops point outwards, so the bevelled margin mitres in a little past its 1" where it rounds
      // each outward point. Along the top the panel still spans the full 36; cut on both sides too ('all'), the panel loses a
      // bit more than 1" to that mitre on each side, landing near 33.7 rather than a clean 34.
      const fw = () => B.facesSVG(B.LAST.e, B.LAST.parts).facets.find(f => f.key === 'main.front').w;
      check(bs().length > 0 && bs().every(b => b.name === 'Scalloped Border Margin' && Math.abs(b.w - 1) < 1e-6) && (where === 'all' ? (fw() > 33 && fw() < 34.5) : Math.abs(fw() - 36) < 1e-6), bt + ' ' + where + ': the margin is not drawn on the face: ' + JSON.stringify(bs().map(b => [b.name, b.w])) + ' faceW ' + fw().toFixed(3));
      T.border.margin = 0; B.refresh(true);
      check(!bs().length && !B.LAST.parts[0].front.border.margin, bt + ' ' + where + ': a margin of 0 still has a band on the face');
    }
    // owner, 2026-12-10: a scalloped border is "a row of scallops with a bevelled margin". The type says it (margin: an edge
    // profile, its width on the face, its drop down the cut line, its finish; sb-data.js); the piece may type each. The margin
    // follows the scalloped line in, its key is the border's ('main.b_front'), it is laid flat as the edge it is and engraved
    // by that edge's rules and its finish, and it is a line of its own on the quote, per linear foot of the scalloped run
    {
      const near = (a, b, tol) => Math.abs(a - b) < (tol || 1e-6);
      const ftOf = len => Math.max(24, Math.floor(len / 2 + 0.5) * 2) / 12;
      const segD = (p, a, b) => { const dx = b.x - a.x, dy = b.y - a.y, l = dx * dx + dy * dy, t = l ? Math.max(0, Math.min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / l)) : 0; return Math.hypot(p.x - a.x - dx * t, p.y - a.y - dy * t); };
      const toLine = (p, pl) => { let d = 1e9; for (let i = 0; i < pl.length; i++) d = Math.min(d, segD(p, pl[i], pl[(i + 1) % pl.length])); return d; };
      const mk = (where, more, top) => { const T = B.newPiece('tablet'); T.top = top || 'top:serp'; T.dims.length = 36; T.dims.height = 24; T.dims.width = 8; T.border = Object.assign(B.newBorder('border:scallop', null), { where }, more || {}); B.P = T; B.refresh(true); return T; };
      const facets = () => B.facesSVG(B.LAST.e, B.LAST.parts).facets, mline = () => B.LAST.q.lines.find(l => /^Border Margin/.test(l.label));
      // the type: kept when saved and read back, and the standard Scalloped has a 1" x 1/2" polished bevel
      const tM = B.decodeType(Object.assign({}, B.encodeType({ kind: 'border', name: 'x', def: { w: 4, h: 0.75 }, margin: { w: 1.5, d: 0.25, profile: 'edge:round', finish: 'steeled' }, nodes: [{ x: 0, y: 1 }, { x: 0.5, y: 0 }, { x: 1, y: 1 }] }), { id: 'x' }));
      check(tM && tM.margin && tM.margin.w === 1.5 && tM.margin.d === 0.25 && tM.margin.profile === 'edge:round' && tM.margin.finish === 'steeled', 'a border type loses its margin when it is saved and read back: ' + JSON.stringify(tM && tM.margin));
      const sc = B.typeOf('border:scallop', 'border').margin;
      check(sc && sc.w === 1 && sc.d === 0.5 && sc.profile === 'edge:bevel' && sc.finish === 'polished', 'the standard Scalloped margin is ' + JSON.stringify(sc));
      check(!B.typeOf('border:shell', 'border').margin, 'Shell Rock has a margin');
      for (const where of ['top', 'all']) for (const top of ['top:serp', 'top:flat']) {
        const what = 'scalloped margin, ' + top + ', ' + where;
        mk(where, null, top); const o = B.LAST.parts[0].front, M = o.border && o.border.margin;
        check(!!M && M.w === 1 && M.d === 0.5 && M.fin === 'polished' && M.t.id === 'edge:bevel' && near(M.run, o.border.run), what + ': the margin is ' + JSON.stringify(M && { w: M.w, d: M.d, fin: M.fin, run: M.run }));
        // the inner line follows the scalloped line in: most of it (over four fifths) a full ~1" in, and never pinched below
        // 0.6" even where the bevel mitres around an outward point or into a scoop — except where it ends against a plain side
        // (within 1.7" of an end of its run); and on the stone. (owner, 2026-12-14: the outward-pointing scallops mitre the
        // bevel closer to the line at the tightest turns than the old inward bellies did, so the floor is 0.6", not 0.9".)
        const bands = B.exportDesign().parts[0].front.bands.filter(b => b.key === 'main.b_front');
        const xy = q => ({ x: q[0], y: q[1] }), inner = [].concat(...bands.map(b => b.inner)).map(xy);
        const ends = [].concat(...bands.map(b => [b.points[0], b.points[b.points.length - b.inner.length - 1]])).map(xy), byEnd = q => ends.some(z => Math.hypot(q.x - z.x, q.y - z.y) < 1.7);
        check(bands.length >= 1 && inner.length > 20 && inner.every(q => toLine(q, o.poly) > 0.6 || byEnd(q)) && inner.filter(q => toLine(q, o.poly) > 0.9).length > inner.length * 0.8 && inner.every(q => q.x > -1e-6 && q.x < 36 + 1e-6 && q.y > -1e-6 && q.y < 24 + 1e-6), what + ': the margin’s inner line does not follow the scallops 1" in (' + inner.length + ' points, nearest ' + Math.min(...inner.filter(q => !byEnd(q)).map(q => toLine(q, o.poly))).toFixed(3) + ')');
        // the quote: the border, and its margin per linear foot of the run under the border's group, in its finish
        const ln = mline();
        check(!!ln && ln.key === 'main.b_front' && ln.group === 'b_scallop' && ln.unit === 'linft' && ln.finish === 'polished' && ln.size === 'margin' && ln.shape === 'edge:bevel' && near(ln.qty, ftOf(M.run)) && /Scalloped, Bevel or Chamfer 1" .* Polished$/.test(ln.label) && B.LAST.q.lines.filter(l => l.key === 'main.border').length === 1, what + ': the margin’s quote line is ' + JSON.stringify(ln));
        // the faces laid flat: the panel (engravable as a face) and the margin as a bevel edge in its own finish
        const fs = facets(), mf = fs.find(f => f.key === 'main.b_front');
        check(!!mf && mf.shape === 'edge:bevel' && mf.finish === 'polished' && fs.some(f => f.key === 'main.front') && new Set(fs.map(f => f.key)).size === fs.length, what + ': the faces laid flat are ' + fs.map(f => f.key + '/' + f.shape).join());
        // nothing else on the face's edges it runs along: it takes the place of an edge set there
        B.P.edges = { 'main.front~top': { type: 'edge:bevel', size: '2', finish: 'polished' } }; B.refresh(true);
        check(!B.LAST.q.lines.some(l => l.key === 'main.e_front~top') && !!mline(), what + ': an edge set on the top still shows beside the margin');
        // the quote asks the add-on matches to DeepCarve (PricingMapDefaults.MapBorder)
        const asks = B.quoteAsks().main.finishing.filter(a => a.kind === 'border');
        check(asks.length === 2 && asks.some(a => a.part === 'border' && a.group === 'b_scallop' && a.key === 'main.border') && asks.some(a => a.part === 'margin' && a.group === 'b_scallop' && a.finish === 'polished' && a.key === 'main.b_front'), what + ': the border asks are ' + JSON.stringify(asks));
      }
      // engraving: the margin is an edge of its profile in its finish, engraved (or not) exactly as that edge would be
      for (const fin of ['polished', 'steeled', 'sawn']) {
        mk('top', { mfinish: fin }); const gm = B.engraveForKey(B.LAST.e, B.LAST.parts, 'main.b_front');
        check(B.LAST.parts[0].front.border.margin.fin === fin && mline().finish === fin && facets().find(f => f.key === 'main.b_front').finish === fin, 'the margin’s finish ' + fin + ' is not kept');
        const T = B.newPiece('tablet'); T.top = 'top:serp'; T.edges = { 'main.front~top': { type: 'edge:bevel', size: '1', finish: fin } }; B.P = T; B.refresh(true);
        const ge = B.engraveForKey(B.LAST.e, B.LAST.parts, 'main.e_front~top');
        check(!!gm && !!ge && gm.ok === ge.ok, 'a ' + fin + ' margin is ' + (gm && gm.ok ? '' : 'not ') + 'engravable and a ' + fin + ' bevel is ' + (ge && ge.ok ? '' : 'not ') + 'engravable');
      }
      // the sizes typed; on the front and the back (twice the run on the quote); 0 is none
      mk('all', { margin: 2, mdepth: 1, faces: 'both' });
      { const M = B.LAST.parts[0].front.border.margin, bk = B.exportDesign().parts[0].front.bands.filter(b => b.key === 'main.b_front'), fs = facets().map(f => f.key);
        check(M.w === 2 && M.d === 1 && near(M.run, 2 * B.LAST.parts[0].front.border.run) && bk.every(b => near(b.w, 2)) && fs.includes('main.b_front') && fs.includes('main.b_back') && near(mline().qty, ftOf(M.run)), 'a typed 2" x 1" margin on both faces is ' + JSON.stringify({ w: M.w, d: M.d, run: M.run, faces: fs })); }
      mk('top', { margin: 0 });
      check(!B.LAST.parts[0].front.border.margin && !mline() && !facets().some(f => f.key === 'main.b_front') && !B.quoteAsks().main.finishing.some(a => a.part === 'margin'), 'a margin of 0 is still made');
      // a designer's own scalloped type, with another margin: a 1.5" Round-Over in steeled
      B.loadAsset({ itemType: 'tablet', piece: { top: 'top:flat', dims: { length: 36, width: 8, height: 24 }, border: { type: 'job:scr', where: 'top', pitch: '', depth: '' } }, types: [{ id: 'job:scr', kind: 'border', name: 'Round Scallop', group: 'b_scallop', def: { w: 6, h: 1 }, margin: { w: 1.5, d: 0.75, profile: 'edge:round', finish: 'steeled' }, nodes: [{ x: 0, y: 1 }, { x: 0.5, y: 0 }, { x: 1, y: 1 }] }] }); B.refresh(true);
      { const M = B.LAST.parts[0].front.border && B.LAST.parts[0].front.border.margin;
        check(!!M && M.t.id === 'edge:round' && M.w === 1.5 && M.d === 0.75 && M.fin === 'steeled' && !!mline() && /Round Scallop, Round-Over 1 1\/2"/.test(mline().label) && B.usedTypes().some(t => t.id === 'job:scr' && t.margin && t.margin.profile === 'edge:round'), 'a designer’s own scalloped type does not keep its margin: ' + JSON.stringify(M && { t: M.t.id, w: M.w, d: M.d, fin: M.fin }) + ' ' + (mline() ? mline().label : 'no line')); }
      // under a Ridge top the repeat is not cut along the top, so neither is the margin: down the sides only
      mk('all', null, 'top:ridge'); B.P.rise = 4; B.refresh(true);
      { const ks = B.exportDesign().parts[0].front.bands.filter(b => b.key === 'main.b_front'), ys = [].concat(...ks.map(b => b.points)).map(q => q[1]);
        check(ks.length >= 1 && Math.max(...ys) < 20 + 1e-6, 'under a ridge top the margin runs along the top (to ' + Math.max(...ys) + ')'); }
    }
    // owner, 2026-12-10: "Shell rock is not right shell rock is where the rock pitch comes onto the face of the granite by x
    // amount, it would be an interior contour of the shape that would be rock pitch". Shell Rock was built as a new outline
    // (uneven scallops cut into the stone's line). It is a band on the FACE: the outline stays as it is, the interior
    // contour is the outline moved in by the width typed along the top (or the top and both sides, never the bottom), the
    // strip between them is rock pitch, and the panel inside keeps the face's finish and is the part that is engraved.
    {
      const near = (a, b, tol) => Math.abs(a - b) < (tol || 1e-6);
      const area = pl => Math.abs(pl.reduce((t, p, i) => { const q = pl[(i + 1) % pl.length]; return t + p.x * q.y - q.x * p.y; }, 0)) / 2;
      const mk = set => { const T = B.newPiece('tablet'); T.dims.length = 36; T.dims.height = 24; T.dims.width = 8; set(T); B.P = T; B.refresh(true); return B.LAST.parts[0]; };
      const sig = o => o.pieces.map(p => p.tag + ':' + p.p.map(q => q.x.toFixed(5) + ',' + q.y.toFixed(5)).join(' ')).join('|');
      const facets = () => B.facesSVG(B.LAST.e, B.LAST.parts).facets, face = k => facets().find(f => f.key === 'main.' + k);
      const segD = (p, a, b) => { const dx = b.x - a.x, dy = b.y - a.y, l = dx * dx + dy * dy, t = l ? Math.max(0, Math.min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / l)) : 0; return Math.hypot(p.x - a.x - dx * t, p.y - a.y - dy * t); };
      const toRun = (p, o, tags) => { let d = 1e9; o.pieces.filter(pc => tags.includes(pc.tag)).forEach(pc => { for (let i = 1; i < pc.p.length; i++) d = Math.min(d, segD(p, pc.p[i - 1], pc.p[i])); }); return d; };
      const runOf = (o, tags) => o.pieces.filter(pc => tags.includes(pc.tag)).reduce((t, pc) => { for (let i = 1; i < pc.p.length; i++) t += Math.hypot(pc.p[i].x - pc.p[i - 1].x, pc.p[i].y - pc.p[i - 1].y); return t; }, 0);
      const shell = (where, more) => Object.assign({ type: 'border:shell', where, pitch: '', depth: '', band: '', faces: 'front' }, more || {});
      const line = () => B.LAST.q.lines.find(l => l.key === 'main.border');
      // the quote counts whole 2" of run, 24" at least (r2 in sb-app.js)
      const ftOf = len => Math.max(24, Math.floor(len / 2 + 0.5) * 2) / 12;
      // a face page starts at its own left edge: back to the stone's own inches (the panel is centred on the stone)
      const onStone = f => f.items[0].sh.poly.map(p => ({ x: p.x + (36 - f.w) / 2, y: p.y }));
      // the type says what it does: a band, no repeat; Scalloped a repeat, no band. Both travel with a saved type
      const tShell = B.decodeType(Object.assign({}, B.encodeType({ kind: 'border', name: 'x', band: { w: 2, finish: 'rock' }, repeat: false, nodes: [{ x: 0, y: 1 }, { x: 1, y: 1 }] }), { id: 'x' }));
      check(tShell && tShell.band && tShell.band.w === 2 && tShell.band.finish === 'rock' && tShell.repeat === false, 'a border type loses its band or its repeat:false when it is saved and read back');
      const tSc = B.decodeType(Object.assign({}, B.encodeType({ kind: 'border', name: 'x', def: { w: 4, h: 0.75 }, nodes: [{ x: 0, y: 1 }, { x: 0.5, y: 0 }, { x: 1, y: 1 }] }), { id: 'x' }));
      check(tSc && tSc.band === null && tSc.repeat === true, 'a repeat border type comes back with a band, or with no repeat');
      for (const top of ['top:serp', 'top:oval', 'top:flat']) for (const where of ['top', 'all']) {
        const what = 'shell rock, ' + top + ', ' + where, tags = where === 'all' ? ['top', 'left', 'right'] : ['top'];
        const plain = sig(mk(T => { T.top = top; }).front), plainFront = face('front'), plainN = facets().length;
        const pt = mk(T => { T.top = top; T.border = shell(where); }), o = pt.front, fs = facets(), fr = fs.find(f => f.key === 'main.front'), pl = fr.items[0].sh.poly;
        // the outline is not rewritten
        check(sig(o) === plain, what + ': the outline of the stone changed');
        check(o.border && o.border.band && o.border.band.w === 2 && o.border.band.fin === 'rock' && near(o.border.run, runOf(o, tags)), what + ': the band, its width or its run is not on the piece: ' + JSON.stringify(o.border && [o.border.band, o.border.run]));
        // the face laid flat for engraving is the panel inside the interior contour, at true size: 2" in from every side the
        // band runs along (a mitre sits a little further in), and still on the outline where it does not
        const dmin = Math.min(...onStone(fr).map(p => toRun(p, o, tags)));
        check(fr.items.length === 1 && area(pl) < area(o.poly) - 0.9 * runOf(o, tags) && dmin > 1.9 && dmin < 2.05, what + ': the front face is not the panel 2" inside the band (nearest ' + dmin.toFixed(3) + ')');
        check(near(fr.w, where === 'all' ? 32 : 36, 0.05) && fr.h < 24 - 1.9 + 1e-6 && fr.h < plainFront.h - 1.9, what + ': the panel is ' + fr.w + ' x ' + fr.h);
        check(pl.every(p => p.x > -1e-6 && p.x < fr.w + 1e-6 && p.y > -1e-6 && p.y < fr.h + 1e-6) && pl.some(p => near(p.y, 0)), what + ': the panel does not sit on the bottom of the stone, or runs off its page');
        check(fr.ok === true && fr.finish === 'polished', what + ': the panel is not a polished face that can be engraved');
        // the band is not a face page and is never engraved; the back is whole
        check(fs.length === plainN && !fs.some(f => /\.b_/.test(f.key)), what + ': the band is offered as a face page: ' + fs.map(f => f.key).join());
        const eg = B.engraveForKey(B.LAST.e, B.LAST.parts, 'main.b_front');
        check(eg && eg.ok === false && /Rock Pitch/.test(eg.why), what + ': the band can be engraved');
        check(near(face('back').w, 36) && near(face('back').h, 24), what + ': the back lost a band it does not have');
        // the drawing (2D view and CorelDRAW): the band in rock pitch with the interior contour, under its own key
        const bands = B.exportDesign().parts[0].front.bands.filter(b => b.key === 'main.b_front');
        check(bands.length >= 1 && bands.every(b => b.kind === 'band' && b.finish === 'rock' && b.look === 'rock' && b.w === 2 && b.name === 'Shell Rock Border' && b.inner.length >= 2 && b.points.length >= 4), what + ': CorelDRAW is not sent the band and its interior contour');
        check(near(bands.reduce((t, b) => t + area(b.points.map(q => ({ x: q[0], y: q[1] }))), 0), area(o.poly) - area(pl), 0.05), what + ': the band drawn is not the strip between the outline and the panel');
        // the quote: one line, by the foot of the run, through the Shell Rock Border group
        const ln = line();
        check(ln && ln.label === 'Border: Shell Rock, 2", 3/8" below the polish' && ln.group === 'b_shell' && ln.unit === 'linft' && ln.finish === 'rock' && ln.shape === 'border:shell' && near(ln.qty, ftOf(o.border.run)) && B.LAST.q.lines.filter(l => /Border/.test(l.label)).length === 1, what + ': the quote line is ' + JSON.stringify(ln));
        check(o.border.run > (where === 'all' ? 70 : 34) && o.border.run < (where === 'all' ? 86 : 42), what + ': the run is ' + o.border.run);
      }
      // the width typed, and the front and the back: the back gets its own band and panel, and the run counts both
      {
        const pt = mk(T => { T.top = 'top:serp'; T.border = shell('all', { band: 3, faces: 'both' }); }), o = pt.front, ln = line();
        check(o.border.band.w === 3 && near(face('front').w, 30) && near(face('back').w, 30) && near(face('front').h, face('back').h), 'shell rock 3", front and back: the panels are ' + face('front').w + ' and ' + face('back').w + ' wide');
        check(near(o.border.run, 2 * runOf(o, ['top', 'left', 'right'])) && ln.label === 'Border: Shell Rock, 3", 3/8" below the polish' && near(ln.qty, ftOf(o.border.run)) && ln.qty > 12, 'shell rock, front and back: the run does not count both faces: ' + o.border.run + ', ' + ln.qty + ' ft');
        check(B.engraveForKey(B.LAST.e, B.LAST.parts, 'main.b_back').ok === false, 'shell rock, front and back: the back band can be engraved');
        // a width of nothing is the type's own 2"; one wider than the stone can take is held to three tenths of its height
        check(mk(T => { T.top = 'top:serp'; T.border = shell('all', { band: 0 }); }).front.border.band.w === 2 && near(mk(T => { T.top = 'top:serp'; T.border = shell('all', { band: 40 }); }).front.border.band.w, 7.2), 'shell rock: a width of 0 or of 40 is not held to a size the stone can take');
      }
      // Symmetric: the panel is the same on both halves
      {
        mk(T => { T.top = 'top:serp'; T.sym = true; T.leftType = T.rightType = 'side:concave'; T.leftAmt = T.rightAmt = 2; T.border = shell('all'); });
        const pl = face('front').items[0].sh.poly, w = face('front').w, op = B.LAST.parts[0].front.poly, mir = (pts, ww) => pts.every(p => pts.some(q => near(q.x, ww - p.x, 0.02) && near(q.y, p.y, 0.02)));
        check(mir(op, 36) && mir(pl, w) && w < 36 - 3.5, 'shell rock with Symmetric: the panel is not the same on both halves');
      }
      // an edge on the same front edges and the band do not fight: the band takes its place (the edge stays on the piece and
      // is back when the border is taken off); an edge on the back, where there is no band, is as it was
      {
        const ed = { 'main.front~top': { type: 'edge:margin', size: '2', finish: 'polished' }, 'main.front~left': { type: 'edge:bevel', size: '1', finish: 'polished' }, 'main.back~top': { type: 'edge:bevel', size: '1', finish: 'polished' } };
        mk(T => { T.top = 'top:oval'; T.edges = JSON.parse(JSON.stringify(ed)); T.border = shell('all'); });
        const keys = B.LAST.q.lines.map(l => l.key).filter(Boolean), fk = facets().map(f => f.key);
        check(!keys.includes('main.e_front~top') && !keys.includes('main.e_front~left') && keys.includes('main.e_back~top') && keys.includes('main.border'), 'shell rock over an edge: the edge under the band is still priced: ' + keys.join());
        check(!fk.includes('main.e_front~top') && !fk.includes('main.e_front~left') && fk.includes('main.e_back~top') && near(face('front').w, 32), 'shell rock over an edge: the edge under the band is still built: ' + fk.join());
        check(Object.keys(B.P.edges).length === 3, 'shell rock over an edge: the edge was taken off the piece');
        B.P.border = null; B.refresh(true);
        const k2 = B.LAST.q.lines.map(l => l.key).filter(Boolean);
        check(k2.includes('main.e_front~top') && k2.includes('main.e_front~left') && !k2.includes('main.border'), 'shell rock taken off: the edges under it are not back');
      }
      // with a ridge or apex top: the band is on the front face, which stops at the shoulder; the top keeps its faces
      for (const top of ['top:ridge', 'top:apex']) {
        const pt = mk(T => { T.top = top; T.rise = 4; T.border = shell('all'); }), fs = facets();
        check(pt.front.crown && near(face('front').w, 32) && near(face('front').h, 18) && ['t_front', 't_back', 't_left', 't_right'].every(k => fs.some(f => f.key === 'main.' + k)) && !fs.some(f => /\.b_/.test(f.key)), top + ' with shell rock: the faces are ' + fs.map(f => f.key + ' ' + f.w + 'x' + f.h).join());
      }
      // shaped corners carry the band round; a special shape takes it too
      {
        mk(T => { T.top = 'top:flat'; ['tl', 'tr'].forEach(k => { T.corners[k].type = 'corner:round'; T.corners[k].r = 3; }); T.border = shell('all'); });
        const o = B.LAST.parts[0].front, dm = Math.min(...onStone(face('front')).map(p => toRun(p, o, ['top', 'left', 'right', 'c_tl', 'c_tr'])));
        check(near(face('front').w, 32, 0.05) && near(face('front').h, 22, 0.05) && dm > 1.9 && dm < 2.05, 'shell rock with round corners: the panel is not 2" in all round (nearest ' + dm.toFixed(3) + ')');
        const sp = mk(T => { T.outlineMode = 'special'; T.border = shell('all'); });
        check(sp.front.border && sp.front.border.band && face('front').w < 36 - 3.5 && line(), 'shell rock on a special shape: no band');
      }
      // not made on a stone with wings (their faces are set back): no band, no line on the quote, nothing throws
      {
        let err = ''; try { mk(T => { T.top = 'top:serp'; T.wings.on = true; T.border = shell('all'); }); } catch (e) { err = e.message; }
        check(!err && B.LAST.parts[0].front.wings && !B.LAST.parts[0].front.border && !line() && !B.exportDesign().parts[0].front.bands.some(b => /\.b_/.test(b.key)), 'shell rock on a stone with wings: ' + (err || 'a band was made'));
      }
      // a stone saved in the drawing and read back: the border and its type travel with it. A stone saved before the band
      // had a width and faces of its own (only type and where) gets the type's 2" on the front
      {
        mk(T => { T.top = 'top:serp'; T.border = shell('all', { band: 2.5, faces: 'both' }); });
        const was = face('front').items[0].sh.poly.map(p => p.x.toFixed(4) + ',' + p.y.toFixed(4)).join(' '), ut = B.usedTypes().find(t => t.id === 'border:shell');
        check(ut && ut.band && ut.band.w === 2 && ut.band.finish === 'rock' && ut.repeat === false, 'shell rock: the type sent with the stone has no band: ' + JSON.stringify(ut && [ut.band, ut.repeat]));
        B.loadAsset({ itemType: 'tablet', piece: JSON.parse(JSON.stringify(B.P)), types: JSON.parse(JSON.stringify(B.usedTypes())) }); B.refresh(true);
        check(JSON.stringify(B.P.border) === JSON.stringify(shell('all', { band: 2.5, faces: 'both' })) && face('front').items[0].sh.poly.map(p => p.x.toFixed(4) + ',' + p.y.toFixed(4)).join(' ') === was && B.LAST.parts[0].front.border.band.faces.length === 2, 'shell rock: a stone read back is not the stone that was saved');
        B.loadAsset({ itemType: 'tablet', piece: { top: 'top:serp', dims: { length: 36, width: 8, height: 24 }, border: { type: 'border:shell', where: 'all', pitch: '', depth: '' } }, types: [] }); B.refresh(true);
        const bd = B.LAST.parts[0].front.border;
        check(bd && bd.band && bd.band.w === 2 && bd.band.faces.join() === 'front' && near(face('front').w, 32), 'shell rock: a stone saved with only the type and where does not get a 2" band on the front');
        // (owner, 2026-12-10) and 3/8" below the polish, the type's own
        check(bd && bd.band && bd.band.depth === 0.375, 'shell rock: a stone saved before Below the Polish is not 3/8" below the polish: ' + (bd && bd.band && bd.band.depth));
      }
      // owner, 2026-12-10: "Shell rock also needs to be below the surface of the polish 1/4" to 3/8"". Below the Polish is a
      // typed setting of the border (P.border.below, '' the type's own: Shell Rock 3/8"), 0 to 1" (and never more than three
      // tenths of the thickness). It is saved with the stone and read back, its type carries its depth, the panel is the same
      // panel whatever the depth, the band is drawn and sent to CorelDRAW with it, the quote line says it (per linear foot as
      // before), and the sides and the top laid flat are that much narrower where the band lies
      {
        const tShell = B.decodeType(Object.assign({}, B.encodeType({ kind: 'border', name: 'x', band: { w: 2, finish: 'rock', depth: 0.25 }, repeat: false, nodes: [{ x: 0, y: 1 }, { x: 1, y: 1 }] }), { id: 'x' }));
        check(tShell && tShell.band && tShell.band.depth === 0.25, 'a border type loses its band\'s depth when it is saved and read back');
        const tOld = B.decodeType(Object.assign({}, B.encodeType({ kind: 'border', name: 'x', band: { w: 2, finish: 'rock' }, repeat: false, nodes: [{ x: 0, y: 1 }, { x: 1, y: 1 }] }), { id: 'x' }));
        check(tOld && tOld.band && !('depth' in tOld.band), 'a band type with no depth comes back with one');
        const depthOf = more => mk(T => { T.top = 'top:serp'; T.border = shell('all', more); }).front.border.band.depth;
        check(depthOf() === 0.375 && depthOf({ below: '' }) === 0.375 && depthOf({ below: 0.25 }) === 0.25 && depthOf({ below: 0 }) === 0 && depthOf({ below: 3 }) === 1 && depthOf({ below: -1 }) === 0.375,
          'Below the Polish: the type\'s own, 1/4", 0, 3" and -1 give ' + [depthOf(), depthOf({ below: 0.25 }), depthOf({ below: 0 }), depthOf({ below: 3 }), depthOf({ below: -1 })].join(', '));
        check(mk(T => { T.top = 'top:flat'; T.dims.width = 2; T.border = shell('all', { below: 1 }); }).front.border.band.depth === 0.6, 'Below the Polish is not held to three tenths of a 2" stone');
        check(typeof B.newBorder !== 'function' || B.newBorder('border:shell', null).below === '', 'a new border does not start with the type\'s own Below the Polish');
        // the panel is the same whatever the depth
        const pan = more => { mk(T => { T.top = 'top:oval'; T.corners.tl.type = T.corners.tr.type = 'corner:og'; T.border = shell('top', more); }); return face('front').items[0].sh.poly.map(p => p.x.toFixed(4) + ',' + p.y.toFixed(4)).join(' '); };
        check(pan({ below: 0 }) === pan() && pan() === pan({ below: 0.25 }), 'Below the Polish changed the panel');
        // saved and read back, with its type
        mk(T => { T.top = 'top:serp'; T.border = shell('all', { band: 2.5, below: 0.25, faces: 'both' }); });
        const ut = B.usedTypes().find(t => t.id === 'border:shell');
        check(ut && ut.band && ut.band.depth === 0.375, 'shell rock: the type sent with the stone has no depth: ' + JSON.stringify(ut && ut.band));
        B.loadAsset({ itemType: 'tablet', piece: JSON.parse(JSON.stringify(B.P)), types: JSON.parse(JSON.stringify(B.usedTypes())) }); B.refresh(true);
        const bd = B.LAST.parts[0].front.border;
        check(B.P.border.below === 0.25 && bd && bd.band.depth === 0.25 && bd.band.faces.length === 2, 'Below the Polish is not read back with the stone: ' + JSON.stringify(B.P.border));
        // the drawing (2D view and CorelDRAW) and the quote
        const bands = B.exportDesign().parts[0].front.bands.filter(b => b.key === 'main.b_front');
        check(bands.length >= 1 && bands.every(b => b.below === 0.25), 'CorelDRAW is not sent how far the band lies below the polish: ' + JSON.stringify(bands.map(b => b.below)));
        const ln = line();
        check(ln && ln.label === 'Border: Shell Rock, 2 1/2", 1/4" below the polish' && ln.unit === 'linft' && ln.size === '2.5', 'the quote line does not say how far below the polish: ' + JSON.stringify(ln && ln.label));
        mk(T => { T.top = 'top:serp'; T.border = shell('all', { below: 0 }); });
        check(line().label === 'Border: Shell Rock, 2"' && B.exportDesign().parts[0].front.bands.every(b => !('below' in b)), 'a band level with the face says it is below the polish');
        // laid flat: a side and the top are as much narrower where the band lies (a 2" band all round, 3/8" below)
        mk(T => { T.top = 'top:flat'; T.border = shell('all'); });
        const tp = face('top'), lf = face('left'), bt = face('bottom');
        check(tp && near(Math.min(tp.w, tp.h), 8 - 0.375, 1e-4) && lf && near(Math.min(lf.w, lf.h), 8 - 0.375, 1e-4) && bt && near(Math.min(bt.w, bt.h), 8, 1e-4), 'laid flat, the top, a side and the bottom are ' + [tp, lf, bt].map(f => f && f.w.toFixed(3) + ' x ' + f.h.toFixed(3)).join(', '));
        // review, 2026-12-10: a band along the top only. The side laid flat steps out where the band ends, as the 3D view
        // lowers that stretch whole (sb-3d.js wallRuns): no point of it slopes between 3/8" in and the full width
        for (const [what, set] of [['flat, top', T => { T.top = 'top:flat'; T.border = shell('top'); }], ['serp, top', T => { T.top = 'top:serp'; T.border = shell('top'); }],
          ['round corners, top', T => { T.top = 'top:flat'; ['tl', 'tr'].forEach(k => { T.corners[k].type = 'corner:round'; T.corners[k].r = 3; }); T.border = shell('top'); }]]) {
          mk(set);
          const fs2 = facets().filter(f => /^main\.(left|right|c_tl|c_tr)$/.test(f.key));
          check(fs2.length >= 2, 'laid flat, ' + what + ': no side: ' + facets().map(f => f.key).join());
          fs2.forEach(f => f.items.forEach(it => { const P = it.sh.poly;
            // every edge of the outline that is not across the face runs straight along it (a slope changes its width)
            const slope = P.some((q, i) => { const r = P[(i + 1) % P.length], dx = Math.abs(r.x - q.x), dy = Math.abs(r.y - q.y); return dx > 1e-4 && dy > 1e-4; });
            check(!slope, 'laid flat, ' + what + ': the ' + f.key + ' slopes where the band ends instead of stepping: ' + P.map(q => q.x.toFixed(3) + ',' + q.y.toFixed(3)).join(' '));
          }));
          const lf2 = face('left'), xs2 = lf2 ? lf2.items[0].sh.poly.map(q => q.x) : [];
          if (what === 'flat, top') check(lf2 && xs2.some(x => near(x, 8 - 0.375, 1e-4)) && xs2.some(x => near(x, 8, 1e-4)), 'laid flat, flat, top: the left side does not keep both its widths: ' + xs2.join());
        }
      }
      // a type may have both: the outline is cut by its repeat AND the band comes onto the face from that outline
      {
        const N2 = (x, y, hi, ho) => ({ x, y, s: false, hi: hi ? { dx: hi[0], dy: hi[1] } : null, ho: ho ? { dx: ho[0], dy: ho[1] } : null });
        const both = { id: 'job:b-both', kind: 'border', name: 'Scallop Rock', group: 'b_scallop', def: { w: 4, h: 0.75 }, band: { w: 2, finish: 'rock' }, nodes: [N2(0, 1, null, [0.1, -0.75]), N2(0.5, 0, [-0.24, 0], [0.24, 0]), N2(1, 1, [-0.1, -0.75], null)] };
        const plain = mk(T => { T.top = 'top:serp'; }).front, a0 = area(plain.poly);
        B.loadAsset({ itemType: 'tablet', piece: { top: 'top:serp', dims: { length: 36, width: 8, height: 24 }, border: { type: 'job:b-both', where: 'all', pitch: '', depth: '', band: '', faces: 'front' } }, types: [both] }); B.refresh(true);
        const o = B.LAST.parts[0].front, pl = face('front').items[0].sh.poly, ln = line();
        check(o.poly.length > plain.poly.length + 20 && area(o.poly) < a0 - 1 && o.border.band && o.border.band.w === 2 && o.border.pitch === 4, 'a border with a repeat and a band: the outline is not cut, or there is no band');
        check(area(pl) < area(o.poly) - 100 && face('front').w < 33 && !facets().some(f => /\.b_/.test(f.key)) && ln && ln.label === 'Border: Scallop Rock, 2"' && ln.group === 'b_scallop', 'a border with a repeat and a band: the panel or the quote line is wrong: ' + JSON.stringify(ln && ln.label));
      }
      // review 2026-12-10: a band along the top only. It was carried as an edge that runs out at the two top corners, and
      // "an edge that ends against a plain side stays within that side": on a curved side (1.2" segments) and at a check
      // corner (a 2" step) that pinched the band to about an inch at its ends, whatever width was typed, and the drawing
      // did not agree with the panel. The band is as wide as typed all the way along; its interior contour runs on to
      // the stone's outline; the panel, the drawing and the quote agree
      {
        const selfX = pl => { const o3 = (p, q, r) => (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x), n = pl.length; let c = 0; for (let i = 0; i < n; i++) for (let j = i + 2; j < n; j++) { if (i === 0 && j === n - 1) continue; const a = pl[i], b = pl[(i + 1) % n], c2 = pl[j], d = pl[(j + 1) % n]; if (o3(a, b, c2) * o3(a, b, d) < -1e-9 && o3(c2, d, a) * o3(c2, d, b) < -1e-9) c++; } return c; };
        const drawn = () => B.exportDesign().parts[0].front.bands.filter(b => b.key === 'main.b_front');
        const drawnArea = () => drawn().reduce((t, b) => t + area(b.points.map(q => ({ x: q[0], y: q[1] }))), 0);
        for (const w of [2, 5]) {
          // curved sides: the contour is the level line the width below the top, from the outline to the outline
          for (const side of ['side:convex', 'side:concave']) {
            const what = 'shell rock along the top, ' + side + ', ' + w + '"', pt = mk(T => { T.top = 'top:flat'; T.leftType = T.rightType = side; T.leftAmt = T.rightAmt = 2; T.border = shell('top', { band: w }); }), o = pt.front, fr = face('front'), pl = onStone(fr);
            const top = pl.filter(p => near(p.y, 24 - w, 1e-6));
            check(near(fr.h, 24 - w) && top.length >= 2 && pl.every(p => p.y < 24 - w + 1e-6), what + ': the panel does not stop at the line ' + w + '" below the top (it is ' + fr.h + ' tall)');
            check(top.length >= 2 && near(toRun({ x: Math.min(...top.map(p => p.x)), y: 24 - w }, o, ['left']), 0, 1e-6) && near(toRun({ x: Math.max(...top.map(p => p.x)), y: 24 - w }, o, ['right']), 0, 1e-6), what + ': the interior contour does not run to the outline at both sides');
            const inn = drawn()[0] && drawn()[0].inner;
            check(inn && inn.every(q => near(q[1], 24 - w, 1e-3)) && near(drawnArea(), area(o.poly) - area(pl), 0.05) && selfX(pl) === 0, what + ': the band drawn is not the strip between the outline and the panel (band ' + drawnArea().toFixed(2) + ', outline less panel ' + (area(o.poly) - area(pl)).toFixed(2) + ')');
          }
          // check corners: the band is the width typed along the top, not the height of the check's step
          {
            const what = 'shell rock along the top, check corners, ' + w + '"', pt = mk(T => { T.top = 'top:flat'; T.corners.tl.type = T.corners.tr.type = 'corner:check'; T.border = shell('top', { band: w }); }), o = pt.front, fr = face('front'), pl = onStone(fr);
            check(near(fr.h, 24 - w) && near(fr.w, 36) && near(area(pl), 36 * (24 - w), 1e-6), what + ': the panel is ' + fr.w + ' x ' + fr.h + ' (area ' + area(pl) + '), not all of the front below the band');
            check(near(drawnArea(), area(o.poly) - area(pl), 0.05), what + ': the band drawn is not the strip between the outline and the panel');
          }
        }
        // shaped corners with the band along the top only: the corner does not carry the band, the contour is one clean
        // line (it folded back on itself at an OG corner), the same on both sides of the stone
        for (const cn of ['corner:og', 'corner:round', 'corner:check']) for (const top of ['top:flat', 'top:oval', 'top:serp']) {
          const what = 'shell rock along the top, ' + cn + ', ' + top, pt = mk(T => { T.top = top; T.corners.tl.type = T.corners.tr.type = cn; T.border = shell('top'); }), o = pt.front, fr = face('front'), pl = onStone(fr);
          check(selfX(pl) === 0 && near(drawnArea(), area(o.poly) - area(pl), 0.05), what + ': the panel crosses itself, or the band drawn is not the rest of the front');
          const xs = pl.map(p => p.x.toFixed(4) + ',' + p.y.toFixed(4)), mir = pl.map(p => (36 - p.x).toFixed(4) + ',' + p.y.toFixed(4));
          // (where the stone's own outline is the same left and right: an OG corner on a curved top is not, on main either)
          const os = o.poly.map(p => p.x.toFixed(4) + ',' + p.y.toFixed(4)), same = o.poly.every(p => os.includes((36 - p.x).toFixed(4) + ',' + p.y.toFixed(4)));
          check(!same || mir.every(q => xs.includes(q)), what + ': the panel is not the same on the left and on the right');
        }
        // a new Shell Rock border goes along the top and both sides; a new Scalloped one along the top; changing between two
        // of the same sort keeps where it goes, and a stone saved with "the top" keeps it
        const nb = (t, was) => (typeof B.newBorder === 'function' ? B.newBorder(t, was) : {});
        check(nb('border:shell', null).where === 'all' && nb('border:scallop', null).where === 'top', 'a new border starts along ' + nb('border:shell', null).where + ' (Shell Rock) and ' + nb('border:scallop', null).where + ' (Scalloped)');
        check(nb('border:shell', { type: 'border:scallop', where: 'top' }).where === 'all' && nb('border:shell', { type: 'border:shell', where: 'top', faces: 'both' }).where === 'top' && nb('border:shell', { type: 'border:shell', where: 'top', faces: 'both' }).faces === 'both', 'changing the border does not keep, or wrongly keeps, where it goes');
        check(mk(T => { T.top = 'top:flat'; T.border = { type: 'border:shell', where: 'top' }; }).front.border.run === 36, 'a stone saved with Shell Rock along the top no longer has it along the top');
        // the quote: the run is every piece that carries the band, a shaped corner between the top and a side with them
        for (const [cn, r] of [['corner:round', 6], ['corner:round', 3], ['corner:check', 0], ['corner:og', 0]]) for (const where of ['all', 'top']) {
          const what = 'shell rock, ' + cn + (r ? ' ' + r : '') + ', ' + where, pt = mk(T => { T.top = 'top:flat'; ['tl', 'tr'].forEach(k => { T.corners[k].type = cn; if (r) T.corners[k].r = r; }); T.border = shell(where); }), o = pt.front, ln = line();
          const carry = runOf(o, where === 'all' ? ['top', 'left', 'right', 'c_tl', 'c_tr'] : ['top']);
          check(near(o.border.run, carry) && ln && near(ln.qty, ftOf(carry)), what + ': the quote counts ' + o.border.run.toFixed(2) + '", the band runs along ' + carry.toFixed(2) + '"');
          if (where === 'all') check(o.border.run > runOf(o, ['top', 'left', 'right']) + 3, what + ': the corners are not in the run');
        }
      }
      // the 3D view (the real three.js): the band is its own rock pitch surface from the outline in to the interior contour,
      // level with the face along both lines and chipped back into the stone between them (never in front of the panel);
      // the panel is flat; band and panel together cover the outline exactly once; the export is one closed mesh
      {
        let K = null; try { K = kit.loadBuilder({ real: true, pictures: true }); } catch (e) { check(false, 'shell rock: the builder did not load in node with three.js: ' + e.message); }
        if (K && K.C && K.C.T3 && K.C.T3.ok) {
          const { C, THREE: T } = K, X = require(path.join(path.dirname(__dirname), 'proof3d', 'p3-export.js'));
          const cases = [
            ['serp, all', P => { P.top = 'top:serp'; P.border = shell('all'); }, 1],
            ['oval, top, front and back', P => { P.top = 'top:oval'; P.border = shell('top', { faces: 'both', band: 3 }); }, 2],
            ['flat, all, polished sides', P => { P.top = 'top:flat'; ['top', 'left', 'right'].forEach(f => { P.faces['main.' + f] = { finish: 'polished', billing: 'finishing' }; }); P.border = shell('all', { band: 1 }); }, 1],
            ['round corners, top', P => { P.top = 'top:flat'; ['tl', 'tr'].forEach(k => { P.corners[k].type = 'corner:round'; P.corners[k].r = 3; }); P.border = shell('top'); }, 1],
            ['round corners, all', P => { P.top = 'top:flat'; ['tl', 'tr'].forEach(k => { P.corners[k].type = 'corner:round'; P.corners[k].r = 3; }); P.border = shell('all'); }, 1],
            ['ridge, all', P => { P.top = 'top:ridge'; P.rise = 4; P.border = shell('all'); }, 1]
          ];
          for (const [name, set, nb] of cases) {
            const what = 'shell rock in 3D, ' + name, P = C.newPiece('tablet'); P.dims.length = 36; P.dims.height = 24; P.dims.width = 8; set(P); C.P = P;
            let err = ''; try { C.refresh(true); } catch (e) { err = e.message; }
            check(!err, what + ': ' + err); if (err) continue;
            const ms = []; C.T3.group.traverse(o => { if (o.isMesh && o.userData.key) ms.push(o); });
            const a2 = m => { const p = m.geometry.attributes.position, ix = m.geometry.index ? m.geometry.index.array : null, n = ix ? ix.length : p.count; let t = 0; for (let i = 0; i < n; i += 3) { const a = ix ? ix[i] : i, b = ix ? ix[i + 1] : i + 1, c = ix ? ix[i + 2] : i + 2; t += Math.abs((p.getX(b) - p.getX(a)) * (p.getY(c) - p.getY(a)) - (p.getY(b) - p.getY(a)) * (p.getX(c) - p.getX(a))) / 2; } return t; };
            const zs = m => { const p = m.geometry.attributes.position, o = []; for (let i = 0; i < p.count; i++) o.push(p.getZ(i)); return o; };
            const bandsM = ms.filter(m => /\.b_/.test(m.userData.key)), bf = bandsM.filter(m => m.userData.key === 'main.b_front'), fr = ms.filter(m => m.userData.key === 'main.front');
            check(bandsM.length === nb && bf.length === 1 && bandsM.every(m => m.userData.look === 'rock' && m.geometry.userData.rock === true), what + ': the band is not one rock pitch surface on each face that carries it: ' + bandsM.map(m => m.userData.key + ' ' + m.userData.look).join());
            if (bf.length !== 1 || fr.length !== 1) continue;
            const zb = zs(bf[0]), zf = zs(fr[0]);
            // owner, 2026-12-10: the band lies below the polish (3/8", Shell Rock's own): its surface between that and a
            // little deeper (the chips go back in), the step up to the face only on the interior contour (the panel's edge)
            const dep = C.LAST.parts[0].front.border.band.depth, pnl = C.facesSVG(C.LAST.e, C.LAST.parts).facets.find(f => f.key === 'main.front').items[0].sh.poly.map(p => ({ x: p.x + (36 - C.facesSVG(C.LAST.e, C.LAST.parts).facets.find(f => f.key === 'main.front').w) / 2 - 18, y: p.y }));
            const onPanel = (x, y) => { let d = 1e9; for (let i = 0; i < pnl.length; i++) { const a = pnl[i], b = pnl[(i + 1) % pnl.length]; d = Math.min(d, segD({ x, y }, a, b)); } return d; };
            const pb = bf[0].geometry.attributes.position, up = []; for (let i = 0; i < pb.count; i++) if (pb.getZ(i) > 4 - dep + 1e-5) up.push(onPanel(pb.getX(i), pb.getY(i)));
            check(dep === 0.375 && Math.max(...zb) < 4 + 1e-6 && Math.max(...zb) > 4 - 1e-6 && Math.min(...zb) < 4 - dep - 0.05 && Math.min(...zb) > 4 - dep - 0.6 && zb.filter(z => z < 4 - 1e-5).every(z => z < 4 - dep + 1e-5 || up.length), what + ': the band is not ' + dep + '" below the polish and chipped a little further back (z ' + Math.min(...zb).toFixed(3) + ' to ' + Math.max(...zb).toFixed(3) + ')');
            check(up.length > 2 && up.every(d => d < 0.03), what + ': the band stands above ' + dep + '" below the polish away from the interior contour (' + (up.length ? Math.max(...up).toFixed(3) : 'no step') + '" from it)');
            check(zf.every(z => near(z, 4, 1e-5)) && fr[0].userData.look === 'polished' && !fr[0].geometry.userData.rock, what + ': the panel is not a flat polished face');
            const o = C.LAST.parts[0].front, pl = C.facesSVG(C.LAST.e, C.LAST.parts).facets.find(f => f.key === 'main.front').items[0].sh.poly;
            check(near(a2(fr[0]), area(pl), 0.5) && near(a2(bf[0]) + a2(fr[0]), area(o.poly), 0.05), what + ': the band and the panel do not cover the front exactly once (band ' + a2(bf[0]).toFixed(2) + ', panel ' + a2(fr[0]).toFixed(2) + ', outline ' + area(o.poly).toFixed(2) + ')');
            // the same stone twice is chipped the same way
            const first = Array.from(bf[0].geometry.attributes.position.array.slice(0, 300)).join(); C.refresh(true);
            let again = ''; C.T3.group.traverse(m => { if (m.isMesh && m.userData.key === 'main.b_front') again = Array.from(m.geometry.attributes.position.array.slice(0, 300)).join(); });
            check(first === again, what + ': the same stone is chipped differently the second time');
            const root = new T.Group(); root.add(C.T3.group);
            const c = X.collect(root, T), sc = X.finish(c.parts, c.textures.map(() => ({ mime: 'image/jpeg', bytes: new Uint8Array([0xff, 0xd8, 0xff]) }))), s = sc.report.stones[0];
            check(X.problems(sc.report) === null && s && s.closed === true && s.open === 0 && s.inward === 0 && s.zero === 0 && s.nonManifold === 0 && s.tJunctions === 0, what + ': the stone does not export as one closed mesh (a gap or an overlap at the band): ' + JSON.stringify(s));
          }
          // review 2026-12-10: the cases two reviewers found open or wrong. Each must export as one closed mesh, with the
          // front covered exactly once (band and panel, less a through cutout)
          const more = [
            ['convex sides, top, 5"', P => { P.top = 'top:flat'; P.leftType = P.rightType = 'side:convex'; P.leftAmt = P.rightAmt = 2; P.border = shell('top', { band: 5 }); }],
            ['check corners, top, 5"', P => { P.top = 'top:flat'; P.corners.tl.type = P.corners.tr.type = 'corner:check'; P.border = shell('top', { band: 5 }); }],
            ['OG corners, top', P => { P.top = 'top:flat'; P.corners.tl.type = P.corners.tr.type = 'corner:og'; P.border = shell('top'); }],
            ['oval, OG corners, top, 5", front and back', P => { P.top = 'top:oval'; P.corners.tl.type = P.corners.tr.type = 'corner:og'; P.border = shell('top', { band: 5, faces: 'both' }); }],
            ['serp, check corners, top', P => { P.top = 'top:serp'; P.corners.tl.type = P.corners.tr.type = 'corner:check'; P.border = shell('top'); }],
            ['serp, concave sides, top, 5"', P => { P.top = 'top:serp'; P.leftType = P.rightType = 'side:concave'; P.leftAmt = P.rightAmt = 2; P.border = shell('top', { band: 5 }); }],
            ['gothic, convex sides, top, 5"', P => { P.top = 'top:gothic'; P.leftType = P.rightType = 'side:convex'; P.leftAmt = P.rightAmt = 2; P.border = shell('top', { band: 5 }); }],
            ['a cutout across the contour, top, 5"', P => { P.top = 'top:flat'; P.additions = [{ uid: 'h1', def: 'cutout', variant: 'cross', x: 18, y: 20, w: 4, h: 4 }]; P.border = shell('top', { band: 5 }); }],
            // (a band wider than the notch beside it is deep is cut straight down the wall of the notch)
            ['serp, a notch, all, 5"', P => { P.top = 'top:serp'; P.additions = [{ uid: 'a1', def: 'notch', variant: 'center', finish: 'steeled', qty: 1, face: null, dx: 0, dy: 0 }]; P.border = shell('all', { band: 5 }); }],
            ['a notch, top, 5"', P => { P.top = 'top:flat'; P.additions = [{ uid: 'a1', def: 'notch', variant: 'center', finish: 'steeled', qty: 1, face: null, dx: 0, dy: 0 }]; P.border = shell('top', { band: 5 }); }],
            // (owner, 2026-12-10) the band below the polish: an edge cut beside it, the most allowed, and level with the face
            ['a bevel on the bottom edge, all, 3/8" below the polish', P => { P.top = 'top:flat'; P.edges = { 'main.front~bottom': { type: 'edge:bevel', size: '1', finish: 'polished' } }; P.border = shell('all'); }],
            ['a bevel on the left end, top, 3/8" below the polish', P => { P.top = 'top:flat'; P.edges = { 'main.front~left': { type: 'edge:bevel', size: '1', finish: 'polished' } }; P.border = shell('top'); }],
            ['serp, a notch, all, 2", 1" below the polish', P => { P.top = 'top:serp'; P.additions = [{ uid: 'a1', def: 'notch', variant: 'center', finish: 'steeled', qty: 1, face: null, dx: 0, dy: 0 }]; P.border = shell('all', { band: 2, below: 1 }); }],
            ['a notch, top, 5", level with the face', P => { P.top = 'top:flat'; P.additions = [{ uid: 'a1', def: 'notch', variant: 'center', finish: 'steeled', qty: 1, face: null, dx: 0, dy: 0 }]; P.border = shell('top', { band: 5, below: 0 }); }],
            ['ridge, top, front and back, 1/4" below the polish', P => { P.top = 'top:ridge'; P.rise = 4; P.border = shell('top', { faces: 'both', below: 0.25 }); }],
            ['a cutout inside the band, all, 5"', P => { P.top = 'top:flat'; P.additions = [{ uid: 'h1', def: 'cutout', variant: 'cross', x: 18, y: 21.5, w: 3, h: 3 }]; P.border = shell('all', { band: 5 }); }],
            ['ridge, a bevel on the front and left end only', P => { P.top = 'top:ridge'; P.rise = 4; P.edges = { 'main.front~left': { type: 'edge:bevel', size: '1', finish: 'polished' } }; }],
            ['apex, a round on the back and left end only', P => { P.top = 'top:apex'; P.rise = 4; P.edges = { 'main.back~left': { type: 'edge:round', size: '1', finish: 'polished' } }; }],
            ['ridge, a notch', P => { P.top = 'top:ridge'; P.rise = 4; P.additions = [{ uid: 'a1', def: 'notch', variant: 'center', finish: 'steeled', qty: 1, face: null, dx: 0, dy: 0 }]; }]
          ];
          for (const [name, set] of more) {
            const what = 'in 3D, ' + name, P = C.newPiece('tablet'); P.dims.length = 36; P.dims.height = 24; P.dims.width = 8; set(P); C.P = P;
            let err = ''; try { C.refresh(true); } catch (e) { err = e.message; }
            check(!err, what + ': ' + err); if (err) continue;
            const ms = []; C.T3.group.traverse(o => { if (o.isMesh && o.userData.key) ms.push(o); });
            const a2 = m => { const p = m.geometry.attributes.position, ix = m.geometry.index ? m.geometry.index.array : null, n = ix ? ix.length : p.count; let t = 0; for (let i = 0; i < n; i += 3) { const a = ix ? ix[i] : i, b = ix ? ix[i + 1] : i + 1, c = ix ? ix[i + 2] : i + 2; t += Math.abs((p.getX(b) - p.getX(a)) * (p.getY(c) - p.getY(a)) - (p.getY(b) - p.getY(a)) * (p.getX(c) - p.getX(a))) / 2; } return t; };
            const box = (m, k) => { const p = m.geometry.attributes.position; let lo = 1e9, hi = -1e9; for (let i = 0; i < p.count; i++) { const v = k === 0 ? p.getX(i) : k === 1 ? p.getY(i) : p.getZ(i); lo = Math.min(lo, v); hi = Math.max(hi, v); } return [lo, hi]; };
            const pt = C.LAST.parts[0], o = pt.front, holes = (pt.holes || []).reduce((t, hh) => t + area(hh), 0);
            if (P.border) {
              const cov = ms.filter(m => /^main\.(b_front|front)$/.test(m.userData.key)).reduce((t, m) => t + a2(m), 0);
              // (an edge cut on the front takes its own strip of it)
              if (!P.edges) check(near(cov, area(o.poly) - holes, 0.05), what + ': the band and the panel cover ' + cov.toFixed(2) + ' of the front, not ' + (area(o.poly) - holes).toFixed(2) + ' (the outline less its cutouts)');
            } else {
              // a crown top: no leftover level face under the Top's key, every slope from the full front line
              const tf = ms.filter(m => m.userData.key === 'main.t_front'), keys = ['t_front', 't_back', 't_left', 't_right'];
              check(!ms.some(m => m.userData.key === 'main.top'), what + ': a face is keyed main.top, which has no page');
              check(tf.length >= 1 && tf.every(m => near(box(m, 2)[1], 4, 1e-5) && near(box(m, 2)[0], 0, 1e-5)), what + ': the front slope does not start at the front line of the stone');
              if (/notch/.test(name)) {
                // two lengths of the crown, one on each piece of the top, none over the notch; no slope twice in one place
                check(keys.every(k => ms.filter(m => m.userData.key === 'main.' + k).length === 2), what + ': not two of each slope: ' + ms.map(m => m.userData.key).join());
                const xs = tf.map(m => box(m, 0)).sort((a, b) => a[0] - b[0]);
                check(xs.length === 2 && near(xs[0][0], -18, 1e-5) && near(xs[0][1], -3, 1e-5) && near(xs[1][0], 3, 1e-5) && near(xs[1][1], 18, 1e-5), what + ': the front slopes are over ' + JSON.stringify(xs) + ', not over each piece of the top');
              }
            }
            const root = new T.Group(); root.add(C.T3.group);
            const c = X.collect(root, T), sc = X.finish(c.parts, c.textures.map(() => ({ mime: 'image/jpeg', bytes: new Uint8Array([0xff, 0xd8, 0xff]) }))), s = sc.report.stones[0];
            check(X.problems(sc.report) === null && s && s.closed === true && s.open === 0 && s.inward === 0 && s.zero === 0 && s.nonManifold === 0 && s.tJunctions === 0, what + ': the stone does not export as one closed mesh: ' + JSON.stringify(s));
          }
          // owner, 2026-12-10: tops made of a front and a side profile. Each exports as one closed mesh with the walls, and
          // holds the stone it should (the body and what is under the lower of the two lines)
          {
            const N2 = (x, y, hi, ho) => ({ x, y, s: false, hi: hi ? { dx: hi[0], dy: hi[1] } : null, ho: ho ? { dx: ho[0], dy: ho[1] } : null });
            const TRI = [N2(0, 0), N2(0.5, 1), N2(1, 0)], RIDGE = [N2(0, 0), N2(0.2, 1), N2(0.8, 1), N2(1, 0)], OFF = [N2(0, 0), N2(0.25, 1), N2(1, 0)], FLAT = [N2(0, 0), N2(0.25, 1), N2(0.75, 1), N2(1, 0)];
            const ROUND = [N2(0, 0, null, [0, 0.55]), N2(0.5, 1, [-0.28, 0], [0.28, 0]), N2(1, 0, [0, 0.55], null)], CURVE = [N2(0, 0, null, [0.2, 0.6]), N2(0.5, 1, [-0.2, 0], [0.2, 0]), N2(1, 0, [-0.2, 0.6], null)];
            // (the off-centre apex is a pyramid; the flat-topped ridge is 288 sq in at the shoulder, 86.4 on top, 172.8 half way up)
            // (polished all round, so the stone holds exactly its own volume: rock pitch is chipped)
            const pol = {}; ['top', 'left', 'right'].forEach(k => { pol['main.' + k] = { finish: 'polished', billing: 'finishing' }; });
            const body = 36 * 8 * 20, two = [
              ['an off-centre apex', TRI, OFF, null, body + 36 * 8 * 4 / 3],
              ['a flat-topped ridge', RIDGE, FLAT, null, body + 4 / 6 * (288 + 86.4 + 4 * 172.8)],
              ['a rounded ridge', RIDGE, ROUND, null, 0],
              ['a curved front under a rounded side', CURVE, ROUND, null, 0],
              ['a side that stops over the shoulder, a gable front', [N2(0, 0.5), N2(0.3, 1), N2(1, 1)], [N2(0, 0.5), N2(0.5, 1), N2(1, 0.25)], null, 0],
              ['a level step in the side, a step in the front', [N2(0, 0), N2(0.3, 0.5), N2(0.6, 0.5), N2(0.6, 1), N2(1, 1)], [N2(0, 0), N2(0.2, 0.5), N2(0.4, 0.5), N2(0.5, 1), N2(1, 0)], null, 0],
              ['an off-centre ridge, a bevel on the front and top, a notch', RIDGE, OFF, P => { P.edges = { 'main.front~top': { type: 'edge:bevel', size: '1', finish: 'polished' } }; P.additions = [{ uid: 'a1', def: 'notch', variant: 'center', finish: 'steeled', qty: 1, face: null, dx: 0, dy: 0 }]; }, 0]
            ];
            two.forEach(([name, nodes, side, set, vol], k) => {
              const what = 'two profiles in 3D, ' + name, id = 'job:two' + k; let err = '';
              try { C.loadAsset({ itemType: 'tablet', piece: { top: id, rise: 4, dims: { length: 36, width: 8, height: 24 }, faces: pol }, types: [{ id, kind: 'top', name, crown: true, nodes, side }] }); if (set) set(C.P); C.refresh(true); } catch (e) { err = e.message; }
              check(!err, what + ': ' + err); if (err) return;
              const ms = []; C.T3.group.traverse(o => { if (o.isMesh && o.userData.key) ms.push(o); });
              check(!ms.some(m => m.userData.key === 'main.top') && ms.some(m => m.userData.key === 'main.t_front') && (name !== 'a flat-topped ridge' || ms.filter(m => m.userData.key === 'main.t_flat').length === 1), what + ': the meshes of the top are ' + ms.map(m => m.userData.key).filter(x => /\.t/.test(x)).join());
              let ymax = -1; ms.forEach(o => { const b = new T.Box3().setFromObject(o); ymax = Math.max(ymax, b.max.y); });
              check(Math.abs(ymax - 24) < 1e-4, what + ': the stone in 3D is ' + ymax + ' tall, not the Height (24)');
              const root = new T.Group(); root.add(C.T3.group);
              const c = X.collect(root, T), sc = X.finish(c.parts, c.textures.map(() => ({ mime: 'image/jpeg', bytes: new Uint8Array([0xff, 0xd8, 0xff]) }))), s = sc.report.stones[0];
              check(X.problems(sc.report) === null && s && s.closed === true && s.open === 0 && s.inward === 0 && s.zero === 0 && s.nonManifold === 0 && s.tJunctions === 0, what + ': the stone does not export as one closed mesh: ' + JSON.stringify(s));
              if (vol && s) check(Math.abs(s.volume - vol) < 0.01, what + ': the stone holds ' + s.volume + ' cubic inches, not ' + vol.toFixed(3));
            });
          }
          // owner, 2026-12-10: the defects the round before left open, each with its case, and a sweep of the common stones
          {
            // one 36 x 8 x 24 tablet with a polished front: built, its meshes, and what the export says of it (t: how long that took)
            const stone = set => {
              const P = C.newPiece('tablet'); P.top = 'top:flat'; P.dims.length = 36; P.dims.height = 24; P.dims.width = 8; P.faces['main.front'] = { finish: 'polished', billing: 'finishing' }; set(P); C.P = P;
              const r = { err: '', ms: [], s: null, prob: null, t: 0 };
              try { C.refresh(true); } catch (e) { r.err = e.message; return r; }
              C.T3.group.traverse(o => { if (o.isMesh && o.userData.key) r.ms.push(o); });
              r.o = C.LAST.parts[0].front;
              const t0 = Date.now(), root = new T.Group(); root.add(C.T3.group);
              try { const c = X.collect(root, T), sc = X.finish(c.parts, c.textures.map(() => ({ mime: 'image/jpeg', bytes: new Uint8Array([0xff, 0xd8, 0xff]) }))); r.s = sc.report.stones[0]; r.rep = sc.report; r.prob = X.problems(sc.report); } catch (e) { r.err = 'the export: ' + e.message; }
              r.t = Date.now() - t0; return r;
            };
            const shut = r => !r.err && r.prob === null && !!r.s && r.s.closed === true && r.s.open === 0 && r.s.inward === 0 && r.s.zero === 0 && r.s.nonManifold === 0 && r.s.tJunctions === 0;
            const why = r => r.err || JSON.stringify(r.s);
            // how much of the front every surface that faces it covers, seen from the front (band, panel, edge strips, corners):
            // the outline's area when they tile it with no gap and no overlap (polished sides: rock pitch bulges)
            const cover = r => r.ms.reduce((t, m) => { const p = m.geometry.attributes.position, ix = m.geometry.index ? m.geometry.index.array : null, n = ix ? ix.length : p.count; for (let i = 0; i < n; i += 3) { const a = ix ? ix[i] : i, b = ix ? ix[i + 1] : i + 1, c = ix ? ix[i + 2] : i + 2; if (p.getZ(a) + p.getZ(b) + p.getZ(c) > 0) t += ((p.getX(b) - p.getX(a)) * (p.getY(c) - p.getY(a)) - (p.getY(b) - p.getY(a)) * (p.getX(c) - p.getX(a))) / 2; } return t; }, 0);
            const pol = P => ['top', 'left', 'right'].forEach(f => { P.faces['main.' + f] = { finish: 'polished', billing: 'finishing' }; });
            const cnr = (P, type, size) => ['tl', 'tr'].forEach(k => { P.corners[k].type = 'corner:' + type; if (size) { P.corners[k].r = size; P.corners[k].w = size; P.corners[k].d = size; } });
            const scal = where => ({ type: 'border:scallop', where, pitch: '', depth: '', band: '', faces: 'front' });
            const bevels = (P, list) => { P.edges = {}; list.forEach(([k, type, size]) => { P.edges['main.front~' + k] = { type, size, finish: 'polished' }; }); };
            // 1, 2. Shell Rock over round corners (the 1" a new corner has, and 2"), along the top and along the top and both
            // sides: 26 open edges after 30 s. The stone was built closed; the export's sealing went round in rings (p3-mesh.js)
            for (const rad of [0, 2]) for (const where of ['top', 'all']) {
              const what = 'shell rock, round corners' + (rad ? ' of ' + rad + '"' : '') + ', ' + where, r = stone(P => { cnr(P, 'round', rad); P.border = shell(where); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r));
              check(r.t < 10000, what + ': the export took ' + r.t + ' ms');
            }
            // 3. Scalloped under a Ridge or Apex top is cut down the sides only: the slopes sit on a straight line
            for (const top of ['ridge', 'apex']) for (const where of ['top', 'all']) {
              const what = 'scalloped under the ' + top + ' top, ' + where, r = stone(P => { P.top = 'top:' + top; P.rise = 4; P.border = scal(where); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); if (r.err) continue;
              const tp = r.o.pieces.filter(pc => pc.tag === 'top'), sd = r.o.pieces.filter(pc => pc.tag === 'left' || pc.tag === 'right'), ln = C.LAST.q.lines.find(l => l.key === 'main.border');
              check(tp.length === 1 && tp[0].p.length === 2 && !!r.o.crown, what + ': the line the slopes rise from is cut');
              if (where === 'top') check(sd.every(pc => pc.p.length === 2) && !r.o.border && !ln, what + ': a side is cut, or the quote has a border');
              else check(sd.length === 2 && sd.every(pc => pc.p.length > 10) && !!r.o.border && near(r.o.border.run, 40, 1e-6) && !!ln && near(ln.qty, ftOf(40), 1e-6), what + ': the sides are not both cut, or the quote does not count the two sides (40"): ' + (r.o.border ? r.o.border.run : 'no border'));
              const ks = C.facesSVG(C.LAST.e, C.LAST.parts).facets.map(f => f.key);
              check(ks.length === new Set(ks).size && ks.includes('main.front') && ks.includes('main.t_front'), what + ': the faces laid flat are ' + ks.join());
            }
            // (the same border on a top that does not slope to the front and back is still cut along the top)
            { const r = stone(P => { P.top = 'top:gable'; P.rise = 4; P.border = scal('top'); }), tp = r.err ? [] : r.o.pieces.filter(pc => pc.tag === 'top');
              check(shut(r) && tp.length === 1 && tp[0].p.length > 10 && !!r.o.border && r.o.border.run > 36, 'scalloped under a gable top is no longer cut along the top'); }
            // 4. a Bevel on the top with a 2" Bevel on a side arris: 63 open edges (flat) and 41 (ridge) after 30 s. The export's
            // sealing split three points in one line again and again; under a Ridge top the level face between the slope's
            // line and the deeper cut at the corner was missing as well (crownStep)
            for (const top of ['flat', 'ridge']) for (const sides of [['left'], ['left', 'right']]) {
              const what = 'a Bevel on the top with a 2" Bevel on ' + sides.join(' and ') + ', ' + top + ' top', r = stone(P => { P.top = 'top:' + top; P.rise = 4; bevels(P, [['top', 'edge:bevel', '1']].concat(sides.map(k => [k, 'edge:bevel', '2']))); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r));
              check(r.t < 10000, what + ': the export took ' + r.t + ' ms (its time limit is 30 s)');
            }
            // 5. Shell Rock along the top only, a real edge on both side arrises, shaped corners: band, edge strips, corners and
            // panel tile the front (sharp, round and check corners; OG corners with the band at its own 2" and a Bevel).
            // Still open, and not asked of here: OG corners with a Margin, or with a band wider than the corner (docs: Later)
            for (const [top, cn, ed, band] of [['flat', 'sharp', 'edge:bevel', 5], ['flat', 'round', 'edge:bevel', 2], ['flat', 'round', 'edge:margin', 5], ['flat', 'check', 'edge:bevel', 5], ['flat', 'check', 'edge:margin', 2], ['flat', 'og', 'edge:bevel', 2], ['serp', 'round', 'edge:round', 5], ['serp', 'check', 'edge:margin', 5]]) {
              const what = 'shell rock along the top of ' + band + '", ' + ed + ' on both side arrises, ' + cn + ' corners, ' + top + ' top';
              const r = stone(P => { P.top = 'top:' + top; pol(P); cnr(P, cn, cn === 'sharp' ? 0 : 2); P.border = shell('top', { band }); bevels(P, ['left', 'right'].map(k => [k, ed, ed === 'edge:margin' ? '' : '1'])); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); if (r.err) continue;
              check(r.ms.some(m => m.userData.key === 'main.b_front') && r.ms.some(m => m.userData.key === 'main.e_front~left') && r.ms.some(m => m.userData.key === 'main.e_front~right'), what + ': the band or an edge is not there: ' + r.ms.map(m => m.userData.key).join());
              check(near(cover(r), area(r.o.poly), 0.01), what + ': the band, the edges and the panel cover ' + cover(r).toFixed(3) + ' of the front, not ' + area(r.o.poly).toFixed(3));
            }
            // an edge on both side arrises only, shaped corners: the plain top keeps no strip of the face (a round corner's
            // last leg left it 0.005" all along; the export ran to its time limit and refused the stone)
            for (const cn of ['round', 'og']) for (const [ed, size] of [['edge:bevel', '1'], ['edge:margin', '']]) {
              const what = ed + ' on both side arrises, ' + cn + ' corners', r = stone(P => { pol(P); cnr(P, cn, 2); bevels(P, ['left', 'right'].map(k => [k, ed, size])); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); if (r.err) continue;
              check(near(cover(r), area(r.o.poly), 0.01), what + ': the edges and the panel cover ' + cover(r).toFixed(3) + ' of the front, not ' + area(r.o.poly).toFixed(3));
              const fr = r.ms.find(m => m.userData.key === 'main.front'), bx = fr ? new T.Box3().setFromObject(fr) : null;
              check(!!bx && near(bx.max.y, 24, 1e-9), what + ': the panel stops ' + (bx ? (24 - bx.max.y).toFixed(4) : '?') + '" short of the plain top');
            }
            // 6. an OG corner on a top that rises from the corner: there on both sides, the same left and right, the stone
            // its full Height (on the right it ran on to the far corner and took the top with it: 22.29" tall, no left corner)
            for (const top of ['serp', 'oval', 'gable']) {
              const what = 'OG corners on the ' + top + ' top', r = stone(P => { P.top = 'top:' + top; P.rise = 4; cnr(P, 'og', 2); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); if (r.err) continue;
              const cl = r.o.pieces.find(pc => pc.tag === 'c_tl'), cr = r.o.pieces.find(pc => pc.tag === 'c_tr'), tp = r.o.pieces.find(pc => pc.tag === 'top'), ys = r.o.poly.map(p => p.y);
              check(!!cl && !!cr && cl.p.length === cr.p.length && cl.p.every((p, i) => { const q = cr.p[cr.p.length - 1 - i]; return near(p.x, 36 - q.x, 1e-6) && near(p.y, q.y, 1e-6); }), what + ': the corners are not the same left and right (' + (cl ? cl.p.length : 0) + ' and ' + (cr ? cr.p.length : 0) + ' points)');
              check(near(Math.max(...ys), 24, 1e-6) && !!tp && Math.abs(tp.p[0].x - tp.p[tp.p.length - 1].x) > 28, what + ': the stone is ' + Math.max(...ys).toFixed(2) + ' tall, not 24, or the top is not between the two corners');
              // each corner ends 2" down the side, and on the top near its own corner
              if (cl && cr) check(near(cl.p[cl.p.length - 1].x, 0, 1e-6) && near(cr.p[0].x, 36, 1e-6) && near(cl.p[cl.p.length - 1].y, cr.p[0].y, 1e-6) && cl.p[0].x < 4 && cr.p[cr.p.length - 1].x > 32, what + ': a corner does not end on the side and on the top beside it');
            }
            // (on a level top the OG corner is as it was: 2" along the top, 2" down the side)
            { const r = stone(P => { cnr(P, 'og', 2); }), cl = r.err ? null : r.o.pieces.find(pc => pc.tag === 'c_tl');
              check(!!cl && near(cl.p[0].x, 2, 1e-6) && near(cl.p[0].y, 24, 1e-6) && near(cl.p[cl.p.length - 1].x, 0, 1e-6) && near(cl.p[cl.p.length - 1].y, 22, 1e-6), 'the OG corner on a level top changed'); }
            // (docs\Later.md, 2026-12-10: 6 of 12 Shell Rock stones along the top with OG corners and an edge on both side
            // arrises exported with 3 to 5 open edges; the fold at the OG corner was closed up 8 runs at a time and left
            // folded. With 40 passes (insetRing) they export closed. Whether they tile the front exactly is still open there)
            for (const [top, ed, band] of [['flat', 'edge:bevel', 5], ['flat', 'edge:margin', 2], ['flat', 'edge:margin', 5], ['flat', 'edge:round', 5], ['serp', 'edge:margin', 2], ['serp', 'edge:margin', 5]]) {
              const what = 'shell rock along the top of ' + band + '", ' + ed + ' on both side arrises, OG corners, ' + top + ' top';
              const r = stone(P => { P.top = 'top:' + top; pol(P); cnr(P, 'og', 2); P.border = shell('top', { band }); bevels(P, ['left', 'right'].map(k => [k, ed, ed === 'edge:margin' ? '' : '1'])); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); if (r.err) continue;
              // (measured again 2026-12-10: they tile the front exactly, and the edge strips are the same left and right)
              check(near(cover(r), area(r.o.poly), 0.01), what + ': the band, the edges and the panel cover ' + cover(r).toFixed(3) + ' of the front, not ' + area(r.o.poly).toFixed(3));
            }
            // (docs\Later.md, second review 2026-12-10, the cases still open, each closed now)
            {
              const size = (P, L, W, H, rise) => { P.dims.length = L; P.dims.width = W; P.dims.height = H; P.rise = rise; };
              const margins = P => bevels(P, [['left', 'edge:margin', ''], ['right', 'edge:margin', '']]);
              // owner, 2026-12-14: the new Shell Rock band picks its own edges (b.sides, any of top/bottom/left/right)
              const shband = (sides, more) => Object.assign({ type: 'border:shell', pitch: '', depth: '', band: '', below: '', faces: 'front', sides }, more || {});
              // owner, 2026-12-14: the polish margin for the top of a tablet's (or slant's) ends is the Margin edge on the
              // end-top edges. It must run DOWN the end (a polished band below the top), not across the top: the Margin's def
              // keeps its sized dimension down the side (def.h > def.w), so edgeGet lays the band on the end, not the top face.
              { const md = C.typeOf('edge:margin', 'edge').def; check(md && md.h > md.w, 'the Margin edge no longer runs down the side (def.h > def.w): a Margin on an end-top edge would polish across the top, not a band down the end'); }
              const endTop = P => { P.edges = { 'main.top~left': { type: 'edge:margin', size: '2', finish: 'polished' }, 'main.top~right': { type: 'edge:margin', size: '2', finish: 'polished' } }; };
              for (const [what, set] of [
                // a fold closed up at an OG corner left its point 0.0015" from the next (insetRing: points under 0.004" made one)
                ['shell rock all round, 4" OG corners, serpentine top 24 x 6 x 18', P => { size(P, 24, 6, 18, 3); P.top = 'top:serp'; cnr(P, 'og', 4); P.border = shell('all', { band: 2 }); }],
                ['shell rock all round, 2" OG corners, oval top 24 x 6 x 18', P => { size(P, 24, 6, 18, 3); P.top = 'top:oval'; cnr(P, 'og', 2); P.border = shell('all', { band: 2 }); }],
                // the band's end put a point 0.016" from a point of the corner (bandEnds: that point is moved there)
                ['shell rock 1" along the top, 4" OG corners, oval top 48 x 10 x 30', P => { size(P, 48, 10, 30, 5); P.top = 'top:oval'; cnr(P, 'og', 4); P.border = shell('top', { band: 1 }); }],
                ['shell rock 2" along the top, 6" OG corners, oval top 48 x 10 x 30', P => { size(P, 48, 10, 30, 5); P.top = 'top:oval'; cnr(P, 'og', 6); P.border = shell('top', { band: 2 }); }],
                ['shell rock 1" along the top, 4" round corners, serpentine top 48 x 10 x 30', P => { size(P, 48, 10, 30, 5); P.top = 'top:serp'; cnr(P, 'round', 4); P.border = shell('top', { band: 1 }); }],
                // the Margin's 0.0019" chamfer lay 0.0007" from the hip line (p3-mesh.js inLine: four triangles on one edge)
                ['a Margin on both side arrises, apex top 24 x 6 x 18', P => { size(P, 24, 6, 18, 4); P.top = 'top:apex'; margins(P); }],
                ['a Margin on both side arrises, apex top 48 x 10 x 30', P => { size(P, 48, 10, 30, 3); P.top = 'top:apex'; margins(P); }],
                // the Margin's mitre with the OG corner's first leg lay on that leg (insetRing: a leg with a hair of width has none)
                ['a Margin on both side arrises, 2" OG corners, serpentine top 24 x 6 x 18', P => { size(P, 24, 6, 18, 4); P.top = 'top:serp'; cnr(P, 'og', 2); margins(P); }],
                // (that leg is 0.003" wide on a Gable or an Oval top: it is left, as taking it away folded the strip the same way)
                ['a Margin on both side arrises, 2" OG corners, gable top 24 x 6 x 18', P => { size(P, 24, 6, 18, 3); P.top = 'top:gable'; cnr(P, 'og', 2); margins(P); }],
                ['a Margin on both side arrises, 2" OG corners, oval top', P => { P.top = 'top:oval'; cnr(P, 'og', 2); margins(P); }],
                // a few from the sweep of tops, corners, borders and edges (2026-12-10, 3,780 stones in three sizes; docs\Later.md)
                ['a bevel along the middle half of the top, 2" round corners', P => { cnr(P, 'round', 2); P.edges = { 'main.front~top': { type: 'edge:bevel', size: '1', finish: 'polished', run: { from: 9, to: 27, out: 0 } } }; }],
                ['a Scalloped border all round with no margin, check corners, apex top, a Margin on both side arrises', P => { P.top = 'top:apex'; cnr(P, 'check', 2); P.border = Object.assign(scal('all'), { margin: 0 }); margins(P); }],
                ['Shell Rock all round, 6" OG corners, oval top 48 x 10 x 30, 1" bevels', P => { size(P, 48, 10, 30, 5); P.top = 'top:oval'; cnr(P, 'og', 6); P.border = shell('all'); bevels(P, [['top', 'edge:bevel', '1'], ['left', 'edge:bevel', '1'], ['right', 'edge:bevel', '1']]); }],
                ['a Scalloped border along the top, 6" round corners, serpentine top 24 x 6 x 18', P => { size(P, 24, 6, 18, 3); P.top = 'top:serp'; cnr(P, 'round', 6); P.border = scal('top'); }],
                // a polish margin for the top of the ends: the Margin edge on the top~end edges, a polished band down each end
                ['a Margin along the top of both ends, flat top', P => { endTop(P); }],
                ['a Margin along the top of both ends, serpentine top', P => { P.top = 'top:serp'; endTop(P); }],
                // owner, 2026-12-14: the new Shell Rock band picks its own edges. Every subset is watertight, the bottom
                // included (the old band never ran it), and a full four-edge ring round the panel (bandRuns: an annulus)
                ['shell rock along the bottom only', P => { P.border = shband(['bottom']); }],
                ['shell rock along the bottom and both ends', P => { P.border = shband(['bottom', 'left', 'right']); }],
                ['shell rock along the left end only', P => { P.border = shband(['left']); }],
                ['shell rock along the top and bottom', P => { P.border = shband(['top', 'bottom']); }],
                ['shell rock as a full ring on all four edges', P => { P.border = shband(['top', 'bottom', 'left', 'right']); }],
                ['shell rock full ring, polished sides, 3" band', P => { pol(P); P.border = shband(['top', 'bottom', 'left', 'right'], { band: 3 }); }],
                ['shell rock full ring on both faces, round corners, serpentine top', P => { P.top = 'top:serp'; cnr(P, 'round', 3); P.border = shband(['top', 'bottom', 'left', 'right'], { faces: 'both' }); }],
                ['shell rock full ring, OG corners', P => { cnr(P, 'og', 2); P.border = shband(['top', 'bottom', 'left', 'right']); }]
              ]) { const r = stone(set); check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); }
              // the full ring runs every edge, so it is longer than the open top-and-both-sides band, and it is one rock surface
              { const all4 = stone(P => { P.border = shband(['top', 'bottom', 'left', 'right']); }), tlr = stone(P => { P.border = shband(['top', 'left', 'right']); });
                check(shut(all4) && !all4.err && all4.o.border && tlr.o.border && all4.o.border.run > tlr.o.border.run + 1,
                  'shell rock on all four edges does not run further than the top and both sides (run ' + (all4.o.border ? all4.o.border.run.toFixed(2) : 'none') + ' vs ' + (tlr.o.border ? tlr.o.border.run.toFixed(2) : 'none') + ')');
                check(all4.ms.filter(m => m.userData.key === 'main.b_front').length === 1 && all4.ms.some(m => m.userData.key === 'main.front'),
                  'the full ring is not one band surface with a panel inside it: ' + all4.ms.map(m => m.userData.key).join()); }
              // a band picked on the bottom alone makes a band (the bottom edge used to carry none)
              { const bo = stone(P => { P.border = shband(['bottom']); });
                check(shut(bo) && bo.o.border && bo.o.border.run > 0, 'shell rock along the bottom only makes no band'); }
              // a tablet on a base with a Bevel Front: the tablet's bottom lies on the base and is left out of the file on purpose,
              // which is not a gap (Export 3D and Make AR file say nothing), and the base is closed
              const P = C.newPiece('tablet'); P.top = 'top:serp'; P.dims.length = 36; P.dims.height = 24; P.dims.width = 8; P.rise = 4; cnr(P, 'og', 2); P.border = scal('all'); C.P = P; C.refresh(true);
              const B = C.newPiece('base'); B.dims.length = 48; B.dims.width = 14; B.dims.height = 8; B.edges = { 'main.front~top': { type: 'edge:bevelfront', size: '', finish: 'polished' } }; K.win.SBPlace.addPiece(C.ROOT, 'base', B); C.refresh(true);
              const root = new T.Group(); root.add(C.T3.group);
              const c = X.collect(root, T), rep = X.finish(c.parts, c.textures.map(() => ({ mime: 'image/jpeg', bytes: new Uint8Array([0xff, 0xd8, 0xff]) }))).report, [ts, bs] = rep.stones;
              check(rep.stones.length === 2 && ts.open > 0 && ts.leftOut === ts.open && ts.gaps === 0 && ts.nonManifold === 0 && bs.open === 0 && bs.gaps === 0 && bs.nonManifold === 0 && X.gaps(rep) === '',
                'a tablet on a base with a Bevel Front: the tablet\'s bottom is left out on purpose and nothing else is open: ' + JSON.stringify(rep.stones.map(s => [s.name, s.open, s.leftOut, s.gaps, s.nonManifold])));
            }
            // owner, 2026-12-10: the Scalloped border's bevelled margin in 3D: its own surface on the faces it is on, and the
            // margin, the panel and the corners tile the front with no gap and no overlap; the stone exports closed (a 1" bevel
            // round the top corner of a stone scalloped along the top and both sides folded over 20 short runs: insetRing)
            for (const [top, cn, where, more] of [['flat', 'sharp', 'top', {}], ['flat', 'sharp', 'all', { faces: 'both' }], ['serp', 'check', 'all', { margin: 2, mdepth: 1 }], ['oval', 'round', 'all', { mfinish: 'steeled' }], ['gable', 'og', 'top', { margin: 0.5, mdepth: 0.25 }]]) {
              const what = 'scalloped margin in 3D, ' + top + ' top, ' + cn + ' corners, ' + where + ' ' + JSON.stringify(more);
              const r = stone(P => { P.top = 'top:' + top; P.rise = 4; pol(P); cnr(P, cn, cn === 'sharp' ? 0 : 2); P.border = Object.assign(scal(where), more); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); if (r.err) continue;
              const mf = r.ms.filter(m => m.userData.key === 'main.b_front'), mb = r.ms.some(m => m.userData.key === 'main.b_back');
              check(mf.length > 0 && mf.every(m => m.userData.look === (more.mfinish || 'polished')) && mb === (more.faces === 'both'), what + ': the margin is not its own surface on the right faces: ' + r.ms.map(m => m.userData.key + '/' + m.userData.look).join());
              check(near(cover(r), area(r.o.poly), 0.01), what + ': the margin, the corners and the panel cover ' + cover(r).toFixed(3) + ' of the front, not ' + area(r.o.poly).toFixed(3));
            }
            // owner, 2026-12-10: an edge that runs part of its side, ending square or running out; and a profile with a finish
            // per segment. Each exports as one closed mesh; the edge is built, laid flat, drawn and quoted only where it runs
            {
              const E = (type, size, more) => Object.assign({ type, size, finish: 'polished' }, more || {});
              const runs = [
                ['a 1" Bevel on the top from 6" to 24", square', { 'main.front~top': E('edge:bevel', '1', { run: { from: 6, to: 24, out: 0 } }) }, 'main.e_front~top', 6, 24],
                ['a 1" Bevel on the top from 6" to 24", running out over 3"', { 'main.front~top': E('edge:bevel', '1', { run: { from: 6, to: 24, out: 3 } }) }, 'main.e_front~top', 6, 24],
                ['a 1" Bevel on the top from the left corner to 20", Bevels on both sides', { 'main.front~top': E('edge:bevel', '1', { run: { from: 0, to: 20, out: 0 } }), 'main.front~left': E('edge:bevel', '1') }, 'main.e_front~top', 0, 20],
                ['a 1" Bevel on the top from 10" to the right corner, Bevels on both sides', { 'main.front~top': E('edge:bevel', '1', { run: { from: 10, to: 36, out: 0 } }), 'main.front~left': E('edge:bevel', '1') }, 'main.e_front~top', 10, 36],
                ['a 2" Ogee on both sides from 4" to 18", running out over 1"', { 'main.front~left': E('edge:ogee', '2', { run: { from: 4, to: 18, out: 1 } }) }, 'main.e_front~left', 4, 18],
                ['a 1" Round-Over on the back top from 2" to 10"', { 'main.back~top': E('edge:round', '1', { run: { from: 2, to: 10, out: 0 } }) }, 'main.e_back~top', 2, 10]
              ];
              for (const [name, edges, key, from, to] of runs) for (const polished of [false, true]) {
                const what = 'part run, ' + name + (polished ? ', polished sides' : ''), r = stone(P => { if (polished) pol(P); P.edges = JSON.parse(JSON.stringify(edges)); });
                check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); if (r.err || polished) continue;
                const ln = C.LAST.q.lines.find(l => l.key === key), len = Math.max(/Bevel/.test(name) ? 36 : 24, to - from); // a Bevel's least is 36"
                check(!!ln && ln.label.includes(', ' + from + '" to ' + to + '"') && near(ln.qty, len / 12, 1e-6), what + ': the quote line is ' + JSON.stringify(ln && { label: ln.label, qty: ln.qty }));
                check(C.quoteAsks().main.finishing.some(a => a.kind === 'edge' && a.key === key && a.run && a.run.from === from && a.run.to === to), what + ': the quote ask does not say where it runs');
              }
              // the front laid flat has the notch only where the top's 1" Bevel runs; the drawing has it there only; the edge
              // laid flat is the length it runs
              {
                const r = stone(P => { P.edges = { 'main.front~top': E('edge:bevel', '1', { run: { from: 6, to: 24, out: 0 } }) }; });
                const fs = r.err ? [] : C.facesSVG(C.LAST.e, C.LAST.parts).facets, fr = fs.find(f => f.key === 'main.front'), ef = fs.find(f => f.key === 'main.e_front~top');
                const pl = fr ? fr.items[0].sh.poly : [], has = (x, y) => pl.some(p => near(p.x, x, 1e-6) && near(p.y, y, 1e-6));
                check(!!fr && has(6, 24) && has(6.02, 23) && has(23.98, 23) && has(24, 24) && pl.filter(p => p.y < 24 - 1e-6 && p.y > 22.5).length === 2 && near(area(pl), 36 * 24 - 17.98, 1e-6), 'part run: the front laid flat is not notched 1" from 6" to 24" only (' + pl.map(p => p.x.toFixed(2) + ',' + p.y.toFixed(2)).join(' ') + ')');
                check(!!ef && ef.w > 17.9 && ef.w < 18.05, 'part run: the edge laid flat is ' + (ef ? ef.w.toFixed(3) : 'not there') + '" long, not 18"');
                const bs = C.exportDesign().parts[0].front.bands.filter(b => b.key === 'main.e_front~top'), xs = [].concat(...bs.map(b => b.points)).map(q => q[0]);
                check(bs.length === 1 && Math.min(...xs) > 6 - 1e-6 && Math.max(...xs) < 24 + 1e-6, 'part run: the drawing has the edge from ' + Math.min(...xs) + ' to ' + Math.max(...xs));
              }
              // a run on a profile's long edge (a base) or under a diminishing chamfer is not taken: the whole edge, as before
              { const P = C.newPiece('base'); P.dims.length = 48; P.dims.width = 14; P.dims.height = 8; P.edges = { 'main.front~top': E('edge:bevel', '1', { run: { from: 6, to: 24, out: 0 } }) }; C.P = P; C.refresh(true);
                const ln = C.LAST.q.lines.find(l => l.key === 'main.e_front~top'); check(!!ln && !/ to /.test(ln.label) && near(ln.qty, 4, 1e-6), 'part run on a base: the quote line is ' + JSON.stringify(ln && { label: ln.label, qty: ln.qty })); }
              // a finish per segment: a 2" Ogee in Polished with its second segment Steeled
              for (const [segs, run] of [[{ 2: 'steeled' }, null], [{ 1: 'sawn' }, { from: 5, to: 25, out: 2 }]]) {
                const what = 'segments ' + JSON.stringify(segs) + (run ? ', run 5" to 25"' : ''), r = stone(P => { P.edges = { 'main.front~top': E('edge:ogee', '2', Object.assign({ segs }, run ? { run } : {})) }; });
                const n = +Object.keys(segs)[0], fin = segs[n], sk = 'main.e_front~top#' + n;
                check(!r.err && r.prob === null && !!r.s && r.s.closed === true && r.s.open === 0 && r.s.inward === 0 && r.s.zero === 0 && r.s.tJunctions === 0, what + ': the stone does not export closed: ' + why(r)); if (r.err) continue;
                check(r.ms.some(m => m.userData.key === sk && m.userData.look === fin) && r.ms.some(m => m.userData.key === 'main.e_front~top' && m.userData.look === 'polished'), what + ': the segment is not its own surface in its finish: ' + r.ms.map(m => m.userData.key + '/' + m.userData.look).filter(k => /e_/.test(k)).join());
                const ls = C.LAST.q.lines.filter(l => /^main\.e_front~top/.test(l.key)), sl = ls.find(l => l.key === sk), ml = ls.find(l => l.key === 'main.e_front~top'), tot = Math.max(24, run ? 20 : 36) / 12;
                check(ls.length === 2 && !!sl && sl.finish === fin && /Segment \d/.test(sl.label) && !!ml && ml.finish === 'polished' && near(sl.qty + ml.qty, tot, 1e-6) && sl.qty > 0.2 * tot && ml.qty > 0.2 * tot, what + ': the quote lines are ' + JSON.stringify(ls.map(l => [l.key, l.label, l.qty])));
                const as = C.quoteAsks().main.finishing.filter(a => a.kind === 'edge');
                check(as.length === 2 && as.some(a => a.key === sk && a.finish === fin && a.segment === n && a.group === 'e_og') && as.some(a => a.key === 'main.e_front~top' && a.finish === 'polished') && near(as.reduce((t, a) => t + a.share, 0), 1, 1e-3), what + ': the quote asks are ' + JSON.stringify(as));
              }
              // a segment set to the edge's own finish is no choice: the stone is as with none
              { const a = stone(P => { P.edges = { 'main.front~top': E('edge:ogee', '2', { segs: { 2: 'polished' } }) }; }), la = C.LAST.q.lines.map(l => l.label + l.qty).join();
                const b = stone(P => { P.edges = { 'main.front~top': E('edge:ogee', '2') }; }), lb = C.LAST.q.lines.map(l => l.label + l.qty).join();
                check(la === lb && a.ms.length === b.ms.length && a.s && b.s && a.s.tris === b.s.tris, 'a segment in the edge\'s own finish changes the stone'); }
            }
            // owner, 2026-12-10 (third review): what the third review found, each with its case
            {
              const E = (type, size, more) => Object.assign({ type, size, finish: 'polished' }, more || {});
              // 1, 2. a margin round scallops 2" apart: the inner line crossed itself at the cusps and went off the stone; it is
              // closed up where it crosses (insetRing), so it stays on the stone, the front laid flat is no bigger than the stone
              // and the stone exports closed. A margin is never wider than half the repeat (a 3" margin there is 1")
              for (const [top, where, m] of [['flat', 'all', 1], ['serp', 'all', 1], ['flat', 'top', 3]]) {
                const what = 'third review, a ' + m + '" margin round scallops 2" apart, ' + top + ' top, ' + where;
                const r = stone(P => { P.top = 'top:' + top; P.rise = 4; P.border = Object.assign(scal(where), { pitch: '2', margin: m, mdepth: m / 2 }); });
                check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); if (r.err) continue;
                const M = C.LAST.parts[0].front.border.margin, inn = [].concat(...C.exportDesign().parts[0].front.bands.filter(b => b.key === 'main.b_front').map(b => b.inner));
                const off = inn.filter(q => q[0] < -1e-6 || q[0] > 36 + 1e-6 || q[1] < -1e-6 || q[1] > 24 + 1e-6), fr = C.facesSVG(C.LAST.e, C.LAST.parts).facets.find(f => f.key === 'main.front');
                check(!!M && near(M.w, 1, 1e-9) && inn.length > 0 && off.length === 0 && !!fr && fr.w <= 36 + 1e-6 && fr.h <= 24 + 1e-6, what + ': the margin is ' + (M && M.w) + '" wide, ' + off.length + ' of its inner points are off the stone, the front laid flat is ' + (fr && fr.w + ' x ' + fr.h));
              }
              // 3. an oval top with check corners, Scalloped all round with no margin and a Round-Over on the top: a leg of the
              // corner was taken for a hair and dropped (insetRing), and the stone was open
              { const r = stone(P => { P.top = 'top:oval'; P.rise = 4; pol(P); cnr(P, 'check', 2); P.border = Object.assign(scal('all'), { margin: 0 }); P.edges = { 'main.front~top': E('edge:round', '1') }; });
                check(shut(r), 'third review, oval top, check corners, Scalloped all round, Round-Over on the top: the stone does not export as one closed mesh: ' + why(r)); }
              // 4, 11. part runs that left the stone open: from 6" to the end of the top (the square end bent the normals of the
              // strip beside it), on round corners (a needle in the cap), and on a side next to a scalloped top
              for (const [name, set] of [
                ['a 1" Bevel on the top from 6" to the end, polished sides', P => { pol(P); P.edges = { 'main.front~top': E('edge:bevel', '1', { run: { from: 6, to: 36, out: 0 } }) }; }],
                ['a 1" Bevel on the top from 9" to 27", round corners, polished sides', P => { pol(P); cnr(P, 'round', 2); P.edges = { 'main.front~top': E('edge:bevel', '1', { run: { from: 9, to: 27, out: 0 } }) }; }],
                ['Scalloped along the top, a 1" Bevel on the sides from 2" to 10"', P => { P.border = scal('top'); P.edges = { 'main.front~left': E('edge:bevel', '1', { run: { from: 2, to: 10, out: 0 } }) }; }]]) {
                const r = stone(set); check(shut(r), 'third review, part run, ' + name + ': the stone does not export as one closed mesh: ' + why(r));
              }
              // 5, 10. a run that is not on its side at all makes no edge: not built, laid flat, quoted nor asked for. A run that
              // goes past the end of its side goes on to the corner, and is asked for as the whole edge
              { stone(P => { P.edges = { 'main.front~top': E('edge:bevel', '1', { run: { from: 40, to: 50, out: 0 } }) }; });
                const ks = C.facesSVG(C.LAST.e, C.LAST.parts).facets.map(f => f.key);
                check(!C.LAST.q.lines.some(l => l.key === 'main.e_front~top') && !C.quoteAsks().main.finishing.some(a => a.key === 'main.e_front~top') && !ks.includes('main.e_front~top'), 'third review, a run from 40" to 50" on a 36" top is still made: ' + ks.join()); }
              { const r = stone(P => { P.top = 'top:serp'; P.rise = 4; P.edges = { 'main.front~left': E('edge:bevel', '1', { run: { from: 0, to: 24, out: 0 } }) }; });
                const ln = C.LAST.q.lines.find(l => l.key === 'main.e_front~left'), as = C.quoteAsks().main.finishing.find(a => a.key === 'main.e_front~left');
                check(shut(r) && !!ln && / to 20"/.test(ln.label) && !!as && !as.run, 'third review, a run from 0" to 24" on a 20" side: ' + (ln ? ln.label : 'no line') + ' ' + JSON.stringify(as && as.run) + ' ' + why(r)); }
              // (integrate, 2026-12-10) a part run is offered only where it is taken (sb-app.js partRunOn): along a Ridge or Apex
              // top the edge runs whole, and its box says so instead of offering From and To; a Serpentine top still takes it
              for (const [top, takes] of [['top:ridge', false], ['top:apex', false], ['top:serp', true]]) {
                stone(P => { P.top = top; P.rise = 4; pol(P); P.edges = { 'main.front~top': E('edge:bevel', '1', { run: { from: 4, to: 14, out: 0 } }), 'main.front~left': E('edge:bevel', '1') }; });
                const pt = C.LAST.parts[0], ln = C.LAST.q.lines.find(l => l.key === 'main.e_front~top'), as = C.quoteAsks().main.finishing.find(a => a.key === 'main.e_front~top');
                const eds = [{ id: 'front~top', a: 'front', b: 'top' }, { id: 'front~left', a: 'front', b: 'left' }];
                check(C.partRunOn(pt, 'front', 'top') === takes && C.partRunOn(pt, 'back', 'top') === takes && C.partRunOn(pt, 'front', 'left') === true && !!ln && / 4" to 14"/.test(ln.label) === takes && !!as && !!as.run === takes
                  && C.cardNoRun(pt, eds, ['front~top']) === !takes && C.cardNoRun(pt, eds, ['front~top', 'front~left']) === (takes ? false : 'some') && C.cardNoRun(pt, eds, []) === false,
                  'part run on a ' + top + ' top: offered ' + C.partRunOn(pt, 'front', 'top') + ', quoted ' + (ln && ln.label) + ', asked ' + JSON.stringify(as && as.run) + ', cards ' + C.cardNoRun(pt, eds, ['front~top']) + '/' + C.cardNoRun(pt, eds, ['front~top', 'front~left']));
              }
              { const src = require('fs').readFileSync(path.join(__dirname, 'sb-app.js'), 'utf8');
                check(src.includes("const noRun=!x||!partRunOn(pt,x.a,x.b);") && src.includes("cardNoRun(pt,edges,r.ids)") && src.includes("!partRunOn(pt,a,b)) return null;"), 'sb-app.js: the edge\'s box, the Edge Finishes card and edgeRunOf no longer share partRunOn'); }
              // 6. a segment in another finish is laid flat on a page of its own, in its finish, under its key
              { stone(P => { P.edges = { 'main.front~top': E('edge:ogee', '2', { segs: { 2: 'steeled' } }) }; });
                const fs = C.facesSVG(C.LAST.e, C.LAST.parts).facets, a = fs.find(f => f.key === 'main.e_front~top'), b = fs.find(f => f.key === 'main.e_front~top#2');
                check(!!a && a.finish === 'polished' && !!b && b.finish === 'steeled' && b.w > 35.9 && b.h > 0.1, 'third review, a segment in Steeled is not laid flat on its own: ' + fs.map(f => f.key + '/' + f.finish).join()); }
              // 7. an edge three faces share (where an Ogee meets the top) is not a gap: an Ogee stone is not "not quite closed"
              { const r = stone(P => { P.edges = { 'main.front~top': E('edge:ogee', '2'), 'main.front~left': E('edge:bevel', '1') }; });
                check(!r.err && !!r.s && r.s.open === 0 && r.s.gaps === 0 && X.gaps(r.rep) === '', 'third review, an Ogee stone is said to be not quite closed: ' + why(r)); }
              // 12. a scalloped type of the designer's own with a margin profile of the designer's own keeps it when saved
              { const prof = { id: 'job:mprof', kind: 'edge', name: 'My Margin', group: 'e_bev', def: { w: 1, h: 0.5 }, nodes: [{ x: 1, y: 0 }, { x: 0, y: 1 }] };
                C.loadAsset({ itemType: 'tablet', piece: { top: 'top:flat', dims: { length: 36, width: 8, height: 24 }, border: { type: 'job:msc', where: 'top', pitch: '', depth: '' } }, types: [prof, { id: 'job:msc', kind: 'border', name: 'My Scallop', group: 'b_scallop', def: { w: 4, h: 0.75 }, margin: { w: 1, d: 0.5, profile: 'job:mprof', finish: 'polished' }, nodes: [{ x: 0, y: 1 }, { x: 0.5, y: 0 }, { x: 1, y: 1 }] }] }); C.refresh(true);
                check(C.usedTypes().some(t => t.id === 'job:mprof') && C.usedTypes().some(t => t.id === 'job:msc'), 'third review, a border\'s own margin profile is not saved with it: ' + C.usedTypes().map(t => t.id).join()); }
            }
            // the sweep: every top with every corner and every border builds, lays its faces flat under keys of their own with
            // the front among them, exports as one closed mesh, and is quoted in numbers
            const notNum = v => typeof v === 'number' ? !isFinite(v) : typeof v === 'string' && /NaN/.test(v);
            for (const top of ['flat', 'serp', 'oval', 'gable', 'ridge', 'apex']) for (const cn of ['sharp', 'round', 'check', 'og']) for (const [bn, bd] of [['no border', null], ['scalloped along the top', scal('top')], ['scalloped along the top and sides', scal('all')], ['shell rock along the top', shell('top')], ['shell rock along the top and sides', shell('all')]]) {
              const what = 'sweep, ' + top + ' top, ' + cn + ' corners, ' + bn, r = stone(P => { P.top = 'top:' + top; P.rise = 4; cnr(P, cn, cn === 'sharp' ? 0 : 2); P.border = bd ? Object.assign({}, bd) : null; });
              check(!r.err, what + ': ' + r.err); if (r.err) continue;
              let ks = []; try { ks = C.facesSVGAll().facets.map(f => f.key); } catch (e) { check(false, what + ': the faces were not laid flat: ' + e.message); }
              check(ks.length > 0 && ks.length === new Set(ks).size && ks.includes('main.front'), what + ': the faces laid flat are ' + ks.join());
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r));
              const q = C.LAST.q;
              check(!!q && Array.isArray(q.lines) && q.lines.length > 0 && !q.lines.some(l => Object.values(l).some(notNum)) && !Object.values(q).some(notNum), what + ': the quote has a number that is not a number');
            }
            // review 2026-12-10 (two reviewers reproduced each of these), each with its case
            // 7. a rounded top made the way the help says: Make Curve on the high point of the side profile. Its first band
            // along the front and the back edge is 0.035" x 36"; the export's even triangles put points every 0.5" along it,
            // the pieces between them came out thinner than sealing can tell from a line, and the stone was open (51 to 60
            // edges, 30 to 72 with a low Rise, 87 with a plain line of five points). p3-mesh.js splitLong
            {
              const n2 = (x, y, hi, ho) => ({ x, y, s: false, hi: hi ? { dx: hi[0], dy: hi[1] } : null, ho: ho ? { dx: ho[0], dy: ho[1] } : null });
              const TRI = [n2(0, 0), n2(0.5, 1), n2(1, 0)], RIDGE = [n2(0, 0), n2(0.2, 1), n2(0.8, 1), n2(1, 0)], peak = px => [n2(0, 0), n2(px, 1, [-1 / 6, 0], [1 / 6, 0]), n2(1, 0)];
              const ROUND = end => [n2(0, 0, null, [0, 0.55]), n2(0.5, 1, [-0.28, 0], [0.28, 0]), n2(1, end, [0, 0.55], null)];
              let k = 0;
              const crown = (nodes, side, rise, width) => {
                const id = 'job:rv-' + (++k), faces = {}; ['front', 'top', 'left', 'right'].forEach(f => { faces['main.' + f] = { finish: 'polished', billing: 'finishing' }; });
                C.loadAsset({ itemType: 'tablet', piece: { top: id, rise, dims: { length: 36, width: width || 8, height: 24 }, faces }, types: [{ id, kind: 'top', name: id, crown: true, nodes, side }] });
                return stone(P => { Object.assign(P, JSON.parse(JSON.stringify(C.P))); });
              };
              for (const [fn, nodes] of [['ridge', RIDGE], ['apex', TRI]]) for (const [px, rise] of [[0.5, 4], [0.5, 2], [0.3, 4], [0.5, 8]]) {
                const what = fn + ' front, the high point of the side profile made a curve at ' + px + ', rise ' + rise, r = crown(nodes, peak(px), rise);
                check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); check(r.t < 10000, what + ': the export took ' + r.t + ' ms');
                const ks = r.err ? [] : C.facesSVG(C.LAST.e, C.LAST.parts).facets.map(f => f.key);
                check(ks.length === new Set(ks).size && ks.includes('main.t_front') && ks.includes('main.t_back'), what + ': the faces laid flat are ' + ks.join());
              }
              for (const width of [4, 12]) { const what = 'ridge front, a curved side profile, rise 0.5, ' + width + '" thick', r = crown(RIDGE, ROUND(0), 0.5, width); check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); }
              for (const [what, nodes, side] of [['ridge front, a curved side profile that stops over the shoulder at the back', RIDGE, ROUND(0.3)], ['apex front, an off-centre curved side profile that stops over the shoulder', TRI, [n2(0, 0), n2(0.35, 1, [-0.1, 0], [0.1, 0]), n2(1, 0.3)]],
                ['ridge front, a side profile with a point 0.0024 from each edge', RIDGE, [n2(0, 0), n2(0.0024, 0.00725), n2(0.5, 1), n2(0.9976, 0.00725), n2(1, 0)]]]) {
                const r = crown(nodes, side, 4); check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r));
              }
              // (docs\Later.md, second review: the same side profile under a curved front line with a low Rise, 4" thick, was
              // open along its first slope, 0.01" wide: 32 to 46 edges. A side profile point within 0.02" of the edge is left out)
              { const CURVE = [n2(0, 0, null, [0.2, 0.6]), n2(0.5, 1, [-0.2, 0], [0.2, 0]), n2(1, 0, [-0.2, 0.6], null)], side = [n2(0, 0), n2(0.0024, 0.00725), n2(0.5, 1), n2(0.9976, 0.00725), n2(1, 0)];
                for (const rise of [0.5, 1]) { const what = 'a curved front, a side profile with a point 0.0024 from each edge, rise ' + rise + ', 4" thick', r = crown(CURVE, side, rise, 4); check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); } }
              // both lines as drawn: a front line drawn to half the top guide under a full triangle side profile is a top of
              // half the Rise with a level strip (Top Flat), on a shoulder at 22
              { const r = crown([n2(0, 0), n2(0.2, 0.5), n2(0.8, 0.5), n2(1, 0)], TRI, 4), tm = r.ms.filter(m => /\.t_/.test(m.userData.key)), bx = new T.Box3(); tm.forEach(m => bx.expandByObject(m));
                check(shut(r) && tm.some(m => m.userData.key === 'main.t_flat') && near(bx.min.y, 22, 1e-6) && near(bx.max.y, 24, 1e-6), 'a front line drawn to half the top guide: the top is from ' + (tm.length ? bx.min.y.toFixed(3) + ' to ' + bx.max.y.toFixed(3) : '?') + ', or it does not close: ' + why(r)); }
            }
            // 8. an edge that runs out round a corner into a plain side. A Margin (1/16") on both side arrises with 6" round
            // corners left a leg 0.0007" wide (6 open edges, closed before the 0.005" strip was taken out); a 1/2" Round-Over on
            // the top left one with a depth and no width (38); on a top that comes into the corner at a slant (Serpentine, Oval,
            // Gable) the edge ended against the side 0.16" wide with a step (3 to 21)
            for (const top of ['flat', 'ridge', 'apex']) for (const [en, ed] of [['a Margin on both side arrises', [['left', 'edge:margin', ''], ['right', 'edge:margin', '']]], ['a 1/2" Round-Over on the top', [['top', 'edge:round', '0.5']]]]) {
              const what = en + ', 6" round corners, ' + top + ' top', r = stone(P => { P.top = 'top:' + top; P.rise = 4; pol(P); cnr(P, 'round', 6); bevels(P, ed); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); if (r.err || top !== 'flat') continue;
              check(near(cover(r), area(r.o.poly), 0.01), what + ': the edges and the panel cover ' + cover(r).toFixed(3) + ' of the front, not ' + area(r.o.poly).toFixed(3));
            }
            for (const [top, cn, size] of [['serp', 'round', 2], ['oval', 'round', 1], ['oval', 'round', 2], ['gable', 'round', 2], ['gable', 'round', 4], ['serp', 'check', 2], ['flat', 'check', 4], ['flat', 'og', 2]]) {
              const what = 'a 1/2" Round-Over on the top, ' + cn + ' corners of ' + size + '", ' + top + ' top', r = stone(P => { P.top = 'top:' + top; P.rise = 4; pol(P); cnr(P, cn, size); bevels(P, [['top', 'edge:round', '0.5']]); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r));
            }
            for (const [top, cn] of [['gable', 'round'], ['serp', 'round'], ['flat', 'check'], ['apex', 'check']]) {
              const what = 'a 1" Round-Over on the left arris, ' + cn + ' corners, ' + top + ' top', r = stone(P => { P.top = 'top:' + top; P.rise = 4; pol(P); cnr(P, cn, 2); bevels(P, [['left', 'edge:round', '1']]); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r));
            }
            // 9. a Gable top, round or OG corners, a Margin down both side arrises: the export never came back (the even
            // triangles made 2.8 million triangles of it, and only sealing looked at the time limit)
            for (const [L, W, H, cn, size] of [[48, 10, 30, 'round', 4], [48, 10, 30, 'og', 2], [36, 8, 24, 'round', 2]]) {
              const what = 'gable top ' + L + ' x ' + W + ' x ' + H + ', ' + cn + ' corners of ' + size + '", a Margin on both side arrises', r = stone(P => { P.top = 'top:gable'; P.rise = L === 48 ? 5 : 4; P.dims.length = L; P.dims.width = W; P.dims.height = H; pol(P); cnr(P, cn, size); bevels(P, [['left', 'edge:margin', ''], ['right', 'edge:margin', '']]); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); check(r.t < 10000, what + ': the export took ' + r.t + ' ms');
            }
            // 10. a large OG corner on a top that rises from the corner: its reach was four times its size, which is the far
            // corner for an 8" corner on a 36" stone, so it still ran across and cut the top off (21.84" tall)
            for (const [top, size] of [['serp', 8], ['serp', 12], ['oval', 9], ['gable', 12], ['flat', 9]]) {
              const what = 'OG corners of ' + size + '" on the ' + top + ' top', r = stone(P => { P.top = 'top:' + top; P.rise = 4; cnr(P, 'og', size); });
              check(shut(r), what + ': the stone does not export as one closed mesh: ' + why(r)); if (r.err) continue;
              const cl = r.o.pieces.find(pc => pc.tag === 'c_tl'), cr = r.o.pieces.find(pc => pc.tag === 'c_tr'), ys = r.o.poly.map(p => p.y);
              check(near(Math.max(...ys), 24, 1e-6) && !!cl && !!cr && cl.p.length === cr.p.length && cl.p.every((p, i) => { const q = cr.p[cr.p.length - 1 - i]; return near(p.x, 36 - q.x, 1e-6) && near(p.y, q.y, 1e-6); }), what + ': the stone is ' + Math.max(...ys).toFixed(2) + ' tall, not 24, or the corners are not the same left and right');
              if (cl && cr) check(near(cl.p[cl.p.length - 1].x, 0, 1e-6) && cl.p[0].x < size + 2 && near(cr.p[0].x, 36, 1e-6) && cr.p[cr.p.length - 1].x > 34 - size, what + ': a corner does not end on the side and on the top beside it');
            }
          }
        }
      }
    }
    // the profiles are data now: the same sections as the code they replaced
    const sec = (it, set) => { const Q = B.newPiece(it); Object.assign(Q.prof, set || {}); B.P = Q; B.refresh(true); const pr = B.LAST.parts[0].prof; return pr.pieces.map(p => p.tag + ':' + p.p.map(q => q.x + ',' + q.y).join(' ')).join('|') + ' ' + pr.frontTop + ' ' + pr.frontFace; };
    check(sec('slant') === 'bottom:0,0 10,0|back:10,0 10,16|topNosing:10,16 8,16|face:8,16 0,3|frontNosing:0,3 0,0 topNosing face', 'profiles: the slant section changed: ' + sec('slant'));
    check(sec('slant', { topNosing: 0, frontNosing: 0 }) === 'bottom:0,0 10,0|back:10,0 10,16|face:10,16 0,0 face face', 'profiles: a slant with no nosings changed');
    check(sec('bevel') === 'bottom:0,0 12,0|back:12,0 12,8|top:12,8 0,6|front:0,6 0,0 undefined top', 'profiles: the bevel section changed: ' + sec('bevel'));
    check(sec('base') === 'bottom:0,0 14,0|back:14,0 14,8|top:14,8 0,8|front:0,8 0,0 undefined undefined', 'profiles: the rectangle section changed: ' + sec('base'));
  }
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
    // owner, 2026-12-10: a new piece has only its primary face checked (the base: its top), so the base's top is looked at
    check(B.importable(ex.facets, true).some(f => f.key === 'p2.top'), 'engravable: the base top left the import list');
    const base = ex.facets.find(f => f.key === 'p2.top');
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
  // owner, 2026-12-09: p3-mesh.js (P3Mesh) before sb-3d.js (orientPiece) and p3-export.js (the AR files cleaned)
  check(at('proof3d/p3-mesh.js') > 0 && at('proof3d/p3-mesh.js') < at('proof3d/p3-export.js') && at('proof3d/p3-mesh.js') < at('shapebuilder/sb-3d.js'),
    'shapebuilder.html loads p3-mesh.js before p3-export.js and sb-3d.js');
  const corel = fs.readFileSync(path.join(__dirname, 'sb-corel.js'), 'utf8');
  check(/'export3d'/.test(corel) && /'chunk'/.test(corel) && /call\('log'/.test(corel) && /engrave: !f\.engraveOff/.test(corel),
    "sb-corel.js sends chunk, export3d and log, and each face's engrave flag");
  // owner, 2026-12-10: the order's 3D folder (Open folder, Save somewhere else) and Save STEP's "Shape only (no lettering)"
  check(/id="stepOnly"/.test(html) && /Shape only \(no lettering\)/.test(html) && html.indexOf('id="stepOnlyWrap"') > html.indexOf('id="expStep"'),
    'shapebuilder.html has the Shape only (no lettering) choice after Save STEP');
  check(/call\('saveStep', \{[^}]*shapeOnly: only, elsewhere, order: whose\.order, linked: whose\.linked \}/.test(corel) && /call\('export3d', \{[^}]*elsewhere, order: whose\.order, linked: whose\.linked \}/.test(corel) && /call\('open3d'/.test(corel) && /S\.stepItems\(T3\.occItems, only\)/.test(corel),
    'sb-corel.js sends shapeOnly and elsewhere, filters the STEP parts with OccSpec.stepItems and opens the folder with open3d');
  // the note's buttons (pure): the function is cut out of sb-corel.js and run
  const m = /function savedActions\(r, open, again\) \{[\s\S]*?\n  \}/.exec(corel);
  check(!!m, 'sb-corel.js has savedActions');
  if (m) {
    const savedActions = new Function('return ' + m[0])(), said = [];
    const inOrder = savedActions({ path: 'C:\\o\\3D\\a.step', inOrder: true }, p => said.push('open ' + p), () => said.push('again'));
    check(inOrder.length === 2 && inOrder[0].label === 'Open folder' && /^Save somewhere else/.test(inOrder[1].label), 'a save in the order\'s 3D folder offers Open folder and Save somewhere else');
    inOrder.forEach(a => a.onclick());
    check(said.join('|') === 'open C:\\o\\3D\\a.step|again', 'the note\'s buttons open the saved file\'s folder and save again somewhere else');
    const picked = savedActions({ path: 'C:\\x\\a.step', inOrder: false }, () => {}, () => {});
    check(picked.length === 1 && picked[0].label === 'Open folder', 'a save where the user picked offers only Open folder');
    check(savedActions({ message: 'cancelled' }, () => {}, () => {}).length === 0 && savedActions(null, () => {}, () => {}).length === 0, 'a cancelled save has no buttons');
  }
  // review 2026-12-10: whose file it is, read at the click (pure): only a stone of the order's own drawing is the order's
  const w = /function order3dOf\(st\) \{[\s\S]*?\n  \}/.exec(corel);
  check(!!w, 'sb-corel.js has order3dOf');
  if (w) {
    const order3dOf = new Function('return ' + w[0])();
    const mine = order3dOf({ order: { number: '24-1187' }, stone: 's1', stoneOrder: '24-1187' });
    check(mine.order === '24-1187' && mine.linked === true, 'a stone of the order\'s drawing is the order\'s');
    const other = order3dOf({ order: { number: '24-1190' }, stone: 's1', stoneOrder: '24-1187' });
    check(other.order === '24-1190' && other.linked === false, 'a stone opened from another order\'s drawing is not the order in front\'s');
    check(order3dOf({ order: { number: '24-1190' }, stone: null, stoneOrder: null }).linked === false, 'a stone that is not in the drawing is not the order\'s');
    check(order3dOf({ order: { number: '24-1190' }, stone: 's2', stoneOrder: null }).linked === false, 'a stone put in a drawing with no order is not the order\'s');
    const none = order3dOf({ order: null, stone: 's1', stoneOrder: null });
    check(none.order === null && none.linked === false && order3dOf(null).linked === false, 'no order: nothing is the order\'s');
  }
  check(/const elsewhere = [^;]*whose = order3dOf\(ST\);\s*\n\s*const T = window\.THREE/.test(corel) && /only = stepOnly\(\), S = window\.OccSpec, whose = order3dOf\(ST\);/.test(corel),
    'Export 3D and Save STEP read whose file it is at the click, before the file is built');
  check((corel.match(/ST\.stoneOrder = /g) || []).length >= 4 && /function stopEditing\(\) \{[^}]*ST\.stoneOrder = null;/.test(corel), 'the stone\'s order is kept with the stone and dropped when editing stops');
  {
    const cs = n => fs.readFileSync(path.join(path.dirname(__dirname), '..', 'src', 'DeepCarveForCorel', n), 'utf8');
    const ex = cs('Proof3D/Exact3D.cs'), sx = cs('ShapeBuilder/SbExport3D.cs'), o3 = cs('Proof3D/Order3D.cs'), pf = cs('Proof3D/Proof3DFiles.cs');
    check(/Order3D\.Plan\(frontOrder, frontFolder, \(string\)args\?\["order"\], \(bool\?\)args\?\["linked"\] \?\? false, elsewhere\)/.test(ex) && /Order3D\.Plan\(frontOrder, frontFolder, \(string\)args\?\["order"\], \(bool\?\)args\?\["linked"\] \?\? false, elsewhere\)/.test(sx),
      'Save STEP and Export 3D only use the order\'s folder when the page\'s order, the stone and the drawing in front agree (Order3D.Plan)');
    check(!/Order3D\.Target\(/.test(ex) && !/Order3D\.Target\(/.test(sx), 'neither files a stone by the drawing in front alone');
    check(/await Task\.Run\(\(\) => Order3D\.SaveInOrder\(/.test(ex) && /await Task\.Run\(\(\) => Order3D\.SaveInOrder\(/.test(sx), 'the order\'s folder is written off the window\'s thread');
    check(ex.indexOf('RememberFlag(ShapeOnlyKey') > ex.indexOf('Proof3DFiles.WriteNew(picked'), 'Shape only is remembered after the file is saved');
    check(!/ToolPaths\.Own\(/.test(o3), 'the Save window\'s start folder is not made before a save');
    check(!/Log\.Write\([^;]*GetFileName/.test(pf) && !/Log\.Write\([^;]*GetFileName/.test(ex) && !/Log\.Write\([^;]*GetFileName/.test(sx) && !/Log\.Write\([^;]*GetFileName/.test(o3), 'no 3D file name (order number, stone name) is written to the log');
    check(!/InvalidOperationException\(/.test(o3.split('internal static List<string> SelfTest')[0]), 'Order3D stops with plain words (ToolStop), never an error whose text is logged');
  }
  const host = fs.readFileSync(path.join(__dirname, 'sb-host.js'), 'utf8');
  check(/Array\.isArray\(action\) \? action : \[action\]/.test(host), 'sb-host.js note takes one button or a list of them');
}

// owner, 2026-12-09 ("the engraving does not show on the 3D tablet ... NO yellow note"): (A) the face design and granite
// pictures were served on deepcarve.local, the host the dockers map to the ui folder, so WebView2 never asked the add-on for
// them and every one was a 404. Their host must never be a folder-mapped host, must be allowed in the pages' img-src, and the
// pages must read them with CORS. (B) a 3D view with no design always says why.
{
  const fs = require('fs'), ui = path.dirname(__dirname), src = path.join(ui, '..', 'src', 'DeepCarveForCorel');
  const corel = fs.readFileSync(path.join(__dirname, 'sb-corel.js'), 'utf8');
  if (fs.existsSync(src)) {
    const read = f => fs.readFileSync(path.join(src, f), 'utf8');
    const art = read('Proof3D/Proof3DArt.cs'), gran = read('ShapeBuilder/SbGranites.cs');
    const host = (art.match(/const string ArtHost = "([^"]+)"/) || [])[1];
    check(!!host, 'Proof3DArt.ArtHost not found');
    check(/const string ArtOrigin = "https:\/\/" \+ ArtHost;/.test(art) && /const string UrlPrefix = ArtOrigin \+ "\/p3art\/";/.test(art),
      'Proof3DArt.UrlPrefix is not on ArtHost');
    check(/const string FillsPrefix = Proof3D\.Proof3DArt\.ArtOrigin \+ "\/fills\/";/.test(gran), 'SbGranites.FillsPrefix is not on Proof3DArt.ArtOrigin');
    // every host any docker maps to a folder (a literal, or WebHost.LibraryHost)
    const mapped = new Set();
    const walk = d => fs.readdirSync(d, { withFileTypes: true }).forEach(e => {
      const p = path.join(d, e.name);
      if (e.isDirectory()) { if (!/^(bin|obj)$/i.test(e.name)) walk(p); return; }
      if (!/\.cs$/i.test(e.name)) return;
      const t = fs.readFileSync(p, 'utf8');
      for (const m of t.matchAll(/SetVirtualHostNameToFolderMapping\(\s*"([^"]+)"/g)) mapped.add(m[1].toLowerCase());
      for (const m of t.matchAll(/const string LibraryHost = "([^"]+)"/g)) mapped.add(m[1].toLowerCase());
    });
    walk(src);
    check(mapped.has('deepcarve.local'), 'the folder-mapped hosts were not found in the add-on source');
    check(host && !mapped.has(host.toLowerCase()), 'the pictures\' host ' + host + ' is mapped to a folder: WebView2 would never ask the add-on for them');
    for (const f of ['Proof3D/Proof3DDocker.cs', 'ShapeBuilder/ShapeBuilderDocker.cs']) {
      const t = read(f);
      check(/AddWebResourceRequestedFilter\(SbGranites\.FillsPrefix/.test(t) && /AddWebResourceRequestedFilter\((Proof3D\.)?Proof3DArt\.UrlPrefix/.test(t), f + ' does not ask for the picture addresses');
      check(/SbGranites\.FillHeaders/.test(t) && !/"Content-Type: image\/jpeg/.test(t), f + ' serves granite pictures without the CORS headers');
    }
    check(/AllowPage = "Access-Control-Allow-Origin: https:\/\/deepcarve\.local"/.test(art) && /ArtHeaders = "Content-Type: image\/png[^;]*\+ AllowPage;/.test(art)
      && /\+ Proof3D\.Proof3DArt\.AllowPage;/.test(gran), 'the picture headers do not allow the page (CORS)');
    for (const h of ['shapebuilder.html', 'proof3d.html']) {
      const csp = (fs.readFileSync(path.join(ui, h), 'utf8').match(/img-src ([^;]+);/) || [])[1] || '';
      check(host && csp.split(/\s+/).includes('https://' + host), h + ': img-src does not allow https://' + host);
    }
    check(host && corel.includes("const ART_ORIGIN = 'https://" + host + "'"), 'sb-corel.js ART_ORIGIN is not https://' + host);
  }
  // the pictures are read with CORS: crossOrigin set before src (sb-corel.js artImage and fillImg, sb-3d.js tex)
  const before = (text, fn) => { const i = text.indexOf(fn); const seg = i < 0 ? '' : text.slice(i, i + 900); const a = seg.indexOf("crossOrigin = 'anonymous'"), b = seg.search(/\.src = /); return i >= 0 && a >= 0 && b > a; };
  check(before(corel, 'function artImage(url)'), 'sb-corel.js artImage: crossOrigin is not set before src');
  check(before(corel, 'function fillImg(url, bright)'), 'sb-corel.js fillImg: crossOrigin is not set before src');
  const s3 = fs.readFileSync(path.join(__dirname, 'sb-3d.js'), 'utf8'), ti = s3.indexOf('function tex(g)'), seg3 = s3.slice(ti, ti + 900);
  check(ti >= 0 && seg3.indexOf("img.crossOrigin='anonymous'") >= 0 && seg3.indexOf("img.crossOrigin='anonymous'") < seg3.indexOf('img.src='), 'sb-3d.js tex: crossOrigin is not set before src');
  // P3Map.loadImage (the 3D Proof's reader) with a stub Image: crossOrigin before src
  {
    const order = [], was = globalThis.Image;
    globalThis.Image = class { set crossOrigin(v) { order.push('co:' + v); } set src(v) { order.push('src'); } };
    require(path.join(ui, 'proof3d', 'p3-map.js')).loadImage('https://dcart.local/p3art/0a1b2c3d/1.png').catch(() => { });
    globalThis.Image = was;
    check(order.join() === 'co:anonymous,src', 'P3Map.loadImage: crossOrigin is not set before src: ' + order.join());
  }

  // (B) the note under the 3D view and the log line: pure functions of sb-corel.js, taken from its text
  const fnOf = name => {
    const i = corel.indexOf('function ' + name + '(');
    if (i < 0) return null;
    let depth = 0, j = corel.indexOf('{', i);
    for (let k = j; k < corel.length; k++) { if (corel[k] === '{') depth++; else if (corel[k] === '}' && --depth === 0) return new Function('return (' + corel.slice(i, k + 1) + ')')(); }
    return null;
  };
  const lines = fnOf('artNoteLines'), logText = fnOf('artLogText');
  check(typeof lines === 'function' && typeof logText === 'function', 'sb-corel.js artNoteLines / artLogText not found');
  // design 2026-12-09 (owner: "It crashed when I tried to put text on the tablet"): the designs come as vectors; an edit or a
  // link copy asks once 1.5 s after the last one; a face not read whole is shown flat (owner, 2026-12-10: with no note and no "old way" button)
  {
    const deb = fnOf('debounce'), drop = fnOf('dropText');
    check(typeof deb === 'function' && typeof drop === 'function', 'sb-corel.js debounce / dropText not found');
    if (deb) {
      let now = 0, q = [], runs = 0;
      const T = { set: (f, n) => { const t = { f, at: now + n, id: q.length }; q.push(t); return t.id; }, clear: id => { if (q[id]) q[id].f = null; } };
      const go = to => { now = to; q.filter(t => t.f && t.at <= now).forEach(t => { const f = t.f; t.f = null; f(); }); };
      const d = deb(() => runs++, 1500, T);
      d(); go(1000); d(); go(2000); d(); go(2400);
      check(runs === 0, 'debounce: nothing while edits keep coming');
      go(3900);
      check(runs === 1, 'debounce: once, 1.5 s after the last edit (' + runs + ')');
      go(9000);
      check(runs === 1, 'debounce: not again without a new edit');
    }
    // owner, 2026-12-09 ('it takes a little while for it to update'): the news is only merged briefly (the add-on waits for
    // quiet), a wait for an edit or a link copy is retried when it ends, and the time from the edit to placed is logged
    {
      const m = /const ART_MERGE_MS = (\d+);/.exec(corel);
      check(m && +m[1] <= 300 && /debounce\(\(\) => \{ ART\.busyTries = 0; fetchArt\(false\); \}, ART_MERGE_MS\)/.test(corel), 'sb-corel.js: the drawing news waits ' + (m ? m[1] : '?') + ' ms before asking (at most 300)');
      const retry = fnOf('artRetryMs'), timing = fnOf('artTimingText');
      check(typeof retry === 'function' && typeof timing === 'function', 'sb-corel.js artRetryMs / artTimingText not found');
      if (retry) {
        check(retry({ busy: true, wait: 'edit', retryMs: 300 }, 0) === 350, 'retry: an edit wait is asked again when it ends: ' + retry({ retryMs: 300 }, 0));
        check(retry({ busy: true, wait: 'link', retryMs: 0 }, 3) === 150, 'retry: never sooner than 150 ms');
        check(retry({ busy: true, wait: 'typing' }, 0) === 2500 && retry({ busy: true, wait: 'mouse' }, 2) === 10000 && retry({ busy: true }, 9) === 30000, 'retry: typing, a mouse button or a tool: 2.5 s doubling up to 30 s');
      }
      if (timing) {
        const t = timing({ sinceEdit: 600, readMs: 120, sentAt: 1000, answeredAt: 1200 }, 1300);
        // owner, 2026-12-10: counted from the change that was seen (an edit heard, or found by the add-on's check)
        check(t === '3d: placed 900 ms after the change was seen (wait 600, read 120, draw 100)', 'timing: the log line: ' + t);
        check(timing(null, 5) === '', 'timing: nothing without an answer');
        const tu = timing({ sinceEdit: -1, readMs: 120, sentAt: 1000, answeredAt: 1200 }, 1300);
        check(tu === '3d: placed 300 ms after it was asked for (read 120, draw 100)' && !/after the change|after the last edit/.test(tu), 'timing: no change seen (the user asked): counted from the request: ' + tu);
      }
      check(/artSoon\(0\);/.test(corel) && /artTimingText\(ART\.timing, Date\.now\(\)\)/.test(corel), 'sb-corel.js: a fresh answer is drawn at once and its timing logged');
    }
    // owner, 2026-12-10: the add-on's check runs only while the 3D view shows a stone
    {
      const want = fnOf('view3dWanted');
      check(typeof want === 'function', 'sb-corel.js view3dWanted not found');
      if (want) check(want(true, '3d', false, false) === true && want(true, 'front', false, false) === false && want(false, '3d', false, false) === false && want(true, '3d', true, false) === false && want(true, '3d', false, true) === false,
        'view3d: wanted only with a stone open, the 3D view showing, the page visible and not put away');
      check(/call\('view3d', \{ on: want \}\)/.test(corel) && /view3dTell\(\);/.test(corel.slice(corel.indexOf('function artNote()'), corel.indexOf('function artLogLine'))) && /view3dTell\(\)/.test(corel.slice(corel.indexOf('function setAway('), corel.indexOf('function setAway(') + 900)),
        'sb-corel.js: the add-on is told when the 3D view shows or hides (each refresh, and Put away)');
      // review 2026-12-10: only an add-on that does not know the action is not asked again
      const gone = fnOf('view3dGone');
      check(typeof gone === 'function' && gone(new Error('The Shape Builder asked for something this add-on does not know (view3d). Install the latest DeepCarve add-on.')) === true
        && gone(new Error('DeepCarve is still busy with the last step. Try again in a moment.')) === false && gone(null) === false, 'view3d: a failure that is not "unknown action" is told again');
      check(/view3dGone\(e\) \? 'off' : null/.test(corel), 'sb-corel.js: view3d is switched off only for an add-on without the action');
    }
    // owner, 2026-12-09: ONE button draws the stone and its face pages together; owner, 2026-12-10: Place in CorelDRAW, then Update
    {
      const label = fnOf('corelLabel'), flags = fnOf('faceSyncFlags');
      check(typeof label === 'function' && typeof flags === 'function', 'sb-corel.js corelLabel / faceSyncFlags not found');
      if (label) check(label(null) === 'Place in CorelDRAW' && label('') === 'Place in CorelDRAW' && label('ab12') === 'Update', 'one button: Place in CorelDRAW first, then Update');
      if (flags) {
        const j = o => JSON.stringify(o);
        check(j(flags({ engrave: true, ok: true }, false)) === j({ engrave: true, make: true }), 'one button: a checked engravable face gets a page');
        // owner, 2026-12-10: with the arrow menu gone, a checked face of any kind gets its page
        check(j(flags({ engrave: false, ok: false })) === j({ engrave: true, make: true }), 'one button: a checked Rock Pitch face gets its page too');
        check(j(flags({ engrave: false, ok: true, engraveOff: true })) === j({ engrave: false, make: false }) && j(flags({ engrave: false, ok: false, engraveOff: true })) === j({ engrave: false, make: false }),
          'one button: an unchecked face never gets a page (its page is removed or unlinked)');
      }
      const ins = (() => { const i = corel.indexOf('async function insert('); return i < 0 ? '' : corel.slice(i, corel.indexOf('\n  }\n', i)); })();
      const has = (t, ...w) => w.every(x => t.includes(x));
      check(has(ins, 'syncFacesArgs()') && corel.includes('syncFaces: true') && !['updateFacesArgs', 'importFaces', 'ST.updateFaces', 'Also update the face pages'].some(w => corel.includes(w)),
        'sb-corel.js: insert sends the faces with the stone every time, and the old Import / Also update the face pages are gone');
      // owner, 2026-12-10: the Engraving step's split button and its arrow menu are gone; the one button is at the top
      {
        const appT = fs.readFileSync(path.join(__dirname, 'sb-app.js'), 'utf8'), cssT = fs.readFileSync(path.join(__dirname, 'sb-theme.css'), 'utf8'), htmlT = fs.readFileSync(path.join(ui, 'shapebuilder.html'), 'utf8');
        check(!['function facePagesButton', 'sbsplit', 'Import All Faces (', 'insert(true)', 'insert(all)'].some(w => corel.includes(w) || cssT.includes(w)) && !/SBX\.facePagesButton|Page only with Import All Faces|eallonly/.test(appT + cssT),
          'the Import Engravable Faces split button and its arrow menu are gone');
        check(/<div class="stepsright">\s*<button[^>]*id="summary"[^>]*><\/button>\s*<button id="sbInsert"[^>]*>Place in CorelDRAW<\/button>/.test(htmlT) && has(corel, "$('#sbInsert').addEventListener('click', () => insert(false))", 'ins.textContent = corelLabel(ST.stone)'),
          'the one Place in CorelDRAW / Update button is at the top of the docker, beside the price');
        check(!/Import into CorelDRAW|Update in CorelDRAW/.test(corel + appT + htmlT), 'the old button names are not shown any more');
        // owner, 2026-12-10: the two help blocks are off the Engraving step (the help page keeps them)
        check(!/text:'How a Curved Face Is Laid Flat'|text:'Which Faces Can Be Engraved'|title==='How a Curved|title==='Which Faces|'Rock Pitch is never engraved\.'|erules/.test(appT + cssT) && /h\('h2',\{text:'Each Face'\}\),tb\)\);\n\}/.test(appT), 'the Engraving step ends with Each Face: the two help blocks are gone');
        const helpT = fs.readFileSync(path.join(ui, 'help', 'shape-builder.md'), 'utf8');
        check(/Place in CorelDRAW/.test(helpT) && !/Import into CorelDRAW|Update in CorelDRAW|Import All Faces|Import Engravable/.test(helpT) && /Rock Pitch is never engraved/i.test(helpT) && /strips/i.test(helpT),
          'help: the button is named Place in CorelDRAW / Update, and the help still says how a curved face is laid flat and which faces can be engraved');
      }
      const host = fs.readFileSync(path.join(src, 'ShapeBuilder', 'SbHost.cs'), 'utf8'), faces = fs.readFileSync(path.join(src, 'ShapeBuilder', 'SbFaces.cs'), 'utf8');
      check(has(host, 'syncFaces', 'SbFaces.Apply(d, id, args, notes)') && has(faces, 'internal static Pruned Prune(', 'mark["unlinked"] = true;'),
        'SbHost.cs / SbFaces.cs: insert with syncFaces makes, updates and prunes the face pages in the same step');
    }
    // owner, 2026-12-09: Select all / Deselect all per granite piece, and bigger checkboxes
    if (B && B.engraveGroups && B.groupToggle) {
      const has = (t, ...w) => w.every(x => t.includes(x));
      const fx = [{ key: 'main.front', piece: 'main', pieceName: 'Tablet' }, { key: 'main.back', piece: 'main', pieceName: 'Tablet', engraveOff: true }, { key: 'p2.top', piece: 'p2', pieceName: 'Base' }];
      const g = B.engraveGroups(fx, 'Stone');
      check(g.length === 2 && g[0].name === 'Tablet' && g[0].faces.length === 2 && g[1].name === 'Base' && g[1].faces.length === 1, 'select all: the faces grouped by piece: ' + JSON.stringify(g.map(x => [x.name, x.faces.length])));
      const one = B.engraveGroups([{ key: 'main.front' }, { key: 'main.back' }], 'Serp Top 24');
      check(one.length === 1 && one[0].name === 'Serp Top 24' && one[0].faces.length === 2, 'select all: a single stone is one group with its name');
      check(B.groupToggle(g[0].faces).label === 'Select all' && B.groupToggle(g[0].faces).off === false, 'select all: a piece with an unchecked face offers Select all');
      check(B.groupToggle(g[1].faces).label === 'Deselect all' && B.groupToggle(g[1].faces).off === true, 'select all: a piece with every face checked offers Deselect all');
      // review 2026-12-09: both buttons on every piece, the one that changes nothing greyed
      const b0 = B.groupButtons(g[0].faces), b1 = B.groupButtons(g[1].faces), b2 = B.groupButtons([{ engraveOff: true }]);
      check(b0.length === 2 && b0[0].label === 'Select all' && !b0[0].disabled && b0[1].label === 'Deselect all' && !b0[1].disabled, 'select all: a partly checked piece offers both');
      check(b1[0].disabled && !b1[1].disabled && !b2[0].disabled && b2[1].disabled && b1[1].off === true && b2[0].off === false, 'select all: the button that changes nothing is greyed');
      // the base's faces in the project (each group's toggle switches only its own piece's faces)
      const SBP = globalThis.SBPlace;
      const R = B.newPiece('tablet'); B.P = R; B.refresh(true); SBP.addPiece(B.ROOT, 'base', B.newPiece('base')); B.refresh(true);
      const all = B.facesSVGAll(), base = all.facets.filter(f => f.piece === 'p2');
      // owner, 2026-12-10: only the primary face of each stone is checked by default
      {
        const it = id => B.itemOf(id), on = fs => fs.filter(f => !f.engraveOff).map(f => f.localKey || f.key);
        check(B.primaryFaceId(it('tablet')) === 'front' && B.primaryFaceId(it('cross')) === 'front' && B.primaryFaceId(it('benchLegs')) === 'front' && B.primaryFaceId(it('columbarium')) === 'front',
          'primary face: the front of an upright piece (tablet, cross, bench legs) and of an assembly');
        check(B.primaryFaceId(it('slant')) === 'face' && B.primaryFaceId(it('custom'), 'profile:slant') === 'face', 'primary face: the slant face of a slant');
        check(['bevel', 'flush', 'base', 'ledger', 'benchTop', 'footstone', 'coping'].every(id => B.primaryFaceId(it(id)) === 'top'), 'primary face: the top of a bevel, a flush marker and the other lie-flat pieces');
        const keys = a => a.map(k => ({ key: k }));
        check(B.primaryFaceKey(it('tablet'), null, keys(['main.back', 'main.front', 'main.top'])) === 'main.front' && B.primaryFaceKey(it('bevel'), null, keys(['main.front', 'main.top'])) === 'main.top'
          && B.primaryFaceKey(it('bevel'), null, keys(['main.front', 'main.back'])) === 'main.front' && B.primaryFaceKey(it('tablet'), null, keys(['main.left'])) === null, 'primary face: its key, else the front, top or slant face the piece has');
        const fo = B.faceOffBy;
        check(fo({ engraveDef: 2 }, 'main.front', 'main.front') === false && fo({ engraveDef: 2 }, 'main.back', 'main.front') === true, 'default checks: a new piece has only its primary face checked');
        check(fo({ engraveDef: 2, engraveOn: { 'main.back': true } }, 'main.back', 'main.front') === false && fo({ engraveDef: 2, engraveOff: { 'main.front': true } }, 'main.front', 'main.front') === true, 'default checks: the user checks more, or unchecks the primary face');
        check(fo({}, 'main.back', 'main.front') === false && fo({ engraveOff: { 'main.top': true } }, 'main.top', 'main.front') === true && fo({ engraveOff: { 'main.top': true } }, 'main.left', 'main.front') === false,
          'default checks: a piece saved before keeps its choices (every face checked but those it switched off)');
        const pc = { engraveDef: 2 };
        B.setFaceOff(pc, 'main.back', false, false); B.setFaceOff(pc, 'main.front', true, true);
        check(JSON.stringify(pc) === JSON.stringify({ engraveDef: 2, engraveOn: { 'main.back': true }, engraveOff: { 'main.front': true } }), 'default checks: a change is kept on the piece: ' + JSON.stringify(pc));
        B.setFaceOff(pc, 'main.back', true, false); B.setFaceOff(pc, 'main.front', false, true);
        check(JSON.stringify(pc) === JSON.stringify({ engraveDef: 2 }), 'default checks: back at the default nothing is kept: ' + JSON.stringify(pc));
        const old = {}; B.setFaceOff(old, 'main.top', true, false);
        check(JSON.stringify(old) === JSON.stringify({ engraveOff: { 'main.top': true } }), 'default checks: an older piece keeps the old way of saving');
        // the real pieces: the tablet + base project built above, then a slant, a bevel and a flush marker
        const tab = all.facets.filter(f => f.piece !== 'p2');
        check(JSON.stringify(on(tab)) === JSON.stringify(['main.front']) && JSON.stringify(on(base)) === JSON.stringify(['main.top']) && tab.length > 3 && base.length > 3,
          'default checks: a new tablet has only its Front checked and its base only its Top: ' + JSON.stringify([on(tab), on(base)]));
        check(all.facets.filter(f => f.primary).length === 2, 'default checks: one primary face per piece');
        const only = id => { B.P = B.newPiece(id); B.refresh(true); return on(B.facesSVGAll().facets); };
        const sl = only('slant'), bv = only('bevel'), fl = only('flush');
        check(JSON.stringify(sl) === JSON.stringify(['main.face']) && JSON.stringify(bv) === JSON.stringify(['main.top']) && JSON.stringify(fl) === JSON.stringify(['main.top']),
          'default checks: a slant has its slant face checked, a bevel and a flush marker their top: ' + JSON.stringify([sl, bv, fl]));
        // review 2026-12-10: a new columbarium (parts, no 'main' piece) has its doors' fronts checked, nothing else
        // (owner, 2026-12-10, the model builder: the columbarium is a model now, 4 x 4 niches with a door on each as it starts)
        const col = only('columbarium'), doors16 = Array.from({ length: 16 }, (_, i) => 'door' + (i + 1) + '.front');
        check(JSON.stringify(col.slice().sort()) === JSON.stringify(doors16.slice().sort()) && B.facesSVGAll().facets.length > 8,
          'default checks: a new columbarium has only its doors\' fronts checked: ' + JSON.stringify(col));
        check(JSON.stringify(B.primaryFaceKeys(it('tablet'), null, keys(['main.back', 'main.front']))) === JSON.stringify(['main.front']) && B.primaryFaceKeys(it('tablet'), null, keys(['main.left'])).length === 0
          && JSON.stringify(B.primaryFaceKeys(it('columbarium'), null, keys(['base.front', 'cap.top']))) === JSON.stringify(['base.front']), 'primary faces: one for a stone, the doors\' fronts (else the first front) for an assembly');
        check(fo({ engraveDef: 2 }, 'door2.front', ['door1.front', 'door2.front']) === false && fo({ engraveDef: 2 }, 'cap.top', ['door1.front', 'door2.front']) === true, 'default checks: several primary faces');
        // an older saved piece (no engraveDef) opened again keeps every face checked but the one it switched off
        const saved = JSON.parse(JSON.stringify(B.newPiece('tablet'))); delete saved.engraveDef; saved.engraveOff = { 'main.top': true };
        B.loadAsset({ itemType: 'tablet', piece: saved, types: [] }); B.refresh(true);
        const kept = B.facesSVGAll().facets;
        check(!B.P.engraveDef && kept.filter(f => f.engraveOff).map(f => f.key).join() === 'main.top' && kept.length > 3, 'default checks: an existing project keeps its saved choices: ' + JSON.stringify(on(kept)));
        const fresh = JSON.parse(JSON.stringify(B.newPiece('tablet'))); fresh.engraveOn = { 'main.back': true };
        B.loadAsset({ itemType: 'tablet', piece: fresh, types: [] }); B.refresh(true);
        check(B.P.engraveDef === 2 && JSON.stringify(on(B.facesSVGAll().facets).sort()) === JSON.stringify(['main.back', 'main.front']), 'default checks: a piece saved since keeps the new default and what was checked');
        // the whole assembly is still drawn on the main page whatever is checked: the drawn parts do not depend on the checks
        B.P = B.newPiece('tablet'); B.refresh(true); SBP.addPiece(B.ROOT, 'base', B.newPiece('base')); B.refresh(true);
        const x1 = B.exportDesign(), n1 = x1.parts.length;
        B.facesSVGAll().facets.forEach(f => { const pc2 = f.piece === 'p2' ? B.ROOT.stack[0].piece : B.ROOT; B.setFaceOff(pc2, f.localKey || f.key, true, !!f.primary); });
        B.refresh(true);
        const x2 = B.exportDesign();
        check(n1 >= 2 && x2.parts.length === n1 && B.facesSVGAll().facets.every(f => f.engraveOff), 'default checks: with every face unchecked the whole assembly is still drawn (' + n1 + ' parts)');
        B.P = B.newPiece('tablet'); B.refresh(true); SBP.addPiece(B.ROOT, 'base', B.newPiece('base')); B.refresh(true);
      }
      check(base.length > 0, 'select all: the base has faces');
      const css = fs.readFileSync(path.join(__dirname, 'sb-theme.css'), 'utf8');
      check(has(css, 'td.echk input[type=checkbox]{width:20px;height:20px', 'label.echkbox{display:flex;align-items:center;justify-content:center;width:44px'), 'sb-theme.css: the face checkboxes are 20 px with a 44 px click area');
      const app = fs.readFileSync(path.join(__dirname, 'sb-app.js'), 'utf8');
      check(has(app, 'setOffMany(g.faces,t.off)', "class:'epiecetoggle','aria-label':", "h('label',{class:'echkbox'", 'groupButtons(g.faces)', 'Checked, it still gets its own page.'), 'sb-app.js: each piece row has its Select all and Deselect all, each checkbox a label, a locked face says that checked it still gets its page');
    } else check(false, 'select all: SBCore.engraveGroups / groupToggle not found');
    // the vector notes' words come from P3Vec.flatNote (it sets globalThis.P3Vec, as the page's window.P3Vec)
    require(path.join(ui, 'proof3d', 'p3-vec.js'));
    if (drop) {
      // owner test 2026-12-09: a plain text never reads as a picture, PowerClip or effect; each text reason has its words
      const said = sk => drop({ key: 'main.back', label: 'Back', reason: 'vector', detail: { skipped: sk, partial: false } });
      const tp = said({ textpage: 1 }), tf = said({ textpath: 1 }), te = said({ texteffect: 1 }), tn = said({ textfont: 1 }), tx = said({ text: 1 });
      check(/Back design shown flat/.test(tp) && /page tab/.test(tp) && !/PowerClip|picture,|old way/.test(tp), 'dropText: lettering unread while its page is behind says to click the page tab, not the old way: ' + tp);
      check(/fitted to a path/.test(tf) && !/PowerClip/.test(tf), 'dropText: a text on a path is named: ' + tf);
      check(/envelope/.test(te) && !/PowerClip/.test(te), 'dropText: a text with an envelope is named: ' + te);
      check(/font/.test(tn) && !/PowerClip/.test(tn), 'dropText: a text whose font could not be read is named: ' + tn);
      const tfr = said({ textframe: 1 });
      check(/paragraph text/.test(tfr) && !/PowerClip/.test(tfr), 'dropText: a paragraph text is named: ' + tfr);
      check(/a text that could not be read/.test(tx) && !/PowerClip/.test(tx), 'dropText: an unread text is named as a text: ' + tx);
      const tfit = said({ textfit: 1 });
      check(/letters could not be matched to its font/.test(tfit) && !/old way/.test(tfit) && !/PowerClip|no outline/.test(tfit), 'dropText: letters not matched to the font are named: ' + tfit);
      check(/Back page tab/.test(tp) && !/stone/.test(tp), 'dropText: the page tab named is the face page tab: ' + tp);
      check(/could not be used/.test(tn) && !/is not one of/.test(tn), 'dropText: a font that could not be used is worded for any reason: ' + tn);
      const mix = said({ powerclip: 1, textpath: 1 });
      check(/a PowerClip and a text fitted to a path/.test(mix) && !/old way/.test(mix), 'dropText: two reasons are both named: ' + mix);
      const flat = drop({ key: 'main.front', label: 'Front', reason: 'vector', detail: { skipped: { powerclip: 1 }, partial: false } });
      const back = drop({ key: 'main.back', label: 'Back', reason: 'vector', detail: { skipped: { back: 1 }, partial: false } });
      const big = drop({ key: 'main.top', label: 'Top', reason: 'vector', detail: { skipped: {}, partial: true } });
      check(/Front design shown flat/.test(flat) && !/old way/.test(flat), 'dropText: a face with a PowerClip is shown flat (the words for the log; no old way): ' + flat);
      check(!/old way/.test(big), 'dropText: a face past the budget offers no old way: ' + big);
      check(/Back design not shown/.test(back) && /not in front/.test(back), 'dropText: a face not readable from behind: ' + back);
      check(/too detailed/.test(big), 'dropText: a face past the budget: ' + big);
    }
    { const hv = fs.readFileSync(path.join(ui, 'shapebuilder.html'), 'utf8'), av = n => hv.indexOf('<script src="' + n + '"'); check(av('proof3d/p3-vec.js') > 0 && av('proof3d/p3-vec.js') < av('proof3d/p3-map.js'), 'shapebuilder.html loads proof3d/p3-vec.js before p3-map.js'); }
    check(/SBHost\.on\('drawing', \(\) => artLater\(\)\)/.test(corel) && /artLater\(\);\s+\/\/ owner, 2026-12-08: the linked design/.test(corel), 'sb-corel.js: the drawing news and the link copy ask through the debounce');
    // owner, 2026-12-10 ("we also can remove the button and yellow text for make picture the old way")
    check(!/faceArtPicture|pictureOldWay|Make picture the old way|ART\.pics|ART\.flat/.test(corel), 'sb-corel.js: the picture the old way and its button are gone');
    {
      const PV = require(path.join(ui, 'proof3d', 'p3-vec.js')), quiet = fnOf('flatQuiet');
      check(!PV.withPictures && !PV.flatFaces && !PV.oldWayHelps && !PV.PICTURE_WARN && typeof PV.flatQuiet === 'function' && typeof quiet === 'function', 'p3-vec.js: the old way helpers are gone, flatQuiet says what is only logged');
      check(PV.flatQuiet({ skipped: { powerclip: 1 } }) && PV.flatQuiet({ skipped: {}, partial: true }) && PV.flatQuiet({ skipped: { bitmap: 2 } }), 'flatQuiet: a design shown flat says nothing on the page');
      // owner 2026-12-15 ("When I scale text up it is not showing on the monument face"): lettering left off is never silent
      check(!PV.flatQuiet({ skipped: { textfit: 1, bitmap: 2 } }) && !PV.flatQuiet({ skipped: { text: 1 } }) && !PV.flatQuiet({ skipped: { textfont: 1 } }), 'flatQuiet: lettering the live view could not read is said under the 3D view');
      if (quiet) check(quiet({ reason: 'vector', detail: { skipped: { textfit: 1 } } }) === false && /Front lettering not shown on the 3D view/.test(drop ? drop({ key: 'main.front', label: 'Front', reason: 'vector', detail: { skipped: { textfit: 1 }, partial: false } }) : ''),
        'sb-corel.js: a text left off the 3D view says so under it, in plain words');
      check(!PV.flatQuiet({ skipped: { back: 1 } }) && !PV.flatQuiet({ skipped: { textpage: 1, powerclip: 1 } }) && !PV.flatQuiet(null), 'flatQuiet: a design not shown, or lettering missing until its page is in front, still says to click the page tab');
      if (quiet) {
        check(quiet({ reason: 'vector', detail: { skipped: { powerclip: 1 } } }) === true && quiet({ reason: 'vector', detail: { skipped: {}, partial: true } }) === true, 'no yellow text for a face shown flat');
        check(quiet({ reason: 'vector', detail: { skipped: { back: 1 } } }) === false && quiet({ reason: 'size' }) === false && quiet({ reason: 'picture' }) === false && quiet(null) === false, 'the other reasons (a design not shown) are still said');
      }
      check(/ART\.drawNotes = \[\.\.\.new Set\(dropped\.filter\(d => !flatQuiet\(d\)\)\.map\(dropText\)\)\];/.test(corel) && /artLog\(placedKeys, dropped, \(r && r\.quiet\) \|\| \[\]\)/.test(corel), 'sb-corel.js: a face shown flat is left out of the note and kept in the log line');
      const p3app = fs.readFileSync(path.join(ui, 'proof3d', 'p3-app.js'), 'utf8');
      check(!/faceArtPicture|pictureOldWay|Make picture the old way|PICTURE_WARN|withPictures/.test(p3app), 'p3-app.js: the 3D Proof has no Make picture the old way button');
    }
  }
  if (lines && logText) {
    const pic = 'Front design not shown: its picture could not be read (not loaded: dcart.local).';
    const a = lines({ answered: true, faces: 0, hostNotes: [], skipped: [], drawNotes: [pic] });
    check(a.length === 2 && a[0] === "No design was found on this stone's face pages." && a[1] === pic, 'note: a 0-face answer after a failed picture keeps the picture note: ' + JSON.stringify(a));
    const b = lines({ busy: true, answered: false, faces: 0, hostNotes: [], drawNotes: [] });
    check(b.length === 1 && /Waiting for CorelDRAW/.test(b[0]), 'note: busy is said: ' + JSON.stringify(b));
    // review, owner 2026-12-09: busy says what to do
    const bt = lines({ busy: 'typing', answered: true, faces: 0, hostNotes: [], drawNotes: [] });
    check(bt.length === 1 && /Finish typing in CorelDRAW \(press Esc\)/.test(bt[0]), 'note: text being typed says press Esc: ' + JSON.stringify(bt));
    const bl = lines({ busy: 'tool', answered: true, faces: 0, hostNotes: [], drawNotes: [] });
    check(bl.length === 1 && /Pick the Pick tool/.test(bl[0]), 'note: the Text tool in hand says pick the Pick tool: ' + JSON.stringify(bl));
    const c = lines({ answered: true, faces: 0, hostNotes: [], skipped: [{ key: 'main.front', label: 'Front', reason: 'has no design' }, { key: 'main.back', label: 'Back', reason: 'design has no size' }], drawNotes: [] });
    check(c.length === 2 && c[0] === 'The Front page has no design on it.' && c[1] === 'The Back page has a design with no size.', 'note: each face skipped by the add-on is listed: ' + JSON.stringify(c));
    const d = lines({ answered: true, faces: 0, hostNotes: ['No face page of this stone was found in this drawing.'], skipped: [], drawNotes: [] });
    check(d.length === 1 && /No face page/.test(d[0]), 'note: no face pages is said: ' + JSON.stringify(d));
    const e = lines({ error: 'boom', answered: true, faces: 0, hostNotes: [], drawNotes: [] });
    check(e.length === 1 && /could not be read from the drawing \(boom\)/.test(e[0]), 'note: an error is said as before');
    check(lines({ answered: true, faces: 2, hostNotes: [], drawNotes: [] }).length === 0, 'note: designs found and placed: no note');
    check(lines({ answered: false, faces: 0, hostNotes: [], drawNotes: [] }).length === 0, 'note: nothing asked yet: no note');
    const t = logText(['main.front', 'main.back', 'p2.e_front~top'], ['main.front'], [], [{ key: 'main.front', label: 'Front', reason: 'picture', detail: { error: 'not loaded: dcart.local' } }], ['x']);
    check(/asked main\.front,main\.back,p2\.e_front~top/.test(t) && /found main\.front/.test(t) && /placed none/.test(t) && /Front: picture \(not loaded: dcart\.local\)/.test(t),
      'log: the keys asked, found and placed, and why one was left off: ' + t);
  }
  check(/user: isUser/.test(corel) && /fetchArt\(false, switched\)/.test(corel) && /fetchArt\(false, true\)/.test(corel),
    'sb-corel.js: switching to 3D and Update ask as the user (not put off for the owner at work)');
  // review, owner 2026-12-09: a new answer drops the last draw's reasons (they were for the old designs); a busy retry
  // stays the user's (or fresh) request; no unused state
  const fa = (() => { const i = corel.indexOf('async function fetchArt('); return i < 0 ? '' : corel.slice(i, corel.indexOf('\n  }\n', i)); })();
  check(/ART\.answered = true;[\s\S]{0,200}ART\.drawNotes = \[\];/.test(fa), 'sb-corel.js: a new answer clears the last draw notes');
  check(/if \(isUser\) ART\.user = true;/.test(fa) && /if \(isFresh\) ART\.fresh = true;/.test(fa), 'sb-corel.js: a busy retry keeps the user / fresh request');
  check(!/againUser/.test(corel) && /again: false, user: false/.test(corel), 'sb-corel.js: ART.user declared, againUser gone');
}

// ---- owner, 2026-12-09 ("the 3D export did not render right on iPhone Quick Look"): the builder's own 3D view, real three.js.
// Every face the builder draws points out of its stone (no Quick Look see-through), and Export 3D makes one clean mesh
// of each stone: a French-top tablet on a base
{
  let K = null;
  try { K = kit.loadBuilder({ real: true, pictures: true }); } catch (e) { check(false, 'the builder did not load in node with three.js: ' + e.message); }
  if (K && K.C && K.C.T3 && K.C.T3.ok) {
    const { C, win, THREE: T } = K, M = require(path.join(path.dirname(__dirname), 'proof3d', 'p3-mesh.js')), X = require(path.join(path.dirname(__dirname), 'proof3d', 'p3-export.js'));
    check(typeof win.P3Mesh === 'object' && typeof C.T3 === 'object', 'the builder in node has P3Mesh and its 3D view');
    const P = C.newPiece('tablet'); P.top = 'top:french'; P.dims.length = 36; P.dims.height = 24; P.dims.width = 8; C.P = P; C.refresh(true);
    const b = C.newPiece('base'); b.dims.length = 48; b.dims.width = 14; b.dims.height = 8; win.SBPlace.addPiece(C.ROOT, 'base', b); C.refresh(true);
    const G = C.T3.group.children;
    check(G.length === 2 && G.every(g => g.userData && g.userData.piece !== undefined) && G.map(g => g.userData.name).join() === 'Tablet,Base',
      'rebuild3D: one group for each piece, with its piece and name: ' + JSON.stringify(G.map(g => g.userData)));
    const root = new T.Group(); root.add(C.T3.group);
    const c = X.collect(root, T), stones = c.parts.filter(p => p.kind === 'stone');
    check(stones.length >= 10 && new Set(stones.map(p => p.piece)).size === 2 && stones.some(p => p.rock), 'collect: the stone parts of two pieces, rock pitch marked');
    for (const k of [0, 1]) {
      const st = M.statsOfParts(stones.filter(p => p.piece === k));
      check(st.inward === 0 && st.zero === 0 && st.volume > 0, 'sb-3d.js: piece ' + k + ' as drawn has faces pointing in or with no size: ' + JSON.stringify(st));
    }
    const sc = X.finish(c.parts, c.textures.map(() => ({ mime: 'image/jpeg', bytes: new Uint8Array([0xff, 0xd8, 0xff]) })));
    const ss = sc.report.stones;
    check(sc.meshes.length === 2 && sc.meshes.map(m => m.name).join() === 'Tablet,Base', 'finish: one mesh for each stone, named: ' + sc.meshes.map(m => m.name).join());
    check(X.problems(sc.report) === null, 'finish: problems: ' + X.problems(sc.report));
    ss.forEach(s => check(s.inward === 0 && s.zero === 0 && s.slivers === 0 && s.tJunctions === 0 && s.volume > 0 && s.disagree === 0,
      'finish: ' + s.name + ' is not clean: ' + JSON.stringify(s)));
    const base = ss.find(s => s.name === 'Base');
    check(base && base.closed && base.open === 0, 'finish: the base is closed (its top under the tablet kept, the tablet bottom dropped)');
    check(sc.report.hidden >= 1, 'finish: the tablet bottom (hidden on the base) is dropped: ' + sc.report.hidden);
    sc.meshes.forEach(m => check(m.groups.length >= 2 && m.groups.reduce((a, g) => a + g.count, 0) === m.idx.length / 3, m.name + ': one group for each finish, covering every triangle'));
    sc.meshes.forEach(m => check(m.cuv && m.cuv.length === m.idx.length * 2 && m.cnrm.length === m.idx.length * 3, m.name + ': a granite uv and a normal for every corner'));
    // review 2026-12-09: a curved surface stays round in the export after a cut redrew it with corners of their own (trimMesh
    // keeps the geometry's userData), and a loose sheet's way out is passed on
    const curved = []; C.T3.group.traverse(o => { if (o.isMesh && o.userData.key && o.geometry.index) curved.push(o); });
    check(curved.length && curved.every(o => o.geometry.userData.smooth === true), 'geoFrom: every surface with shared corners is marked smooth');
    const o0 = curved.find(o => !o.geometry.userData.cap) || curved[0], g2 = o0.geometry.toNonIndexed(); g2.userData = o0.geometry.userData;
    const m2 = new T.Mesh(g2, o0.material); m2.userData = Object.assign({}, o0.userData); const r2 = new T.Group(); r2.add(m2);
    const c2 = X.collect(r2, T);
    check(c2.parts.length === 1 && c2.parts[0].smooth === true && c2.parts[0].idx === null, 'collect: a cut surface (no shared corners) of a curve is still smooth');
    // owner, 2026-12-10: a ridge or apex top in the 3D view: one mesh for each slope and each end, under the key of its face
    // page, and a design laid over the page lands on that mesh (p3-map.js: the same check the 3D view makes before it shows one)
    {
      const PM = require(path.join(path.dirname(__dirname), 'proof3d', 'p3-map.js')), fs0 = require('fs');
      const tri = (c, hs) => T.ShapeUtils.triangulateShape(c.map(p => new T.Vector2(p.x, p.y)), hs.map(x => x.map(p => new T.Vector2(p.x, p.y))));
      for (const top of ['top:ridge', 'top:apex']) {
        C.loadAsset({ itemType: 'tablet', piece: { top, rise: 4, dims: { length: 36, width: 8, height: 24 }, faces: { 'main.top': { finish: 'polished', billing: 'finishing' } } }, types: [] }); C.refresh(true);
        const info = PM.keyInfo(T, C.T3.group, k => k), fs = C.facesSVG(C.LAST.e, C.LAST.parts).facets, slopes = fs.filter(f => /\.t_/.test(f.key));
        check(slopes.length === 4 && !info.keyBoxes['main.top'] && slopes.every(f => info.keyBoxes[f.key] && info.keyParts[f.key] === 1), top + ': the 3D view does not have one mesh for each slope: ' + Object.keys(info.keyBoxes).join());
        slopes.forEach(f => { const ov = PM.overlay(PM.facetData(f), tri); check(!ov.none && PM.aligned(PM.boxOf(ov.pos), info.keyBoxes[f.key]), top + ': a design on the ' + f.name + ' page does not land on its slope'); });
        check(['front', 'back'].every(k => { const f = fs.find(x => x.key === 'main.' + k), ov = f && PM.overlay(PM.facetData(f), tri); return ov && !ov.none && PM.aligned(PM.boxOf(ov.pos), info.keyBoxes[f.key]); }), top + ': a design on the front or back page does not land on its face');
        // a click on a slope picks the Top (one finish for the whole top), and the whole top lights up
        check(slopes.every(f => C.topKeyOf(f.key) === 'main.top') && C.topKeyOf('p2.t_left') === 'p2.top' && C.topKeyOf('main.front') === 'main.front' && C.topKeyOf('main.e_front~top') === 'main.e_front~top'
          && /function faceKey3\(k\)\{[^\n]*t_\(front\|back\|left\|right\)[^\n]*'\.top'/.test(fs0.readFileSync(path.join(__dirname, 'sb-3d.js'), 'utf8')), top + ': a slope picked in 3D does not select the Top');
        let ymax = -1; C.T3.group.traverse(o => { if (o.isMesh && o.geometry && o.geometry.attributes.position) { const b = new T.Box3().setFromObject(o); ymax = Math.max(ymax, b.max.y); } });
        check(Math.abs(ymax - 24) < 1e-4, top + ': the stone in 3D is ' + ymax + ' tall, not the Height (24)');
      }
    }
  }
}

// owner, 2026-12-09: the Shape Builder project kept in the drawing (SbProject, "project" news): pure functions of sb-corel.js
{
  const fs = require('fs'), src = path.join(path.dirname(__dirname), '..', 'src', 'DeepCarveForCorel');
  const corel = fs.readFileSync(path.join(__dirname, 'sb-corel.js'), 'utf8');
  const fnOf = name => {
    const i = corel.indexOf('function ' + name + '(');
    if (i < 0) return null;
    let depth = 0; const j = corel.indexOf('{', i);
    for (let k = j; k < corel.length; k++) { if (corel[k] === '{') depth++; else if (corel[k] === '}' && --depth === 0) return new Function('return (' + corel.slice(i, k + 1) + ')')(); }
    return null;
  };
  const plan = fnOf('projectPlan'), auto = fnOf('autoOpenSel');
  check(typeof plan === 'function' && typeof auto === 'function', 'sb-corel.js projectPlan / autoOpenSel not found');
  if (plan && auto) {
    const st = (o, piece = { name: 'x' }) => Object.assign({ notDrawn: false, piece }, o);
    const pg = (docKey, stones, more) => Object.assign({ docKey, source: 'file', legacy: false, stones }, more || {});
    const one = pg('d1', [st({ stone: 'A', name: 'Smith' })]);
    // a project event loads into an empty builder
    let r = plan({ stone: null, docKey: null, clean: true, remembered: {} }, one);
    check(r.act === 'load' && r.stone === 'A' && !r.list, 'project: an empty builder does not load the drawing\'s stone: ' + JSON.stringify(r));
    // a builder with unsaved edits is never replaced (the page asks); a new design not yet drawn too
    r = plan({ stone: 'Z', docKey: 'd0', clean: false, remembered: {} }, one);
    check(r.act === 'ask' && r.stone === 'A', 'project: unsaved edits of another drawing\'s stone are replaced: ' + JSON.stringify(r));
    r = plan({ stone: null, docKey: null, clean: false, dirtyNew: true, remembered: {} }, one);
    check(r.act === 'ask', 'project: a new design not yet drawn is replaced: ' + JSON.stringify(r));
    // a clean stone of another drawing gives way to this drawing's
    r = plan({ stone: 'Z', docKey: 'd0', clean: true, remembered: {} }, one);
    check(r.act === 'load' && r.stone === 'A', 'project: a clean stone of another drawing stays open: ' + JSON.stringify(r));
    // the same drawing (also after its id became a GUID at the first Put): nothing happens
    r = plan({ stone: 'A', docKey: 'file:c:\\x.cdr', clean: false, remembered: {} }, pg('guid1', [st({ stone: 'A' })]));
    check(r.act === 'none' && r.sameDoc, 'project: the drawing of the open stone is taken for another: ' + JSON.stringify(r));
    // each drawing is its own project: switching back opens the stone last open there, not the newest
    const two = pg('d2', [st({ stone: 'B', name: 'Newest' }), st({ stone: 'C', name: 'Older' })]);
    r = plan({ stone: 'A', docKey: 'd1', clean: true, remembered: { d1: 'A', d2: 'C' } }, two);
    check(r.act === 'load' && r.stone === 'C' && r.list, 'project: switching back does not reopen the stone last open there: ' + JSON.stringify(r));
    r = plan({ stone: 'A', docKey: 'd1', clean: true, remembered: { d1: 'A' } }, two);
    check(r.act === 'load' && r.stone === 'B', 'project: a drawing not opened here before does not open its newest stone: ' + JSON.stringify(r));
    r = plan({ stone: null, docKey: null, clean: true, remembered: { d2: '' } }, two);
    check(r.act === 'none' && r.list, 'project: after New stone the drawing\'s stone opens again by itself: ' + JSON.stringify(r));
    // several stones: the list shows; a stone no longer drawn is listed, never opened
    const gone = pg('d3', [st({ stone: 'G', notDrawn: true }), st({ stone: 'H' })]);
    r = plan({ stone: null, clean: true, remembered: {} }, gone);
    check(r.act === 'load' && r.stone === 'H' && r.list, 'project: a stone no longer drawn is opened or not listed: ' + JSON.stringify(r));
    r = plan({ stone: null, clean: true, remembered: {} }, pg('d4', [st({ stone: 'G', notDrawn: true })]));
    check(r.act === 'none' && r.list, 'project: a drawing with only a stone no longer drawn opens it: ' + JSON.stringify(r));
    // an old drawing (stones drawn before they were kept in the file): the notice first, the stones after the button
    const old = pg('file:old', [st({ stone: 'L' })], { source: 'drawing', legacy: true });
    r = plan({ stone: null, clean: true, remembered: {} }, old);
    check(r.act === 'notice' && r.stone === 'L', 'project: an old drawing does not show the Read stones notice: ' + JSON.stringify(r));
    r = plan({ stone: null, clean: true, remembered: {} }, Object.assign({}, old, { legacy: false }));
    check(r.act === 'load' && r.stone === 'L', 'project: Read stones from this drawing does not load: ' + JSON.stringify(r));
    // a drawing with no stone: a clean stone of another drawing is no longer edited; unsaved work stays
    r = plan({ stone: 'A', docKey: 'd1', clean: true, remembered: {} }, pg('d5', []));
    check(r.act === 'stop', 'project: a clean stone of another drawing stays "being edited" in a drawing without it: ' + JSON.stringify(r));
    r = plan({ stone: 'A', docKey: 'd1', clean: false, remembered: {} }, pg('d5', []));
    check(r.act === 'none', 'project: unsaved edits are dropped for a drawing with no stone: ' + JSON.stringify(r));
    check(plan({ stone: null, clean: true }, null).act === 'none' && plan(null, { stones: 'x' }).act === 'none', 'project: odd news is not ignored');
    // a stone selected on the artboard opens by itself only while nothing here is unsaved
    const sel = { stone: 'B', piece: { name: 'b' }, name: 'b' };
    check(auto({ stone: 'A', clean: true }, sel) === true, 'selection: a selected stone does not open in a clean builder');
    check(auto({ stone: 'A', clean: false }, sel) === false, 'selection: a selected stone replaces unsaved edits');
    check(auto({ stone: 'B', clean: true }, sel) === false, 'selection: the open stone opens again');
    check(auto({ stone: null, clean: true, updating: true }, sel) === false, 'selection: a stone opens while an update runs');
    check(auto({ stone: null, clean: true }, { stone: 'O', piece: null, legacy: { top: 'serp' } }) === false, 'selection: an old Shapes tab stone opens by itself');
    check(auto({ stone: null, clean: true }, null) === false && auto(null, sel) === false, 'selection: odd input opens a stone');
  }
  // Update with another drawing in front asks first (never builds the open stone into it as a new stone without a word)
  const other = fnOf('otherDrawing');
  check(typeof other === 'function', 'sb-corel.js otherDrawing not found');
  if (other) {
    check(other({ stone: 'X', docKey: 'dA', project: { docKey: 'dB' } }) === true, 'update: a stone of drawing A is built into drawing B without asking');
    check(other({ stone: 'X', docKey: 'dA', project: { docKey: 'dA' } }) === false, 'update: the same drawing asks');
    check(other({ stone: null, docKey: 'dA', project: { docKey: 'dB' } }) === false, 'update: a new design asks');
    check(other({ stone: 'X', docKey: null, project: { docKey: 'dB' } }) === false && other(null) === false, 'update: an unknown drawing asks');
    check(/otherDrawing\(ST\)/.test(corel) && corel.includes('This stone is in another drawing. Put it in this drawing as a new stone?') && /stone: asNew \? null : ST\.stone/.test(corel),
      'insert() does not ask before building a stone of another drawing');
  }
  check(!/Undo brings it back/.test(corel), 'Remove still promises Undo brings the stone back');
  // the page's words and calls, and the add-on's side of them
  ['Read stones from this drawing', 'This drawing was made before the Shape Builder kept its stones in the file.', 'Pick one to edit.',
    'You switched drawings. Keep editing ', ' is open as a new design.', "on('project'", "'project.read'", "'project.forget'", 'Loaded \' + (s.name']
    .forEach(w => check(corel.includes(w), 'sb-corel.js does not have: ' + w));
  const host = fs.readFileSync(path.join(src, 'ShapeBuilder', 'SbHost.cs'), 'utf8'), dock = fs.readFileSync(path.join(src, 'ShapeBuilder', 'ShapeBuilderDocker.cs'), 'utf8');
  check(/case "project\.read"/.test(host) && /case "project\.forget"/.test(host), 'SbHost.cs: project.read / project.forget not answered');
  check(/name = "project"/.test(dock) && /ProjectSoon\(\)/.test(dock), 'ShapeBuilderDocker.cs: the project news is not sent');
  const proj = fs.readFileSync(path.join(src, 'ShapeBuilder', 'SbProject.cs'), 'utf8');
  ['The stone on the artboard is older than its saved details (probably Undo). Using what is drawn.', ' is no longer drawn. Redraw it or remove it from the list.',
    "This drawing's saved stone details could not be read. The stones were read from the drawing itself."]
    .forEach(w => check(proj.includes(w), 'SbProject.cs does not say: ' + w));
  // the granite pictures are answered on the UI thread (owner's log 2026-12-09 09:27:19): no await left in the docker's ServeFill
  const sf = dock.slice(dock.indexOf('void ServeFill('), dock.indexOf('MaxFillBytes ='));
  check(sf.length > 0 && !/await|async/.test(sf) && /WebServe\.Deferred\(/.test(sf), 'ShapeBuilderDocker.cs ServeFill still awaits off the UI thread');
}

// ---- owner, 2026-12-10: models (columbarium, bench units). The model builder, plan step 3: a model is a shape type of kind
// 'model' (settings, values worked out from them, parts placed against each other: sb-place.js modelLayout); the
// Columbarium is one (single-sided, niches open on the front, a door in front of each niche). The fixed columbarium and its
// tests are gone (owner: nothing has shipped, no saved designs to keep).
{
  const fs = require('fs'), os = require('os'), cp = require('child_process'), ui = path.dirname(__dirname);
  const near = (a, b) => Math.abs(a - b) < 1e-6;
  // 1. the rules: sums over settings with + - * / and brackets only; anything else is 0, nothing is run as code
  {
    const env = { num: id => ({ nx: 4, nw: 12, wall: 2 })[id] || 0, choice: id => (id === 'doors' ? 'double' : ''), part: (id, k) => (id === 'base' && k === 'height' ? 6 : 0) };
    const R = r => S.evalRule(r, env);
    check(R('nx*nw+(nx-1)*wall') === 54 && R('2*(3+4)-1') === 13 && R('-wall+base.height') === 4 && R('nw/0') === 0 && R(' 1.5 + .5 ') === 2, 'model rules: the sums are not worked out');
    check(R('process.exit(1)') === 0 && R('constructor') === 0 && R('__proto__') === 0 && R('nx; 5') === 0 && R('nx**2') === 0 && R('(nx') === 0 && R('') === 0 && R(null) === 0,
      'model rules: text that is not a sum is not 0');
    check(R({ sum: [1, 'nx', { p: 'wall' }] }) === 7 && R({ mul: [2, 'nw'] }) === 24 && R({ sub: [10, 3, 2] }) === 5 && R({ div: [9, 3] }) === 3 && R({ div: [9, 0] }) === 0 && R({ max: [1, 'nx'] }) === 4 && R({ min: [1, 'nx'] }) === 1,
      'model rules: the data rules are not worked out');
    check(R({ eq: ['doors', 'double'] }) === 1 && R({ eq: ['doors', 'single'] }) === 0 && R({ pick: 'doors', of: { single: 1, double: 'nx*2' } }) === 8 && R({ pick: 'doors', of: { single: 1 }, else: 3 }) === 3 && R({ part: 'base', dim: 'height' }) === 6,
      'model rules: choices and parts are not read');
    check(S.evalWord({ pick: 'doors', of: { double: 'top:serp' } }, env) === 'top:serp' && S.evalWord({ pick: 'doors', of: {} }, env) === null && S.evalWord('top:gable', env) === 'top:gable', 'model rules: a shape picked by a choice');
    const p = { id: 'nx', def: 4, min: 1, max: 12, step: 1 }, c = { id: 'doors', def: 'single', choices: [['single', 'Single', 1], ['double', 'Double', 2]] };
    check(S.paramValue(p, 99) === 12 && S.paramValue(p, 0) === 1 && S.paramValue(p, 2.6) === 3 && S.paramValue(p, 'x') === 4 && S.paramValue(c, 'triple') === 'single' && S.paramValue(c, 'double') === 'double',
      'model settings: not held to their limits and choices');
  }
  // 2. the three stacking roles are anchor presets, and a part is set against another box by its face and alignment
  {
    check(S.canSit('die', 'base') && S.canSit('die', 'subbase') && S.canSit('base', 'subbase') && !S.canSit('base', 'base') && !S.canSit('subbase', 'base') && !S.canSit('constructor', 'base') && !S.canSit('x', 'base'),
      'stacking presets: what sits on what changed');
    const T = { x: 0, y: 6, z: 0, L: 40, W: 20, H: 10 }, me = { L: 4, W: 2, H: 3 }, at = (f, a) => S.anchorAt(T, me, f, a);
    check(JSON.stringify(at('top')) === JSON.stringify({ x: 0, y: 16, z: 0 }) && near(at('top', 'left back').x, -18) && near(at('top', 'left back').z, -9) && near(at('front', 'right top').z, 11) && near(at('front', 'right top').x, 18) && near(at('front', 'right top').y, 13)
      && near(at('left').x, -22) && near(at('right').x, 22) && near(at('back').z, -11) && near(at('bottom').y, 3) && near(at('inside', 'middle').y, 9.5), 'anchors: a box is not set against its target as asked');
  }
  // 3. the Columbarium model: parts, counts and places
  const D = (() => { const w = { window: {} }; w.window = w; require('vm').runInNewContext(fs.readFileSync(path.join(__dirname, 'sb-data.js'), 'utf8'), w); return w.SB.dataShapes(); })();
  const COL = D.BUILTIN.find(t => t.id === 'model:columbarium');
  check(!!COL && COL.kind === 'model' && D.KIND_NAME.model && D.KIND_ONE.model, 'the Columbarium model is not in the standard library');
  if (COL) {
    const L = g => S.modelLayout(COL, g), ids = (lay, t) => lay.parts.filter(p => p.tid === t), one = (lay, id) => lay.parts.find(p => p.id === id);
    const d = L({}), by = t => ids(d, t).length;
    check(d.parts.length === 38 && by('base') === 1 && by('lwall') === 1 && by('rwall') === 1 && by('back') === 1 && by('shelf') === 5 && by('divider') === 12 && by('door') === 16 && by('cap') === 1,
      'columbarium 4 x 4: the parts are not base, two side walls, back, 5 shelves, 12 dividers, 16 doors and a cap: ' + d.parts.map(p => p.id).join());
    check(JSON.stringify(d.counts.map(c => c.n)) === '[16,16]' && near(d.size.length, 62) && near(d.size.width, 22.25) && near(d.size.height, 68),
      'columbarium 4 x 4: counts or size: ' + JSON.stringify([d.counts, d.size]));
    // each niche is a real opening: door k sits centred on its niche, in front of the walls; door 1 is the top left
    const lw = one(d, 'lwall'), d1 = one(d, 'door1'), d16 = one(d, 'door16'), wallFront = lw.pos[2] + lw.dims.width / 2;
    check(near(d1.pos[0], lw.pos[0] + 1 + 12 / 2) && near(d1.pos[1] + d1.dims.height / 2, 6 + 2 + 3 * 14 + 6) && near(d1.pos[2] - d1.dims.width / 2, wallFront) && near(d1.dims.length, 13) && near(d1.dims.height, 13),
      'columbarium: door 1 is not centred on the top left niche in front of the walls: ' + JSON.stringify(d1));
    check(near(d16.pos[0], -d1.pos[0]) && near(d16.pos[1] + 6.5, 6 + 2 + 6), 'columbarium: door 16 is not on the bottom right niche');
    const sh = ids(d, 'shelf'), dv = ids(d, 'divider');
    check(sh.every(p => near(p.pos[2] + p.dims.width / 2, wallFront) && near(p.dims.length, 54)) && near(Math.min(...sh.map(p => p.pos[1])), 6) && near(Math.max(...sh.map(p => p.pos[1] + p.dims.height)), 64)
      && dv.every(p => near(p.dims.height, 12) && p.pos[1] >= 8 - 1e-9), 'columbarium: the shelves and dividers do not frame the niches');
    // no two parts take the same room (the niches are open, the parts do not overlap)
    const over = (a, b) => ['x', 'y', 'z'].every((k, i) => { const s = i === 0 ? 'length' : i === 1 ? 'height' : 'width', lo = p => (i === 1 ? p.pos[1] : p.pos[i] - p.dims[s] / 2), hi = p => lo(p) + p.dims[s]; return Math.min(hi(a), hi(b)) - Math.max(lo(a), lo(b)) > 1e-6; });
    let clash = null; d.parts.forEach((a, i) => d.parts.slice(i + 1).forEach(b => { if (!clash && over(a, b)) clash = a.id + ' / ' + b.id; }));
    check(!clash, 'columbarium: two parts overlap: ' + clash);
    const dbl = L({ doors: 'double', nx: 3, ny: 2 }), nb = L({ base: 'none', cap: 'serp' }), big = L({ nx: 12, ny: 8, doors: 'double' });
    // (owner, 2026-12-10, review: a niche's two leaves meet in its middle; door is the left leaf of each niche, doorR the right)
    check(ids(dbl, 'door').length === 6 && ids(dbl, 'doorR').length === 6 && near(one(dbl, 'door1').dims.length, (12 + 2 - 1) / 2) && near(one(dbl, 'door1').pos[0] + one(dbl, 'door1').dims.length / 2, one(dbl, 'doorR1').pos[0] - one(dbl, 'doorR1').dims.length / 2)
      && dbl.counts[1].n === 12 && dbl.counts[0].n === 6, 'columbarium: double doors are not two leaves a niche, meeting in its middle');
    check(!one(nb, 'base') && near(one(nb, 'lwall').pos[1], 0) && one(nb, 'cap').shape.top === 'top:serp' && near(one(nb, 'cap').dims.height, 7) && nb.shown.capRise && !nb.shown.baseH && !d.shown.capRise,
      'columbarium: no base, a serp cap, or the settings shown');
    check(big.parts.length === 1 + 2 + 1 + 9 + 88 + 96 + 96 + 1 && !big.full && near(big.size.length, 12 * 12 + 13 * 2 + 4), 'columbarium 12 x 8 double: ' + big.parts.length + ' parts');
    check(JSON.stringify(L({ cap: 'bevel' }).parts.find(p => p.id === 'cap').edges['front~top']) === JSON.stringify({ type: 'edge:bevel', size: '1', finish: 'polished' }) && !Object.keys(one(d, 'cap').edges).length,
      'columbarium: the bevelled cap does not carry its bevels');
    check(near(L({ nx: 1, ny: 1 }).size.length, 12 + 4 + 4) && ids(L({ nx: 1, ny: 1 }), 'divider').length === 0, 'columbarium 1 x 1: no dividers, three walls round one niche');
  }
  // 4. in the builder: the piece, its parts, faces, quote, Save and Load, 3D and exact 3D
  let K = null; try { K = kit.loadBuilder({ real: true }); } catch (e) { check(false, 'models: the builder did not load with three.js: ' + e.message); }
  const C = K && K.C;
  if (C && C.LAST) {
    C.P = C.newPiece('columbarium'); C.refresh(true);
    const P = C.P, parts = () => C.LAST.parts;
    check(P.model && P.model.type === 'model:columbarium' && !('asm' in P) && P.model.params.nx === 4 && near(P.dims.length, 62) && near(P.dims.height, 68) && parts().length === 38,
      'columbarium piece: no model, or its size is not the model\'s: ' + JSON.stringify([P.model, P.dims]));
    check(parts().every(p => p.kind === 'profile' && p.calc && p.priceItem) && parts().find(p => p.id === 'door3').priceItem.id === 'tablet' && parts().find(p => p.id === 'shelf2').priceItem.id === 'flush' && parts().find(p => p.id === 'cap').priceItem.id === 'base',
      'columbarium piece: the parts are not priced like the pieces they are');
    const lw = parts().find(p => p.id === 'lwall');
    check(JSON.stringify(lw.calc) === JSON.stringify({ src: 'tablet', a: 17, b: 58, t: 2 }) && JSON.stringify(lw.priceDims) === JSON.stringify({ length: 17, width: 2, height: 58 }), 'columbarium: a side wall is not priced as a 17 x 58 tablet, 2" thick: ' + JSON.stringify(lw.calc));
    const q = C.LAST.q, gran = q.lines.filter(l => l.kind === 'granite');
    check(gran.length === 38 && gran.some(l => l.label === 'Door 1: Granite (Georgia Grey)') && near(gran.find(l => l.part === 'door1').qty, 14 * 14 / 144), 'columbarium quote: one granite line per part: ' + gran.length);
    const ex = C.exportAll(), xd = ex.parts.find(p => p.id === 'door2');
    check(!ex.many && xd && xd.own === true && xd.item.id === 'tablet' && JSON.stringify(xd.dims) === JSON.stringify({ length: 13, width: 1.25, height: 13 }), 'columbarium: a door is not sent to DeepCarve as a tablet of its size: ' + JSON.stringify(xd && [xd.item.id, xd.dims, xd.own]));
    const drawn = C.exportDesign();
    check(drawn.parts.length === 38 && drawn.parts.find(p => p.id === 'door5').role === 'door' && drawn.parts.find(p => p.id === 'divider1').role === 'wall' && drawn.parts.find(p => p.id === 'shelf1').role === 'shelf',
      'columbarium: the parts are not drawn with their roles');
    check(C.modelSummary(C.modelOfPiece(P).lay) === '16 niches, 16 doors, 38 parts', 'columbarium: the summary does not count the niches and doors');
    let panelOk = true; try { C.modelSection(); } catch (e) { panelOk = false; }
    check(panelOk, 'columbarium: the Model Settings panel throws');
    // a setting held to its limits, the size follows, and a bevelled cap's edges are on the quote
    P.model.params.nx = 40; P.model.params.cap = 'bevel'; P.model.params.doors = 'double'; C.refresh(true);
    check(P.model.params.nx === 12 && near(P.dims.length, 12 * 12 + 13 * 2 + 4) && parts().filter(p => p.tid === 'door' || p.tid === 'doorR').length === 96 && C.LAST.q.lines.filter(l => /^Cap, .* Edge: Bevel or Chamfer 1"/.test(l.label)).length === 3,
      'columbarium: 40 across is not held to 12, or the bevelled cap\'s edges are not priced: ' + JSON.stringify([P.model.params.nx, P.dims]));
    // faces laid flat: every door's front is its own engravable page, checked as it starts
    const fs1 = C.facesSVGAll().facets, df = fs1.filter(f => /^doorR?\d+\.front$/.test(f.key));
    check(df.length === 96 && df.every(f => f.ok && !f.engraveOff && (f.tid === 'door' || f.tid === 'doorR')) && fs1.filter(f => !f.engraveOff).length === 96, 'columbarium: the doors\' fronts are not engravable pages, checked');
    // Save and Load: the settings are in the piece, the model travels with the stone
    const saved = JSON.parse(JSON.stringify(C.ROOT)), types = C.usedTypes();
    check(types.some(t => t.id === 'model:columbarium' && t.kind === 'model' && t.std && t.parts.length === 9) && types.some(t => t.id === 'edge:bevel'), 'columbarium: its model is not saved with the stone');
    C.loadAsset({ itemType: 'columbarium', piece: saved, types }); C.refresh(true);
    check(C.P !== P && C.P.model.params.doors === 'double' && C.P.model.params.cap === 'bevel' && parts().length === 1 + 2 + 1 + 5 + 44 + 96 + 1, 'columbarium: not the same after Save and Load: ' + parts().length);
    // the encoding of a model (shop library, job types) keeps its data and is read back
    const enc = C.encodeType(C.typeOf('model:columbarium', 'model')), dec = C.decodeType(Object.assign({ id: 'x1' }, JSON.parse(JSON.stringify(enc))));
    check(enc.kind === 'model' && dec && dec.kind === 'model' && dec.id === 'c:x1' && JSON.stringify(dec.parts) === JSON.stringify(COL.parts) && JSON.stringify(dec.params) === JSON.stringify(COL.params) && !C.decodeType({ id: 'x2', kind: 'model', name: 'Empty', parts: [] }),
      'models: a model is not written and read back as data');
    // 3D: every part has its meshes; exact 3D: one solid spec per part, none refused
    C.P = C.newPiece('columbarium'); Object.assign(C.P.model.params, { cap: 'serp', nx: 2, ny: 2 }); C.refresh(true);
    const keys = new Set(); C.T3.group.traverse(o => { if (o.isMesh && o.userData && o.userData.key) keys.add(String(o.userData.key).split('.')[0]); });
    check(parts().length > 10 && parts().every(p => keys.has(p.id)) && parts().find(p => p.id === 'cap').kind === 'upright', 'columbarium 3D: a part has no mesh: ' + parts().filter(p => !keys.has(p.id)).map(p => p.id).join());
    const O = require(path.join(ui, 'proof3d', 'occ-spec.js'));
    const why = parts().map(pt => O.partSpec(C.LAST.e, pt, { capEdge: () => null, lookForKey: () => 'polished' })).filter(r => !r.spec);
    check(!why.length, 'columbarium exact 3D: parts refused: ' + why.map(r => r.why).join());
  }
  // 5. a plain upright, base and sub-base give the same parts, faces, quote, drawing and 3D as main (main's files read with
  //    git show into a temp folder). Skipped where there is no git or no main (an installed copy).
  let tmp = null;
  try {
    const root = path.dirname(ui), show = p => cp.execFileSync('git', ['show', 'main:' + p], { cwd: root, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'], maxBuffer: 64 << 20 });
    const files = ['sb-nodekit.js', 'sb-data.js', 'sb-place.js', 'sb-flatten.js', 'sb-3d.js', 'sb-app.js'].map(f => ['ui/shapebuilder/' + f, show('ui/shapebuilder/' + f)]).concat([['ui/proof3d/p3-mesh.js', show('ui/proof3d/p3-mesh.js')]]);
    tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'sb-main-'));
    fs.mkdirSync(path.join(tmp, 'ui', 'shapebuilder', 'vendor'), { recursive: true }); fs.mkdirSync(path.join(tmp, 'ui', 'proof3d'), { recursive: true });
    files.forEach(([p, t]) => fs.writeFileSync(path.join(tmp, p), t));
    fs.copyFileSync(path.join(__dirname, 'vendor', 'three.min.js'), path.join(tmp, 'ui', 'shapebuilder', 'vendor', 'three.min.js'));
  } catch (e) { tmp = null; }
  if (tmp) {
    try {
      const kitMain = require(path.join(tmp, 'ui', 'shapebuilder', 'sb-nodekit.js'));
      const r4 = v => (typeof v === 'number' ? +v.toFixed(4) : v);
      const pts = a => (a || []).map(p => r4(p.x) + ',' + r4(p.y)).join(' ');
      const sig = (Kt) => {
        const B2 = Kt.C, out = [];
        (B2.LAST.all || []).forEach(a => out.push(['piece', a.uid, a.role, a.off.map(r4).join()].join('|'), ...a.parts.map(pt => [pt.id, pt.kind, ['length', 'width', 'height'].map(k => r4(pt.dims[k])).join('x'), pt.pos.map(r4).join(), pts(pt.front && pt.front.poly), pts(pt.prof && pt.prof.poly)].join('|'))));
        B2.facesSVGAll().facets.forEach(f => out.push(['face', f.key, r4(f.w), r4(f.h), f.ok, !!f.engraveOff, f.finish].join('|')));
        ((B2.LAST.qAll || B2.LAST.q).lines || []).forEach(l => out.push(['line', l.label, r4(l.qty), l.key || '', l.unit, l.part || ''].join('|')));
        out.push('drawn|' + JSON.stringify(B2.exportDesign(), (k, v) => (typeof v === 'number' ? r4(v) : v)));
        const T = Kt.THREE, box = new T.Box3(); let n = 0; const mk = [];
        B2.T3.group.traverse(o => { if (o.isMesh) { n++; const g = o.geometry, pa = g && g.attributes && g.attributes.position; mk.push((o.userData && o.userData.key) + ':' + (pa ? pa.count : 0)); } });
        box.setFromObject(B2.T3.group);
        out.push('3d|' + n + '|' + mk.join(',') + '|' + box.min.toArray().map(r4).join() + '|' + box.max.toArray().map(r4).join());
        return out;
      };
      const designs = [
        ['a tablet', (B2) => { B2.P = B2.newPiece('tablet'); }],
        ['a tablet on a base', (B2, SP) => { B2.P = B2.newPiece('tablet'); B2.refresh(true); SP.addPiece(B2.ROOT, 'base', B2.newPiece('base')); }],
        ['a tablet on a base on a sub-base, set back', (B2, SP) => { B2.P = B2.newPiece('tablet'); B2.refresh(true); SP.addPiece(B2.ROOT, 'base', B2.newPiece('base')); SP.addPiece(B2.ROOT, 'subbase', B2.newPiece('base')); B2.ROOT.place.setback = 2; }],
        // the dies' places typed as main spaces them (Move3D review: automatic dies with rock pitch ends now keep the rock's room)
        ['two dies and a slant on a base', (B2, SP) => { B2.P = B2.newPiece('tablet'); B2.refresh(true); SP.addPiece(B2.ROOT, 'base', B2.newPiece('base')); SP.addPiece(B2.ROOT, 'die', B2.newPiece('tablet')); SP.addPiece(B2.ROOT, 'die', B2.newPiece('slant'));
          const p0 = SP.placeAll(B2.ROOT); B2.ROOT.place.x = p0.main.x; B2.ROOT.stack.forEach(t => { if (t.role === 'die') t.place.x = p0[t.uid].x; }); }]
      ];
      for (const [label, make] of designs) {
        const got = [];
        for (const k of [kit, kitMain]) {
          const Kt = k.loadBuilder({ real: true });
          make(Kt.C, Kt.win.SBPlace); Kt.C.refresh(true);
          got.push(sig(Kt));
        }
        const a = got[0], b = got[1], i = a.findIndex((x, j) => x !== b[j]);
        check(a.length === b.length && i < 0, 'plain stones as on main: ' + label + ' differs' + (i >= 0 ? ': ' + String(a[i]).slice(0, 160) + ' / main: ' + String(b[i]).slice(0, 160) : ' in its number of parts, faces or lines'));
      }
    } catch (e) { check(false, 'plain stones as on main: ' + ((e && e.stack) || e)); }
    try { fs.rmSync(tmp, { recursive: true, force: true }); } catch (e) { /* a temp folder left behind does no harm */ }
  }
}

// ---- owner, 2026-12-10: models (columbarium, bench units): the four bench units and the Model Builder for every designer.
// Each built-in model builds at its defaults and at its smallest and largest settings, with every choice, with no part in
// another's room and no number that is not a number; in the builder every part is a real piece (unique face keys, priced
// like the piece it is, a quote with no NaN, one closed mesh on export); a model's mistakes (a sum that cannot be read, an
// anchor loop) are reported, never thrown; a model saved, encoded, read back and used again gives the same parts.
{
  const fs = require('fs'), ui = path.dirname(__dirname);
  const D = (() => { const w = { window: {} }; w.window = w; require('vm').runInNewContext(fs.readFileSync(path.join(__dirname, 'sb-data.js'), 'utf8'), w); return w.SB.dataShapes(); })();
  const MODELS = ['model:columbarium', 'model:bench', 'model:benchback', 'model:benchcrem', 'model:benchped'];
  const fine = v => typeof v === 'number' && isFinite(v);
  const over = (a, b) => ['x', 'y', 'z'].every((k, i) => { const s = i === 0 ? 'length' : i === 1 ? 'height' : 'width', lo = p => (i === 1 ? p.pos[1] : p.pos[i] - p.dims[s] / 2), hi = p => lo(p) + p.dims[s]; return Math.min(hi(a), hi(b)) - Math.max(lo(a), lo(b)) > 1e-6; });
  const clashOf = lay => { let c = null; lay.parts.forEach((a, i) => lay.parts.slice(i + 1).forEach(b => { if (!c && over(a, b)) c = a.id + ' / ' + b.id; })); return c; };
  // every setting at its smallest, at its largest, and every list setting at each of its choices (all their mixes)
  const settingsOf = m => {
    const nums = m.params.filter(p => !Array.isArray(p.choices)), lists = m.params.filter(p => Array.isArray(p.choices));
    let mixes = [{}]; lists.forEach(p => { const next = []; S.choicesOf(p).forEach(c => mixes.forEach(x => next.push(Object.assign({}, x, { [p.id]: c.id })))); mixes = next; });
    const out = [];
    mixes.forEach(x => { out.push(x); ['min', 'max'].forEach(k => { const o = Object.assign({}, x); nums.forEach(p => { o[p.id] = p[k]; }); out.push(o); }); });
    return out;
  };
  for (const id of MODELS) {
    const m = D.BUILTIN.find(t => t.id === id);
    check(!!m && m.kind === 'model' && Array.isArray(m.items) && m.items.length === 1 && Array.isArray(m.primary) && m.primary.length > 0, 'models: ' + id + ' is not a built-in model with its item type and faces to engrave');
    if (!m) continue;
    check(S.modelCheck(m).length === 0, 'models: ' + id + ' has mistakes: ' + JSON.stringify(S.modelCheck(m)));
    const all = settingsOf(m);
    let bad1 = null;
    for (const g of all) {
      let lay = null; try { lay = S.modelLayout(m, g); } catch (e) { bad1 = 'throws at ' + JSON.stringify(g) + ': ' + e.message; break; }
      const nan = lay.parts.find(p => !p.pos.every(fine) || !['length', 'width', 'height'].every(k => fine(p.dims[k]) && p.dims[k] > 0));
      const ids = lay.parts.map(p => p.id), clash = clashOf(lay);
      if (!lay.parts.length || nan || new Set(ids).size !== ids.length || !['length', 'width', 'height'].every(k => fine(lay.size[k]) && lay.size[k] > 0) || clash || lay.counts.some(c => !fine(c.n)) || lay.problems.length) {
        bad1 = JSON.stringify(g) + ': ' + (nan ? 'a size that is not a number in ' + nan.id : clash ? 'parts overlap: ' + clash : 'parts ' + ids.length + ', size ' + JSON.stringify(lay.size)); break;
      }
    }
    check(!bad1, 'models: ' + id + ' at its smallest, largest and every choice: ' + bad1);
  }
  // the bench units as built: what they are made of, where the seat is, what the settings change
  {
    const L = (id, g) => S.modelLayout(D.BUILTIN.find(t => t.id === id), g || {}), one = (lay, pid) => lay.parts.find(p => p.id === pid), near = (a, b) => Math.abs(a - b) < 1e-6;
    const b = L('model:bench'), seat = one(b, 'seat'), lg = one(b, 'legL');
    check(b.parts.map(p => p.id).join() === 'seat,legL,legR' && near(seat.pos[1], 14) && near(b.size.height, 18) && near(b.size.length, 48) && near(lg.pos[0] - lg.dims.length / 2, -24 + 6) && near(lg.dims.width, 14),
      'bench on two legs: not a 48" seat 18" high on two legs set in 6": ' + JSON.stringify(b.parts.map(p => [p.id, p.pos, p.dims])));
    check(near(one(L('model:bench', { legD: 30, seatD: 12 }), 'legL').dims.width, 12), 'bench on two legs: a leg deeper than the seat');
    check(JSON.stringify(one(L('model:bench', { edge: 'pencil' }), 'seat').edges['front~top']) === JSON.stringify({ type: 'edge:pencil', size: '0.5', finish: 'polished' }) && !Object.keys(seat.edges).length, 'bench: the seat edge is not on its front top edge');
    const bk = L('model:benchback'), bl = L('model:benchback', { backOn: 'legs' }), back = one(bk, 'back'), back2 = one(bl, 'back');
    check(near(back.pos[1], 18) && near(back.pos[2] - back.dims.width / 2, one(bk, 'seat').pos[2] - 8) && near(bk.size.height, 34) && bk.parts.length === 4,
      'bench with a back: the back does not stand on the back of the seat');
    check(bl.parts.length === 6 && near(back2.pos[1], 14) && near(back2.dims.height, 20) && near(back2.pos[2] + back2.dims.width / 2, one(bl, 'seat').pos[2] - 8) && near(one(bl, 'blegL').pos[1], 0) && near(one(bl, 'blegL').pos[0], one(bl, 'legL').pos[0]),
      'bench with a back on its own legs: ' + JSON.stringify(bl.parts.map(p => [p.id, p.pos, p.dims])));
    const cr = L('model:benchcrem'), ce = L('model:benchcrem', { door: 'end', hollow: 'right' });
    check(cr.parts.length === 11 && cr.counts.map(c => c.n).join() === '2,2' && one(cr, 'ldoor') && near(one(cr, 'seat').pos[1], 14) && near(one(cr, 'ldoor').pos[2] + 1, 8) && one(cr, 'ldoor').role === 'door',
      'cremation bench: not two urn compartments with a niche door on the front: ' + cr.parts.map(p => p.id).join());
    check(ce.parts.length === 7 && one(ce, 'lleg') && one(ce, 'redoor') && !one(ce, 'rdoor') && ce.counts.map(c => c.n).join() === '1,1' && near(one(ce, 'redoor').pos[0] + 1, ce.size.length / 2 - 2),
      'cremation bench: one compartment with its door on the end: ' + ce.parts.map(p => p.id).join());
    const big = L('model:benchcrem', { urnW: 20, urnD: 16, urnH: 18, wall: 3 }), cf = one(big, 'lfloor'), cb = one(big, 'lback'), ci = one(big, 'linner');
    check(near(cf.dims.length, 26) && near(cf.dims.width, 22) && near(cb.dims.height, 18) && near(ci.dims.width, 16) && near(one(big, 'seat').pos[1], 21), 'cremation bench: the urn space is not the room inside the compartment');
    const pt = L('model:benchped'), pb = L('model:benchped', { seatAt: 'between', pedH: 24, drop: 6 });
    check(near(pt.size.length, 48) && near(one(pt, 'seat').pos[1], 14) && near(one(pt, 'pedR').pos[1], 0) && near(one(pt, 'pedR').pos[0] + 5, 24),
      'bench with end pedestals: the seat is not on top of the pedestals');
    check(near(pb.size.length, 68) && near(one(pb, 'seat').pos[1] + 4, 18) && near(one(pb, 'pedR').pos[1], 0) && near(one(pb, 'pedL').pos[0] + 5, -24) && near(pb.size.height, 24) && !pt.shown.drop && pb.shown.drop,
      'bench with end pedestals: the seat is not set between them, 6" below their tops: ' + JSON.stringify(pb.parts.map(p => [p.id, p.pos])));
  }
  // a model's mistakes are reported in plain words, never thrown: a sum that cannot be read, a name that is nothing, an
  // anchor loop, a size loop, a part set against a part that is not there
  const BAD = { id: 'c:bad', kind: 'model', name: 'Bad', params: [{ id: 'w', name: 'Width', def: 10, min: 1, max: 20 }],
    parts: [{ id: 'a', name: 'Slab A', item: 'base', dims: { length: 'w*', width: 'w', height: 'nothing' }, anchor: { to: 'b', face: 'top' } },
      { id: 'b', name: 'Slab B', item: 'base', dims: { length: 'w', width: 'c.length', height: 2 }, anchor: { to: 'a', face: 'side' } },
      { id: 'c', name: 'Slab C', item: 'base', dims: { length: 'b.width', width: 4, height: 2 }, anchor: { to: 'gone' } }] };
  {
    let probs = null, lay = null, err = '';
    try { probs = S.modelCheck(BAD); lay = S.modelLayout(BAD, {}); } catch (e) { err = e.message; }
    const said = re => !!probs && probs.some(x => re.test(x.where + ': ' + x.text));
    check(!err && lay && Array.isArray(lay.problems) && lay.problems.length === probs.length, 'model mistakes: modelLayout throws or does not report them: ' + err);
    check(said(/Slab A.*Length: "w\*" is not a sum that can be read/) && said(/Slab A.*Height: "nothing" is not a setting/) && said(/Anchor loop: Slab [AB] → Slab [AB] → Slab [AB]/) && said(/Size loop: Slab [BC] → Slab [BC]/)
      && said(/Slab C.*"gone", which is not a part/) && said(/Slab B.*"side" is not a face/), 'model mistakes are not all reported: ' + JSON.stringify(probs));
    check(S.modelCheck(null).length === 1 && S.modelCheck({ parts: [{ id: '1x' }, { id: 'ok', dims: {} }] }).some(x => /cannot be used in a sum/.test(x.text)) && S.modelCheck({ params: [{ id: 'k', choices: [], def: 'x' }], parts: [{ id: 'p', dims: { length: 1, width: 1, height: 1 } }] }).some(x => /no choices/.test(x.text)),
      'model mistakes: ids, empty lists and no model at all');
    check(S.modelCheck({ params: [{ id: 'n', def: 50, min: 1, max: 12 }], vars: [{ id: 'u', rule: 'v*2' }, { id: 'v', rule: 'n' }], parts: [{ id: 'p', dims: { length: 'u', width: 1, height: 1 } }] }).map(x => x.text).join('|').match(/outside 1 to 12|used before it is worked out/g).length === 2,
      'model mistakes: a default outside its limits, a value used before it is worked out');
  }
  // in the builder (real three.js): each bench as a piece
  let K = null; try { K = kit.loadBuilder({ real: true, pictures: true }); } catch (e) { check(false, 'bench units: the builder did not load with three.js: ' + e.message); }
  const C = K && K.C;
  if (C && C.LAST && C.T3 && C.T3.ok) {
    const T = K.THREE, X = require(path.join(ui, 'proof3d', 'p3-export.js'));
    /* owner, 2026-12-10 (review): each part of a model is a stone of its own in the export, as a die on a base is: the faces
       where parts touch are left out of the AR file (p3-mesh dropHidden), and with them kept every part is one closed solid */
    const exported = () => { const root = new T.Group(); root.add(C.T3.group); const c = X.collect(root, T), sc = X.finish(c.parts, c.textures.map(() => ({ mime: 'image/jpeg', bytes: new Uint8Array([0xff, 0xd8, 0xff]) })));
      const by = new Map(); c.parts.filter(p => p.kind === 'stone').forEach(p => { const k = p.piece == null ? 'auto' : p.piece; if (!by.has(k)) by.set(k, { name: p.pieceName, parts: [] }); by.get(k).parts.push({ pos: p.pos, nrm: p.nrm, uv: null, idx: p.idx, mat: 0, rock: p.rock, smooth: p.smooth, exact: p.exact }); });
      sc.kept = K.win.P3Mesh.clean([...by.values()], { keepHidden: true }).map(M => K.win.P3Mesh.stats(M)); return sc; };
    const solid = s => s.closed === true && s.open === 0 && s.nonManifold === 0 && s.inward === 0 && s.zero === 0 && s.tJunctions === 0;
    const sound = (sc, n) => X.problems(sc.report) === null && sc.report.stones.length === n && sc.report.stones.every(s => s.nonManifold === 0 && s.inward === 0 && s.zero === 0 && s.tJunctions === 0) && sc.kept.length === n && sc.kept.every(solid);
    const ITEM = { seat: 'benchTop', leg: 'benchLegs', pedestal: 'benchPed', back: 'tablet', wall: 'tablet', door: 'tablet', floor: 'base' };
    check(C.itemOf('bench').family === 'assembly' && C.newPiece('bench').model.type === 'model:bench', 'bench units: no Bench item type built from the bench model');
    for (const id of MODELS.slice(1)) {
      const m = D.BUILTIN.find(t => t.id === id);
      // every choice at the standard sizes, and the smallest and largest sizes with the first choices
      const mixes = settingsOf(m), plain = mixes.filter((x, i) => i % 3 === 0);
      for (const g of [{ edge: 'round' }].concat(plain.slice(0, 8), mixes.slice(1, 3))) {
        const what = id + ' ' + JSON.stringify(g);
        C.P = C.newPiece('bench'); C.P.model = { type: id, params: Object.assign({}, g) }; let err = '';
        try { C.refresh(true); } catch (e) { err = e.message; }
        check(!err, what + ': ' + err); if (err) continue;
        const parts = C.LAST.parts, lay = S.modelLayout(m, g), q = C.LAST.q;
        check(parts.length === lay.parts.length && parts.every(p => p.priceItem && p.calc && ITEM[p.role] === p.priceItem.id), what + ': the parts are not priced like the pieces they are: ' + parts.map(p => p.id + ':' + (p.priceItem && p.priceItem.id)).join());
        const fac = C.facesSVGAll().facets, keys = fac.map(f => f.key);
        check(fac.length >= parts.length * 6 && new Set(keys).size === keys.length && parts.every(p => keys.includes(p.id + '.front') && keys.includes(p.id + '.top')), what + ': face keys are missing or not unique');
        const on = fac.filter(f => !f.engraveOff).map(f => f.key), want = m.primary;
        check(on.length > 0 && on.every(k => { const f = fac.find(x => x.key === k), face = k.slice(k.indexOf('.') + 1); return want.includes(k) || (!!f.tid && want.includes(f.tid + '.' + face)); }), what + ': the faces checked to engrave are not the model\'s: ' + on.join());
        const nan = q.lines.find(l => !fine(+l.qty) || Object.keys(l).some(k => typeof l[k] === 'number' && !isFinite(l[k])));
        check(q.lines.length >= parts.length && !nan && (q.total == null || fine(+q.total)), what + ': the quote has a line that is not a number: ' + JSON.stringify(nan));
        if (g.edge === 'round') check(q.lines.some(l => /^Seat, Front \/ Top Edge: Round-Over 1"/.test(l.label)), what + ': the seat edge is not on the quote: ' + q.lines.map(l => l.label).join(' | '));
        const meshKeys = new Set(); C.T3.group.traverse(o => { if (o.isMesh && o.userData && o.userData.key) meshKeys.add(String(o.userData.key).split('.')[0]); });
        check(parts.every(p => meshKeys.has(p.id)), what + ': a part has no 3D mesh');
        const sc = exported();
        check(sound(sc, parts.length), what + ': does not export one sound stone a part, each closed with the faces where parts touch: ' + JSON.stringify(sc.report.stones.concat(sc.kept).filter(s => !solid(s))).slice(0, 600));
      }
    }
    // the Model Builder: Copy and edit a built-in shows it on the stone as it is drawn; Cancel puts the stone back
    C.P = C.newPiece('tablet'); C.refresh(true); const tablet = C.P;
    C.openModelEditor({ typeId: 'model:benchback', asCopy: true, back: 'library' }); C.refresh(true);
    const M = C.MED;
    check(M.open && M.draft && M.draft.name === 'Bench With a Back Copy' && C.P !== tablet && C.P.model.type === '__model' && C.LAST.parts.length === 4 && C.P.itemType === 'bench',
      'Model Builder: Copy and edit does not show the model on the stone: ' + JSON.stringify([M.open, C.P.model, C.LAST.parts.length]));
    let formOk = true; try { C.modelEditor({ append() {} }); C.modelLibrary({ append() {} }, false); C.modelLibrary({ append() {} }, true); } catch (e) { formOk = e.message; }
    check(formOk === true, 'Model Builder: the form or the Models tab throws: ' + formOk);
    // a typed change shows at once; a mistake is listed, not thrown, and blocks Use on This Piece
    M.draft.parts.find(p => p.id === 'back').dims.height = 'backH+backOn*seatT+2'; C.refresh(true);
    check(Math.abs(C.LAST.parts.find(p => p.id === 'back').dims.height - 18) < 1e-6, 'Model Builder: a typed sum does not show on the stone');
    M.draft.parts.find(p => p.id === 'seat').anchor = { to: 'back', face: 'bottom' }; M.draft.parts.find(p => p.id === 'legL').dims.width = 'ld+'; let thrown = '';
    try { C.refresh(true); C.modelEditor({ append() {} }); C.useModelHere(); } catch (e) { thrown = e.message; }
    check(!thrown && M.open && /Put right/.test(M.msg) && S.modelCheck(M.draft).some(x => /Anchor loop/.test(x.text)) && S.modelCheck(M.draft).some(x => /"ld\+" is not a sum/.test(x.text)), 'Model Builder: an anchor loop or a bad sum is not reported: ' + thrown + ' ' + M.msg);
    C.closeModelEditor(false); C.refresh(true);
    check(!M.open && C.P === tablet && C.LAST.parts.length === 1, 'Model Builder: Cancel does not put the stone back');
    // Use on This Piece: the model is the stone's own (a job type) and travels with it; Save, read back and use again
    C.openModelEditor({ typeId: 'model:benchcrem', asCopy: true }); C.refresh(true);
    M.draft.name = 'Two Urn Bench'; M.draft.params.find(p => p.id === 'urnH').def = 14; C.P.model.params.urnH = 14; C.P.model.params.door = 'end'; C.refresh(true);
    const before = JSON.stringify(C.LAST.parts.map(p => [p.id, p.dims, p.pos]));
    C.useModelHere(); C.refresh(true);
    const jid = C.P.model.type, sig = () => JSON.stringify(C.LAST.parts.map(p => [p.id, p.dims, p.pos]));
    check(!M.open && /^job:model/.test(jid) && C.jobTypes[jid] && C.jobTypes[jid].name === 'Two Urn Bench' && sig() === before && C.P.model.params.door === 'end' && C.P.model.params.urnH === 14,
      'Model Builder: Use on This Piece does not put the model on the piece as drawn: ' + jid);
    const saved = JSON.parse(JSON.stringify(C.ROOT)), types = C.usedTypes();
    check(types.some(t => t.id === jid && t.kind === 'model' && t.parts.length === 17 && t.primary.length === 5), 'Model Builder: the model does not travel with the stone');
    C.loadAsset({ itemType: 'bench', piece: saved, types: JSON.parse(JSON.stringify(types)) }); C.refresh(true);
    check(sig() === before, 'Model Builder: the stone is not the same after Save and Load');
    // saved in the shop library (encoded as storeSet keeps it), read back by every PC and used again: the same parts
    const enc = JSON.parse(JSON.stringify(C.encodeType(Object.assign({}, C.jobTypes[jid], { ver: 1, lineage: '' }))));
    C.S.types.push(Object.assign({ id: 'twourn' }, enc));
    const back2 = C.typeOf('c:twourn', 'model');
    check(!!back2 && back2.kind === 'model' && back2.name === 'Two Urn Bench' && JSON.stringify(back2.parts) === JSON.stringify(C.jobTypes[jid].parts) && JSON.stringify(back2.primary) === JSON.stringify(C.jobTypes[jid].primary),
      'Model Builder: a model saved in the library is not read back as it was');
    C.useModel(back2); C.P.model.params = { door: 'end' }; C.refresh(true);
    check(C.P.model.type === 'c:twourn' && sig() === before, 'Model Builder: a saved model used again does not give the same parts');
    check(C.decodeType(Object.assign({ id: 'again' }, JSON.parse(JSON.stringify(C.encodeType(back2))))).parts.length === 17, 'Model Builder: encode and decode again lose parts');
    // Edit of a shop model opens it for Update; a bad model of the shop's still builds what it can and says what is wrong
    C.openModelEditor({ typeId: 'c:twourn' });
    check(M.open && M.typeId === 'c:twourn' && M.draft.name === 'Two Urn Bench', 'Model Builder: Edit of a shop model does not open it for Update');
    C.closeModelEditor(false);
    C.jobTypes['job:bad'] = Object.assign({}, BAD, { id: 'job:bad' }); C.P = C.newPiece('bench'); C.P.model = { type: 'job:bad', params: {} }; let e2 = '';
    try { C.refresh(true); C.modelSection(); } catch (e) { e2 = e.message; }
    check(!e2 && C.LAST.parts.length >= 1, 'a model with mistakes throws in the builder: ' + e2);
  }
}

// ---- owner, 2026-12-10: models (columbarium, bench units), after review. Random settings within every limit (not only all
// smallest or all largest): each columbarium door covers its niche, double leaves meet, bench legs and pedestals stand on the
// ground, pedestals never overlap. Ids that are names of plain objects (valueOf, constructor) are ids like any other; a part
// set against a copy that is not built is left out and said; a model that is not found is not swapped for another one; a
// model part is priced, asked, drawn and exported like the piece it is; the Model Builder blocks CorelDRAW while it is open.
{
  const fs = require('fs'), ui = path.dirname(__dirname), vm = require('vm');
  const D = (() => { const w = { window: {} }; w.window = w; vm.runInNewContext(fs.readFileSync(path.join(__dirname, 'sb-data.js'), 'utf8'), w); return w.SB.dataShapes(); })();
  const M = id => D.BUILTIN.find(t => t.id === id), near = (a, b) => Math.abs(a - b) < 1e-6, one = (lay, id) => lay.parts.find(p => p.id === id);
  const fine = v => typeof v === 'number' && isFinite(v);
  const box = p => ({ x0: p.pos[0] - p.dims.length / 2, x1: p.pos[0] + p.dims.length / 2, y0: p.pos[1], y1: p.pos[1] + p.dims.height, z0: p.pos[2] - p.dims.width / 2, z1: p.pos[2] + p.dims.width / 2 });
  const over = (a, b) => { const A = box(a), B = box(b); return Math.min(A.x1, B.x1) - Math.max(A.x0, B.x0) > 1e-6 && Math.min(A.y1, B.y1) - Math.max(A.y0, B.y0) > 1e-6 && Math.min(A.z1, B.z1) - Math.max(A.z0, B.z0) > 1e-6; };
  // a steady list of random numbers (the same every run)
  let seed = 20261210; const rnd = () => { seed = (seed * 1103515245 + 12345) % 2147483648; return seed / 2147483648; };
  const pick = p => { const ch = S.choicesOf(p); if (ch.length) return ch[Math.floor(rnd() * ch.length)].id; const st = p.step || 0.25; return +(p.min + Math.round(rnd() * (p.max - p.min) / st) * st).toFixed(4); };
  // every niche opening (between the side walls or dividers and the shelves, at the front of the walls) is covered by doors
  const uncovered = lay => {
    const cols = lay.parts.filter(p => p.tid === 'lwall' || p.tid === 'rwall' || p.tid === 'divider').map(box), rows = lay.parts.filter(p => p.tid === 'shelf').map(box), doors = lay.parts.filter(p => p.role === 'door').map(box);
    const xs = [...new Set(cols.map(b => b.x0).concat(cols.map(b => b.x1)).map(v => +v.toFixed(6)))].sort((a, b) => a - b), ys = [...new Set(rows.map(b => b.y0).concat(rows.map(b => b.y1)).map(v => +v.toFixed(6)))].sort((a, b) => a - b);
    const front = Math.max(...cols.map(b => b.z1));
    for (let i = 1; i + 1 < xs.length; i += 2) for (let k = 1; k + 1 < ys.length; k += 2) {
      const ox0 = xs[i], ox1 = xs[i + 1], oy0 = ys[k], oy1 = ys[k + 1]; if (ox1 - ox0 < 1e-6 || oy1 - oy0 < 1e-6) continue;
      for (let a = 0; a <= 8; a++) for (let b = 0; b <= 8; b++) {
        const x = ox0 + (ox1 - ox0) * a / 8, y = oy0 + (oy1 - oy0) * b / 8;
        if (!doors.some(d => d.x0 <= x + 1e-6 && x - 1e-6 <= d.x1 && d.y0 <= y + 1e-6 && y - 1e-6 <= d.y1 && near(d.z0, front))) return `the niche ${ox0}..${ox1} x ${oy0}..${oy1} is open at (${x}, ${y})`;
      }
    }
    return null;
  };
  for (const id of ['model:columbarium', 'model:bench', 'model:benchback', 'model:benchcrem', 'model:benchped']) {
    const m = M(id); let bad = null;
    for (let n = 0; n < (id === 'model:columbarium' ? 250 : 600) && !bad; n++) {
      const g = {}; m.params.forEach(p => { g[p.id] = pick(p); });
      if (id === 'model:columbarium') { g.nx = Math.min(g.nx, 6); g.ny = Math.min(g.ny, 5); }
      const lay = S.modelLayout(m, g), at = JSON.stringify(g) + ': ';
      const nan = lay.parts.find(p => !p.pos.every(fine) || !['length', 'width', 'height'].every(k => fine(p.dims[k]) && p.dims[k] > 0));
      let clash = null; lay.parts.forEach((a, i) => lay.parts.slice(i + 1).forEach(b => { if (!clash && over(a, b)) clash = a.id + ' / ' + b.id; }));
      if (nan) bad = at + 'a size that is not a number in ' + nan.id;
      else if (clash) bad = at + 'parts overlap: ' + clash;
      else if (lay.problems.length || lay.notes.length) bad = at + JSON.stringify(lay.problems.concat(lay.notes));
      else if (id === 'model:columbarium') {
        const u = uncovered(lay), want = g.nx * g.ny * (g.doors === 'double' ? 2 : 1);
        if (u) bad = at + u; else if (lay.counts[1].n !== want) bad = at + lay.counts[1].n + ' doors, not ' + want;
      } else {
        const up = lay.parts.find(p => ['leg', 'pedestal', 'floor'].indexOf(p.role) >= 0 && !near(p.pos[1], 0) && p.id[0] !== 'b');
        const bleg = lay.parts.find(p => /^bleg/.test(p.id) && !near(p.pos[1], 0));
        if (up || bleg) bad = at + (up || bleg).id + ' does not stand on the ground: ' + JSON.stringify((up || bleg).pos);
        else if (!near(Math.min(...lay.parts.map(p => p.pos[1])), 0)) bad = at + 'nothing stands on the ground';
      }
    }
    check(!bad, 'models after review: ' + id + ' at random settings: ' + bad);
  }
  // the reviewers' cases, each by name
  {
    const COL = M('model:columbarium'), PED = M('model:benchped');
    const c1 = S.modelLayout(COL, { nx: 1, ny: 1, wall: 1, reveal: 2 }), d1 = one(c1, 'door1');
    check(near(d1.dims.length, 12) && near(d1.dims.height, 12) && !uncovered(c1), 'columbarium: a reveal more than the wall leaves the niche open: ' + JSON.stringify(d1));
    const c2 = S.modelLayout(COL, { nw: 6, wall: 1, reveal: 4, doors: 'double' });
    check(c2.counts[1].n === 32 && c2.parts.filter(p => p.role === 'door').every(p => near(p.dims.length, 3)) && !uncovered(c2), 'columbarium: double doors with a big reveal are dropped: ' + c2.counts[1].n);
    const c3 = S.modelLayout(COL, { nx: 1, ny: 1, doors: 'double' }), l = one(c3, 'door1'), r = one(c3, 'doorR1');
    check(near(l.pos[0] + l.dims.length / 2, 0) && near(r.pos[0] - r.dims.length / 2, 0) && !uncovered(c3), 'columbarium: a slot is left between the two leaves of a niche');
    const p1 = S.modelLayout(PED, { seatAt: 'between', drop: 12 });
    check(near(one(p1, 'pedL').pos[1], 0) && near(one(p1, 'pedR').pos[1], 0) && near(one(p1, 'seat').pos[1], 0), 'bench with end pedestals: a big drop lifts the pedestals: ' + JSON.stringify(p1.parts.map(p => [p.id, p.pos])));
    const p2 = S.modelLayout(PED, { seatL: 24, pedW: 24 }), p3 = S.modelLayout(PED, { seatL: 42.25, pedW: 23.25, pedH: 46, seatD: 25.75, seatT: 2.25 });
    check(!over(one(p2, 'pedL'), one(p2, 'pedR')) && !over(one(p3, 'pedL'), one(p3, 'pedR')) && near(one(p2, 'seat').dims.length, 50), 'bench with end pedestals: the pedestals overlap under a short seat');
  }
  // ids that are names every plain object has: nothing is dropped, nothing is NaN, nothing throws
  {
    const a = S.modelLayout({ params: [], parts: [{ id: 'valueOf', dims: { length: 10, width: 10, height: 10 } }] }, {});
    const b = S.modelLayout({ params: [{ id: 'w', def: 10 }], parts: [{ id: 'a', dims: { length: 10, width: 10, height: 10 }, anchor: { to: 'toString', face: 'top' } }] }, {});
    const c = S.modelLayout({ params: [{ id: 'w', def: 10 }], parts: [{ id: 'constructor', dims: { length: 10, width: 10, height: 10 } }, { id: 'b', dims: { length: 5, width: 5, height: 5 }, anchor: { to: 'constructor', face: 'top' } }] }, {});
    const d = S.modelLayout({ params: [{ id: 'constructor', def: 'a', choices: [['a', 'A'], ['b', 'B']] }], parts: [{ id: 'p', when: { eq: ['constructor', 'a'] }, dims: { length: 'hasOwnProperty+3', width: 10, height: 10 } }] }, {});
    check(a.parts.length === 1 && a.parts[0].id === 'valueOf' && !a.problems.length, 'models: a part named valueOf is dropped');
    check(b.parts[0].pos.every(fine) && b.problems.some(x => /"toString", which is not a part/.test(x.text)), 'models: a part set against "toString" is NaN or not reported');
    check(c.parts.length === 2 && near(one(c, 'b').pos[1], 10) && !c.problems.length, 'models: a part named constructor breaks the check: ' + JSON.stringify(c.problems));
    check(d.parts.length === 1 && d.problems.some(x => /"hasOwnProperty" is not a setting/.test(x.text)), 'models: a choice named constructor is not read, or hasOwnProperty is a name: ' + JSON.stringify([d.parts.length, d.problems]));
  }
  // a part set against a copy that is not built at these settings is left out and the layout says so (not put at the middle)
  {
    const m2 = JSON.parse(JSON.stringify(M('model:columbarium'))); m2.parts.push({ id: 'vase', name: 'Vase', item: 'vase', dims: { length: 4, width: 4, height: 6 }, anchor: { to: 'door16', face: 'front' } });
    const at4 = S.modelLayout(m2, {}), at2 = S.modelLayout(m2, { nx: 2, ny: 2 });
    check(JSON.stringify(one(at4, 'vase').pos) === JSON.stringify([21, 7.5, 10.125]) && !at4.notes.length && !one(at2, 'vase') && at2.notes.some(x => /Vase.*"door16", which is not built/.test(x.where + x.text)), 'models: a part set against a copy that is gone: ' + JSON.stringify(at2.notes));
    const z = S.modelLayout({ params: [{ id: 'L', name: 'Length', def: 0, min: 0, max: 120 }], parts: [{ id: 'slab', name: 'Slab', item: 'base', dims: { length: 'L', width: 16, height: 4 } }] }, {});
    check(!z.parts.length && z.notes.some(x => /builds no parts/.test(x.text)), 'models: a model that builds no parts does not say so');
  }
  // in the builder
  let K = null; try { K = kit.loadBuilder({ real: true, pictures: true }); } catch (e) { check(false, 'models after review: the builder did not load: ' + e.message); }
  const C = K && K.C;
  if (C && C.LAST && C.T3 && C.T3.ok) {
    const T = K.THREE, X = require(path.join(ui, 'proof3d', 'p3-export.js'));
    // a model that is not found: the piece keeps its own settings and size, is not priced, and cannot go to CorelDRAW
    C.S.types.push(Object.assign({ id: 'mine' }, C.encodeType(Object.assign({}, C.typeOf('model:bench', 'model'), { name: 'Mine' }))));
    C.P = C.newPiece('bench'); C.P.model = { type: 'c:mine', params: { edge: 'round', seatL: 60 } }; C.refresh(true);
    const keep = JSON.stringify([C.P.model, C.P.dims]);
    check(C.modelOfPiece(C.P).t.name === 'Mine' && C.LAST.parts.length === 3 && !C.modelRefusal(), 'models: a shop model is not used');
    C.S.types.pop(); C.refresh(true);
    check(C.modelOfPiece(C.P) === null && JSON.stringify([C.P.model, C.P.dims]) === keep && C.LAST.parts.length === 1 && C.LAST.parts[0].ghost && !C.LAST.q.lines.length && /not in the library on this PC/.test(C.modelRefusal()),
      'models: a model that is not found becomes another one, or is priced: ' + JSON.stringify([C.P.model, C.LAST.q.lines.length, C.modelRefusal()]));
    // a model that builds no parts: not priced, not placed
    C.jobTypes['job:z'] = Object.assign(C.decodeType({ id: 'z', kind: 'model', name: 'Zero', params: [{ id: 'L', name: 'Length', def: 0, min: 0, max: 120 }], parts: [{ id: 'slab', name: 'Slab', item: 'base', dims: { length: 'L', width: 16, height: 4 } }] }), { id: 'job:z' });
    C.P = C.newPiece('bench'); C.P.model = { type: 'job:z', params: {} }; C.refresh(true);
    check(C.LAST.q.lines.every(l => fine(+l.qty)) && !C.LAST.q.lines.some(l => l.kind === 'granite') && /Zero builds no parts/.test(C.modelRefusal()), 'models: a model that builds no parts is quoted or placed: ' + JSON.stringify(C.LAST.q.lines));
    C.jobTypes['job:v'] = Object.assign(C.decodeType({ id: 'v', kind: 'model', name: 'V', parts: [{ id: 'valueOf', item: 'base', dims: { length: 40, width: 16, height: 4 } }] }), { id: 'job:v' });
    C.P = C.newPiece('bench'); C.P.model = { type: 'job:v', params: {} }; C.refresh(true);
    check(C.LAST.parts.length === 1 && C.LAST.parts[0].id === 'valueOf' && C.LAST.q.lines.every(l => fine(+l.qty)) && near(C.P.dims.length, 40), 'models: a part named valueOf gives a NaN quote');
    // the add-on's item types and roles: a leg or pedestal goes on the quote as a Tablet (priced as one), and the bench stands beside
    const corel = fs.readFileSync(path.join(__dirname, 'sb-corel.js'), 'utf8'), cut = (a, b) => corel.slice(corel.indexOf(a), corel.indexOf(b));
    const qi = vm.runInNewContext('(function(C){const rootP=()=>C.P;' + cut('  const DC_ITEM', '  const ST = {') + cut('  function itemInfo(it)', '  const graniteInfo') + cut('  function partItemInfo(it)', '    return itemInfo(it);\n  }') + 'return itemInfo(it);}return {itemInfo,partItemInfo};})')(C);
    check(qi.partItemInfo(C.itemOf('benchLegs')).deepcarve.name === 'Tablet' && qi.partItemInfo(C.itemOf('benchPed')).deepcarve.name === 'Tablet' && qi.partItemInfo(C.itemOf('benchTop')).deepcarve.name === 'Bench Top' && qi.itemInfo(C.itemOf('benchLegs')).deepcarve === null
      && /p\.own \? partItemInfo\(p\.item\)/.test(corel), 'models: a bench leg or pedestal has no DeepCarve item type on the quote');
    for (const [id, want] of [['model:bench', 'bench-top,bench-leg'], ['model:benchped', 'pedestal,bench-top'], ['model:benchcrem', 'bench-top,base,wall,door']]) {
      C.P = C.newPiece('bench'); C.P.model = { type: id, params: {} }; C.refresh(true);
      const roles = [...new Set(C.exportDesign().parts.map(p => p.role))].join();
      check(roles === want, 'models: ' + id + ' is drawn with the roles ' + roles + ', not ' + want);
    }
    // a side wall priced as a tablet turned a quarter round: its big outside face is asked as the tablet's front; a serp cap's top
    C.P = C.newPiece('columbarium'); C.P.model.params = { cap: 'serp', nx: 2, ny: 2 }; C.P.faces['lwall.left'] = { finish: 'rock', billing: 'finishing' }; C.P.faces['lwall.front'] = { finish: 'rock', billing: 'finishing' }; C.refresh(true);
    const ex = C.exportAll(), lwq = ex.asks.lwall.finishing;
    check(JSON.stringify(ex.parts.find(p => p.id === 'lwall').dims) === JSON.stringify({ length: 17, width: 2, height: 58 - 28 }) && lwq.some(f => f.key === 'lwall.left' && f.face === 'front') && lwq.some(f => f.key === 'lwall.front' && f.face === 'right')
      && ex.asks.door1.finishing.every(f => f.face === f.key.split('.')[1]) && ex.asks.cap.shape.top === 'top:serp' && ex.asks.door1.shape.top === 'top:flat', 'models: a turned wall or a cap is asked by the wrong face or top: ' + JSON.stringify([lwq.map(f => f.key + '>' + f.face), ex.asks.cap.shape]));
    // Export 3D: one stone a part, each sound; with the faces where they touch kept, each closed (the columbarium too)
    const exported = () => { const root = new T.Group(); root.add(C.T3.group); const c = X.collect(root, T), sc = X.finish(c.parts, c.textures.map(() => ({ mime: 'image/jpeg', bytes: new Uint8Array([0xff, 0xd8, 0xff]) })));
      const by = new Map(); c.parts.filter(p => p.kind === 'stone').forEach(p => { const k = p.piece == null ? 'auto' : p.piece; if (!by.has(k)) by.set(k, { name: p.pieceName, parts: [] }); by.get(k).parts.push({ pos: p.pos, nrm: p.nrm, uv: null, idx: p.idx, mat: 0, rock: p.rock, smooth: p.smooth, exact: p.exact }); });
      sc.kept = K.win.P3Mesh.clean([...by.values()], { keepHidden: true }).map(Q => K.win.P3Mesh.stats(Q)); return sc; };
    const solid = s => s.closed === true && s.open === 0 && s.nonManifold === 0 && s.inward === 0 && s.zero === 0 && s.tJunctions === 0;
    for (const g of [{}, { nx: 2, ny: 3, cap: 'gable', doors: 'double' }]) {
      C.P = C.newPiece('columbarium'); C.P.model.params = g; C.refresh(true); const t0 = Date.now(), sc = exported(), n = C.LAST.parts.length;
      check(X.problems(sc.report) === null && sc.report.stones.length === n && sc.report.stones.every(s => s.nonManifold === 0 && s.inward === 0 && s.zero === 0) && sc.kept.length === n && sc.kept.every(solid) && Date.now() - t0 < 15000,
        'models: the columbarium ' + JSON.stringify(g) + ' does not export one sound stone a part: ' + JSON.stringify(sc.kept.filter(s => !solid(s))).slice(0, 400));
    }
    { const P = C.newPiece('tablet'); P.faces['main.front'] = { finish: 'polished', billing: 'finishing' }; C.P = P; C.refresh(true); const sc = exported(); check(sc.report.stones.length === 1 && solid(sc.report.stones[0]), 'models: a plain tablet no longer exports as one closed stone'); }
    // (merge, 2026-12-10) a model's parts with the borders branch's edges: a finish per segment on a bevelled cap (Bevels
    // on its ends from the model), on a bench seat with Bevels on its ends, and on a base the same way, export one sound
    // stone a part (the segments of one edge are one piece round the end edges: sb-3d.js capRing), with no "not quite
    // closed" note, the segment its own surface; a part run on a serp cap (an upright part) is built where it runs and
    // exports closed; a segment of a turned wall is asked by the face the add-on knows (the tablet's front is its left)
    {
      const og = { type: 'edge:ogee', size: '2', finish: 'polished', segs: { 2: 'steeled' } }, bev = { type: 'edge:bevel', size: '1', finish: 'polished' };
      for (const [label, set, sk] of [
        ['a bevelled cap, a 2" Ogee on its front in two finishes', () => { C.P = C.newPiece('columbarium'); C.P.model.params = { nx: 1, ny: 1, cap: 'bevel' }; C.P.edges = { 'cap.front~top': og }; }, 'cap.e_front~top#2'],
        ['a bench seat, a 2" Ogee on its front in two finishes, Bevels on its ends', () => { C.P = C.newPiece('bench'); C.P.model = { type: 'model:bench', params: {} }; C.P.edges = { 'seat.front~top': og, 'seat.top~left': bev, 'seat.top~right': bev }; }, 'seat.e_front~top#2'],
        ['a base, a 2" Ogee on its front in two finishes, Bevels on its ends', () => { C.P = C.newPiece('base'); C.P.edges = { 'main.front~top': og, 'main.left~top': bev, 'main.right~top': bev }; }, 'main.e_front~top#2'],
        // (integrate, 2026-12-10) a Margin on the front of a base, a flat cap or a bench seat (one finish, or a finish per
        // segment) with a Bevel round the front of its ends: the Margin's 1/16" round between the plain top and the bevelled
        // front is taken as a sharp corner (sb-3d.js sharpJoin). As a corner piece the end bevel's inner line turned back
        // along the top and 1 to 2 edges were shared by more than two faces
        ['a base, a 2" Margin on its front, a Bevel on the Front / Left', () => { C.P = C.newPiece('base'); C.P.edges = { 'main.front~top': { type: 'edge:margin', size: '2', finish: 'polished' }, 'main.front~left': bev }; }, 'main.e_front~left'],
        ['a base, a 2" Margin on its front with segment 2 Steeled, a Bevel on the Front / Left', () => { C.P = C.newPiece('base'); C.P.edges = { 'main.front~top': { type: 'edge:margin', size: '2', finish: 'polished', segs: { 2: 'steeled' } }, 'main.front~left': bev }; }, 'main.e_front~top#2'],
        ['a flat cap, a 2" Margin on its front, a Bevel on the Front / Left', () => { C.P = C.newPiece('columbarium'); C.P.model.params = { nx: 1, ny: 1, cap: 'flat' }; C.P.edges = { 'cap.front~top': { type: 'edge:margin', size: '2', finish: 'polished' }, 'cap.front~left': bev }; }, 'cap.e_front~left'],
        ['a flat cap, a 2" Margin on its front with segment 2 Steeled, a Bevel on the Front / Left', () => { C.P = C.newPiece('columbarium'); C.P.model.params = { nx: 1, ny: 1, cap: 'flat' }; C.P.edges = { 'cap.front~top': { type: 'edge:margin', size: '2', finish: 'polished', segs: { 2: 'steeled' } }, 'cap.front~left': bev }; }, 'cap.e_front~top#2'],
        ['a bench seat, a 2" Margin on its front, a Bevel on the Front / Left', () => { C.P = C.newPiece('bench'); C.P.model = { type: 'model:bench', params: {} }; C.P.edges = { 'seat.front~top': { type: 'edge:margin', size: '2', finish: 'polished' }, 'seat.front~left': bev }; }, 'seat.e_front~left'],
        ['a bench seat, a 2" Margin on its front with segment 2 Steeled, a Bevel on the Front / Left', () => { C.P = C.newPiece('bench'); C.P.model = { type: 'model:bench', params: {} }; C.P.edges = { 'seat.front~top': { type: 'edge:margin', size: '2', finish: 'polished', segs: { 2: 'steeled' } }, 'seat.front~left': bev }; }, 'seat.e_front~top#2'],
        ['a serp cap, a 1" Bevel on its front top from 2" to 8"', () => { C.P = C.newPiece('columbarium'); C.P.model.params = { nx: 1, ny: 1, cap: 'serp' }; C.P.edges = { 'cap.front~top': Object.assign({}, bev, { run: { from: 2, to: 8, out: 0 } }) }; }, 'cap.e_front~top']
      ]) {
        set(C.P); C.refresh(true); const sc = exported(), ks = new Set(); C.T3.group.traverse(m => { if (m.isMesh && m.userData && m.userData.key) ks.add(m.userData.key); });
        check(X.problems(sc.report) === null && X.gaps(sc.report) === '' && sc.report.stones.every(s => s.nonManifold === 0 && s.inward === 0 && s.zero === 0) && sc.kept.every(solid) && ks.has(sk),
          'models and edges: ' + label + ': not one sound stone a part, said to be not quite closed, or no ' + sk + ' surface: ' + X.gaps(sc.report) + ' ' + JSON.stringify(sc.report.stones.filter(s => s.nonManifold || s.inward || s.zero).concat(sc.kept.filter(s => !solid(s)))).slice(0, 400));
      }
      check(C.LAST.q.lines.some(l => l.key === 'cap.e_front~top' && / 2" to 8"/.test(l.label)) && C.exportAll().asks.cap.finishing.some(a => a.key === 'cap.e_front~top' && a.run && a.run.from === 2 && a.run.to === 8),
        'models and edges: the serp cap\'s part run is not quoted or asked where it runs');
      C.P = C.newPiece('columbarium'); C.P.model.params = { cap: 'serp', nx: 2, ny: 2 }; C.P.edges = { 'lwall.front~top': { type: 'edge:ogee', size: '1', finish: 'polished', segs: { 2: 'steeled' } } }; C.refresh(true);
      const wq = C.exportAll().asks.lwall.finishing.filter(a => a.kind === 'edge');
      check(wq.length === 2 && wq.every(a => JSON.stringify(a.faces) === JSON.stringify(['top', 'right'])) && wq.some(a => a.key === 'lwall.e_front~top#2' && a.finish === 'steeled' && a.segment === 2),
        'models and edges: a turned wall\'s segment is not asked by the faces the add-on knows: ' + JSON.stringify(wq));
    }
    // the Model Builder open: nothing goes to CorelDRAW, a stone is not opened over it, the Place button is dimmed
    C.P = C.newPiece('tablet'); C.refresh(true); C.openModelEditor({ typeId: 'model:bench', asCopy: true }); C.refresh(true);
    check(/Finish the Model Builder first/.test(C.modelRefusal()) && /async function insert\(\)[\s\S]{0,200}editorRefusal\(\)/.test(corel) && /editorRefusal\(\); if \(no\) \{ window\.SBHost\.note\(no\); return; \} \}\n    EXP\.busy = true/.test(corel)
      && /C\.MED && C\.MED\.open\) \{ if \(!opts\.auto\)/.test(corel) && /function quoteRefusal[\s\S]{0,300}editorRefusal\(\)/.test(corel), 'models: the Model Builder does not block Place, Update, Export 3D, a quote or opening a stone');
    // a top shape that is not on this PC is said; a designer who is not an admin cannot save to the shop library (the add-on's rule)
    check(C.modelProblems({ parts: [{ id: 'cap', name: 'Cap', dims: { length: 40, width: 10, height: 8 }, shape: { top: 'c:nosuchtop', rise: 3 } }] }).some(x => /Cap.*"c:nosuchtop" is not in the library on this PC, so it is built with a flat top/.test(x.where + x.text))
      && !C.modelProblems(C.MED.draft).length, 'models: a top shape that is not here is not said');
    const host = K.win.SBHost; K.win.SBHost = new Proxy(host, { get: (t, k) => (k === 'admin' ? false : k === 'inHost' ? true : t[k]) });
    C.MED.draft.name = 'Not Mine'; let txt = '';
    try { C.modelEditor({ append() {} }); C.saveModel(true); txt = C.MED.msg; } catch (e) { txt = 'throws ' + e.message; }
    K.win.SBHost = host;
    check(C.MED.open && /needs a DeepCarve admin/.test(txt), 'models: a designer who is not an admin is not told the shop library needs an admin: ' + txt);
    C.closeModelEditor(false);
    // a model made for this stone only opens in the Model Builder again under its own name; Cancel leaves the stone as it was
    C.openModelEditor({ typeId: 'model:bench', asCopy: true }); C.refresh(true); C.MED.draft.name = 'Here Only'; C.useModelHere(); C.refresh(true);
    const jid = C.P.model.type; C.openModelEditor({ typeId: jid }); C.refresh(true);
    check(/^job:model/.test(jid) && C.MED.open && C.MED.draft.name === 'Here Only' && C.P.model.type === '__model', 'models: a model made with Use on This Piece does not open again');
    C.closeModelEditor(false); check(C.P.model.type === jid, 'models: Cancel does not put the stone back');
    let sec = ''; try { C.modelSection(); } catch (e) { sec = e.message; }
    check(!sec, 'models: Model Settings throws: ' + sec);
  }
}

// owner, 2026-12-10: the granite finish pictures. Rock Pitch on a top piece (tablet, slant, cap, a columbarium's walls and
// doors...) is the granite's rock face photo (Rough.fil, laid over the face in its own proportion); on a base, a sub-base or a
// columbarium's base part it is the long base strip (Horizontal.fil wider than tall, else Vertical.fil). Bridge 3.12 sends
// both: wide / tall for top pieces, baseWide / baseTall for bases (SbGranites.BridgeFills).
{
  const fs = require('fs');
  const corel = fs.readFileSync(path.join(__dirname, 'sb-corel.js'), 'utf8'), s3 = fs.readFileSync(path.join(__dirname, 'sb-3d.js'), 'utf8'), app = fs.readFileSync(path.join(__dirname, 'sb-app.js'), 'utf8');
  const m = corel.match(/const picOf = ([^\n]+);\n/);
  check(!!m, 'finish pictures: sb-corel.js has no picOf');
  if (m) {
    const picOf = new Function('return ' + m[1])();
    const pic = n => ({ url: 'https://dcart.local/fills/textures/GeorgiaGray/' + n + '.fil' });
    const rock = { finish: 'Pitched', stretch: true, wide: Object.assign(pic('Rough'), { cover: true }), tall: Object.assign(pic('Rough'), { cover: true }), baseWide: pic('Horizontal'), baseTall: pic('Vertical') };
    const name = p => (p && p.url ? p.url.split('/').pop() : null);
    check(name(picOf(rock, 36, 6, false)) === 'Rough.fil' && name(picOf(rock, 6, 30, false)) === 'Rough.fil', 'finish pictures: a tablet\'s rock pitch face does not take the rock face photo (Rough.fil)');
    check(name(picOf(rock, 36, 6, true)) === 'Horizontal.fil' && name(picOf(rock, 6, 10, true)) === 'Vertical.fil', 'finish pictures: a base\'s rock pitch face does not take Horizontal.fil / Vertical.fil');
    const older = { finish: 'Pitched', stretch: true, wide: pic('Horizontal'), tall: pic('Vertical') };
    check(name(picOf(older, 36, 6, true)) === 'Horizontal.fil' && name(picOf(older, 6, 36, false)) === 'Vertical.fil', 'finish pictures: an older add-on (no baseWide) is not read as before');
    const noBase = { finish: 'Pitched', stretch: true, wide: pic('Rough'), tall: pic('Rough'), baseWide: null, baseTall: null };
    check(picOf(noBase, 36, 6, true) === null, 'finish pictures: a base whose granite has no Horizontal.fil does not show the finish shade');
    const saw = { finish: 'Rough', wide: pic('Frost'), tall: pic('Frost'), baseWide: pic('Frost'), baseTall: pic('Frost') };
    check(name(picOf(saw, 36, 6, true)) === 'Frost.fil' && name(picOf(saw, 6, 36, false)) === 'Frost.fil', 'finish pictures: Sawn does not take the same picture on a base and a top piece');
  }
  // a granite with the base strips but no Rough.fil (Granite Textures Bronze, Ground): a base shows the strip, a top piece the shade
  {
    const grab = n => { const i = corel.indexOf('function ' + n + '('); let d = 0; for (let k = corel.indexOf('{', i); k < corel.length; k++) { if (corel[k] === '{') d++; else if (corel[k] === '}' && !--d) return corel.slice(i, k + 1); } return ''; };
    const R = { library: true, finishes: { rock: { finish: 'Pitched', k: 60, plain: false, stretch: true, wide: null, tall: null,
      baseWide: { url: 'https://dcart.local/fills/textures/Bronze/Horizontal.fil', tileIn: 12, tileH: 3 }, baseTall: { url: 'https://dcart.local/fills/textures/Bronze/Vertical.fil', tileIn: 3, tileH: 12 } } } };
    let lib = null;
    try {
      lib = new Function('R', 'const fillsOf = () => R, grayOf = (r, f) => ({ gray: true, k: f.k }), fillUrlOk = () => true, fillImg = u => ({ url: u, img: {} });\nconst picOf = ' + (m ? m[1] : 'null') + ';\n'
        + grab('libInfo') + '\n' + grab('libFill') + '\nreturn { libInfo, libFill };')(R);
    } catch (e) { check(false, 'finish pictures: libInfo / libFill could not be read from sb-corel.js: ' + e.message); }
    if (lib) {
      const info = lib.libInfo('bronze', 'rock'), onBase = lib.libFill('bronze', 'rock', 36, 8, true), onTop = lib.libFill('bronze', 'rock', 24, 30, false);
      check(info && !info.gray && onBase && /Horizontal\.fil$/.test(onBase.url || ''), 'finish pictures: a base in Rock Pitch shows the shade when its granite has Horizontal.fil but no Rough.fil: ' + JSON.stringify(onBase));
      check(onTop && onTop.gray && onTop.k === 60, 'finish pictures: a top piece in Rock Pitch without Rough.fil does not show the shade: ' + JSON.stringify(onTop));
    }
  }
  check(/function libFill\(id, fin, w, h, base\)[\s\S]{0,300}picOf\(f, w, h, !!base\)/.test(corel) && /cover: !!\(f\.stretch && p\.cover\)/.test(corel),
    'finish pictures: sb-corel.js libFill does not pick by base / top piece, or loses the cover flag');
  check(/fillImg\(p\.url, !!p\.bright\)/.test(corel) && /brightness\(1\.\d+\)/.test(corel), 'finish pictures: a Steeled that stands in with Frost.fil (bright) is not shown brighter');
  check(/SBX\.libFill\(gid,fin,1,1,!!base\)/.test(s3) && /SBX\.libFill\(gid,fin,fit\.W,fit\.H,!!base\)/.test(s3) && /if\(pic\.cover\)q=coverUV/.test(s3),
    'finish pictures: sb-3d.js libFace does not pass base / top piece, or does not lay a cover picture in its own proportion');
  check((app.match(/base:baseOf\(e,pt,''\),pieces:/g) || []).length === 3 && /SBX\.libFill\(graniteId\(g\),fin,x1-x0,y1-y0,!!base\)/.test(app) && /sh\.base=isBasePart\(a\.e,/.test(app),
    'finish pictures: the 2D views do not tell a base\'s faces from a top piece\'s');
  // owner, 2026-12-14: a base's ends were the whole Rock Pitch strip squeezed; the strip now has one scale along a piece's sides
  {
    const i = s3.indexOf('function stripScale('); let d = 0, src = '';
    for (let k = s3.indexOf('{', i); i >= 0 && k < s3.length; k++) { if (s3[k] === '{') d++; else if (s3[k] === '}' && !--d) { src = s3.slice(i, k + 1); break; } }
    check(!!src && /stripPart\(G,\(pre\?pre\+'\|':''\)\+pt\.id\+'\.'\)/.test(s3) && /stripPart\(G,pref\)/.test(s3) && /if\(!pic\.cover&&!fit\.flat&&!fit\.rot&&fit\.W>fit\.H\) geo\.userData\.strip=/.test(s3),
      'rock pitch strip: sb-3d.js does not lay the base strip at one scale along a piece (stripScale, stripPart after the standard and the exact meshes)');
    if (src) {
      const stripScale = new Function(src + '; return stripScale;')();
      const front = { U: [0, 0, 1, 1], W: 48, url: 'H' }, end = { U: [0, 0, 1, 1], W: 12, url: 'H' }, tall = { U: [0, 0, 1, 1], W: 6, url: 'V' };
      const n = stripScale([front, end, tall]);
      check(n === 1 && front.U.join() === '0,0,1,1' && Math.abs(end.U[0] - 0.375) < 1e-9 && Math.abs(end.U[2] - 0.625) < 1e-9 && end.U[1] === 0 && end.U[3] === 1 && tall.U.join() === '0,0,1,1',
        'rock pitch strip: a 12 in end of a 48 in base does not show the middle quarter of the strip (front, other pictures unchanged): ' + JSON.stringify([front.U, end.U, tall.U]));
    }
  }
  const cm = s3.match(/function coverUV\(q,W,H,aspect\)\{[^\n]+\}/);
  check(!!cm, 'finish pictures: sb-3d.js has no coverUV');
  if (cm) {
    const coverUV = new Function(cm[0] + '; return coverUV;')();
    const a = coverUV([0, 0], 6, 24, 1), b = coverUV([1, 1], 6, 24, 1), c = coverUV([0, 0], 24, 24, 1);
    check(Math.abs(a[0] - 0.375) < 1e-9 && Math.abs(b[0] - 0.625) < 1e-9 && a[1] === 0 && b[1] === 1 && c[0] === 0 && c[1] === 0,
      'finish pictures: a 6" x 24" face does not show a 6" wide strip of the square rock photo, centred: ' + JSON.stringify([a, b, c]));
  }
  // the builder's looks with no picture: Steeled a little brighter than Sawn (3D emissive, 2D overlay)
  const em = k => { const r = s3.match(new RegExp("look==='" + k + "'\\)\\{[^}]*emissive\\.set\\(0x([0-9a-f]{6})\\);m\\.emissiveIntensity=([0-9.]+)")); if (!r) return null; const v = parseInt(r[1], 16); return (((v >> 16) & 255) * 0.299 + ((v >> 8) & 255) * 0.587 + (v & 255) * 0.114) * +r[2]; };
  check(em('steeled') != null && em('sawn') != null && em('steeled') > em('sawn') + 5 && em('steeled') < em('sawn') + 20, 'finish pictures: the 3D Steeled look is not a little brighter than Sawn: ' + em('steeled') + ' / ' + em('sawn'));
  const ov = k => { const r = app.match(new RegExp("if\\(look==='" + k + "'\\) return `<path d=\"\\$\\{d\\}\" fill-rule=\"evenodd\" fill=\"#([0-9a-f]{3,6})\" fill-opacity=\"([0-9.]+)\"")); if (!r) return null; const hx = r[1].length === 3 ? r[1].replace(/./g, x => x + x) : r[1], v = parseInt(hx, 16), op = +r[2]; return [((v >> 16) & 255), op]; };
  const os = ov('steeled'), on = ov('sawn');
  check(os && on && [0, 100, 200].every(b => b * (1 - os[1]) + os[0] * os[1] > b * (1 - on[1]) + on[0] * on[1]), 'finish pictures: the 2D Steeled look is not brighter than Sawn on every stone: ' + JSON.stringify([os, on]));
  // which pieces are bases: a Base, a Sub-base, a columbarium's base part; never a tablet, a columbarium's cap, walls or doors
  const C = loadBuilder();
  if (C && C.isBasePart) {
    C.P = C.newPiece('tablet'); C.refresh(true);
    const tab = C.LAST.parts[0];
    check(!C.baseOf(C.P, tab, '') && !C.isBasePart(C.P, tab, 'die'), 'finish pictures: a tablet is taken for a base');
    check(C.isBasePart(C.P, tab, 'base') && C.isBasePart(C.P, tab, 'subbase'), 'finish pictures: a base or sub-base of an assembly is not a base');
    C.P = C.newPiece('base'); C.refresh(true);
    check(C.baseOf(C.P, C.LAST.parts[0], '') && C.baseOf(C.P, C.LAST.parts[0].id, ''), 'finish pictures: a Base on its own is not a base');
    C.P = C.newPiece('slant'); C.refresh(true);
    check(!C.baseOf(C.P, C.LAST.parts[0], ''), 'finish pictures: a slant is taken for a base');
    C.P = C.newPiece('columbarium'); C.refresh(true);
    const cp = id => C.LAST.parts.find(p => p.id === id);
    check(cp('base') && C.baseOf(C.P, cp('base'), '') && cp('cap') && !C.baseOf(C.P, cp('cap'), '') && !C.baseOf(C.P, cp('lwall'), '') && !C.baseOf(C.P, cp('door1'), ''),
      'finish pictures: a columbarium\'s base part is not a base, or its cap, walls or doors are: ' + JSON.stringify(['base', 'cap', 'lwall', 'door1'].map(i => cp(i) ? C.baseOf(C.P, cp(i), '') : 'none')));
    C.P = C.newPiece('tablet'); C.refresh(true);
  } else check(false, 'finish pictures: SBCore has no isBasePart / baseOf');
}

// ---- Move3D step 1 (owner, 2026-12-14; docs\Move3D-Plan.md): pan, right-drag to move a piece, Set and Free mode ----
{
  const pcs = (l, w, h) => ({ dims: { length: l, width: w, height: h } });
  // placeAll: Free mode places and ground z; a die on a free base follows the base; none of it changes an old stone
  {
    const r = pcs(24, 6, 30); S.addPiece(r, 'base', pcs(36, 14, 8));
    const before = JSON.stringify(S.placeAll(r));
    r.place.free = null; r.stack[0].place.z = null;
    check(JSON.stringify(S.placeAll(r)) === before, 'Move3D: an empty free / z changes where the pieces are');
    r.stack[0].place.free = { x: 10, y: 0, z: 3 };
    let p = S.placeAll(r);
    check(p.p2.free === true && near(p.p2.x, 10) && near(p.p2.z, 3), 'Move3D: a free base is not at its free place: ' + JSON.stringify(p.p2));
    same(p.main, { x: 10, y: 8, z: 3 }, 'Move3D: the die on a free base does not follow the base');
    r.stack[0].place.free = { x: 0, y: -5, z: 0 }; p = S.placeAll(r);
    check(near(p.p2.y, 0), 'Move3D: a free piece goes below the ground');
    delete r.stack[0].place.free; r.stack[0].place.z = -4; p = S.placeAll(r);
    check(near(p.p2.z, -4) && near(p.main.z, -4), 'Move3D: ground z does not move the base and what is on it: ' + JSON.stringify(p));
    // a free die takes no room in the even spacing of the dies left on the base
    const t = pcs(20, 6, 30); S.addPiece(t, 'base', pcs(60, 14, 8)); S.addPiece(t, 'die', pcs(20, 6, 30));
    t.stack[1].place.free = { x: 50, y: 0, z: 20 }; const q = S.placeAll(t);
    check(near(q.main.x, 0) && near(q.p3.x, 50), 'Move3D: a free die still counts in the spacing of the others: ' + JSON.stringify(q));
  }
  // carried: the piece and everything on it
  {
    const r = pcs(24, 6, 30); S.addPiece(r, 'base', pcs(36, 14, 8)); S.addPiece(r, 'subbase', pcs(44, 18, 6));
    check(S.carried(r, 'p3').sort().join() === 'main,p2,p3' && S.carried(r, 'p2').sort().join() === 'main,p2' && S.carried(r, 'main').join() === 'main', 'Move3D: carried is wrong: ' + S.carried(r, 'p3'));
  }
  // Set mode on a support: 2 in grid, anchors within 1 in, stays over the support
  {
    const r = pcs(24, 6, 30); S.addPiece(r, 'base', pcs(36, 14, 8));
    const go = (x, z) => S.dragTo(r, 'main', { x, y: 8, z }, { mode: 'set' });
    let a = go(3.1, 0);
    check(near(a.x, 4) && a.place.x === 4 && a.place.setback === null && near(a.y, 8), 'Move3D set: 3.1 does not go to 4 on the grid: ' + JSON.stringify(a));
    a = go(0.8, 0); check(a.place.x === 0 && a.snaps.indexOf('Centred') >= 0, 'Move3D set: 0.8 in from the centre does not snap centred');
    a = go(5.3, 0); check(a.place.x === 6 && a.snaps.indexOf('Flush right end') >= 0, 'Move3D set: 0.7 in from the right end does not snap flush');
    a = go(-40, 0); check(a.place.x === -6 && near(a.x, -6), 'Move3D set: a die leaves its base: ' + JSON.stringify(a));
    a = go(0, -3.5); check(a.place.setback === 8 && near(a.z, -4) && a.snaps.indexOf('Flush back') >= 0, 'Move3D set: flush back is not setback SW - W: ' + JSON.stringify(a));
    a = go(0, 1.3); check(a.place.setback === 2 && near(a.z, 2), 'Move3D set: the setback is not on the 2 in grid: ' + JSON.stringify(a));
    a = go(0, 3.6); check(a.place.setback === 0 && a.snaps.indexOf('Flush front') >= 0, 'Move3D set: flush front does not win');
    // the drop: written to the place, the die's free place gone, automatic dies beside it keep their place
    const t = pcs(20, 6, 30); S.addPiece(t, 'base', pcs(60, 14, 8)); S.addPiece(t, 'die', pcs(20, 6, 30));
    t.place.free = { x: 1, y: 2, z: 3 }; const was3 = S.placeAll(t).p3.x;
    const res = S.dragTo(t, 'main', { x: -21, y: 8, z: 0 }, { mode: 'set', place: S.placeAll(t) });
    S.moveTo(t, 'main', res, S.placeAll(t));
    const q = S.placeAll(t);
    check(!t.place.free && t.place.x === -20 && near(q.main.x, -20), 'Move3D set: the drop is not written, or the free place is kept: ' + JSON.stringify(t.place));
    check(near(q.p3.x, was3) && t.stack[1].place.x != null, 'Move3D set: the other automatic die moved when the first was put down: ' + q.p3.x + ' / ' + was3);
  }
  // Set mode on the ground: x and z on the grid, in line and flush with another ground piece
  {
    const b = pcs(24, 6, 30); S.addPiece(b, 'die', pcs(20, 10, 30));
    const at = S.placeAll(b), go = (x, z) => S.dragTo(b, 'p2', { x, y: 0, z }, { mode: 'set', place: at });
    let a = go(at.p2.x + 0.3, 5.1); check(near(a.z, 6) && a.place.z === 6 && a.y === 0, 'Move3D set: ground z is not on the grid: ' + JSON.stringify(a));
    a = go(at.p2.x, 0.6); check(a.place.z === null && a.snaps.indexOf('In line') >= 0, 'Move3D set: in line does not win within 1 in');
    a = go(at.p2.x, 2.3); check(near(a.z, 2) && a.snaps.indexOf('Flush back') >= 0 && go(at.p2.x, -2.3).snaps.indexOf('Flush front') >= 0, 'Move3D set: flush back with the other ground piece does not win: ' + JSON.stringify(a));
    S.moveTo(b, 'p2', go(30, 6), at); const q = S.placeAll(b);
    check(near(q.p2.x, 30) && near(q.p2.z, 6) && b.stack[0].place.z === 6, 'Move3D set: a ground piece is not put down where it was dragged: ' + JSON.stringify(q.p2));
  }
  // Free mode: no snaps, 1/4 in, never below the ground, Shift moves up and down only; what it carries comes along
  {
    const r = pcs(24, 6, 30); S.addPiece(r, 'base', pcs(36, 14, 8));
    const at = S.placeAll(r);
    let a = S.dragTo(r, 'main', { x: 3.13, y: 99, z: -1.1 }, { mode: 'free', place: at });
    check(near(a.x, 3.25) && near(a.z, -1) && near(a.y, 8) && a.snaps.length === 0 && a.place.free && near(a.place.free.x, 3.25), 'Move3D free: not to 1/4 in, or y moved without Shift: ' + JSON.stringify(a));
    a = S.dragTo(r, 'main', { x: 50, y: 12.6, z: 50 }, { mode: 'free', place: at, shift: true });
    check(near(a.x, 0) && near(a.z, 0) && near(a.y, 12.5), 'Move3D free: Shift does not move only up and down: ' + JSON.stringify(a));
    a = S.dragTo(r, 'main', { x: 0, y: -9, z: 0 }, { mode: 'free', place: at, shift: true }); check(a.y === 0, 'Move3D free: a piece goes below the ground');
    S.moveTo(r, 'main', S.dragTo(r, 'main', { x: 40, z: 0 }, { mode: 'free', place: at }), at);
    check(r.place.on === 'p2' && r.place.free && r.place.free.x === 40, 'Move3D free: the support is not kept, or free not written: ' + JSON.stringify(r.place));
    // the base moved in Free mode takes the free die with it
    const at2 = S.placeAll(r); S.moveTo(r, 'p2', S.dragTo(r, 'p2', { x: 10, z: 0 }, { mode: 'free', place: at2 }), at2);
    check(r.place.free.x === 50, 'Move3D free: a free die does not go with its base: ' + JSON.stringify(r.place.free));
  }
  // the 3D view: buttons, pan, re-centre, no autoscroll or menu, no refit or exact 3D during a move
  {
    const fs = require('fs'), s3 = fs.readFileSync(path.join(__dirname, 'sb-3d.js'), 'utf8'), app = fs.readFileSync(path.join(__dirname, 'sb-app.js'), 'utf8'), html = fs.readFileSync(path.join(path.dirname(__dirname), 'shapebuilder.html'), 'utf8');
    check(s3.includes("el.addEventListener('contextmenu',ev=>ev.preventDefault());") && s3.includes("el.addEventListener('auxclick',ev=>{if(ev.button===1)ev.preventDefault();});") && s3.includes("el.addEventListener('mousedown',ev=>{if(ev.button===1)ev.preventDefault();});") && /'pointerdown',ev=>\{\s*if\(ev\.button===1\) ev\.preventDefault\(\);/.test(s3), 'sb-3d.js: the right-click menu or the wheel autoscroll is not stopped over the 3D view');
    check(s3.includes("mode:btn===1?'pan':btn===2?'none':'orbit'") && s3.includes("if(btn===2){const mv=moveStart(ev)"), 'sb-3d.js: the wheel does not pan or the right button does not move a piece');
    check(s3.includes('T3.cam.lookAt(A)') && s3.includes('function aim3D(){return T3.pan?T3.tgt.clone().add(T3.pan)'), 'sb-3d.js: render3D does not aim at the target plus the pan');
    check(s3.includes('t-lastMid.t<350') && s3.includes('recentre3D()') && /function recentre3D\(\)\{[^\n]*T3\.pan\.set\(0,0,0\)/.test(s3), 'sb-3d.js: a double click of the wheel does not centre the stone again');
    check(s3.includes('if(!T3.drag) try{occBuild(') && s3.includes('if(!T3.drag){\n    const box=new THREE.Box3()'), 'sb-3d.js: exact 3D or the camera fit runs during a move');
    check(s3.includes("if(ev.key!=='Escape')return;if(T3.drag==='move'){ev.preventDefault();down=null;ptrs.clear();moveEnd(false);}"), 'sb-3d.js: Escape does not put a moved piece back');
    check(app.includes('if(ED.open||ED.inplace||MED.open||T3.drag) return;') && /function mvDrop\(\)\{[\s\S]*?SBP\.moveTo\(ROOT,m\.uid,r,m\.place\);[\s\S]*?clearTimeout\(HIST\.timer\); snap\(\); refresh\(true\);/.test(app), 'sb-app.js: a move is not one undo step at the drop');
    check(/<button[^>]*id="move3dMode"[^>]*aria-pressed="false"[^>]*title="Set mode: right-drag/.test(html) && html.includes('wheel-drag to pan, right-drag to move a piece') && app.includes("const HINT3D='Click a face to set its finish; drag its arrow to stretch it. Drag to turn, wheel-drag to pan, right-drag to move a piece, scroll to zoom.'"), 'shapebuilder.html / sb-app.js: no Set / Free mode button, or the 3D hints do not name the new buttons');
  }
  // the builder: a move then Undo puts the place back (the page functions under node)
  {
    const C = loadBuilder(), T3 = C && C.T3;
    if (C && C.LAST && T3) {
      C.P = C.newPiece('tablet'); C.refresh(true);
      const R = C.ROOT; S.addPiece(R, 'base', C.newPiece('base')); C.refresh(true);
      const keep = JSON.stringify(R.place);
      // as sb-3d.js does: start, drag, drop (the hooks are the ones given to make3D)
      const hk = C.moveHooks;
      check(hk && hk.can('active') === true, 'Move3D: the builder will not move a piece of an assembly');
      if (hk && hk.can('active') === true) {
        const from = hk.start('active'); T3.drag = 'move';
        const r = hk.drag({ x: from.x + 4.2, y: from.y, z: from.z }, false); T3.drag = null; hk.drop();
        check(r && near(r.x, from.x + 4) && C.ROOT.place.x === 4, 'Move3D: the drop did not write the place: ' + JSON.stringify(C.ROOT.place));
        C.stepHist(-1);
        check(JSON.stringify(C.ROOT.place) === keep, 'Move3D: Undo does not put the place back: ' + JSON.stringify(C.ROOT.place) + ' / ' + keep);
      }
      C.P = C.newPiece('tablet'); C.refresh(true);
      check(C.moveHooks.can('active') === 'Add a base or another piece to move pieces.', 'Move3D: a single stone can be moved');
    } else check(false, 'Move3D: the builder did not load for the move test');
  }
}

// ---- Move3D step 2 (owner, 2026-12-14; docs\Move3D-Plan.md): Set mode joints pieces together, no overlaps, rock pitch and the spot joint ----
{
  const pcs = (l, w, h) => ({ dims: { length: l, width: w, height: h } }), R = S.ROCK_HIGH;
  const names = { main: 'Die 1', p2: 'Base', p3: 'Die 2' }, nm = u => names[u] || u;
  const boxAt = (r, at, u) => S.boxOf(S.pieces(r).find(p => p.uid === u), at);
  const clash = (A, B) => Math.min(A.x1, B.x1) - Math.max(A.x0, B.x0) > 1e-6 && Math.min(A.y1, B.y1) - Math.max(A.y0, B.y0) > 1e-6 && Math.min(A.z1, B.z1) - Math.max(A.z0, B.z0) > 1e-6;
  // no option: placeAll exactly as before (no joints, no rock height)
  {
    const r = pcs(24, 10, 30); S.addPiece(r, 'base', pcs(36, 14, 8));
    check(JSON.stringify(S.placeAll(r)) === JSON.stringify(S.placeAll(r, { proud: () => ({}) })), 'Move3D 2: placeAll changes with no rock pitch');
  }
  // contact: a die 0.6 in from another snaps to touch it; a die dragged into another stops touching it
  {
    const t = pcs(20, 6, 30); S.addPiece(t, 'base', pcs(60, 14, 8)); S.addPiece(t, 'die', pcs(20, 6, 30));
    const at = S.placeAll(t), go = x => S.dragTo(t, 'main', { x, y: 8, z: 0 }, { mode: 'set', place: at, name: nm });
    let a = go(at.p3.x - 20 - 0.6);
    check(near(a.x, at.p3.x - 20) && a.snaps[0] === 'Touching Die 2' && near(a.place.x, at.p3.x - 20), 'Move3D 2: a die 0.6 in from another does not snap to touch it: ' + JSON.stringify(a));
    a = go(at.p3.x - 20 - 1.6); check(!a.snaps.some(w => /^Touching/.test(w)) && a.place.x === -8, 'Move3D 2: a die 1.6 in away snaps to touch (only within 1 in): ' + JSON.stringify(a));
    a = go(2); check(near(a.x, at.p3.x - 20) && a.snaps[0] === 'Touching Die 2', 'Move3D 2: a die dragged into another is not stopped touching it: ' + JSON.stringify(a));
    a = go(at.p3.x); check(near(a.x, at.p3.x - 20), 'Move3D 2: a die dragged onto another is not put back beside it, on the side it came from: ' + JSON.stringify(a));
    // collision refused: wherever the mouse goes, the die never overlaps the other die, and stays on its base
    let bad1 = null;
    for (let i = 0; i < 300 && !bad1; i++) {
      const w = { x: -40 + (i * 37 % 80) + (i % 7) * 0.13, y: 8, z: -8 + (i * 11 % 16) * 1.07 }, q = S.dragTo(t, 'main', w, { mode: 'set', place: at });
      const p = Object.assign({}, at, { main: { x: q.x, y: q.y, z: q.z } });
      if (clash(boxAt(t, p, 'main'), boxAt(t, p, 'p3')) || Math.abs(q.x) > 20 + 1e-6 || Math.abs(q.z) > 4 + 1e-6) bad1 = JSON.stringify({ w, q });
    }
    check(!bad1, 'Move3D 2: a die overlaps another die or leaves its base: ' + bad1);
    // the last good place is kept when nothing else will do (a die hanging past its base's end, a die beside it, as deep as
    // the base: no room on the base to push it to), with the word of what is in the way
    {
      const u = pcs(20, 6, 30); S.addPiece(u, 'base', pcs(60, 6, 8)); S.addPiece(u, 'die', pcs(20, 6, 30)); u.place.x = -25; u.stack[1].place.x = -5;
      const au = S.placeAll(u), last = { x: -25, y: 8, z: 0, place: { x: -25, setback: null, free: null }, snaps: [] };
      const bl = S.dragTo(u, 'main', { x: -6, y: 8, z: 0 }, { mode: 'set', place: au, name: nm, last });
      check(bl.blocked === 'p3' && bl.x === -25 && bl.snaps[0] === 'Blocked by Die 2', 'Move3D 2: a move with no room is not refused: ' + JSON.stringify(bl));
    }
    // the drop keeps the other automatic die where it is (it does not slide into the moved one)
    const res = go(at.p3.x - 20 - 0.4); S.moveTo(t, 'main', res, at); const q = S.placeAll(t);
    check(near(q.p3.x, at.p3.x) && near(q.main.x, at.p3.x - 20) && !clash(boxAt(t, q, 'main'), boxAt(t, q, 'p3')), 'Move3D 2: the dies do not stay touching after the drop: ' + JSON.stringify(q));
  }
  // two ground bases butt together; with rock pitch ends they keep the rock gap and a side spot joint fills it
  {
    const b = pcs(24, 6, 30); S.addPiece(b, 'base', pcs(36, 14, 8)); S.addPiece(b, 'base', pcs(36, 14, 8));
    const at = S.placeAll(b), go = (x, o) => S.dragTo(b, 'p3', { x, y: 0, z: 0 }, Object.assign({ mode: 'set', place: at, name: nm }, o || {}));
    let a = go(at.p2.x + 36 + 0.7);
    check(near(a.x, at.p2.x + 36) && a.snaps[0] === 'Touching Base' && a.y === 0, 'Move3D 2: two ground bases do not butt together: ' + JSON.stringify(a));
    a = go(at.p2.x + 10); check(!clash(boxAt(b, Object.assign({}, at, { p3: a }), 'p3'), boxAt(b, at, 'p2')) && !clash(boxAt(b, Object.assign({}, at, { p3: a }), 'p3'), boxAt(b, at, 'main')), 'Move3D 2: a ground base runs into another: ' + JSON.stringify(a));
    const rk = u => (u === 'p2' ? { right: R } : {}), atR = S.placeAll(b, { proud: rk });
    a = go(at.p2.x + 36 + 0.7, { place: atR, proud: rk });
    check(near(a.x, at.p2.x + 36 + R), 'Move3D 2: a base against a rock pitch end does not keep the rock gap: ' + JSON.stringify(a));
    S.moveTo(b, 'p3', a, atR); const q = S.placeAll(b, { proud: rk }), j = q.p3.joints && q.p3.joints.find(x => x.side === 'left');
    check(j && near(j.h, R) && j.pads.length === 2 && j.pads.every(p => near(p.w, R) && near(p.x, -18 - R / 2)) && !q.p2.joints, 'Move3D 2: no side spot joint in the rock gap between two bases: ' + JSON.stringify(q.p3));
  }
  // rock pitch top: the die rests on the highest point of the rock, and a spot joint fills the gap
  {
    const top = u => (u === 'p2' ? { top: R } : {});
    const r = pcs(24, 10, 30); S.addPiece(r, 'base', pcs(36, 14, 8)); const p = S.placeAll(r, { proud: top }), sp = p.main.spot;
    check(near(p.main.y, 8 + R) && near(p.p2.y, 0), 'Move3D 2: the die does not sit on the highest point of a rock pitch top: ' + JSON.stringify(p.main));
    check(sp && sp.side === 'top' && sp.on === 'p2' && near(sp.h, R) && sp.pads.length === 4 && p.main.joints.length === 1, 'Move3D 2: no spot joint under the die (2 rows of 2 under a 24 in die): ' + JSON.stringify(sp));
    check(sp && sp.pads.every(q => near(q.w, 2.5) && near(q.d, 2.5) && near(q.t, R) && near(q.y, -R) && Math.abs(q.x) + q.w / 2 <= 12 - 2 + 1e-6 && Math.abs(q.z) + q.d / 2 <= 5 - 2 + 1e-6)
      && near(Math.max(...sp.pads.map(q => q.x + q.w / 2)), 10), 'Move3D 2: the pads are not inside the contact area, 2 in from its edges: ' + JSON.stringify(sp && sp.pads));
    const r2 = pcs(48, 12, 30); S.addPiece(r2, 'base', pcs(60, 16, 8)); const s2 = S.placeAll(r2, { proud: top }).main.spot;
    check(s2 && s2.pads.length === 6 && s2.pads.every(q => near(q.w, 3)), 'Move3D 2: a 48 in die does not get 2 rows of 3 pads: ' + JSON.stringify(s2));
    const r3 = pcs(24, 6, 30); S.addPiece(r3, 'base', pcs(36, 14, 8)); const s3 = S.placeAll(r3, { proud: top }).main.spot;
    check(s3 && s3.pads.length === 2 && s3.pads.every(q => near(q.z, 0)), 'Move3D 2: under 8 in deep the spot joint is not one row: ' + JSON.stringify(s3));
    // a die on the rock overhanging its base: the pads stay on the contact area only
    r.place.x = 10; const s4 = S.placeAll(r, { proud: top }).main.spot;
    check(s4 && near(Math.max(...s4.pads.map(q => q.x + q.w / 2)), 8 - 2), 'Move3D 2: the spot joint goes past the edge of the base: ' + JSON.stringify(s4));
    delete r.place.x;
    // Set mode keeps the rock height; Free mode does not snap to it
    const a = S.dragTo(r, 'main', { x: 3.1, y: 0, z: 0 }, { mode: 'set', place: p, proud: top });
    check(near(a.y, 8 + R) && a.place.x === 4, 'Move3D 2: Set mode puts the die into the rock: ' + JSON.stringify(a));
  }
  // ROCK_HIGH is the highest a chip stands out in the 3D view: the same rockDisp in sb-3d.js and occ-rock.js, sampled
  {
    const fs = require('fs'), s3 = fs.readFileSync(path.join(__dirname, 'sb-3d.js'), 'utf8'), oc = fs.readFileSync(path.join(path.dirname(__dirname), 'proof3d', 'occ', 'occ-rock.js'), 'utf8');
    const rawOf = (src, name) => { const i = src.indexOf('function ' + name + '('), j = src.indexOf('\n}', i); return i < 0 ? '' : src.slice(i, j + 2); }, fnOf = (src, name) => rawOf(src, name).replace(/\s+/g, '');
    const a = fnOf(s3, 'rockDisp'), b = fnOf(oc, 'rockDisp');
    check(a && a === b, 'Move3D 2: rockDisp in sb-3d.js and occ-rock.js are not the same (ROCK_HIGH reads it)');
    const rockDisp = new Function('return ' + rawOf(s3, 'rockDisp').replace(/^function rockDisp/, 'function'))(), noise = new Function('return ' + rawOf(s3, 'rockNoise').replace(/^function rockNoise/, 'function'))();
    let mx = 0; for (let sd = 0; sd < 6; sd++) { const nz = noise(sd * 977 + 13); for (let u = 0; u < 60; u += 0.37) for (let v = 0; v < 30; v += 0.41) mx = Math.max(mx, rockDisp(nz, u, v, 1)); }
    check(mx > 1.2 && mx <= R + 1e-9 && R - mx < 0.3, 'Move3D 2: ROCK_HIGH is not the highest point of the rock: ' + mx.toFixed(3) + ' / ' + R);
  }
  // the builder: a die on a base with a rock pitch top sits on the rock; the spot joint shows in the 3D view, the Assembly
  // panel and goes to CorelDRAW with the piece; a move in Set mode keeps the dies apart
  {
    let K = null; try { K = kit.loadBuilder({ real: true }); } catch (e) { check(false, 'Move3D 2: the builder did not load with three.js: ' + e.message); }
    if (K && K.C && K.C.T3 && K.C.T3.ok) {
      const C = K.C; C.P = C.newPiece('tablet'); C.P.dims.length = 24; C.P.dims.width = 10; C.refresh(true);
      const R0 = C.ROOT, bu = S.addPiece(R0, 'base', C.newPiece('base')); C.refresh(true);
      const base = R0.stack[0].piece, bh = base.dims.height; base.faces['main.top'] = { finish: 'rock', billing: 'granite' }; C.refresh(true);
      const at = C.LAST.place.main, die = C.LAST.all.find(a => a.uid === 'main');
      check(near(at.y, bh + R) && at.spot && at.spot.on === bu && die.joints && die.joints.length === 1, 'Move3D 2: in the builder the die does not sit on the rock pitch top: ' + JSON.stringify(at));
      if (C.VIEW !== '3d') check(false, 'Move3D 2: the builder does not open on the 3D view');
      const pads = []; C.T3.group.traverse(o => { if (o.isMesh && o.userData && o.userData.joint) pads.push(o); });
      check(pads.length === at.spot.pads.length && pads.every(m => !m.userData.key && m.name === 'Spot joint' && m.parent && m.parent.userData.piece === 'active') && !C.T3.meshes.some(m => m.userData.joint),
        'Move3D 2: the spot joint is not drawn in the 3D view under the die (or it can be picked): ' + pads.length);
      const ex = C.exportDesign().parts.find(p => p.piece === 'main');
      check(ex && ex.spotJoints && ex.spotJoints[0].on === bu && ex.spotJoints[0].pads.length === at.spot.pads.length && near(ex.spotJoints[0].gap, R), 'Move3D 2: the spot joint is not sent with the piece: ' + JSON.stringify(ex && ex.spotJoints));
      base.faces['main.top'] = { finish: 'polished', billing: 'granite' }; C.refresh(true);
      check(near(C.LAST.place.main.y, bh) && !C.LAST.place.main.spot, 'Move3D 2: a polished top still lifts the die');
    } else check(false, 'Move3D 2: the builder did not load with three.js for the rock pitch test');
    const app = require('fs').readFileSync(path.join(__dirname, 'sb-app.js'), 'utf8');
    check(app.includes('...spotLines(uid),') && app.includes('Spot joint: ${n} setting') && app.includes('last:MV.good}); MV.res=r;'), 'sb-app.js: the Assembly panel does not list the spot joint, or a move does not keep its last good place');
  }
}

// ---- Move3D step 3 (owner, 2026-12-14; docs\Move3D-Plan.md section 4): stretch a face with its arrow, Auto scale and Center ----
{
  const pcs = (l, w, h) => ({ dims: { length: l, width: w, height: h } });
  const names = { main: 'Die 1', p2: 'Base', p3: 'Die 2' }, nm = u => names[u] || u;
  // faceAxis: the main part's ends, front, back and top (its slopes too) have a size; nothing else gets an arrow
  {
    const fa = k => { const a = S.faceAxis(k); return a ? a.axis + (a.side > 0 ? '+' : '-') + a.dir.join(',') : null; };
    const want = { 'main.left': 'length-−1,0,0'.replace('−', '-'), 'main.right': 'length+1,0,0', 'main.front': 'width+0,0,1', 'main.back': 'width-0,0,-1', 'main.top': 'height+0,1,0',
      'main.t_front': 'height+0,1,0', 'main.t_flat': 'height+0,1,0', 'main.right~hole': 'length+1,0,0', 'main.bottom': null, 'wingL.front': null, 'band1.top': null, 'base.top': null, 'main.a_1': null, '': null };
    Object.keys(want).forEach(k => check(fa(k) === want[k], 'Move3D 3: faceAxis(' + k + ') is ' + fa(k) + ', expected ' + want[k]));
  }
  // the four ways (owner): a 24 in die on a 36 in base (6 in margins), its right end dragged out 4 in
  {
    const mk = () => { const r = pcs(24, 10, 30); S.addPiece(r, 'base', pcs(36, 14, 8)); return r; };
    const go = (auto, center) => { const r = mk(), p = S.stretchPlan(r, 'main', 'length', 1, 4, { auto, center }, { name: nm }), by = {}; p.changes.forEach(c => { by[c.uid] = c; }); return { p, by, r }; };
    const L = (q, u, d) => (q.by[u] && q.by[u].dims ? q.by[u].dims.length : d), edges = (q, u, Ln) => [q.p.place[u].x - Ln / 2, q.p.place[u].x + Ln / 2];
    let q = go(true, true);
    check(L(q, 'main') === 32 && near(q.p.place.main.x, 0) && L(q, 'p2') === 44 && near(q.p.place.p2.x, 0) && q.p.dd === 4,
      'Move3D 3: Auto scale + Center does not grow the die both ways and the base with it: ' + JSON.stringify(q.p.changes) + ' ' + JSON.stringify(q.p.place));
    q = go(true, false); let d = edges(q, 'main', 28), b = edges(q, 'p2', 40);
    check(L(q, 'main') === 28 && L(q, 'p2') === 40 && near(d[0], -12) && near(d[1], 16) && near(b[1] - d[1], 6) && near(d[0] - b[0], 6),
      'Move3D 3: Auto scale alone does not keep the left end and the base margins: ' + JSON.stringify(q.p.changes) + ' ' + JSON.stringify(q.p.place));
    q = go(false, true);
    check(L(q, 'main') === 32 && near(q.p.place.main.x, 0) && !q.by.p2 && q.p.changes.length === 1 && !q.by.main.place,
      'Move3D 3: Center alone changes something besides the die, or not both ways: ' + JSON.stringify(q.p.changes));
    q = go(false, false); d = edges(q, 'main', 28);
    check(L(q, 'main') === 28 && near(d[0], -12) && near(d[1], 16) && !q.by.p2 && q.by.main.place && q.by.main.place.x === 2,
      'Move3D 3: with neither the left end does not stay, or the base changes: ' + JSON.stringify(q.p.changes) + ' ' + JSON.stringify(q.p.place));
    // the left end dragged out: the right end stays
    const r = mk(), p = S.stretchPlan(r, 'main', 'length', -1, 6, { auto: false, center: false });
    check(near(p.place.main.x + 15, 12) && p.changes[0].dims.length === 30, 'Move3D 3: the left end grows the wrong way: ' + JSON.stringify(p.place.main));
    // the front with Auto scale alone: the base grows at the front, the back faces stay
    const w = S.stretchPlan(mk(), 'main', 'width', 1, 2, { auto: true, center: false }), wb = w.changes.find(c => c.uid === 'p2');
    check(w.changes[0].dims.width === 12 && wb && wb.dims.width === 16 && near(w.place.p2.z - 8, -7) && near(w.place.main.z - 6, -5), 'Move3D 3: the front stretch does not keep the back faces: ' + JSON.stringify(w));
    // sizes stay 2 in or more: the change stops in 2 in steps
    const s = S.stretchPlan(mk(), 'main', 'length', 1, -30, { auto: false, center: true });
    check(s.dd === -11 && s.changes[0].dims.length === 2, 'Move3D 3: a stretch goes under 2 in: ' + JSON.stringify(s));
    // a single stone: only its size changes (no place is typed)
    const one = pcs(24, 10, 30), so = S.stretchPlan(one, 'main', 'length', 1, 4, { auto: true, center: false });
    check(so.changes.length === 1 && !so.changes[0].place && !one.place && so.changes[0].dims.length === 28, 'Move3D 3: a single stone gets a place: ' + JSON.stringify(so));
  }
  // the top: the piece grows up and what sits on it rises; Center and Auto scale change nothing else
  {
    const r = pcs(24, 10, 30); S.addPiece(r, 'base', pcs(36, 14, 8));
    [[true, true], [false, false]].forEach(([auto, center]) => {
      const p = S.stretchPlan(r, 'p2', 'height', 1, 2, { auto, center });
      check(p.changes.length === 1 && p.changes[0].dims.height === 10 && near(p.place.main.y, 10) && near(p.place.p2.y, 0), 'Move3D 3: a taller base does not lift the die: ' + JSON.stringify(p));
    });
  }
  // the base stretched with neither: the dies on it stay where they are (their places typed in)
  {
    const r = pcs(24, 10, 30); S.addPiece(r, 'base', pcs(60, 14, 8)); S.addPiece(r, 'die', pcs(20, 10, 30));
    const at = S.placeAll(r), p = S.stretchPlan(r, 'p2', 'length', 1, 4, { auto: false, center: false });
    check(near(p.place.main.x, at.main.x) && near(p.place.p3.x, at.p3.x) && near(p.place.p2.x, 2) && p.changes.find(c => c.uid === 'p2').dims.length === 64, 'Move3D 3: the dies move when their base is stretched: ' + JSON.stringify(p.place) + ' / ' + JSON.stringify(at));
    // Set mode: a die stretched toward another stops touching it; Free mode does not stop; Auto scale moves the other die
    const at2 = S.placeAll(r), gap = (at2.p3.x - 10) - (at2.main.x + 12);
    const st = S.stretchPlan(r, 'main', 'length', 1, 12, { auto: false, center: false }, { place: at2, name: nm });
    check(near(st.dd, Math.floor(gap * 4) / 4) && st.snaps[0] === 'Touching Die 2' && near(st.place.p3.x, at2.p3.x) && st.place.main.x + st.changes[0].dims.length / 2 <= at2.p3.x - 10 + 1e-6,
      'Move3D 3: a die stretched into another is not stopped touching it: ' + JSON.stringify(st) + ' gap ' + gap);
    const fr = S.stretchPlan(r, 'main', 'length', 1, 12, { auto: false, center: false }, { place: at2, mode: 'free' });
    check(fr.dd === 12, 'Move3D 3: Free mode stops a stretch at another piece: ' + fr.dd);
    const au = S.stretchPlan(r, 'main', 'length', 1, 12, { auto: true, center: false }, { place: at2, name: nm });
    const ab = au.changes.find(c => c.uid === 'p2');
    check(au.dd === 12 && ab && ab.dims.length === 72 && near(au.place.p3.x - at2.p3.x, 12) && near((au.place.p3.x - 10) - (au.place.main.x + 18), gap),
      'Move3D 3: with Auto scale the die beside it does not move out (and the base grow): ' + JSON.stringify(au));
    const bl = S.stretchPlan(Object.assign(r, {}), 'main', 'length', 1, 2, { auto: false, center: false }, { place: Object.assign({}, at2, { p3: Object.assign({}, at2.p3, { x: at2.main.x + 22 }) }), name: nm });
    check(bl.dd === 0 && bl.blocked === 'p3' && !bl.changes.length && bl.snaps[0] === 'Blocked by Die 2', 'Move3D 3: a stretch with no room is not refused: ' + JSON.stringify(bl));
  }
  // the builder: drag the arrow (the hooks sb-3d.js calls), one undo step, Escape puts it back; the four check box settings
  {
    const C = loadBuilder(), T3 = C && C.T3;
    if (C && C.stretchHooks) {
      C.P = C.newPiece('tablet'); C.refresh(true);
      const R = C.ROOT; S.addPiece(R, 'base', C.newPiece('base')); C.refresh(true);
      const hk = C.stretchHooks, L0 = C.P.dims.length, B0 = R.stack[0].piece.dims.length, keep = JSON.stringify(C.ROOT);
      const run = (prefs, d) => { const ok = hk.start('main.right', prefs); T3.drag = 'stretch'; const w = ok ? hk.drag(d) : null; T3.drag = null; if (ok) hk.drop(); return w; };
      // a 4.6 in drag: one-sided, the face goes 4 (size +4); with Center 1 in of drag is 2 in of size, so +9.2 snaps to +10
      const rows = [[{ auto: true, center: true }, L0 + 10, B0 + 10, 0], [{ auto: true, center: false }, L0 + 4, B0 + 4, 2], [{ auto: false, center: true }, L0 + 10, B0, 0], [{ auto: false, center: false }, L0 + 4, B0, 2]];
      rows.forEach(([prefs, l, b, cx]) => {
        const w = run(prefs, 4.6), at = C.LAST.place.main;
        check(near(C.ROOT.dims.length, l) && near(C.ROOT.stack[0].piece.dims.length, b) && near(at.x, cx) && (w || '').startsWith('Length ') && (w || '').includes('(+' + (l - L0)),
          'Move3D 3: the builder stretch with ' + JSON.stringify(prefs) + ' gives die ' + C.ROOT.dims.length + ' base ' + C.ROOT.stack[0].piece.dims.length + ' at ' + at.x + ' (' + w + ')');
        C.stepHist(-1);
        check(JSON.stringify(C.ROOT) === keep, 'Move3D 3: Undo does not put the stone back after a stretch with ' + JSON.stringify(prefs));
      });
      // a pause in the middle (no step), then Escape: nothing changes and no undo step
      const n0 = C.dirty(); hk.start('main.right', { auto: true, center: false }); T3.drag = 'stretch'; hk.drag(8); T3.drag = null; hk.cancel();
      check(JSON.stringify(C.ROOT) === keep && C.dirty() === n0, 'Move3D 3: Escape does not put the stretch back');
      check(hk.start('main.bottom') === false && hk.start('p2|main.top') === false, 'Move3D 3: a face with no size can be stretched');
    } else check(false, 'Move3D 3: the builder did not load for the stretch test');
  }
  // the 3D view: the arrow stands on the selected face, pointing out; none for a face with no size
  {
    let K = null; try { K = kit.loadBuilder({ real: true }); } catch (e) { check(false, 'Move3D 3: the builder did not load with three.js: ' + e.message); }
    if (K && K.C && K.C.T3 && K.C.T3.ok) {
      const C = K.C, T3 = C.T3; C.P = C.newPiece('tablet'); C.refresh(true);
      C.select('main.right');
      const box = new K.THREE.Box3(); T3.meshes.forEach(m => { if (m.userData.key === 'main.right') box.expandByObject(m); });
      const A = T3.arrow;
      check(A && A.visible && T3.arrowKey === 'main.right' && near(A.position.x, box.max.x) && T3.arrowDir.join() === '1,0,0' && !T3.meshes.includes(A),
        'Move3D 3: no arrow on the right end, or not on its face: ' + (A && JSON.stringify(A.position)) + ' / ' + box.max.x);
      C.select('main.top'); check(A.visible && T3.arrowDir.join() === '0,1,0', 'Move3D 3: no arrow up from the top');
      C.select('main.bottom'); check(!A.visible, 'Move3D 3: an arrow on the bottom');
      C.select(null); check(!A.visible, 'Move3D 3: the arrow stays with nothing selected');
    } else check(false, 'Move3D 3: the builder did not load with three.js for the arrow test');
  }
  // the wiring: the arrow's drag in sb-3d.js, the check boxes, the settings and the host action
  {
    const fs = require('fs'), rd = f => fs.readFileSync(path.join(__dirname, f), 'utf8'), root = path.join(__dirname, '..', '..');
    const s3 = rd('sb-3d.js'), app = rd('sb-app.js'), cor = rd('sb-corel.js'), html = fs.readFileSync(path.join(path.dirname(__dirname), 'shapebuilder.html'), 'utf8');
    check(s3.includes("else if(btn===0&&arrowHit(ev)){const st=stretchStart(ev);") && s3.includes("else if(T3.drag==='stretch'){ev.preventDefault();down=null;ptrs.clear();stretchEnd(false);}") && s3.includes("const stretchEnd=(drop)=>{T3.drag=null;"),
      'sb-3d.js: a left press on the arrow does not stretch, or Escape does not put it back');
    check(/function stDrop\(\)\{[\s\S]*?clearTimeout\(HIST\.timer\); snap\(\); refresh\(true\);/.test(app) && app.includes('stretchHooks:{start:stStart,drag:stDrag,drop:stDrop,cancel:stCancel}'), 'sb-app.js: a stretch is not one undo step at the drop');
    check(/<input type="checkbox" id="stretchAuto" checked>Auto scale/.test(html) && /<input type="checkbox" id="stretchCenter">Center/.test(html) && html.includes('drag its arrow to stretch it'), 'shapebuilder.html: no Auto scale / Center check boxes on the 3D view bar');
    check(cor.includes("['#stretchAuto', 'shapebuilder.stretch-auto-scale'], ['#stretchCenter', 'shapebuilder.stretch-center']") && cor.includes("window.SBHost.call('setting', { key, on: !!cb.checked })") && cor.includes("['stretchAuto', '#stretchAuto'], ['stretchCenter', '#stretchCenter']"),
      'sb-corel.js: the check boxes do not follow or save the settings');
    const cs = fs.readFileSync(path.join(root, 'src', 'DeepCarveForCorel', 'ShapeBuilder', 'ShapeBuilderTools.cs'), 'utf8'), hs = fs.readFileSync(path.join(root, 'src', 'DeepCarveForCorel', 'ShapeBuilder', 'SbHost.cs'), 'utf8'), lay = fs.readFileSync(path.join(root, 'ui', 'settings-layout.js'), 'utf8');
    check(cs.includes('StretchAutoKey = "shapebuilder.stretch-auto-scale"') && cs.includes('StretchCenterKey = "shapebuilder.stretch-center"') && /Key = StretchAutoKey[^}]*Default = 1/.test(cs) && /Key = StretchCenterKey[^}]*Default = 0/.test(cs)
      && cs.includes('stretchAuto = ToolSettings.Switch(StretchAutoKey, true), stretchCenter = ToolSettings.Switch(StretchCenterKey, false)'), 'ShapeBuilderTools.cs: the two stretch settings are missing or not sent to the page');
    check(hs.includes('case "setting": return SetSetting(args);') && hs.includes('key == ShapeBuilderTools.StretchAutoKey || key == ShapeBuilderTools.StretchCenterKey') && !/case "setting":[^\n]*\n[^\n]*TouchesDrawing/.test(hs), 'SbHost.cs: the setting action takes other keys, or is missing');
    check(lay.includes('key: "shapebuilder.stretch-auto-scale", label: "Stretch: Auto scale"') && lay.includes('key: "shapebuilder.stretch-center", label: "Stretch: Center"'), 'settings-layout.js: the two stretch rows are missing');
  }
}

// ---- Move3D review (2026-12-14): rock pitch room, no going deeper into a piece, a Free drop moves no one else, Center steps ----
{
  const pcs = (l, w, h) => ({ dims: { length: l, width: w, height: h } }), R = S.ROCK_HIGH;
  const ends = u => (u === 'main' || u === 'p3' ? { left: R, right: R } : {});
  // two automatic dies with rock pitch ends keep both rocks' room apart (each end's chips stand out R), on a wide base and a short one
  [50, 40].forEach(bl => {
    const r = pcs(24, 8, 24); S.addPiece(r, 'base', pcs(bl, 14, 8)); S.addPiece(r, 'die', pcs(24, 8, 24));
    const p = S.placeAll(r, { proud: ends }), gap = (p.p3.x - 12) - (p.main.x + 12), j = (p.p3.joints || []).find(x => x.side === 'left');
    check(gap >= 2 * R - 1e-6 && near(p.main.x + p.p3.x, 0) && j && near(j.h, gap), 'Move3D review: automatic rock pitch dies on a ' + bl + ' in base run into each other: gap ' + gap + ' ' + JSON.stringify(p));
    check(JSON.stringify(S.placeAll(r)) === JSON.stringify(S.placeAll(r, { proud: () => ({}) })), 'Move3D review: with no rock pitch the even spacing changes');
  });
  // Set mode: a die against another, both ends rock pitch, touches with both rocks' room
  {
    const r = pcs(20, 6, 30); S.addPiece(r, 'base', pcs(70, 14, 8)); S.addPiece(r, 'die', pcs(20, 6, 30)); r.place.x = -20; r.stack[1].place.x = 20;
    const at = S.placeAll(r, { proud: ends }), a = S.dragTo(r, 'main', { x: 20 - 20 - 2 * R - 0.5, y: 0, z: 0 }, { mode: 'set', place: at, proud: ends });
    check(near(a.x, -2 * R) && /^Touching/.test(a.snaps[0] || ''), 'Move3D review: two rock pitch ends do not keep both rocks apart: ' + JSON.stringify(a));
    // typed into each other: the die can come out but not go further in
    r.place.x = 1; const in0 = S.placeAll(r, { proud: ends });
    const deeper = S.dragTo(r, 'main', { x: 2, y: 0, z: 0 }, { mode: 'set', place: in0, proud: ends }), out = S.dragTo(r, 'main', { x: -10, y: 0, z: 0 }, { mode: 'set', place: in0, proud: ends });
    check(deeper.blocked === 'p3' && near(deeper.x, 1) && !out.blocked && out.x < 1, 'Move3D review: a die already in another goes further in, or cannot come out: ' + JSON.stringify([deeper, out]));
  }
  // Free mode drop: the automatic die left on the base stays where it was (the preview showed it still)
  {
    const r = pcs(24, 8, 24); S.addPiece(r, 'base', pcs(36, 14, 8)); S.addPiece(r, 'die', pcs(10, 8, 20));
    const at = S.placeAll(r), res = S.dragTo(r, 'p3', { x: at.p3.x + 20, y: 8, z: 20 }, { mode: 'free', place: at }); S.moveTo(r, 'p3', res, at);
    const q = S.placeAll(r); check(near(q.main.x, at.main.x) && q.p3.free, 'Move3D review: a Free drop moves the other die: ' + JSON.stringify([at.main, q.main]));
  }
  // Center: the size goes in 2 in steps (1 in of face travel each side)
  {
    const r = pcs(24, 8, 24); S.addPiece(r, 'base', pcs(36, 14, 8));
    const c = S.stretchPlan(r, 'main', 'length', 1, 1, { auto: false, center: true });
    check(c.dd === 1 && c.changes[0].dims.length === 26, 'Move3D review: with Center the size does not go 24 to 26: ' + JSON.stringify(c));
    const app = require('fs').readFileSync(path.join(__dirname, 'sb-app.js'), 'utf8');
    check(app.includes("const st=s.prefs.center&&s.fa.axis!=='height'?1:2, dd=Math.round(d/st)*st;"), 'sb-app.js: a Center stretch does not step 1 in of drag (2 in of size)');
  }
}

bad.forEach(b => console.log('sb-selftest: ' + b));
if (bad.length) process.exitCode = 1;
