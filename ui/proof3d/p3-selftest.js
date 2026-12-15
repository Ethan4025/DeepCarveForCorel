/* DeepCarve 3D Proof: page checks in node (tools\check-build.ps1 runs it; print only). Prints "3D Proof page OK" or the
 * problems. No browser, no add-on, no network: the relay table (p3-relay.js), the stack (p3-stack.js), the face designs on
 * the stone (p3-map.js: front, back, ends, top, scale, offsets, curved strips, alignment), and that every
 * script proof3d.html names exists.
 *   node ui\proof3d\p3-selftest.js
 */
'use strict';
const fs = require('fs'), path = require('path');
const here = __dirname, ui = path.dirname(here);
const fails = [];
const check = (ok, what) => { if (!ok) fails.push(what); };

const R = require(path.join(here, 'p3-relay.js'));
for (const a of ['store.list', 'granites', 'fills']) check(R.route(a) === 'host', a + ' goes to the add-on');
check(R.route('hello') === 'hello' && R.route('readSelection') === 'selection' && R.route('facePages') === 'facePages', 'hello, readSelection and facePages are answered on the page');
for (const a of ['insert', 'store.set', 'store.del', 'sizes', 'pricing', 'quote.send', 'quote.state', 'facesToPages', 'linkFaces', 'toString', '__proto__', 'constructor', '', null, undefined, 'STORE.LIST'])
  check(R.route(a) === 'refuse', String(a) + ' is refused');
const h = R.local('hello', { unit: 'in' });
check(h.signedIn === false && h.admin === false && h.locked === false && h.order === null && h.settings.unit === 'in', 'hello: signed out, not admin, not locked, no order, the settings');
check(R.local('selection').stone === null && Array.isArray(R.local('selection').parts) && R.local('facePages').count === 0, 'nothing selected, no face pages');

const S = require(path.join(here, 'p3-stack.js'));
const box = (w, d, hgt) => ({ min: [0, 0, 0], max: [w, hgt, d] });
const near = (a, b) => Math.abs(a - b) < 1e-9;
{
  const r = S.layout([Object.assign({ id: 'base', tier: 'base' }, box(48, 14, 8)), Object.assign({ id: 'die', tier: 'top' }, box(36, 8, 24))]);
  const b = r.moves.base, d = r.moves.die;
  check(near(b[1], 0) && near(d[1], 8), 'the die stands on the base');
  check(near(b[0] + 24, 0) && near(d[0] + 18, 0), 'base and die are centered left to right');
  check(near(b[2] + 7, 0) && near(d[2] + 4, 0), 'base and die are centered front to back');
  check(near(r.max[1], 32) && near(r.min[1], 0), 'the stack is 32 in tall');
}
{
  const r = S.layout([Object.assign({ id: 'a', tier: 'top' }, box(20, 6, 30)), Object.assign({ id: 'b', tier: 'top' }, box(20, 6, 30))]);
  check(near(r.moves.a[1], 0) && near(r.moves.a[0], -22) && near(r.moves.b[0], 2), 'two dies with no base stand on the ground side by side, 4 in apart');
}
{
  const r = S.layout([Object.assign({ id: 'base', tier: 'base' }, box(48, 14, 8)), Object.assign({ id: 'ledger', tier: 'beside' }, box(30, 72, 4))]);
  check(near(r.moves.ledger[1], 0) && near(r.moves.ledger[0], 24 + 12), 'a ledger stands on the ground to the right');
}
{
  const moved = { id: 'm', tier: 'base', min: [-10, 5, -3], max: [10, 9, 3] };
  const r = S.layout([moved]);
  check(near(r.moves.m[0], 0) && near(r.moves.m[1], -5) && near(r.moves.m[2], 0), 'a stone not built at the origin is put on the ground, centered');
  check(Object.keys(S.layout([]).moves).length === 0 && Object.keys(S.layout(null).moves).length === 0, 'no stones: nothing moved');
}

{
  const T = S.tierOf;
  check(T('top', ['custom'], { id: 'shop-serp-base', name: 'Serp Top Base', family: 'profile' }) === 'base', 'a shop\'s own base item type goes in the base row');
  check(T('top', ['custom'], { id: 'x1', name: 'Sub-base', family: 'profile' }) === 'base' && T('top', [], { id: 'base2', name: 'Shop Slab', family: 'profile' }) === 'base', 'a sub-base, and an item type whose id says base');
  check(T('top', ['custom'], { id: 'x2', name: 'Baseline Die', family: 'upright' }) === 'top' && T('top', ['custom'], { id: 'x3', name: 'Vase', family: 'profile' }) === 'top', 'Baseline and Vase are not bases');
  check(T('top', ['die'], { id: 'base', name: 'Base', family: 'profile' }) === 'top' && T('top', ['custom'], { id: 'set-base', name: 'Base Set', family: 'assembly' }) === 'top', 'a die role or an assembly is left as it is');
  check(T('beside', ['custom'], { id: 'b', name: 'Base', family: 'profile' }) === 'beside' && T('base', ['base'], null) === 'base' && T('top', ['custom'], null) === 'top', 'other rows and a missing item type are left as they are');
  const r = S.layout([Object.assign({ id: 'die', tier: 'top' }, box(36, 8, 24)), Object.assign({ id: 'sb', tier: T('top', ['custom'], { id: 'shop-base', name: 'Shop Base', family: 'profile' }) }, box(48, 14, 8))]);
  check(near(r.moves.sb[1], 0) && near(r.moves.die[1], 8), 'the die stands on a shop\'s own base');
}
{
  // Sub-base + Base + Die as three Shape Builder stones: stacked, not side by side
  const r = S.layout([
    Object.assign({ id: 'base', tier: 'base', name: 'Base', kind: 'shop-base Base' }, box(42, 12, 8)),
    Object.assign({ id: 'sub', tier: 'base', name: 'Sub-base', kind: 'shop-subbase Sub-base' }, box(54, 18, 6)),
    Object.assign({ id: 'die', tier: 'top', name: 'Die' }, box(30, 6, 24))]);
  check(near(r.moves.sub[1], 0) && near(r.moves.base[1], 6) && near(r.moves.die[1], 14), 'sub-base on the ground, base on the sub-base, die on the base');
  check(near(r.moves.sub[0] + 27, 0) && near(r.moves.base[0] + 21, 0) && near(r.moves.die[0] + 15, 0), 'sub-base, base and die are centered');
  check(near(r.max[1], 38) && S.isSub({ kind: 'Sub Base' }) && S.isSub({ name: 'subbase' }) && !S.isSub({ name: 'Base', kind: 'base' }), 'the set is 38 in tall; sub-base words');
  const two = S.layout([Object.assign({ id: 'a', tier: 'base', name: 'Base' }, box(20, 6, 8)), Object.assign({ id: 'b', tier: 'base', name: 'Base' }, box(20, 6, 8))]);
  check(near(two.moves.a[1], 0) && near(two.moves.b[1], 0) && near(two.moves.b[0], 2), 'two bases with no sub-base stand side by side');
}

/* the face designs on the stone (p3-map.js): faces made as the Shape Builder makes them (sb-flatten.js facetsOf and
   layoutFacet: inches, y up, a face seen from outside the stone), a 24 x 8 x 30 tablet */
const M = require(path.join(here, 'p3-map.js'));
{
  const L = 24, W = 8, H = 30, V = (x, y) => ({ x, y });
  const rect = (w, h) => [V(0, 0), V(w, 0), V(w, h), V(0, h)];
  const fan = c => c.slice(2).map((_, i) => [0, i + 1, i + 2]);
  const lay = (key, shapes, pos) => {   // sb-app.js layoutFacet
    let x = 0, hmax = 0;
    const items = shapes.map(s => {
      const xs = s.poly.map(p => p.x), ys = s.poly.map(p => p.y), x0 = Math.min(...xs), y0 = Math.min(...ys), w = Math.max(...xs) - x0, hh = Math.max(...ys) - y0;
      const o = { sh: { poly: s.poly.map(p => V(p.x - x0, p.y - y0)), holes: [] }, x, w, h: hh, x0, y0, src: s }; x += w + 1; hmax = Math.max(hmax, hh); return o;
    });
    return M.facetData({ key, name: key, w: Math.max(0.01, x - 1), h: hmax, pos: pos || [0, 0, 0], items });
  };
  const mirrorX = (poly, w) => poly.map(p => V(w - p.x, p.y)).reverse();
  const at = (fd, u, v) => M.pointOnStone(fd, u, v);
  const same = (a, b) => !!a && a.every((x, k) => Math.abs(x - b[k]) < 1e-9);
  const front = lay('p.front', [{ poly: rect(L, H), holes: [], cap: q => [q.x - L / 2, q.y, W / 2], n: [0, 0, 1] }]);
  const back = lay('p.back', [{ poly: mirrorX(rect(L, H), L), holes: [], cap: q => [L / 2 - q.x, q.y, -W / 2], n: [0, 0, -1] }]);
  const left = lay('p.left', [{ poly: mirrorX(rect(W, H), W), holes: [], cap: q => [-L / 2, q.y, q.x - W / 2], n: [-1, 0, 0] }]);
  const right = lay('p.right', [{ poly: rect(W, H), holes: [], cap: q => [L / 2, q.y, W / 2 - q.x], n: [1, 0, 0] }]);
  check(same(at(front, 0, 0), [-12, 0, 4]) && same(at(front, 24, 30), [12, 30, 4]) && same(at(front, 6, 10), [-6, 10, 4]), 'front: the face page\'s bottom left is the stone\'s front bottom left, its top right the front top right');
  check(same(at(back, 0, 0), [12, 0, -4]) && same(at(back, 24, 30), [-12, 30, -4]), 'back: mirrored, its page\'s left is the stone\'s right end (seen from behind)');
  check(same(at(left, 0, 0), [-12, 0, -4]) && same(at(left, 8, 30), [-12, 30, 4]), 'left end: its page\'s left is the back (seen from the left)');
  check(same(at(right, 0, 0), [12, 0, 4]) && same(at(right, 8, 30), [12, 30, -4]), 'right end: its page\'s left is the front (seen from the right)');
  // a flat top, laid flat with the front at the bottom of its page (sb-flatten.js flatStrip: a level face has the back at the top)
  const top = lay('p.top', [{ poly: rect(L, W), holes: [], C: [0, H / 2, 0],
    quads: [{ p2: [V(0, 0), V(0, 8), V(24, 8), V(24, 0)], p3: [[-12, 30, 4], [-12, 30, -4], [12, 30, -4], [12, 30, 4]] }] }]);
  check(same(at(top, 0, 0), [-12, 30, 4]) && same(at(top, 24, 8), [12, 30, -4]) && same(at(top, 12, 4), [0, 30, 0]), 'top: front at the bottom of its page, back at the top');
  // a part set on another (a die on its base: pos)
  const raised = lay('d.front', [{ poly: rect(L, H), holes: [], cap: q => [q.x - L / 2, q.y, W / 2], n: [0, 0, 1] }], [0, 8, 1]);
  check(same(at(raised, 0, 0), [-12, 8, 5]), 'a part\'s place (pos) is added');
  // a face of two pieces laid side by side, 1 in apart (the second one's own x0)
  const two = lay('p.two', [
    { poly: rect(10, 5), holes: [], cap: q => [q.x, q.y, 0], n: [0, 0, 1] },
    { poly: [V(5, 0), V(9, 0), V(9, 3), V(5, 3)], holes: [], cap: q => [100 + q.x, q.y, 0], n: [0, 0, 1] }]);
  check(two.w === 15 && same(at(two, 11, 1), [105, 1, 0]) && same(at(two, 3, 2), [3, 2, 0]), 'a face of two pieces: the second piece\'s point comes from its own place');

  // the overlay: scale, offsets, outward normals, pushed 0.02 in out
  const fo = M.overlay(front, fan);
  const fb = M.boxOf(fo.pos);
  check(!fo.none && fo.count === 6, 'front overlay: two triangles');
  check(Math.abs(fb.min[0] + 12) < 1e-9 && Math.abs(fb.max[0] - 12) < 1e-9 && Math.abs(fb.max[1] - 30) < 1e-9 && Math.abs(fb.min[2] - 4.02) < 1e-9, 'front overlay: true size, 0.02 in out from the face');
  const nrmOk = (g, n) => { for (let i = 0; i < g.nrm.length; i += 3) if (Math.abs(g.nrm[i] - n[0]) > 1e-9 || Math.abs(g.nrm[i + 1] - n[1]) > 1e-9 || Math.abs(g.nrm[i + 2] - n[2]) > 1e-9) return false; return true; };
  check(nrmOk(fo, [0, 0, 1]) && nrmOk(M.overlay(back, fan), [0, 0, -1]) && nrmOk(M.overlay(left, fan), [-1, 0, 0]) && nrmOk(M.overlay(right, fan), [1, 0, 0]), 'every flat face\'s overlay faces out of the stone (front, back, ends), whichever way its outline runs');
  const uvAt = (g, p) => { for (let i = 0, j = 0; i < g.pos.length; i += 3, j += 2) if (Math.abs(g.pos[i] - p[0]) < 1e-6 && Math.abs(g.pos[i + 1] - p[1]) < 1e-6 && Math.abs(g.pos[i + 2] - p[2]) < 1e-6) return [g.uv[j], g.uv[j + 1]]; return null; };
  check(same(uvAt(fo, [-12, 0, 4.02]), [0, 0]) && same(uvAt(fo, [12, 30, 4.02]), [1, 1]), 'front overlay: the picture\'s bottom left on the front bottom left');
  const bo = M.overlay(back, fan);
  check(same(uvAt(bo, [12, 0, -4.02]), [0, 0]) && same(uvAt(bo, [-12, 30, -4.02]), [1, 1]), 'back overlay: mirrored as seen from behind');
  const to = M.overlay(top, fan);
  check(nrmOk(to, [0, 1, 0]) && same(uvAt(to, [-12, 30.02, 4]), [0, 0]) && same(uvAt(to, [12, 30.02, -4]), [1, 1]), 'top overlay: faces up, front edge at the bottom of the picture');
  check(M.aligned(M.boxOf(fo.pos), { min: [-12, 0, 4], max: [12, 30, 4] }), 'the front overlay lines up with the stone\'s front');
  check(!M.aligned(M.boxOf(fo.pos), { min: [-11.8, 0, 4], max: [12.2, 30, 4] }) && !M.aligned(M.boxOf(fo.pos), null), 'a shifted overlay (0.2 in) is caught');

  // a curved strip (a round top, 9 points round a half circle), its quads laid flat side by side
  const pts = [], n = 9;
  for (let i = 0; i < n; i++) { const t = Math.PI - i / (n - 1) * Math.PI; pts.push([12 * Math.cos(t), 24 + 12 * Math.sin(t)]); }
  let s0 = 0; const along = [0];
  for (let i = 1; i < n; i++) { s0 += Math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1]); along.push(s0); }
  const quads = [];
  for (let i = 0; i < n - 1; i++) quads.push({
    p2: [V(along[i], 0), V(along[i], 8), V(along[i + 1], 8), V(along[i + 1], 0)],
    p3: [[pts[i][0], pts[i][1], 4], [pts[i][0], pts[i][1], -4], [pts[i + 1][0], pts[i + 1][1], -4], [pts[i + 1][0], pts[i + 1][1], 4]] });
  const arch = lay('p.top', [{ poly: [V(0, 0), V(s0, 0), V(s0, 8), V(0, 8)], holes: [], quads, C: [0, 15, 0] }]);
  const ao = M.overlay(arch, fan);
  let outward = !ao.none, ordered = !ao.none;
  for (let i = 0; i < (ao.pos || []).length; i += 9) {
    const c = [0, 1, 2].map(k => (ao.pos[i + k] + ao.pos[i + 3 + k] + ao.pos[i + 6 + k]) / 3);
    if ((c[0] - 0) * ao.nrm[i] + (c[1] - 15) * ao.nrm[i + 1] + c[2] * ao.nrm[i + 2] <= 0) outward = false;
  }
  for (let i = 0, j = 0; i < (ao.pos || []).length; i += 3, j += 2) {
    // the point before its 0.02 in push, then the arc length to it: u must be that share of the curve
    const x = ao.pos[i] - ao.nrm[i] * M.PUSH, y = ao.pos[i + 1] - ao.nrm[i + 1] * M.PUSH;
    const k = pts.findIndex(p => Math.abs(p[0] - x) < 1e-6 && Math.abs(p[1] - y) < 1e-6);
    if (k < 0 || !(Math.abs(ao.uv[j] - along[k] / s0) < 1e-6)) ordered = false;
  }
  check(outward, 'a curved strip: every triangle faces out of the stone');
  check(ordered && Math.abs(arch.w - s0) < 1e-9, 'a curved strip: the picture runs round the curve in order, as long as the curve');

  // a face with no way to carry a design (rock pitch, the narrow faces round an edge: no cap, no quads)
  const edge = lay('p.edge', [{ poly: rect(L, 1), holes: [] }]);
  check(M.overlay(edge, fan).none === true && at(edge, 1, 0.5) === null, 'a face with no cap and no quads is left plain');
  check(M.facetData(null) === null && M.overlay(null, fan).none === true, 'no face: nothing');

  // a winged upright's back (sb-3d.js): the key's box is the main back and the wing backs set in 1 in behind it, wider
  const wback = lay('p.back', [{ poly: mirrorX(rect(16, H), 16), holes: [], cap: q => [8 - q.x, q.y, -W / 2], n: [0, 0, -1] }]);
  const wbo = M.boxOf(M.overlay(wback, fan).pos), wkb = { min: [-12, 0, -4], max: [12, 30, -3] };
  check(!M.aligned(wbo, wkb) && M.alignedIn(wbo, wkb, M.outOf(wback)), 'a winged back lines up with its key\'s box (the main back and the set-in wing backs)');
  check(!M.alignedIn(wbo, { min: [-12, 0, -3.8], max: [12, 30, -3] }, M.outOf(wback)) && !M.alignedIn(wbo, { min: [-6, 0, -4], max: [6, 30, -3] }, M.outOf(wback)) && !M.alignedIn(wbo, null, [0, 0, -1]),
    'a winged back off the back plane, or wider than its key\'s box, is caught');
  check(M.outOf(top) === null && JSON.stringify(M.outOf(front)) === '[0,0,1]', 'a flat face has one outward normal, a strip has none');
  // a wing face (laid flat with no cap): the front's cap on the wing's plane, 1 in in from the front
  const wing = lay('p.wingL', [{ poly: rect(4, 20), holes: [] }]), wkbox = { min: [-12, 0, 3], max: [-8, 20, 3] };
  const wc = M.wingCap(wing, [front, back], wkbox);
  check(!!wc && same(at(wc, 0, 0), [-12, 0, 3]) && same(at(wc, 4, 20), [-8, 20, 3]), 'a wing face: its page\'s corners on the wing\'s corners, set in from the front');
  const wo = wc && M.overlay(wc, fan);
  check(!!wo && !wo.none && nrmOk(wo, [0, 0, 1]) && M.aligned(M.boxOf(wo.pos), wkbox), 'a wing face\'s overlay faces out and lines up with the wing');
  check(M.overlay(wing, fan).none === true && M.wingCap(wing, [front], { min: [-12, 0, 2], max: [-8, 20, 3] }) === null && M.wingCap(wing, [back], wkbox) === null && M.wingCap(edge, [front], wkbox) === null,
    'a wing that is not flat, a stone with no front, or a face that is not a wing: not given a cap');
  check(M.facetData({ key: 'p.front', look: 'rock', w: 1, h: 1, items: [] }).look === 'rock' && front.look === '', 'a face keeps its finish look (rock pitch is left off)');

  // where the picture goes on the face's canvas: 10 px per inch, y flipped (the canvas's top row is the face's top)
  const r = M.composeRect(front, [2, 20, 10, 5], 10);
  check(r.cw === 240 && r.ch === 300 && r.dx === 20 && r.dy === 50 && r.dw === 100 && r.dh === 50, 'the picture is placed on the face canvas with y flipped');
  const big = M.composeRect(lay('big', [{ poly: rect(96, 30), holes: [], cap: q => [q.x, q.y, 0], n: [0, 0, 1] }]), [0, 0, 96, 30]);
  check(big.cw === 2048 && big.ch === 640, 'a face canvas is at most 2048 pixels long');
  check(M.composeRect(lay('small', [{ poly: rect(8, 4), holes: [], cap: q => [q.x, q.y, 0], n: [0, 0, 1] }]), [0, 0, 8, 4]).cw === 8 * 150, 'a small face is drawn at 150 pixels per inch');
  check(M.sameSize(front, 24.01, 29.99) && !M.sameSize(front, 24.1, 30) && M.sameSize(front, undefined, null), 'a face page within 0.02 in of the face fits');
}

// Make AR file (batch p3c): our .glb and .usdz written from a one-triangle stone and read back
{
  const X = require(path.join(here, 'p3-export.js')), G = require(path.join(here, 'p3-glb.js')), U = require(path.join(here, 'p3-usdz.js'));
  const close6 = (a, b) => Math.abs(a - b) < 1e-6;
  check(U.crc32(new TextEncoder().encode('123456789')) === 0xCBF43926, 'CRC32 of "123456789" is CBF43926');
  // a triangle 36 in wide and 36 in high, standing 10 in off the ground, with a granite picture
  const tri = {
    pos: [0, 10, 0, 36, 10, 0, 0, 46, 0], nrm: [0, 0, 1, 0, 0, 1, 0, 0, 1], uv: [0, 0, 1, 0, 0, 1], idx: [0, 1, 2],
    mat: { color: [1, 1, 1], rough: 0.3, tex: 0, wrap: 'repeat', double: true }
  };
  const png = new Uint8Array([137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3]);
  const sc = X.finish([tri, Object.assign({}, tri, { pos: tri.pos.map((v, i) => i % 3 === 2 ? v - 4 : v) })], [{ mime: 'image/png', bytes: png }]);
  const p = sc.meshes[0].pos;
  check(close6(p[3] - p[0], 0.9144) && close6(p[7] - p[1], 0.9144), '36 in is 0.9144 m');
  check(Math.min(p[1], p[4], p[7]) === 0, 'the lowest point is on the ground (y = 0)');
  check(close6(p[0], -0.4572) && close6(p[3], 0.4572) && close6(p[2], 0.0508), 'centered left to right and front to back');
  check(sc.materials.length === 1 && sc.meshes[1].mat === 0, 'two pieces with the same finish share one material');

  const glb = G.write(sc);
  check(G.check(glb) === null, 'the .glb passes its own check: ' + G.check(glb));
  const g = G.read(glb), prim = g.json.meshes[0].primitives[0];
  check(g.version === 2 && g.length === glb.length && glb.length % 4 === 0, '.glb: version 2, its length is the byte count');
  check(g.jsonLength % 4 === 0 && g.binLength % 4 === 0 && 20 + g.jsonLength + 8 + g.binLength === glb.length, '.glb: JSON and BIN chunks 4-byte aligned');
  check(glb[0] === 0x67 && glb[1] === 0x6C && glb[2] === 0x54 && glb[3] === 0x46, '.glb starts with "glTF"');
  const pa = g.json.accessors[prim.attributes.POSITION];
  check(!!pa.min && !!pa.max && close6(pa.max[0] - pa.min[0], 0.9144) && pa.min[1] === 0, '.glb: POSITION has min and max, in meters');
  check(close6(G.values(g, prim.attributes.POSITION)[3], 0.4572), '.glb: the points read back');
  const uv = G.values(g, prim.attributes.TEXCOORD_0);
  check(uv[1] === 1 && uv[5] === 0, '.glb: v runs down (1 - v)');
  check(JSON.stringify(G.values(g, prim.indices)) === '[0,1,2]' && g.json.accessors[prim.indices].componentType === 5123, '.glb: small meshes use 16-bit indices');
  const gm = g.json.materials[0];
  check(gm.pbrMetallicRoughness.metallicFactor === 0 && gm.pbrMetallicRoughness.roughnessFactor === 0.3 && gm.doubleSided === true && gm.alphaMode === 'OPAQUE', '.glb: material metal 0, roughness, two-sided');
  check(g.json.images[0].mimeType === 'image/png' && g.json.samplers[0].wrapS === 10497 && g.json.asset.version === '2.0', '.glb: picture, repeat, asset 2.0');
  const bad = glb.slice(); bad[8] ^= 1;
  check(G.check(bad) !== null, 'a .glb with a wrong length fails its check');
  const big = { pos: new Array(70000 * 3).fill(0).map((_, i) => i % 3 === 0 ? i : 0), idx: [0, 1, 69999], mat: {} };
  const gb = G.read(G.write(X.finish([big], [])));
  check(gb.json.accessors[gb.json.meshes[0].primitives[0].indices].componentType === 5125, '.glb: big meshes use 32-bit indices');

  const z = U.write(sc);
  check(U.check(z) === null, 'the .usdz passes its own check: ' + U.check(z));
  const e = U.read(z);
  check(e.length === 2 && e[0].name === 'proof.usda' && e[1].name === 'textures/t0.png', '.usdz: proof.usda first, then the picture');
  check(e.every(x => x.at % 64 === 0 && x.crcOk && x.stored), '.usdz: every entry stored, CRC right, its data at a multiple of 64 bytes');
  const text = new TextDecoder().decode(e[0].data);
  check(/metersPerUnit = 1/.test(text) && /upAxis = "Y"/.test(text) && /defaultPrim = "Root"/.test(text), '.usdz: meters, y up, Root');
  check(text.indexOf('point3f[] points = [(-0.4572, 0, 0.0508), (0.4572, 0, 0.0508), (-0.4572, 0.9144, 0.0508)]') >= 0, '.usdz: the points in meters');
  check(/asset inputs:file = @textures\/t0\.png@/.test(text) && /token inputs:wrapS = "repeat"/.test(text) && /UsdPreviewSurface/.test(text), '.usdz: the picture on the material');
  check(text.indexOf('texCoord2f[] primvars:st = [(0, 0), (1, 0), (0, 1)]') >= 0, '.usdz: st not flipped');
  check(Buffer.from(e[1].data).equals(Buffer.from(png)), '.usdz: the picture is kept as it is');
  let aligned = true;
  for (let n = 0; n < 140; n++) {
    const zz = U.zip([{ name: 'a.usda', data: new Uint8Array(n) }, { name: 'textures/' + 'x'.repeat(n % 17 + 1) + '.png', data: new Uint8Array(n % 5 + 1) }]);
    const ee = U.read(zz);
    if (!ee.every(x => x.at % 64 === 0 && x.crcOk)) aligned = false;
  }
  check(aligned, '.usdz: every entry 64-byte aligned for any name and size');
  const zb = z.slice(); zb[e[1].at] ^= 0xff;
  check(U.check(zb) !== null, 'a .usdz with a changed picture fails its CRC check');

  check(X.caption('0002-26-0052', ['Serp Top', 'Base']) === 'Order 0002-26-0052  ·  Serp Top, Base  ·  Colors are approximate', 'the picture\'s caption');
  check(X.caption(null, []) === 'Colors are approximate', 'a caption with no order or names');
  check(X.base64(new Uint8Array([1, 2, 3, 250])) === 'AQID+g==', 'pieces are sent as base64');

  // colors are passed as three.js r128 uses them (already linear), not decoded a second time
  const gray = X.finish([{ pos: tri.pos, idx: [0, 1, 2], mat: { color: [0.55, 0.55, 0.55], emissive: [0.3, 0.3, 0.3] } }], []);
  check(gray.materials[0].color[0] === 0.55 && gray.materials[0].emissive[0] === 0.3, 'AR colors are the colors on screen (got ' + gray.materials[0].color[0] + ', ' + gray.materials[0].emissive[0] + ')');
  const gg = G.read(G.write(gray));
  check(gg.json.materials[0].pbrMetallicRoughness.baseColorFactor[0] === 0.55, '.glb: the color as on screen');
  // a see-through picture keeps its own amount in the .usdz, as in the .glb
  const half = X.finish([Object.assign({}, tri, { mat: { color: [1, 1, 1], tex: 0, blend: true, alpha: 0.5 } })], [{ mime: 'image/png', bytes: png }]);
  const ht = new TextDecoder().decode(U.read(U.write(half))[0].data);
  check(/float4 inputs:scale = \(1, 1, 1, 0\.5\)/.test(ht) && /inputs:opacity\.connect/.test(ht), '.usdz: a see-through picture keeps its own amount');
  check(!/inputs:scale/.test(text), '.usdz: an untinted, solid picture has no scale');
}

/* round 14 (owner, 2026-12-08): assemblies and the designs that load by themselves */
{
  // an assembly (a die on a base) is ONE stone: layout moves it as a whole, so the die keeps the place typed on the base
  const asm = { id: 'asm', tier: 'base', min: [-24, -8, -7], max: [24, 24, 7] };
  const r = S.layout([asm]);
  const m = r.moves.asm;
  check(near(m[0], 0) && near(m[1], 8) && near(m[2], 0), 'an assembly is moved as a whole: onto the ground, centred');
  // a die set back 2 in on its base inside the assembly: its place relative to the base is the same after the move
  const die = { min: [-18, 0, 1], max: [18, 24, 5] }, base = { min: [-24, -8, -7], max: [24, 0, 7] };
  const moved = b => ({ min: b.min.map((v, k) => v + m[k]), max: b.max.map((v, k) => v + m[k]) });
  check(near(moved(die).min[1] - moved(base).max[1], 0) && near(moved(die).max[2] - moved(base).max[2], -2), 'an assembly\'s own setback and height stay as the builder made them');
  // a separate die stone still stands on an assembly as on any base row
  const two = S.layout([asm, Object.assign({ id: 'd2', tier: 'top' }, box(20, 6, 20))]);
  check(near(two.moves.d2[1], 32), 'a separate stone in the top row stands on the assembly');
}
{
  check(S.whenChanged({ busy: true }) === 'skip' && S.whenChanged({ saving: true }) === 'skip' && S.whenChanged({ hidden: true }) === 'skip' && S.whenChanged({}) === 'read',
    'changed: skipped while reading, saving or hidden, else the stones are read');
  check(S.afterRead('ab12cd34', 'ab12cd34') === false && S.afterRead('ab12cd34', 'ff00ff00') === true && S.afterRead(null, 'ab12cd34') === true && S.afterRead(null, null) === false,
    'changed: loads again only when the drawing mark changed');
}
{
  // edge strips: only a straight chamfer (exact) carries a design; a rounded or ogee strip, and an old facet that says
  // nothing about exact with no quads, stay plain; a sloping face with quads that says nothing is mapped as before
  const q = [{ p2: [{ x: 0, y: 0 }, { x: 10, y: 0 }, { x: 10, y: 1 }, { x: 0, y: 1 }], p3: [[0, 0, 1], [10, 0, 1], [10, 0.7, 0.3], [0, 0.7, 0.3]] }];
  const strip = exact => M.facetData({ key: 'main.chamferTop', w: 10, h: 1, items: [{ x: 0, w: 10, h: 1, x0: 0, y0: 0, src: { quads: q, C: [5, -5, 0], exact } }] });
  const tri = c => c.slice(2).map((_, i) => [0, i + 1, i + 2]);
  check(strip(true).items[0].kind === 'quads' && !M.overlay(strip(true), tri).none, 'a straight chamfer strip carries its design');
  check(strip(false).items[0].kind === 'none' && M.overlay(strip(false), tri).none === true && strip(false).items[0].exact === false, 'a rounded edge strip stays plain');
  const slope = M.facetData({ key: 'main.top', w: 10, h: 1, items: [{ x: 0, w: 10, h: 1, x0: 0, y0: 0, src: { quads: q, C: [5, -5, 0] } }] });
  check(slope.items[0].kind === 'quads' && slope.items[0].exact === null, 'a sloping face that does not say exact is mapped as before');
  const old = M.facetData({ key: 'main.edge', w: 10, h: 1, items: [{ x: 0, w: 10, h: 1, x0: 0, y0: 0, src: {} }] });
  check(old.items[0].kind === 'none', 'an edge with neither cap nor quads stays plain');
  // the 3D mesh keys of an assembly turned into the face pages' keys (bridge A2)
  check(M.faceKey('main.front') === 'main.front' && M.faceKey('main|main.front') === 'main.front' && M.faceKey('p2|main.front') === 'p2.front'
    && M.faceKey('p2|wingL.back') === 'p2-wingL.back' && M.faceKey('p2|p2.top') === 'p2.top' && M.faceKey('p3|p3-wingR.front') === 'p3-wingR.front',
    'mesh keys: main unchanged, p2, p2-wingL');
}

// owner, 2026-12-08: each face key's box on a built stone (P3Map.keyInfo, shared by the 3D Proof and the Shape Builder's own
// 3D view). The builder's view names the piece being worked on without "uid|": its keyOf adds the piece's uid first.
{
  const T = require(path.join(ui, 'shapebuilder', 'vendor', 'three.min.js'));
  const root = new T.Group(), G1 = new T.Group(), G2 = new T.Group();
  G2.position.set(0, 10, 0); root.add(G1); root.add(G2);
  const box = (key, x, y, z, w, h, d) => { const m = new T.Mesh(new T.BoxGeometry(w, h, d), new T.MeshStandardMaterial({ roughness: 0.3 })); m.position.set(x, y, z); m.userData = { key }; return m; };
  G1.add(box('main.front', 0, 5, 0, 24, 10, 1));     // the piece being worked on: the base (p2), keys without "uid|"
  G1.add(box('main.front', 20, 5, 0, 4, 10, 1));     // a set-in second mesh of the same face
  G2.add(box('main|main.front', 0, 15, 0, 20, 30, 1)); // the die (main), keyed "main|..." as another piece
  const art = new T.Mesh(new T.BoxGeometry(1, 1, 1)); art.userData = { key: 'main.front', p3art: true }; G1.add(art);   // a design already put on: not counted
  const keyOf = active => k => M.faceKey(k.indexOf('|') >= 0 || active === 'main' ? k : active + '|' + k);
  const r = M.keyInfo(T, root, keyOf('p2'));
  const near = (a, b) => a.every((v, i) => Math.abs(v - b[i]) < 1e-6);
  check(r.keyBoxes['p2.front'] && near(r.keyBoxes['p2.front'].min, [-12, 0, -0.5]) && near(r.keyBoxes['p2.front'].max, [22, 10, 0.5]) && r.keyParts['p2.front'] === 2,
    'keyInfo: the piece being worked on (p2) gets its own keys, both meshes counted, the design left out');
  check(r.keyBoxes['main.front'] && near(r.keyBoxes['main.front'].min, [-10, 10, -0.5]) && near(r.keyBoxes['main.front'].max, [10, 40, 0.5]) && r.keyParts['main.front'] === 1,
    'keyInfo: the other piece (main) keeps its place in the stone');
  check(r.rough['p2.front'] === 0.3, 'keyInfo: roughness read');
  const one = M.keyInfo(T, root);
  check(one.keyBoxes['main.front'] && one.keyParts['main.front'] === 3 && !one.keyBoxes['p2.front'], 'keyInfo: without keyOf the keys are read as the 3D Proof reads them');
  check(keyOf('main')('main.front') === 'main.front' && keyOf('p2')('wingL.back') === 'p2-wingL.back' && keyOf('p2')('p3|main.top') === 'p3.top', 'keyOf: the active piece named by its uid');
}

// owner, 2026-12-08: a design left off says why (dress -> dropped), and the walls of a hole through the stone (keyed
// "<face>~hole", sb-3d.js) no longer make the front's box as deep as the stone, so a design on a holed front lines up
{
  const T = require(path.join(ui, 'shapebuilder', 'vendor', 'three.min.js'));
  const V = (x, y) => ({ x, y }), rect = [V(0, 0), V(24, 0), V(24, 30), V(0, 30)];
  const fd = M.facetData({ key: 'h.front', name: 'Front', look: 'polished', w: 24, h: 30, pos: [0, 0, 0],
    items: [{ x: 0, w: 24, h: 30, x0: 0, y0: 0, src: { poly: rect, holes: [], cap: q => [q.x - 12, q.y, 4], n: [0, 0, 1] } }] });
  const G = new T.Group();
  const mesh = (key, w, h, d, x, y, z) => { const m = new T.Mesh(new T.BoxGeometry(w, h, d), new T.MeshStandardMaterial()); m.position.set(x, y, z); m.userData = { key }; G.add(m); };
  mesh('h.front', 24, 30, 0.0001, 0, 15, 4);
  mesh('h.front~hole', 2, 2, 8, 0, 15, 0);           // a hole's walls, the stone's whole depth
  const info = M.keyInfo(T, G);
  check(info.keyBoxes['h.front'] && Math.abs(info.keyBoxes['h.front'].min[2] - 4) < 1e-3 && !info.keyBoxes['h.front~hole'], 'keyInfo: a hole wall is not counted in its face\'s box');
  const built = Object.assign({ group: G, faces: [fd] }, info);
  const fakeCanvas = () => ({ width: 0, height: 0, getContext: () => ({ clearRect() {}, drawImage() {} }) });
  const opts = { T, canvas: fakeCanvas, load: () => Promise.resolve({}), into: new T.Group() };
  M.dress(built, [{ key: 'h.front', label: 'Front', url: 'x', rect: [0, 0, 24, 30], face: [24, 30] }], opts).then(r => {
    check(r.placed.length === 1 && r.placedKeys[0] === 'h.front' && !r.dropped.length, 'dress: a design on a holed front is placed: ' + JSON.stringify(r.dropped));
  }).catch(e => check(false, 'dress (holed front) threw: ' + e.message));
  M.dress(built, [{ key: 'h.front', label: 'Front', url: 'x', rect: [0, 0, 34.4, 23.2], face: [34.36, 23.21] },
    { key: 'h.gone', label: 'Back', url: 'y', rect: [0, 0, 1, 1], face: [1, 1] }], opts).then(r => {
    const d = r.dropped[0] || {};
    check(r.placed.length === 0 && r.dropped.length === 2 && d.reason === 'size' && d.key === 'h.front' && d.detail && d.detail.page[0] === 34.36 && d.detail.face[0] === 24,
      'dress: a size-mismatched face is dropped with reason size: ' + JSON.stringify(r.dropped));
    check(r.dropped[1].reason === 'gone' && r.notes.length === 2, 'dress: a page that is no face of the stone is dropped with reason gone');
  }).catch(e => check(false, 'dress (size) threw: ' + e.message));
  // owner, 2026-12-09 ("the engraving does not show"): a picture that does not load is said (reason picture, with why) and
  // nothing is put on the stone
  const into2 = new T.Group();
  M.dress(built, [{ key: 'h.front', label: 'Front', url: 'https://dcart.local/p3art/0a1b2c3d/1.png', rect: [0, 0, 24, 30], face: [24, 30] }],
    { T, canvas: fakeCanvas, load: () => Promise.reject(new Error('not loaded: dcart.local')), into: into2 }).then(r => {
    const d = r.dropped[0] || {};
    check(r.placed.length === 0 && !r.placedKeys.length && into2.children.length === 0 && d.reason === 'picture' && d.detail && d.detail.error === 'not loaded: dcart.local',
      'dress: a picture that does not load is dropped with reason picture and its error, nothing placed: ' + JSON.stringify(r.dropped));
  }).catch(e => check(false, 'dress (picture) threw: ' + e.message));
}

// owner, 2026-12-09: the face pictures come from the add-on's own host (another origin): loadImage asks for them with CORS,
// set before the address (else the canvas they are drawn on cannot be a texture), and a failed load says the host
{
  const order = [];
  const was = globalThis.Image;
  globalThis.Image = class {
    set crossOrigin(v) { order.push('crossOrigin=' + v); this._co = v; }
    get crossOrigin() { return this._co; }
    set src(v) { order.push('src'); setTimeout(() => this.onerror && this.onerror(new Error('x')), 0); }
  };
  M.loadImage('https://dcart.local/p3art/0a1b2c3d/1.png').then(() => check(false, 'loadImage: a failed picture resolved'), e => {
    check(order[0] === 'crossOrigin=anonymous' && order[1] === 'src', 'loadImage: crossOrigin is set before src: ' + order.join(','));
    check(/dcart\.local/.test(e.message), 'loadImage: a failed load names the host: ' + e.message);
  }).finally(() => { globalThis.Image = was; });
  check(M.hostOf('https://dcart.local/p3art/x/1.png') === 'dcart.local' && M.hostOf('::bad') !== undefined, 'hostOf: a picture address\'s host');
}

// owner, 2026-12-08 (Shape Builder Export 3D): a lost granite picture gives its face the picture's mean color (or a gray), never
// white; a face design with no picture is left out of the AR file
{
  const X = require(path.join(here, 'p3-export.js'));
  const tri = { pos: [0, 0, 0, 1, 0, 0, 0, 1, 0], uv: [0, 0, 1, 0, 0, 1], nrm: [0, 0, 1, 0, 0, 1, 0, 0, 1], idx: null };
  const sc = X.finish([Object.assign({ mat: { color: [1, 1, 1], tex: 0 } }, tri), Object.assign({ mat: { color: [1, 1, 1], tex: 1, blend: true } }, tri),
    Object.assign({ mat: { color: [1, 1, 1], tex: 2 } }, tri)],
    [{ mean: [0.2, 0.3, 0.4], design: false }, { mean: null, design: true }, { mean: null, design: false }]);
  check(sc.meshes.length === 2 && sc.images.length === 0, 'export: a design with no picture is left out, no image written for a lost one');
  check(sc.materials[sc.meshes[0].mat].color.join() === '0.2,0.3,0.4' && sc.materials[sc.meshes[1].mat].color[0] < 0.5 && !sc.materials[sc.meshes[0].mat].tex,
    'export: a lost granite picture gives its mean color, or a gray');
}

// owner, 2026-12-09 ("the 3D export did not render right on iPhone Quick Look"): a stone made as the old export had it (the
// back and ends pointing in, the front a fan of needles with a face of no size, the tablet bottom lying on the base top,
// points on one side of an edge only; the rock pitch finish on plain faces) comes out as one clean mesh for each stone, every face pointing out
{
  const X = require(path.join(here, 'p3-export.js')), G = require(path.join(here, 'p3-glb.js')), U = require(path.join(here, 'p3-usdz.js'));
  const Mx = require(path.join(here, 'p3-mesh.js'));
  const pol = { color: [0.3, 0.3, 0.3], rough: 0.2, tex: 0 }, rock = { color: [0.5, 0.5, 0.5], rough: 0.9, tex: 0 }, sawn = { color: [0.4, 0.4, 0.4], rough: 0.7 };
  // a face from its corners (counter-clockwise seen from n), flipped when inward
  const face = (pts, n, mat, piece, inward, extra) => {
    const pos = [].concat(...pts), nrm = [].concat(...pts.map(() => n)), uv = [].concat(...pts.map(p => [p[0] / 12, p[1] / 12]));
    const idx = []; for (let i = 1; i + 1 < pts.length; i++) inward ? idx.push(0, i + 1, i) : idx.push(0, i, i + 1);
    return Object.assign({ pos, nrm, uv, idx, mat, kind: 'stone', piece, pieceName: piece ? 'Base' : 'Tablet' }, extra || {});
  };
  // box faces; xs: the x of points along the front bottom edge (the old fan)
  const box = (x0, x1, y0, y1, z0, z1, piece, inward, mats) => [
    face([[x0, y0, z0], [x0, y1, z0], [x1, y1, z0], [x1, y0, z0]], [0, 0, -1], mats.back, piece, inward),
    face([[x0, y0, z0], [x0, y0, z1], [x0, y1, z1], [x0, y1, z0]], [-1, 0, 0], mats.side, piece, inward),
    face([[x1, y0, z0], [x1, y1, z0], [x1, y1, z1], [x1, y0, z1]], [1, 0, 0], mats.side, piece, inward),
    face([[x0, y1, z0], [x0, y1, z1], [x1, y1, z1], [x1, y1, z0]], [0, 1, 0], mats.top, piece, inward),
    face([[x0, y0, z0], [x1, y0, z0], [x1, y0, z1], [x0, y0, z1]], [0, -1, 0], sawn, piece, inward)];
  // the tablet front: a fan from its top left corner over 12 points on the bottom edge, one of them twice (no size)
  const fx = [-18, -15, -12, -9, -6, -6, -3, 0, 3, 6, 9, 12, 15, 18];
  const fan = [[-18, 32, 4]].concat(fx.map(x => [x, 8, 4]), [[18, 32, 4]]);
  const tablet = [face(fan, [0, 0, 1], pol, 0, false)].concat(box(-18, 18, 8, 32, -4, 4, 0, true, { back: pol, side: rock, top: rock }).map((f, i) => i === 0 ? face([[-18, 8, -4], [-18, 32, -4], [18, 32, -4], [18, 8, -4]], [0, 0, -1], pol, 0, true) : f));
  const base = [face([[-24, 0, 7], [24, 0, 7], [24, 8, 7], [-24, 8, 7]], [0, 0, 1], rock, 1, false)].concat(box(-24, 24, 0, 8, -7, 7, 1, false, { back: rock, side: rock, top: pol }));
  // the tablet's design on its front, 0.02 in out, wound the wrong way
  const art = { pos: [-10, 12, 4.02, -10, 28, 4.02, 10, 12, 4.02, 10, 28, 4.02], nrm: [0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1], uv: [0, 0, 0, 1, 1, 0, 1, 1], idx: [0, 1, 2, 2, 1, 3],
    mat: { color: [1, 1, 1], tex: 1, blend: true }, kind: 'art' };
  const before = Mx.statsOfParts(tablet.map((p, i) => ({ pos: p.pos, nrm: p.nrm, uv: p.uv, idx: p.idx, mat: i })));
  check(before.inward > 0 && before.volume < 0 && before.zero > 0 && before.tJunctions > 0 && before.slivers > 0,
    'the old tablet: faces in, inside out, a face of no size, points on one side of an edge, needles: ' + JSON.stringify(before));
  const imgs = [{ mime: 'image/jpeg', bytes: new Uint8Array([0xff, 0xd8, 0xff, 1]) }, { mime: 'image/png', bytes: new Uint8Array([137, 80, 78, 71, 13, 10, 26, 10]) }];
  const sc = X.finish(tablet.concat(base, [art]), imgs);
  const st = sc.meshes.filter(m => m.kind === 'stone');
  check(st.length === 2 && st.map(m => m.name).join() === 'Tablet,Base', 'Make AR file: one mesh for each stone, named: ' + sc.meshes.map(m => m.name).join());
  sc.report.stones.forEach(s => check(s.inward === 0 && s.disagree === 0 && s.zero === 0 && s.slivers === 0 && s.tJunctions === 0 && s.volume > 0,
    'Make AR file: ' + s.name + ' is clean: ' + JSON.stringify(s)));
  const rb = sc.report.stones.find(s => s.name === 'Base'), rt = sc.report.stones.find(s => s.name === 'Tablet');
  check(rb && rb.closed && rb.open === 0 && rt && !rt.closed, 'Make AR file: the base closed, the tablet open only where its bottom lay');
  check(sc.report.hidden === 2 && X.problems(sc.report) === null, 'Make AR file: the tablet bottom (2 faces, hidden on the base) left out: ' + sc.report.hidden);
  // owner, 2026-12-10: the open edges round a face left out on purpose are not a gap, and nothing is said; a face missing
  // from a stone is a gap, said in plain words (the file is still made)
  check(rt && rt.open > 0 && rt.leftOut === rt.open && rt.gaps === 0 && rb.gaps === 0 && X.gaps(sc.report) === '', 'Make AR file: the open edges round the tablet bottom are taken for a gap: ' + JSON.stringify(rt) + ' ' + X.gaps(sc.report));
  { const holed = X.finish(base.slice(0, 1).concat(base.slice(2)), imgs), hb = holed.report.stones[0], words = X.gaps(holed.report);
    check(hb && hb.open > 0 && hb.gaps === 1 && hb.leftOut === 0 && X.problems(holed.report) === null && /^Base is not quite closed: 1 small gap in its surface\. The file was made anyway; a 3D printer or an AR viewer may show it\.$/.test(words), 'Make AR file: a stone with a face missing is not said to have gaps: ' + JSON.stringify(hb) + ' ' + words); }
  check(st.every(m => m.groups.length >= 2 && m.groups.reduce((a, g) => a + g.count, 0) === m.idx.length / 3 && m.groups.every(g => sc.materials[g.mat] && !sc.materials[g.mat].double)),
    'Make AR file: one group for each finish, every face in one, none drawn from both sides');
  const design = sc.meshes.find(m => m.kind === 'art');
  if (design) {
    const p = design.pos, a = [p[3] - p[0], p[4] - p[1], p[5] - p[2]], b = [p[6] - p[0], p[7] - p[1], p[8] - p[2]];
    check(a[0] * b[1] - a[1] * b[0] > 0 && Math.abs(design.nrm[2] - 1) < 1e-6, 'Make AR file: the design faces out of the front, as its normal says');
    check(Math.abs(p[2] - (4.02 - 0) * 0.0254) < 1e-6 || Math.abs(p[2] - 0.0254 * 4.02) < 1e-4, 'Make AR file: the design 0.02 in in front of the face');
  } else check(false, 'Make AR file: the design is missing');
  const glb = G.write(sc), g = G.read(glb);
  check(G.check(glb) === null, 'the stones .glb passes its check: ' + G.check(glb));
  const gm = g.json.meshes.filter(m => /Tablet|Base/.test(m.name || ''));
  check(gm.length === 2 && gm.every(m => m.primitives.length >= 2) && g.json.materials.every(m => !m.doubleSided), '.glb: a mesh for each stone, a primitive for each finish, one side drawn');
  const z = U.write(sc), text = new TextDecoder().decode(U.read(z)[0].data);
  check(U.check(z) === null, 'the stones .usdz passes its check: ' + U.check(z));
  check(/def Mesh "Tablet"/.test(text) && /def Mesh "Base"/.test(text) && /interpolation = "faceVarying"/.test(text) && /def GeomSubset "M\d+"/.test(text)
    && /familyName = "materialBind"/.test(text) && /subsetFamily:materialBind:familyType = "partition"/.test(text) && !/doubleSided = 1/.test(text),
    '.usdz: a Mesh for each stone, normals per corner, a subset for each finish, one side drawn');
  const zb = new TextEncoder().encode(text.replace(/int\[\] indices = \[(\d+)/, 'int[] indices = [99999'));
  check(U.check(U.zip([{ name: 'proof.usda', data: zb }])) !== null, '.usdz check: a finish naming a face that is not there fails');
  check(() => { try { X.problems({ stones: [{ name: 'S', inward: 3, zero: 0, closed: true, volume: 1 }] }); return true; } catch (e) { return false; } }, 'problems runs');
  check(/faces point into the stone/.test(X.problems({ stones: [{ name: 'S', tris: 1000, inward: 30, zero: 0, closed: true, volume: 1 }] })), 'Make AR file stops on faces pointing in');
  { const w = []; check(X.problems({ stones: [{ name: 'S', tris: 2000, inward: 3, zero: 0, closed: true, volume: 1 }] }, m => w.push(m)) === null && w.length === 1, 'Make AR file: a few doubtful faces are only logged'); }

  // the pieces: ear clipping and flips, welding, T-junctions, hidden faces
  // (the sides come with a point every inch, as splitLong leaves them)
  const every = r => [].concat(...r.map((p, i) => { const q = r[(i + 1) % r.length], n = Math.round(Math.hypot(q[0] - p[0], q[1] - p[1])); return Array.from({ length: n }, (_, k) => [p[0] + (q[0] - p[0]) * k / n, p[1] + (q[1] - p[1]) * k / n]); }));
  const sq = every([[0, 0], [10, 0], [10, 10], [0, 10]]), hole = every([[3, 3], [3, 7], [7, 7], [7, 3]]);
  const tr = Mx.triangulate([sq, hole], { h: 1 });
  const ar = t => { const [A, B, C] = t.map(i => tr.pts[i]); return ((B[0] - A[0]) * (C[1] - A[1]) - (B[1] - A[1]) * (C[0] - A[0])) / 2; };
  check(tr && Math.abs(tr.tris.reduce((s, t) => s + ar(t), 0) - 84) < 1e-9 && tr.tris.every(t => ar(t) > 0)
    && Math.max(...tr.tris.map(t => Mx.aspectOf(...t.map(i => tr.pts[i].concat(0))))) < 4, 'triangulate: a square with a hole, area kept, all one way round, even triangles');
  const sliv = Mx.triangulate([[[0, 0], [10, 0], [10, 0.001], [5, 5], [0, 0.001]]]);
  check(sliv && sliv.tris.length === 3, 'triangulate: an outline with near-straight corners');
  const w = Mx.weld([0, 0, 0, 1, 0, 0, 0.0002, 0, 0, 1, 0.0001, 0]);
  check(w.P.length === 2 && w.map[2] === 0 && w.map[3] === 1, 'weld: points within 0.0008 in are one');
  const tj = { P: [[0, 0, 0], [2, 0, 0], [1, 1, 0], [1, 0, 0], [1, -1, 0]], T: [
    { v: [0, 1, 2], n: [[0, 0, 1], [0, 0, 1], [0, 0, 1]], uv: null, part: 0, mat: 0 },
    { v: [0, 4, 3], n: [[0, 0, 1], [0, 0, 1], [0, 0, 1]], uv: null, part: 0, mat: 0 },
    { v: [3, 4, 1], n: [[0, 0, 1], [0, 0, 1], [0, 0, 1]], uv: null, part: 0, mat: 0 }] };
  check(Mx.splitTJunctions(tj) === 1 && tj.T.length === 4 && tj.T.every(t => t.v.indexOf(3) >= 0 || !(t.v.indexOf(0) >= 0 && t.v.indexOf(1) >= 0)), 'T-junctions: a point on another face\'s side splits it');
  const cube = (x0, x1, y0, y1, nm) => Mx.fromParts(box(x0, x1, y0, y1, -2, 2, 0, false, { back: sawn, side: sawn, top: sawn }).map((p, i) => ({ pos: p.pos, nrm: p.nrm, uv: null, idx: p.idx, mat: i })));
  const lo = cube(-5, 5, 0, 2), hi = cube(-1, 1, 2, 4);
  check(Mx.dropHidden([lo, hi]) === 2 && hi.T.length === 8 && lo.T.length === 10, 'dropHidden: the bottom of a stone on another is left out, the top it sits on kept');

  // review 2026-12-09: (1) parts that overlap inside one stone, (2) a curve cut by a notch, (3) the stones made once whatever the
  // pictures' size, (4) a loose sheet just off a face, (5) a hole in the face a stone sits on
  {
    const two = box(0, 10, 0, 10, 0, 4, 0, false, { back: sawn, side: sawn, top: sawn }).concat(box(3, 7, 0, 12, -1, 5, 0, true, { back: sawn, side: sawn, top: sawn }))
      .concat([face([[0, 10, 4], [0, 0, 4], [10, 0, 4], [10, 10, 4]].reverse(), [0, 0, 1], sawn, 0, false), face([[3, 0, 5], [7, 0, 5], [7, 12, 5], [3, 12, 5]], [0, 0, 1], sawn, 0, true)]);
    const S = Mx.clean([{ parts: two.map(p => ({ pos: p.pos, nrm: p.nrm, uv: null, idx: p.idx, mat: 0 })), name: 'X' }])[0];
    const inA = q => q[0] > 0 && q[0] < 10 && q[1] > 0 && q[1] < 10 && q[2] > 0 && q[2] < 4, inB = q => q[0] > 3 && q[0] < 7 && q[1] > 0 && q[1] < 12 && q[2] > -1 && q[2] < 5;
    let vis = 0, wrong = 0;
    S.T.forEach(t => {
      const [A, B, C] = t.v.map(i => S.P[i]), c = [(B[1] - A[1]) * (C[2] - A[2]) - (B[2] - A[2]) * (C[1] - A[1]), (B[2] - A[2]) * (C[0] - A[0]) - (B[0] - A[0]) * (C[2] - A[2]), (B[0] - A[0]) * (C[1] - A[1]) - (B[1] - A[1]) * (C[0] - A[0])];
      const l = Math.hypot(c[0], c[1], c[2]), m = [0, 1, 2].map(k => (A[k] + B[k] + C[k]) / 3), fr = m.map((x, k) => x + c[k] / l * 1e-3), bk = m.map((x, k) => x - c[k] / l * 1e-3);
      const inU = q => inA(q) || inB(q); if (inU(fr) && inU(bk)) return; vis++; if (inU(fr) && !inU(bk)) wrong++;
    });
    const so = Mx.stats(S);
    check(vis > 100 && wrong === 0 && so.inward === 0, 'two parts overlapping in one stone: every face seen points out (' + wrong + ' of ' + vis + '), stats ' + so.inward);
  }
  {
    // a curved strip with corners of its own (a cut redrew it): smooth keeps its own normals
    const pos = [], nrm = [];
    for (let i = 0; i < 8; i++) { const a0 = i / 8 * Math.PI / 2, a1 = (i + 1) / 8 * Math.PI / 2, P0 = [Math.cos(a0) * 10, Math.sin(a0) * 10], P1 = [Math.cos(a1) * 10, Math.sin(a1) * 10];
      [[P0, 0, a0], [P1, 0, a1], [P1, 4, a1], [P0, 0, a0], [P1, 4, a1], [P0, 4, a0]].forEach(([p, z, a]) => { pos.push(p[0], p[1], z); nrm.push(Math.cos(a), Math.sin(a), 0); }); }
    const sc2 = X.finish([{ pos, nrm, uv: null, idx: null, mat: sawn, kind: 'stone', piece: 0, smooth: true }], []);
    const cn = sc2.meshes[0].cnrm; let curved = 0; for (let i = 0; i < cn.length; i += 9) if (Math.abs(cn[i] - cn[i + 3]) > 1e-3 || Math.abs(cn[i + 1] - cn[i + 4]) > 1e-3) curved++;
    check(curved > 0, 'Make AR file: a curve with corners of its own keeps its round normals');
  }
  {
    // the stones are made once for the two picture sizes (arFiles' cache)
    const cache = {}, parts = tablet.concat(base, [art]);
    const s1 = X.finish(parts, imgs, cache), made = cache.stones, s2 = X.finish(parts, imgs, cache);
    check(made && cache.stones === made && s2.meshes.length === s1.meshes.length && s2.meshes.every((m, i) => m.idx.length === s1.meshes[i].idx.length && m.pos.length === s1.meshes[i].pos.length),
      'Make AR file: the stones are made once, the same both times');
    const s3 = X.finish(parts, [{ mean: [0.3, 0.3, 0.3] }, imgs[1]], cache);
    check(s3.meshes.filter(m => m.kind === 'stone').every(m => !m.cuv || m.groups.some(g => s3.materials[g.mat].tex)) && s3.images.length === 1,
      'Make AR file: a granite picture lost on the second try leaves its faces gray, with no picture and no uv asked for');
  }
  {
    // a loose sheet just off a face (a cut's fallback skin), wound in, its normals out: no ray can judge it, the normals say
    const sheet = { P: [[0, 0, 0], [10, 0, 0], [10, 10, 0], [0, 10, 0]], T: [
      { v: [0, 2, 1], n: [[0, 0, 1], [0, 0, 1], [0, 0, 1]], uv: null, part: 0, mat: 0 }, { v: [0, 3, 2], n: [[0, 0, 1], [0, 0, 1], [0, 0, 1]], uv: null, part: 0, mat: 0 }] };
    Mx.orientMesh(sheet);
    check(sheet.T.every(t => { const [A, B, C] = t.v.map(i => sheet.P[i]); return (B[0] - A[0]) * (C[1] - A[1]) - (B[1] - A[1]) * (C[0] - A[0]) > 0; }), 'a loose sheet faces the way its normals say');
  }
  {
    // a hole in the base top under the tablet's bottom: the bottom stays
    const top = [[-24, 7], [2, 7], [2, -7], [-24, -7]], ring = [[[-24, -7], [2, -7], [2, 7], [-24, 7]], [[4, -7], [24, -7], [24, 7], [4, 7]], [[2, -7], [4, -7], [4, -1], [2, -1]], [[2, 1], [4, 1], [4, 7], [2, 7]]];
    const holed = Mx.fromParts(ring.map(r => face(r.map(p => [p[0], 8, p[1]]).reverse(), [0, 1, 0], sawn, 1, false)).map(p => ({ pos: p.pos, nrm: p.nrm, uv: null, idx: p.idx, mat: 0 })));
    const tb = Mx.fromParts([face([[-18, 8, -4], [18, 8, -4], [18, 8, 4], [-18, 8, 4]], [0, -1, 0], sawn, 0, false)].map(p => ({ pos: p.pos, nrm: p.nrm, uv: null, idx: p.idx, mat: 0 })));
    const up = holed.T.every(t => { const [A, B, C] = t.v.map(i => holed.P[i]); return (B[2] - A[2]) * (C[0] - A[0]) - (B[0] - A[0]) * (C[2] - A[2]) > 0; });
    const tbDown = tb.T.every(t => { const [A, B, C] = t.v.map(i => tb.P[i]); return (B[2] - A[2]) * (C[0] - A[0]) - (B[0] - A[0]) * (C[2] - A[2]) < 0; });
    check(up && tbDown && Mx.dropHidden([tb, holed]) === 0 && tb.T.length === 2, 'dropHidden: a tablet bottom over a hole in the base top is kept');
    const whole = Mx.fromParts([face([[-24, 8, 7], [24, 8, 7], [24, 8, -7], [-24, 8, -7]], [0, 1, 0], sawn, 1, false)].map(p => ({ pos: p.pos, nrm: p.nrm, uv: null, idx: p.idx, mat: 0 })));
    const tb2 = Mx.fromParts([face([[-18, 8, -4], [18, 8, -4], [18, 8, 4], [-18, 8, 4]], [0, -1, 0], sawn, 0, false)].map(p => ({ pos: p.pos, nrm: p.nrm, uv: null, idx: p.idx, mat: 0 })));
    check(Mx.dropHidden([tb2, whole]) === 2, 'dropHidden: the same bottom on a whole base top goes');
  }
}

// owner, 2026-12-09 ("sink the text into or the panels (based on the type) into the model"): the carving maps (p3-carve.js)
{
  const K = require(path.join(here, 'p3-carve.js'));
  const near2 = (a, b, t) => Math.abs(a - b) <= t;
  // the distance transform against brute force on a random 32 x 32 mask (and the nearest pixel it names)
  {
    const w = 32, h = 32, f = new Uint8Array(w * h);
    let seed = 7; const rnd = () => (seed = (seed * 1103515245 + 12345) & 0x7fffffff) / 0x7fffffff;
    for (let i = 0; i < w * h; i++) f[i] = rnd() < 0.05 ? 1 : 0;
    f[100] = 1;
    const r = K.edt(f, w, h, true); let bad = 0;
    for (let i = 0; i < w * h; i++) {
      let b = Infinity;
      for (let j = 0; j < w * h; j++) if (f[j]) { const dx = i % w - j % w, dy = ((i / w) | 0) - ((j / w) | 0); b = Math.min(b, dx * dx + dy * dy); }
      const a = r.at[i], ax = i % w - a % w, ay = ((i / w) | 0) - ((a / w) | 0);
      if (Math.abs(r.d2[i] - b) > 1e-6 || ax * ax + ay * ay !== b || !f[a]) bad++;
    }
    check(bad === 0, 'carve: the distance transform matches brute force (' + bad + ' wrong)');
  }
  const PX = 0.01;                                   // 100 pixels to the inch
  const grid = (w, h, paint) => { const g = new Uint8Array(w * h); for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) g[y * w + x] = (paint(x, y) || 0) * K.STEP; return g; };
  const classes = [{ id: 1, cls: 'vcut', profile: 'v', depth: 0.125 }, { id: 2, cls: 'sunkpanel', profile: 'floor', depth: 0.25 },
    { id: 3, cls: 'polish', profile: 'keep', depth: 0 }, { id: 4, cls: 'raisedR', profile: 'roundRaised', depth: 0.125 }, { id: 5, cls: 'vcut', profile: 'v', depth: 0.02 }];
  // a V-cut bar 40 x 10 px (0.4 x 0.1 in): the centre at its half width (0.05 in, under the 1/8 in depth), 0 at its edge, symmetric
  {
    const w = 60, h = 30, g = grid(w, h, (x, y) => x >= 10 && x < 50 && y >= 10 && y < 20 ? 1 : 0);
    const H = K.heights(K.decode(g, null, w, h), w, h, classes, PX), col = y => H[y * w + 30];
    check(near2(col(14), -0.05, PX) && near2(col(15), -0.05, PX), 'carve: a V-cut bar is cut to its half width at its centre: ' + col(14).toFixed(4));
    check(col(10) > -PX - 1e-9 && col(9) === 0 && col(20) === 0, 'carve: a V-cut bar is 0 outside and about 0 at its edge');
    check([0, 1, 2, 3, 4].every(k => near2(col(10 + k), col(19 - k), 1e-9)), 'carve: a V-cut bar is symmetric across its width');
    const g2 = grid(w, h, (x, y) => x >= 10 && x < 50 && y >= 10 && y < 20 ? 5 : 0), H2 = K.heights(K.decode(g2, null, w, h), w, h, classes, PX);
    check(near2(H2[15 * w + 30], -0.02, 1e-9), 'carve: a wide stroke is cut no deeper than its depth');
    // the occlusion: 0..1, lower in the cut, 1 off the design
    const O = K.occlusion(H, null, w, h, PX);
    check(O.vals.every(v => v >= 0 && v <= 1) && O.vals[15 * w + 30] < 0.9 && O.vals[2 * w + 2] === 1, 'carve: the occlusion is within 0..1, darker in a cut, 1 off the design');
    // review 2026-12-09: the ao map carries only its share (AO_MAP), the colours the rest: never darkened twice
    const Oh = K.occlusion(H, null, w, h, PX, K.AO_MAP), cIn = 15 * w + 30;
    check(K.AO_MAP === 0.5 && Math.abs(Oh.rgba[cIn * 4] / 255 - (1 - 0.5 * (1 - O.vals[cIn]))) < 0.01 && Oh.rgba[(2 * w + 2) * 4] === 255 && Oh.vals[cIn] === O.vals[cIn],
      'carve: the ao map is at half strength (' + Oh.rgba[cIn * 4] + '), its values whole');
    // the normals: unit length, flat off the design, the walls leaning out of the cut
    const N = K.normals(H, w, h, PX); let unit = true;
    for (let i = 0; i < w * h; i++) { const v = [0, 1, 2].map(k => N[i * 4 + k] / 127.5 - 1); if (Math.abs(Math.hypot(v[0], v[1], v[2]) - 1) > 0.02) unit = false; }
    const o = (x, y) => (y * w + x) * 4;
    check(unit, 'carve: every normal is of unit length');
    check(N[o(2, 2)] === 128 && N[o(2, 2) + 1] === 128 && N[o(2, 2) + 2] === 255, 'carve: off the design the normal is flat (128, 128, 255)');
    check(N[o(30, 11) + 1] < 120 && N[o(30, 18) + 1] > 136, 'carve: the upper wall of a cut leans down, the lower wall leans up (+y up the picture)');
  }
  // a sunk panel: a flat floor at 1/4 in, its wall within 0.04 in of its edge
  {
    const w = 80, h = 80, g = grid(w, h, (x, y) => x >= 10 && x < 70 && y >= 10 && y < 70 ? 2 : 0);
    const H = K.heights(K.decode(g, null, w, h), w, h, classes, PX);
    let floor = true, wall = true;
    for (let y = 10; y < 70; y++) for (let x = 10; x < 70; x++) {
      const d = Math.min(x - 10, 69 - x, y - 10, 69 - y) * PX;
      if (d >= 0.04 && Math.abs(H[y * w + x] + 0.25) > 1e-6) floor = false;
      if (d < 0.04 - PX && !(H[y * w + x] > -0.25)) wall = false;
    }
    check(floor, 'carve: a sunk panel has a flat floor at 1/4 in');
    check(wall, 'carve: a sunk panel\'s wall is within 0.04 in of its edge');
    // review 2026-12-09: at a coarse scale (0.05 in a pixel) the wall is still 2 pixels wide, never a 1-pixel step
    const PXC = 0.05, Hc = K.heights(K.decode(g, null, w, h), w, h, classes, PXC);
    check(Hc[40 * w + 10] > -0.25 + 1e-6 && Hc[40 * w + 10] < 0 && near2(Hc[40 * w + 12], -0.25, 1e-6), 'carve: a coarse sunk panel\'s wall is at least 2 pixels wide: ' + Hc[40 * w + 10].toFixed(4));
    // a polish letter left in a sunk panel stays at the face (0); a V-cut letter in it is cut into the panel's floor
    const g2 = grid(w, h, (x, y) => x >= 30 && x < 50 && y >= 30 && y < 50 ? 3 : x >= 10 && x < 70 && y >= 10 && y < 70 ? 2 : 0);
    const H2 = K.heights(K.decode(g2, null, w, h), w, h, classes, PX);
    check(H2[40 * w + 40] === 0 && H2[35 * w + 31] === 0 && near2(H2[20 * w + 40], -0.25, 1e-6), 'carve: a polish letter in a sunk panel stays at the face, the floor round it at 1/4 in');
    const g3 = grid(w, h, (x, y) => x >= 30 && x < 50 && y >= 36 && y < 44 ? 1 : x >= 10 && x < 70 && y >= 10 && y < 70 ? 2 : 0);
    const H3 = K.heights(K.decode(g3, null, w, h), w, h, classes, PX);
    check(H3[40 * w + 40] < -0.25 - 0.02 && near2(H3[34 * w + 40], -0.25, 1e-6), 'carve: a V-cut letter in a sunk panel is cut into its floor, the floor next to it stays flat: ' + H3[40 * w + 40].toFixed(4));
  }
  // a band wrapped round the tablet's corner (docs\BandBuilder-Plan.md B5 step 9, 2026-12-14): a sunk band and a V-cut bar
  // that run to the picture's left border; with that border open they carry on across it, no wall there, their other walls kept
  {
    const w = 60, h = 40, g = grid(w, h, (x, y) => y >= 10 && y < 30 && x < 50 ? 2 : 0);
    const shut = K.heights(K.decode(g, null, w, h), w, h, classes, PX), open = K.heights(K.decode(g, null, w, h), w, h, classes, PX, ['left']);
    check(shut[20 * w] > -0.25 + 1e-6, 'carve: a sunk band at a closed border has a wall there: ' + shut[20 * w].toFixed(4));
    check(near2(open[20 * w], -0.25, 1e-6) && near2(open[20 * w + 1], -0.25, 1e-6), 'carve: a sunk band at an open border runs on at its floor, no wall: ' + open[20 * w].toFixed(4));
    check(open[20 * w + 49] > -0.25 + 1e-6 && open[10 * w] > -0.25 + 1e-6 && open[29 * w + 5] > -0.25 + 1e-6, 'carve: an open border keeps the band\'s own walls (its end, its top and bottom)');
    const gv = grid(w, h, (x, y) => y >= 15 && y < 25 && x < 40 ? 1 : 0);
    const vs = K.heights(K.decode(gv, null, w, h), w, h, classes, PX), vo = K.heights(K.decode(gv, null, w, h), w, h, classes, PX, ['left', 'nope']);
    check(vs[19 * w] > -PX - 1e-9 && near2(vo[19 * w], vo[19 * w + 20], 1e-9), 'carve: a V-cut bar carried on across an open border is cut full at it');
    const b = K.build(gv, null, w, h, classes, PX, { open: ['left'] });
    check(near2(b.H[19 * w], vo[19 * w], 1e-9), 'carve: build passes the open borders on');
    check(Array.from(K.heights(K.decode(g, null, w, h), w, h, classes, PX, null)).every((v, i) => v === shut[i]), 'carve: no open borders is as before');
  }
  // a round raised disc stands out of the face
  {
    const w = 60, h = 60, g = grid(w, h, (x, y) => (x - 30) * (x - 30) + (y - 30) * (y - 30) < 400 ? 4 : 0);
    const H = K.heights(K.decode(g, null, w, h), w, h, classes, PX);
    check(H[30 * w + 30] > 0.1 && Math.min.apply(null, Array.from(H)) >= 0, 'carve: a round raised disc stands out (' + H[30 * w + 30].toFixed(3) + ' in)');
  }
  // the mask: gray id * 17 (no blending), a clear pixel is no design, an unknown id is no class
  {
    const ids = K.decode(new Uint8Array([0, 17, 34, 255, 34]), new Uint8Array([255, 255, 255, 255, 0]), 5, 1);
    check(ids[0] === 0 && ids[1] === 1 && ids[2] === 2 && ids[3] === 15 && ids[4] === 0, 'carve: the mask grays decode to class ids');
    check(K.table([{ id: 1, profile: 'nope', depth: 1 }, { id: 2, profile: 'v', depth: 5 }])[2].depth === 1 && K.table([{ id: 1, profile: 'nope' }])[1] === null, 'carve: depths are kept within 1 in, an unknown profile is no class');
    check(K.scaleFor(1000, 1000) === 1 && K.scaleFor(2048, 2048) < 1 && Math.round(2048 * K.scaleFor(2048, 2048)) ** 2 <= K.BUDGET + 4096, 'carve: a big face\'s maps are made smaller');
  }
  // a slope rising to the picture's top: its normal leans down the picture (green under 128) and the .glb puts the picture's
  // top row (glTF v = 0) at the face's top, so the same picture is right in three.js, the .glb and the .usdz
  {
    const w = 8, h = 8, H = new Float32Array(w * h);
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) H[y * w + x] = (h - y) * 0.001;
    const N = K.normals(H, w, h, PX);
    check(N[(4 * w + 4) * 4 + 1] < 128 && N[(4 * w + 4) * 4] === 128, 'carve: a slope rising up the picture leans its normal down (green ' + N[(4 * w + 4) * 4 + 1] + ')');
  }
  // the PNG writer and reader (node only: the sample export)
  {
    const zlib = require('zlib'), px = new Uint8ClampedArray(3 * 2 * 4).map((_, i) => (i * 37) & 255);
    const back = K.png.decode(zlib, K.png.encode(zlib, 3, 2, px));
    check(back.w === 3 && back.h === 2 && back.rgba.every((v, i) => v === px[i]), 'carve: a PNG written is read back the same');
  }
  // the AR files: a carved design's maps as glTF normalTexture, occlusionTexture and metallicRoughnessTexture (each picture
  // once, on the design's uv) and as USD inputs:normal (raw, scale 2 bias -1), inputs:occlusion and metallic
  {
    const X = require(path.join(here, 'p3-export.js')), G = require(path.join(here, 'p3-glb.js')), U = require(path.join(here, 'p3-usdz.js'));
    const png = n => ({ mime: 'image/png', bytes: new Uint8Array([137, 80, 78, 71, 13, 10, 26, 10, n, n, n]) });
    const art = { kind: 'art', pos: [0, 10, 0.02, 36, 10, 0.02, 0, 46, 0.02], nrm: [0, 0, 1, 0, 0, 1, 0, 0, 1], uv: [0, 0, 1, 0, 0, 1], idx: [0, 1, 2],
      mat: { color: [1, 1, 1], rough: 0.4, tex: 0, wrap: 'clamp', blend: true, ntex: 1, aotex: 2, mrtex: 3 } };
    const flat = Object.assign({}, art, { uv: null, pos: art.pos.map((v, i) => i % 3 === 0 ? v + 40 : v) });
    const sc = X.finish([art, flat], [png(1), png(2), png(3), png(4)]);
    const carvedMat = sc.materials[sc.meshes[0].mat], flatMat = sc.materials[sc.meshes[1].mat];
    check(carvedMat.ntex && carvedMat.aotex && carvedMat.mrtex && carvedMat.metal === 1 && !flatMat.ntex && !flatMat.aotex && !flatMat.tex,
      'carve: the design keeps its maps; a mesh with no uv keeps none');
    const glb = G.write(sc), g = G.read(glb), j = g.json, m0 = j.materials[j.meshes[0].primitives[0].material];
    check(G.check(glb) === null, 'carve: the .glb passes its check: ' + G.check(glb));
    check(m0.normalTexture && j.textures[m0.normalTexture.index] && m0.occlusionTexture && j.textures[m0.occlusionTexture.index]
      && m0.pbrMetallicRoughness.metallicRoughnessTexture && m0.pbrMetallicRoughness.metallicFactor === 1, 'carve: the .glb material names its normal, occlusion and metal textures');
    check(j.images.length === 4 && new Set(j.textures.map(t => t.source)).size === 4, 'carve: each picture is in the .glb once');
    check(j.bufferViews.every(v => (v.byteOffset || 0) % 4 === 0), 'carve: every buffer view is 4-byte aligned');
    check(j.meshes[1].primitives.every(p => p.attributes.TEXCOORD_0 != null || !(j.materials[p.material] || {}).normalTexture), 'carve: no texture without a uv');
    const topV = G.values(g, j.meshes[0].primitives[0].attributes.TEXCOORD_0)[5];
    check(Math.abs(topV) < 1e-6, 'carve: the face\'s top (v = 1) is the picture\'s top row in the .glb (v = 0)');
    const bad = JSON.parse(JSON.stringify(j)); bad.materials[0].normalTexture = { index: 99 };
    const enc = new TextEncoder().encode(JSON.stringify(bad)), pad = (4 - enc.length % 4) % 4, jb = new Uint8Array(enc.length + pad).fill(0x20); jb.set(enc);
    const bb = new Uint8Array(20 + jb.length + 8 + g.binLength), dv = new DataView(bb.buffer);
    dv.setUint32(0, 0x46546C67, true); dv.setUint32(4, 2, true); dv.setUint32(8, bb.length, true); dv.setUint32(12, jb.length, true); dv.setUint32(16, 0x4E4F534A, true);
    bb.set(jb, 20); dv.setUint32(20 + jb.length, g.binLength, true); dv.setUint32(24 + jb.length, 0x004E4942, true); bb.set(g.bin, 28 + jb.length);
    check(/texture that is not there/.test(G.check(bb) || ''), 'carve: a .glb naming a missing texture fails its check');
    const usdz = U.write(sc), text = U.usda(sc);
    check(U.check(usdz) === null, 'carve: the .usdz passes its check: ' + U.check(usdz));
    check(/normal3f inputs:normal\.connect = </.test(text) && /float inputs:occlusion\.connect = <[^>]*Occlusion\.outputs:r>/.test(text) && /float inputs:metallic\.connect = /.test(text)
      && /sourceColorSpace = "raw"/.test(text) && /float4 inputs:scale = \(2, 2, 2, 1\)/.test(text) && /float4 inputs:bias = \(-1, -1, -1, 0\)/.test(text),
      'carve: the .usda connects the normal (raw, scale 2, bias -1), the occlusion and the metal');
    check(U.read(usdz).every(e => e.at % 64 === 0) && [...text.matchAll(/@([^@]+)@/g)].every(a => U.read(usdz).some(e => e.name === a[1])), 'carve: the .usdz entries are 64-byte aligned and every picture named is in it');
    const short = U.zip([{ name: 'proof.usda', data: new TextEncoder().encode(text) }]);
    check(/not in the file/.test(U.check(short) || ''), 'carve: a .usdz missing a picture it names fails its check');
  }
  // dress: a design with a mask is shown carved (normal, occlusion and leaf maps on the second uv); a mask that cannot be read
  // leaves it flat with a note, never left off
  {
    const T = require(path.join(ui, 'shapebuilder', 'vendor', 'three.min.js'));
    const V = (x, y) => ({ x, y }), rect = [V(0, 0), V(10, 0), V(10, 10), V(0, 10)];
    const fd = M.facetData({ key: 'c.front', name: 'Front', look: 'polished', w: 10, h: 10, pos: [0, 0, 0],
      items: [{ x: 0, w: 10, h: 10, x0: 0, y0: 0, src: { poly: rect, holes: [], cap: q => [q.x - 5, q.y, 2], n: [0, 0, 1] } }] });
    const G = new T.Group(), box = new T.Mesh(new T.BoxGeometry(10, 10, 0.0001), new T.MeshStandardMaterial()); box.position.set(0, 5, 2); box.userData = { key: 'c.front' }; G.add(box);
    const built = Object.assign({ group: G, faces: [fd] }, M.keyInfo(T, G));
    // a canvas with pixels (nearest drawing), enough for dress
    const pixCanvas = () => {
      const c = { width: 0, height: 0, data: null };
      const buf = () => { if (!c.data || c.data.length !== c.width * c.height * 4) c.data = new Uint8ClampedArray(c.width * c.height * 4); return c.data; };
      c.getContext = () => ({
        clearRect() { buf().fill(0); },
        drawImage(img, dx, dy, dw, dh) {
          const d = buf();
          for (let y = Math.max(0, Math.floor(dy)); y < Math.min(c.height, Math.ceil(dy + dh)); y++) for (let x = Math.max(0, Math.floor(dx)); x < Math.min(c.width, Math.ceil(dx + dw)); x++) {
            const sx = Math.min(img.width - 1, Math.floor((x + 0.5 - dx) / dw * img.width)), sy = Math.min(img.height - 1, Math.floor((y + 0.5 - dy) / dh * img.height));
            for (let k = 0; k < 4; k++) d[(y * c.width + x) * 4 + k] = img.rgba[(sy * img.width + sx) * 4 + k];
          }
        },
        getImageData(x, y, w, h) { return { data: buf().slice(0, w * h * 4), width: w, height: h }; },
        putImageData(im) { buf().set(im.data); },
        createImageData(w, h) { return { data: new Uint8ClampedArray(w * h * 4), width: w, height: h }; }
      });
      return c;
    };
    const iw = 100, ih = 50, col = { width: iw, height: ih, rgba: new Uint8ClampedArray(iw * ih * 4).fill(200) };
    const mk = new Uint8ClampedArray(iw * ih * 4);
    for (let y = 0; y < ih; y++) for (let x = 0; x < iw; x++) { const v = x > 20 && x < 80 && y > 15 && y < 35 ? 17 : 0; mk.set([v, v, v, 255], (y * iw + x) * 4); }
    const mask = { width: iw, height: ih, rgba: mk };
    const art = { key: 'c.front', label: 'Front', url: 'c', rect: [2, 4, 6, 3], face: [10, 10], carve: { mask: 'm', classes: [{ id: 1, cls: 'vcut', profile: 'v', depth: 0.125, metal: true }] } };
    const into = new T.Group();
    M.dress(built, [art], { T, canvas: pixCanvas, load: u => Promise.resolve(u === 'm' ? mask : col), into }).then(r => {
      const m = into.children[0], mat = m && m.material;
      check(r.placed.length === 1 && r.carved.length === 1 && mat && mat.normalMap && mat.aoMap && mat.metalnessMap && m.geometry.attributes.uv2 && m.userData.p3carve,
        'dress: a design with a mask is shown carved: ' + JSON.stringify(r.notes));
      const st = m && m.userData.p3carve && m.userData.p3carve.stats;
      check(st && st.min < -0.05 && st.ids.length === 1 && st.ids[0] === 1, 'dress: the carving cuts the letters in: ' + JSON.stringify(st));
      // leaf shine (owner 2026-12-15): leaf is whole metal in the app too, with surroundings to reflect (half was flat paint)
      check(mat && mat.metalness === M.APP_METAL && M.APP_METAL === 1 && mat.envMap && mat.envMap.mapping === T.EquirectangularReflectionMapping && m.userData.p3leaf && m.userData.p3leaf.env,
        'dress: carved leaf is whole metal with its surroundings to reflect (leaf shine)');
      // review 2026-12-09: every texture of a carved design is freed, each once
      const freed = new Map();
      ['map', 'normalMap', 'aoMap', 'roughnessMap', 'metalnessMap'].forEach(k => { const t = mat[k]; if (t && !t.p3wrapped) { t.p3wrapped = true; const d = t.dispose.bind(t); t.dispose = () => { freed.set(t, (freed.get(t) || 0) + 1); d(); }; } });
      M.freeArt(mat);
      check(freed.size === 4 && [...freed.values()].every(n => n === 1) && freed.has(mat.map) && freed.has(mat.normalMap) && freed.has(mat.aoMap) && freed.has(mat.metalnessMap),
        'freeArt: the picture, normal, occlusion and leaf maps are each freed once (' + freed.size + ')');
      // review 2026-12-09: a redraw of the same design does not make its maps again (the Shape Builder redraws after each edit)
      const K2 = global.P3Carve || require('./p3-carve.js'), build = K2.build; let builds = 0;
      K2.build = function () { builds++; return build.apply(this, arguments); };
      const load = u => Promise.resolve(u === 'm' ? mask : col);
      return M.dress(built, [art], { T, canvas: pixCanvas, load, into: new T.Group() }).then(r3 => {
        const art2 = Object.assign({}, art, { carve: { mask: 'm', classes: [{ id: 1, cls: 'vcut', profile: 'v', depth: 0.0625, metal: true }] } });
        return M.dress(built, [art2], { T, canvas: pixCanvas, load, into: new T.Group() }).then(r4 => {
          K2.build = build;
          check(r3.carved.length === 1 && builds === 1 && r4.carved.length === 1, 'dress: the same design drawn again reuses its maps; a new depth makes them again (' + builds + ' built)');
        });
      }).catch(e => { K2.build = build; throw e; });
    }).catch(e => check(false, 'dress (carve) threw: ' + e.message));
    const into2 = new T.Group(), warn = console.warn;
    console.warn = () => {};          // the warning the page writes for a mask not read
    M.dress(built, [art], { T, canvas: pixCanvas, load: u => u === 'm' ? Promise.reject(new Error('no mask')) : Promise.resolve(col), into: into2 }).then(r => {
      console.warn = warn;
      check(r.placed.length === 1 && !r.carved.length && !r.dropped.length && into2.children.length === 1 && !into2.children[0].material.normalMap
        && !r.notes.length && r.quiet.some(n => /shown flat \(its carving could not be read\)/.test(n)), 'dress: a mask that is not read leaves the design flat, said in the log words only (no note on the page)');
    }).catch(e => { console.warn = warn; check(false, 'dress (carve flat) threw: ' + e.message); });
  }
}

// design 2026-12-09 (owner: "It crashed when I tried to put text on the tablet"): the face designs come as vectors read in
// place (Proof3D\FaceVector.cs); p3-vec.js draws them and makes the carving mask, p3-map.js dresses the stone with them
{
  const PV = require(path.join(here, 'p3-vec.js'));
  const subs = PV.parse('M 0 0 L 4 0 L 4 4 L 0 4 Z M 1 1 L 1 3 L 3 3 L 3 1 Z');
  check(subs.length === 2 && subs.every(s => s.closed) && subs[0].segs.length === 3 && subs[1].start[0] === 1, 'vec: an O parses as two closed sub-paths');
  const k = 0.5522847498;
  const circ = PV.parse('M 6 5 C 6 ' + (5 + k) + ' ' + (5 + k) + ' 6 5 6 C ' + (5 - k) + ' 6 4 ' + (5 + k) + ' 4 5 C 4 ' + (5 - k) + ' ' + (5 - k) + ' 4 5 4 C ' + (5 + k) + ' 4 6 ' + (5 - k) + ' 6 5 Z');
  const pts = PV.flatten(circ[0], 0.001);
  check(circ[0].segs.length === 4 && pts.length > 16 && pts.every(p => Math.abs(Math.hypot(p[0] - 5, p[1] - 5) - 1) < 0.002), 'vec: a circle flattens onto the circle (' + pts.length + ' points)');
  check(PV.parse('m 1 1 l 2 0 h 1 v 1 z')[0].segs.map(s => s.p.join(',')).join(' ') === '3,1 4,1 4,2', 'vec: relative and H, V forms');
  check(PV.parse('').length === 0 && PV.parse(null).length === 0, 'vec: nothing parses as nothing');
  // the mask: a 4 x 4 O at 10 px per inch, with a hole; a later shape over an earlier one; a shadow (id 0) left off
  const vec = { v: 1, box: [0, 0, 4, 4], hash: 'h1', partial: false, skipped: {},
    shapes: [{ d: 'M 0 0 L 4 0 L 4 4 L 0 4 Z M 1 1 L 1 3 L 3 3 L 3 1 Z', rule: 'evenodd', fill: '#000000', a: 1, id: 1 },
             { d: 'M 3.5 3.5 L 4 3.5 L 4 4 L 3.5 4 Z', rule: 'evenodd', fill: '#ff0000', a: 1, id: 2 },
             { d: 'M 0 0 L 1 0 L 1 1 L 0 1 Z', rule: 'evenodd', fill: '#333333', a: 1, id: 0, shadow: true }],
    classes: [{ id: 1, cls: 'vcut', profile: 'v', depth: 0.125, metal: false }, { id: 2, cls: 'polish', profile: 'flat', depth: 0, metal: false }] };
  const m = PV.ids(vec, 40, 40, { ppi: 10, ox: 0, oy: 40 });
  const at = (x, y) => m.ids[y * 40 + x];
  check(at(5, 35) === 1 && at(20, 20) === 0 && at(37, 2) === 2 && at(15, 35) === 1 && at(15, 25) === 0, 'vec: the mask has the O, its hole and the shape over it (y up)');
  check(m.gray[5 * 40 + 5] === 1 * PV.STEP && m.alpha[20 * 40 + 20] === 0 && m.alpha[5 * 40 + 5] === 255 && m.gray[2 * 40 + 37] === 2 * PV.STEP, 'vec: gray is id x 17, alpha marks the cuts');
  const lineOnly = PV.ids({ shapes: [{ d: 'M 0 2 L 4 2', fill: null, line: { color: '#000', w: 0.4 }, id: 3 }] }, 40, 40, { ppi: 10, ox: 0, oy: 40 });
  check(lineOnly.ids[20 * 40 + 20] === 3 && lineOnly.ids[10 * 40 + 20] === 0, 'vec: an outline pen is in the mask at its width');
  // correctness review 2026-12-09: a font's overlapping strokes (nonzero) are not holes; even-odd keeps its holes
  const two = 'M 0 0 L 3 0 L 3 3 L 0 3 Z M 1 1 L 4 1 L 4 4 L 1 4 Z';
  const nz = PV.ids({ shapes: [{ d: two, rule: 'nonzero', fill: '#000', id: 1 }] }, 40, 40, { ppi: 10, ox: 0, oy: 40 });
  const eo = PV.ids({ shapes: [{ d: two, rule: 'evenodd', fill: '#000', id: 1 }] }, 40, 40, { ppi: 10, ox: 0, oy: 40 });
  check(nz.ids[20 * 40 + 20] === 1 && eo.ids[20 * 40 + 20] === 0 && nz.ids[35 * 40 + 5] === 1 && eo.ids[35 * 40 + 5] === 1, 'vec: nonzero fills overlapping letter strokes, even-odd leaves the overlap open');
  const hole = PV.ids({ shapes: [{ d: 'M 0 0 L 4 0 L 4 4 L 0 4 Z M 1 1 L 1 3 L 3 3 L 3 1 Z', rule: 'nonzero', fill: '#000', id: 1 }] }, 40, 40, { ppi: 10, ox: 0, oy: 40 });
  check(hole.ids[20 * 40 + 20] === 0 && hole.ids[35 * 40 + 5] === 1, 'vec: nonzero still keeps a counter drawn the other way round (the hole of an O)');
  // correctness review 2026-12-09: an open curve's fill is not painted or carved (CorelDRAW paints closed paths only)
  const open = PV.ids({ shapes: [{ d: 'M 0 0 L 4 0 L 4 4 L 0 4', rule: 'evenodd', fill: '#000', id: 1 }] }, 40, 40, { ppi: 10, ox: 0, oy: 40 });
  check(open.ids[20 * 40 + 20] === 0 && PV.fillable(PV.parse('M 0 0 L 4 0 L 4 4 L 0 0')[0]) && !PV.fillable(PV.parse('M 0 0 L 4 0')[0]), 'vec: an open path is not filled; one ending on its start is');
  // the colour picture: the transform puts y up on the face's canvas; shadows left off when carving; granite as a pattern
  const calls = [];
  const cx = { save() {}, restore() {}, setTransform(...a) { calls.push(['T', a]); }, beginPath() { calls.push(['B']); }, moveTo() {}, lineTo() {}, bezierCurveTo() {}, closePath() {},
    fill(r) { calls.push(['F', r, this.fillStyle, this.globalAlpha]); }, stroke() { calls.push(['S', this.strokeStyle, this.lineWidth]); },
    createPattern(img) { return { img, setTransform() {} }; } };
  const r = { ppi: 10, dx: 2, dy: 3, dh: 40, dw: 40 };
  const img = { width: 100, height: 50 };
  const vec2 = { shapes: [{ d: 'M 0 0 L 1 0 L 1 1 Z', fill: '#111111', a: 0.5, line: { color: '#ffffff', w: 0.02, behind: true }, id: 1 },
    { d: 'M 0 0 L 1 0 L 1 1 Z', fill: '#222222', granite: { url: 'g.jpg', tileIn: 12 }, id: 1 },
    { d: 'M 0 0 L 1 1 Z', fill: '#333333', id: 0, shadow: true }] };
  const n = PV.drawColour(cx, vec2, r, new Map([['g.jpg', img]]), { carve: true });
  const T0 = calls[0], fills = calls.filter(c => c[0] === 'F');
  check(n === 2 && T0[1].join(',') === '10,0,0,-10,2,43' && fills.length === 2, 'vec: the picture is drawn y up from the face rect, shadow left off when carved');
  check(fills[0][1] === 'evenodd' && fills[0][2] === '#111111' && fills[0][3] === 0.5 && calls.findIndex(c => c[0] === 'S') < calls.findIndex(c => c[0] === 'F'), 'vec: even-odd fill, its transparency, a pen behind drawn first');
  check(fills[1][2] && fills[1][2].img === img, 'vec: a granite fill is its picture as a pattern');
  calls.length = 0;
  PV.drawColour(cx, vec2, r, new Map(), { carve: false });
  check(calls.filter(c => c[0] === 'F').map(c => c[2]).join(' ') === '#111111 #222222 #333333', 'vec: no granite picture: its shade; flat: the shadow drawn');
  check(PV.flatWhy(vec) === null && PV.flatWhy({ skipped: { bitmap: 1 } }).skipped.bitmap === 1 && PV.flatWhy({ partial: true, skipped: {} }).partial, 'vec: why a face is flat');
  // dress with vectors: carved from the vectors, no image loaded but the granite; a face not read whole is flat with a note
  const T = require(path.join(ui, 'shapebuilder', 'vendor', 'three.min.js'));
  const V = (x, y) => ({ x, y }), rect = [V(0, 0), V(4, 0), V(4, 4), V(0, 4)];
  const fd = M.facetData({ key: 'v.front', name: 'Front', look: 'polished', w: 4, h: 4, pos: [0, 0, 0],
    items: [{ x: 0, w: 4, h: 4, x0: 0, y0: 0, src: { poly: rect, holes: [], cap: q => [q.x - 2, q.y, 1], n: [0, 0, 1] } }] });
  const G = new T.Group(), box = new T.Mesh(new T.BoxGeometry(4, 4, 0.0001), new T.MeshStandardMaterial()); box.position.set(0, 2, 1); box.userData = { key: 'v.front' }; G.add(box);
  const built = Object.assign({ group: G, faces: [fd] }, M.keyInfo(T, G));
  const canvas = () => {
    const c = { width: 0, height: 0 };
    const buf = () => { if (!c.data || c.data.length !== c.width * c.height * 4) c.data = new Uint8ClampedArray(c.width * c.height * 4); return c.data; };
    c.getContext = () => Object.assign(Object.create(cx), { clearRect() { buf().fill(0); }, getImageData(x, y, w, h) { return { data: buf().slice(0, w * h * 4) }; }, putImageData(im) { buf().set(im.data); },
      createImageData(w, h) { return { data: new Uint8ClampedArray(w * h * 4), width: w, height: h }; } });
    return c;
  };
  const loads = [];
  const art = { key: 'v.front', label: 'Front', face: [4, 4], vec };
  M.dress(built, [art], { T, canvas, load: u => { loads.push(u); return Promise.resolve(img); }, into: new T.Group() }).then(rr => {
    check(rr.placed.length === 1 && rr.carved.length === 1 && !rr.dropped.length && loads.length === 0, 'dress: a design from vectors is placed and carved, nothing loaded: ' + JSON.stringify(rr.notes));
    const flat = Object.assign({}, art, { vec: Object.assign({}, vec, { hash: 'h2', skipped: { powerclip: 1 } }) });
    return M.dress(built, [flat], { T, canvas, load: () => Promise.resolve(img), into: new T.Group() }).then(r2 => {
      const d = r2.dropped[0] || {};
      check(r2.placed.length === 1 && !r2.carved.length && d.reason === 'vector' && d.detail.skipped.powerclip === 1 && !r2.notes.length && /shown flat/.test(r2.quiet.join(' ')) && !/old way/.test(r2.quiet.join(' ') + d.text),
        'dress: a design not read whole is shown flat with reason vector, no note on the page and no old way: ' + JSON.stringify([r2.dropped, r2.notes, r2.quiet]));
    });
  }).catch(e => check(false, 'dress (vec) threw: ' + e.message));
  const back = Object.assign({}, art, { vec: { v: 1, box: [0, 0, 4, 4], hash: 'h3', partial: false, shapes: [], classes: [], skipped: { back: 1 } } });
  M.dress(built, [back], { T, canvas, load: () => Promise.resolve(img), into: new T.Group() }).then(r3 => {
    check(!r3.placed.length && r3.dropped.length === 1 && r3.dropped[0].reason === 'vector' && /not in front/.test(r3.notes.join(' ')), 'dress: a face not readable from behind says so: ' + JSON.stringify(r3.notes));
  }).catch(e => check(false, 'dress (vec back) threw: ' + e.message));
  // owner 2026-12-15 ("When I scale text up it is not showing on the monument face"): a text the live view could not read is
  // never left off in silence: the note under the view says the lettering is not shown and why, even when it was the
  // face's only shape (nothing else placed)
  ['text', 'textfit', 'textpath', 'texteffect', 'textframe', 'textfont'].forEach(kind => {
    check(!PV.flatQuiet({ skipped: { [kind]: 1 }, partial: false }) && !PV.flatQuiet({ skipped: { [kind]: 1, powerclip: 1 }, partial: false }), 'vec: a text not read (' + kind + ') is said on the page');
    const t = PV.flatNote('Front', { skipped: { [kind]: 1 }, partial: false });
    check(/^Front lettering not shown on the 3D view/.test(t) && /cannot read/.test(t), 'vec: the note says the lettering is not shown: ' + t);
  });
  check(PV.flatQuiet({ skipped: { powerclip: 1 }, partial: false }) && PV.flatQuiet({ skipped: {}, partial: true }), 'vec: a design shown flat without its text missing still says nothing on the page');
  const onlyText = Object.assign({}, art, { vec: { v: 1, box: [0, 0, 4, 4], hash: 'h4', partial: false, shapes: [], classes: [], skipped: { textfit: 1 } } });
  M.dress(built, [onlyText], { T, canvas, load: () => Promise.resolve(img), into: new T.Group() }).then(r4 => {
    check(!r4.placed.length && r4.dropped.length === 1 && r4.dropped[0].reason === 'vector' && /Front lettering not shown/.test(r4.notes.join(' ')) && !r4.quiet.length,
      'dress: a face whose only text could not be read says so on the page: ' + JSON.stringify([r4.notes, r4.quiet]));
  }).catch(e => check(false, 'dress (vec text) threw: ' + e.message));
}
{ const h2 = fs.readFileSync(path.join(ui, 'proof3d.html'), 'utf8'), at = n => h2.indexOf('<script src="proof3d/' + n + '"'); check(at('p3-vec.js') > 0 && at('p3-vec.js') < at('p3-map.js'), 'proof3d.html loads p3-vec.js before p3-map.js'); }
{ const h3 = fs.readFileSync(path.join(ui, 'shapebuilder.html'), 'utf8'), at = n => h3.indexOf('<script src="proof3d/' + n + '"'); check(at('p3-vec.js') > 0 && at('p3-vec.js') < at('p3-map.js'), 'shapebuilder.html loads p3-vec.js before p3-map.js'); }

const html = fs.readFileSync(path.join(ui, 'proof3d.html'), 'utf8');
for (const m of html.matchAll(/<script src="([^"]+)"/g)) check(fs.existsSync(path.join(ui, m[1])), 'proof3d.html names a missing script: ' + m[1]);
{ const at = n => html.indexOf('<script src="proof3d/' + n + '"'); check(at('p3-mesh.js') > 0 && at('p3-mesh.js') < at('p3-export.js'), 'proof3d.html loads p3-mesh.js before p3-export.js'); }
{ const at = n => html.indexOf('<script src="proof3d/' + n + '"'); check(at('p3-carve.js') > 0 && at('p3-carve.js') < at('p3-map.js'), 'proof3d.html loads p3-carve.js before p3-map.js (the carving)'); }
check(/data-view="reset"/.test(html) && (html.match(/class="primary"/g) || []).length === 1, 'one navy button and a Reset View');

// Add to Display (owner, 2026-12-12): the lettering and the design are kept or left out by the two answers
{
  const D = require(path.join(here, 'p3-display.js'));
  const vec = { v: 1, box: [0, 0, 10, 8], hash: 'H', shapes: [{ d: 'M0 0', text: true, id: 1 }, { d: 'M1 1', id: 2 }, { d: 'M2 2', id: 3 }], classes: [] };
  const arts = { s1: [{ stone: 's1', key: 'main.front', label: 'Front', vec }, { stone: 's1', key: 'main.back', label: 'Back', vec: Object.assign({}, vec, { shapes: [{ d: 'M0 0', text: true, id: 1 }] }) }],
                 s2: [{ stone: 's2', key: 'main.front', label: 'Front', url: 'https://dcart.local/x.png' }] };
  const all = D.filter(arts, { text: true, design: true });
  check(all.arts.s1.length === 2 && all.arts.s1[0].vec.shapes.length === 3 && all.arts.s1[0].vec.hash === 'H' && all.arts.s2.length === 1 && !all.left.length, 'display: both wanted keeps everything as it is');
  const noText = D.filter(arts, { text: false, design: true });
  check(noText.arts.s1.length === 1 && noText.arts.s1[0].vec.shapes.every(s => !s.text) && noText.arts.s1[0].vec.shapes.length === 2 && noText.arts.s1[0].vec.hash !== 'H', 'display: no lettering leaves the text out (a face of lettering only goes) with a new hash');
  check(!noText.arts.s2 && noText.left.join() === 'Front', 'display: a picture made the old way cannot be split and is left out');
  const noDesign = D.filter(arts, { text: true, design: false });
  check(noDesign.arts.s1.length === 2 && noDesign.arts.s1.every(a => a.vec.shapes.every(s => s.text)), 'display: no design keeps only the lettering');
  check(!Object.keys(D.filter(arts, { text: false, design: false }).arts).length, 'display: neither leaves the plain stones');
  check(vec.shapes.length === 3 && arts.s1[0].vec.hash === 'H', 'display: the faces read are not changed');
  const c = D.counts(arts);
  check(c.text === 2 && c.design === 2 && c.pictures === 1, 'display: counts the lettering and the design shapes');
  check(JSON.stringify(D.size([0.9144, 0.762, 0.2032])) === '[0.914,0.762,0.203]' && D.size([0, 1, 1]) === null && D.size(null) === null, 'display: the size in meters, to the mm');
  check(D.name('ORD-12', ['Die', 'Base']) === 'ORD-12 Die, Base' && D.name(null, []) === 'Monument' && D.name(null, ['a', 'b', 'c', 'd', 'e']) === 'a, b, c and 2 more', 'display: the first name');
  check(/id="p3Disp"/.test(fs.readFileSync(path.join(ui, 'proof3d.html'), 'utf8')), 'proof3d.html has the Add to Display button');

  // the finishing details and the design packet (owner, 2026-12-12: "send everything that is not standard")
  check(D.feetInches(36) === '3-0' && D.feetInches(8) === '0-8' && D.feetInches(28) === '2-4' && D.feetInches(42.5) === '3-6 1/2'
        && D.feetInches(11.99) === '1-0' && D.feetInches(0) === '', 'display: sizes in feet-inches as a shop writes them');
  const quote = { many: true, parts: [
      { id: 'main', name: 'Die', piece: 'main', role: 'die', item: 'Upright', granite: 'Georgia Grey', dims: { length: 36, width: 8, height: 28 } },
      { id: 'p2', name: 'Base', piece: 'p2', role: 'base', item: 'Base', granite: 'Georgia Grey', dims: { length: 42, width: 14, height: 6 } }],
    asks: {
      main: { services: ['Starburst'], shape: { top: 'top:serp', topName: 'Serp Top', left: 'side:straight', right: 'side:taper' },
        finishing: [{ kind: 'face', face: 'left', label: 'Left End', finishName: 'Rock Pitch' },
                    { kind: 'edge', label: 'Top Edge', finishName: 'Rock Pitch', size: '1', run: { from: 2, to: 8 } },
                    { kind: 'addition', label: 'Vase Hole', qty: 2, finishName: 'Polished' }] },
      p2: { services: [], shape: { top: 'top:flat', topName: 'Flat Top' }, finishing: [] } } };
  const stones = [{ stone: 's1', name: 'Smith', quote }];
  const paint = { 's1|main': [{ paint: 'White', sqIn: 42.04 }], 's1|p2': [] };
  const det = D.details(stones, { text: true, design: true, paint });
  const g = t => det.find(x => x.title === t), v = (t, l) => ((g(t) || { lines: [] }).lines.find(x => x.label === l) || {}).value;
  check(det && v('Die', 'Size') === '3-0 x 0-8 x 2-4 (36 x 8 x 28 in, W x T x H)' && v('Base', 'Size') === '3-6 x 1-2 x 0-6 (42 x 14 x 6 in, W x T x H)',
        'display: each piece is a group with its size: ' + JSON.stringify(det));
  check(v('Die', 'Top shape') === 'Serp Top' && v('Die', 'Right end') === 'Taper' && v('Die', 'Left end') === undefined && v('Die', 'Left End') === 'Rock Pitch'
        && v('Die', 'Top Edge') === 'Rock Pitch, 1 in, from 2 to 8 in' && v('Die', 'Vase Hole') === '2 x Vase Hole, Polished', 'display: the finishing that is not standard is listed');
  check(v('Base', 'Faces') === 'Shop standard' && v('Die', 'Faces') === undefined, 'display: a piece at the shop standard says so');
  check(v('Paint', 'Die: White') === '42 sq in' && v('Services', 'Die') === 'Starburst' && !g('Notes'), 'display: paint and services');
  const det2 = D.details(stones, { text: false, design: true, paint, left: ['Back'] });
  check(!det2.some(x => x.title === 'Paint') && det2.find(x => x.title === 'Notes').lines.some(l => /lettering was left off/.test(l.value))
        && det2.find(x => x.title === 'Notes').lines.some(l => l.label === 'Left off' && /^Back/.test(l.value)), 'display: no paint when the lettering is left off, and the notes say why');
  check(D.details([{ stone: 's', name: 'x', quote: null }], { text: true, design: true }) === null && D.details(null, {}) === null, 'display: nothing read, no details');
  const long = { many: false, parts: [{ id: 'main', name: 'N'.repeat(500), dims: { length: 1, width: 1, height: 1 } }],
    asks: { main: { finishing: Array.from({ length: 90 }, (_, i) => ({ kind: 'face', label: 'Face ' + i + '\n\tx', finishName: 'F'.repeat(300) })) } } };
  const d3 = D.details([{ stone: 's', name: 'S', quote: long }], { text: true, design: true });
  check(d3[0].title.length === 200 && d3[0].lines.length === 60 && /more not listed/.test(d3[0].lines[59].value)
        && d3[0].lines.every(l => l.value.length <= 200 && !/[\n\t]/.test(l.label)), 'display: details kept within the Display\'s limits');
  const many = Array.from({ length: 30 }, (_, i) => ({ stone: 's' + i, name: 'Stone ' + i, quote: long }));
  const d4 = D.details(many, { text: true, design: true });
  check(d4.length <= 20 && Buffer.byteLength(JSON.stringify(d4)) <= 32 * 1024, 'display: at most 20 groups and 32 KB');
  const pk = D.packet(stones, { text: true, design: true, paint });
  check(pk.version === 1 && pk.units === 'in' && pk.stones[0].asks.main.finishing.length === 3 && pk.paint['s1|main'][0].paint === 'White', 'display: the packet keeps what the details were made from');
  check(JSON.stringify(D.packet(stones, { text: false, design: true, paint }).paint) === '{}' && D.packet([], {}) === null, 'display: no paint in the packet without the lettering');
  const big = D.packet(many, { text: true, design: true });
  check(big === null || (Buffer.byteLength(JSON.stringify(big)) <= 64 * 1024 && !big.stones[0].asks), 'display: the packet is 64 KB or less');
  // the Display pick (owner, 2026-12-14)
  const L = { supported: true, displays: [{ id: 'd1', name: 'Front yard', published: true }, { id: 'd2', name: 'Showroom', published: false }] };
  const p1 = D.picks(L, 'd2');
  check(p1.show && p1.value === 'd2' && p1.options.map(o => o.label).join('|') === 'Front yard|Showroom (not published)|Library only (no display)', 'display pick: every display, then Library only; the last pick kept');
  check(D.picks(L, 'gone').value === 'd1' && D.picks(L, '').value === '', 'display pick: the first display when the last one is gone; Library only kept');
  const p0 = D.picks({ supported: true, displays: [] }, 'd1');
  check(p0.show && p0.options.length === 1 && p0.value === '' && /no display yet/.test(p0.hint), 'display pick: no display yet says so');
  check(!D.picks({ supported: false, displays: [] }, '').show && !D.picks(null, '').show, 'display pick: none from an older Virtual Display');
  check(/id="p3DispPick"/.test(fs.readFileSync(path.join(ui, 'proof3d.html'), 'utf8')), 'proof3d.html has the Display pick');
  const app = fs.readFileSync(path.join(here, 'p3-app.js'), 'utf8');
  check(!/^\s+let [^;]*\bheld\b/m.test(app.split('async function load(')[1] || ''), 'p3-app.js: load() does not hide the stones kept for Add to Display');
}

// shape carving (owner 2026-12-15): the heatmaps sink the design where they are deeper (P3Carve.withHeat), and each
// heatmap lands where the add-on says (P3Map.heatField: at in inches from the lower left of the design's box)
{
  const K = require(path.join(here, 'p3-carve.js')), M = require(path.join(here, 'p3-map.js'));
  const H = new Float32Array([0, -0.1, -0.3, 0.05]);
  K.withHeat(H, new Float32Array([-0.2, 0, -0.1, -0.375]));
  const n6 = (a, b) => Math.abs(a - b) < 1e-6;
  check(n6(H[0], -0.2) && n6(H[1], -0.1) && n6(H[2], -0.3) && n6(H[3], -0.375), 'shape carving: the deeper of the cut and the heatmap');
  check(K.withHeat(new Float32Array(2), null)[0] === 0 && K.withHeat(new Float32Array(2), new Float32Array(3))[0] === 0, 'shape carving: no heatmap, nothing sunk');
  // a canvas that fills the drawn box with the picture's gray (no smoothing): enough to see where a heatmap lands
  const canvas = () => {
    let W = 0, Hh = 0, px = null;
    return {
      set width(v) { W = v; }, get width() { return W; }, set height(v) { Hh = v; }, get height() { return Hh; },
      getContext: () => ({
        clearRect() { px = new Uint8ClampedArray(W * Hh * 4); },
        drawImage(img, x, y, w, h) {
          for (let j = Math.max(0, Math.round(y)); j < Math.min(Hh, Math.round(y + h)); j++)
            for (let i = Math.max(0, Math.round(x)); i < Math.min(W, Math.round(x + w)); i++) { const o = (j * W + i) * 4; px[o] = px[o + 1] = px[o + 2] = img.gray; px[o + 3] = 255; }
        },
        getImageData: () => ({ data: px })
      })
    };
  };
  // a 10 x 8 in face, the design's box 4 x 2 in at (3, 1) in, 10 px an inch
  const r = M.composeRect({ w: 10, h: 8 }, [3, 1, 4, 2], 10);
  const F = M.heatField({ canvas }, r, 1, r.cw, r.ch, [{ img: { gray: 0 }, depth: 0.375, at: [1, 0.5, 1, 1] }]);
  const at = (xIn, yIn) => F[Math.floor((8 - yIn) * 10) * r.cw + Math.floor(xIn * 10)];
  check(F && Math.abs(at(4.5, 2) + 0.375) < 1e-6 && at(3.5, 2) === 0 && at(4.5, 1.2) === 0 && at(4.5, 2.8) === 0, 'shape carving: a heatmap lands at its place on the design, black at the deepest');
  const G = M.heatField({ canvas }, r, 1, r.cw, r.ch, [{ img: { gray: 255 }, depth: 0.375, at: [0, 0, 4, 2] }]);
  check(G === null && M.heatField({ canvas }, r, 1, r.cw, r.ch, []) === null, 'shape carving: a white heatmap sinks nothing');
  const half = M.heatField({ canvas }, r, 1, r.cw, r.ch, [{ img: { gray: 128 }, depth: 0.5, at: [0, 0, 4, 2] }, { img: { gray: 0 }, depth: 0.1, at: [0, 0, 4, 2] }]);
  check(half && Math.abs(half[Math.floor(6 * 10) * r.cw + 50] + 0.5 * (1 - 128 / 255)) < 1e-6, 'shape carving: two heatmaps, the deeper one counts');
  const map = fs.readFileSync(path.join(here, 'p3-map.js'), 'utf8');
  check(/loadHeat\(a\.carve\.heat/.test(map) && /loadHeat\(vec\.heat/.test(map), 'shape carving: both the picture and the vector faces read their heatmaps');
}

// leaf shine (owner, 2026-12-15: "The leaf is also not shiny any more on the 3D proof"): since 2026-12-09 a leaf gradient
// came as one averaged colour and leaf was half metal with nothing to reflect, so it looked like flat paint. Now the page
// draws the gradient (p3-vec.js), leaf is metal whether carved or not (P3Vec.metalMap), and it reflects P3Map.envPixels.
{
  const PV = require(path.join(here, 'p3-vec.js'));
  const T = require(path.join(ui, 'shapebuilder', 'vendor', 'three.min.js'));
  // (stand-ins when a helper is missing, so a build without the fix lists what fails instead of stopping)
  const gradLine = PV.gradLine || (() => []), pathBox = PV.pathBox || (() => null), metalMap = PV.metalMap || (() => null);
  const envPixels = M.envPixels || ((w, h) => new Uint8ClampedArray(w * h * 4)), leafEnv = M.leafEnv || (() => null);
  const GOLD = [['#8a6a1f', 0], ['#e9c766', 18], ['#b8902f', 36], ['#f7e7a6', 52], ['#a57c25', 70], ['#e2be5c', 86], ['#9c7726', 100]];
  const leafShape = { d: 'M 1 1 L 3 1 L 3 3 L 1 3 Z', rule: 'evenodd', fill: '#c39f4c', grad: { angle: 45, stops: GOLD }, metal: true, a: 1, id: 1 };
  // the gradient line: across the box through its middle, at CorelDRAW's angle (counter-clockwise, y up)
  const L45 = gradLine([1, 1, 3, 3], 45), L0 = gradLine([0, 0, 4, 2], 0), L90 = gradLine([0, 0, 4, 2], 90);
  const nearAll = (a, b) => a.length === b.length && a.every((v, i) => Math.abs(v - b[i]) < 1e-9);
  check(nearAll(L45, [1, 1, 3, 3]) && nearAll(L0, [0, 1, 4, 1]) && nearAll(L90, [2, 0, 2, 2]), 'leaf: a linear fountain runs across the shape\'s box at its angle: ' + JSON.stringify([L45, L0, L90]));
  check(JSON.stringify(pathBox('M 1 1 L 3 1 C 4 1 4 3 3 3 Z')) === '[1,1,4,3]' && pathBox('') === null, 'leaf: a path\'s box (curve controls in)');
  // drawn as its gradient, every stop in its place (before: one flat colour)
  const made = [];
  const cx = { save() {}, restore() {}, setTransform() {}, beginPath() {}, moveTo() {}, lineTo() {}, bezierCurveTo() {}, closePath() {}, stroke() {},
    fill() { made.push(this.fillStyle); },
    createLinearGradient(x0, y0, x1, y1) { const g = { line: [x0, y0, x1, y1], stops: [], addColorStop(p, c) { this.stops.push([p, c]); } }; return g; } };
  PV.drawColour(cx, { shapes: [leafShape, { d: 'M 0 0 L 1 0 L 1 1 Z', fill: '#123456', id: 2 }] }, { ppi: 10, dx: 0, dy: 0, dh: 40, dw: 40 }, new Map(), { carve: false });
  const lg = made[0];
  check(lg && typeof lg === 'object' && nearAll(lg.line, [1, 1, 3, 3]) && lg.stops.length === 7 && lg.stops[3][0] === 0.52 && lg.stops[3][1] === '#f7e7a6' && made[1] === '#123456',
    'leaf: a leaf gradient is drawn with its light and dark bands, not one averaged colour: ' + JSON.stringify(made));
  made.length = 0;
  PV.drawColour(Object.assign({}, cx, { createLinearGradient: undefined }), { shapes: [leafShape] }, { ppi: 10, dx: 0, dy: 0, dh: 40, dw: 40 }, new Map(), {});
  check(made[0] === '#c39f4c', 'leaf: with no gradient to draw, its average colour');
  // the metal map with no carving: leaf B = 255 (metal) G = 64 (smooth); a shape over it hides it; no leaf: none
  const m = { ppi: 10, ox: 0, oy: 40 };
  const mm = metalMap({ shapes: [leafShape, { d: 'M 2.5 2.5 L 3 2.5 L 3 3 L 2.5 3 Z', fill: '#000000', id: 2 }] }, 40, 40, m, 0.6);
  const px = (x, y) => [mm[(y * 40 + x) * 4 + 1], mm[(y * 40 + x) * 4 + 2]];
  check(mm && px(15, 25).join() === '64,255' && px(5, 5).join() === '153,0' && px(28, 12).join() === '153,0', 'leaf: its metal map with no carving (leaf metal and smooth, the rest the face\'s roughness, a shape over it hides it)');
  check(metalMap({ shapes: [{ d: leafShape.d, fill: '#ff0000', id: 1 }] }, 40, 40, m, 0.6) === null, 'leaf: no leaf, no metal map');
  const byClass = metalMap({ shapes: [{ d: leafShape.d, fill: '#ff0000', id: 1 }], classes: [{ id: 1, cls: 'vcut', metal: true }] }, 40, 40, m, 0.6);
  check(byClass && byClass[(25 * 40 + 15) * 4 + 2] === 255, 'leaf: a metal class makes its shapes leaf too');
  // the surroundings leaf reflects: a bright sky and soft lights, a darker ground, strong light and dark (metal shows contrast)
  const W = 128, H = 64, env = envPixels(W, H);
  const lum = (x, y) => { const o = (y * W + x) * 4; return 0.2126 * env[o] + 0.7152 * env[o + 1] + 0.0722 * env[o + 2]; };
  const at = d => { const l = Math.hypot(d[0], d[1], d[2]); const lon = Math.atan2(d[2] / l, d[0] / l), lat = Math.asin(d[1] / l);
    return lum(Math.min(W - 1, Math.floor((lon / (2 * Math.PI) + 0.5) * W)), Math.min(H - 1, Math.floor((0.5 - lat / Math.PI) * H))); };
  let lo = 255, hi = 0, top = 0, bottom = 0;
  for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) { const v = lum(x, y); lo = Math.min(lo, v); hi = Math.max(hi, v); if (y < H / 4) top += v; if (y >= 3 * H / 4) bottom += v; }
  check(env.length === W * H * 4 && hi > 245 && lo < 90 && top > bottom * 1.5, 'leaf: the surroundings have bright lights, dark places, and a sky brighter than the ground: ' + [lo, hi].map(Math.round));
  // a V-cut letter seen from the front: its two walls (45 degrees, one facing up, one down) reflect different things, so its
  // leaf shows light and dark as real leaf does (the reflection of the view (0, 0, -1) off each wall's normal)
  const refl = n => { const v = [0, 0, -1], k = 2 * (v[0] * n[0] + v[1] * n[1] + v[2] * n[2]); return [v[0] - k * n[0], v[1] - k * n[1], v[2] - k * n[2]]; };
  const s2 = Math.SQRT1_2, up = at(refl([0, s2, s2])), down = at(refl([0, -s2, s2]));
  check(up - down > 80, 'leaf: a V-cut\'s upper and lower walls reflect light and dark (' + Math.round(up) + ' / ' + Math.round(down) + ')');
  // the surroundings are made once and shared (never freed with a design)
  const fakeCanvas = () => { const c = { width: 0, height: 0 }; c.getContext = () => ({ createImageData(w, h) { return { data: new Uint8ClampedArray(w * h * 4) }; }, putImageData() {} }); return c; };
  const e1 = leafEnv(T, { canvas: fakeCanvas }), e2 = leafEnv(T, { canvas: fakeCanvas });
  check(e1 && e1 === e2 && e1.mapping === T.EquirectangularReflectionMapping && e1.encoding === T.sRGBEncoding && leafEnv(null, {}) === null, 'leaf: the surroundings picture is made once, as an equirectangular sRGB envMap');
  const freedEnv = [];
  const fm = new T.MeshStandardMaterial(); fm.envMap = { dispose() { freedEnv.push(1); } };
  M.freeArt(fm);
  check(!freedEnv.length, 'leaf: freeing a design leaves the shared surroundings alone');

  // dress: leaf shines when the design is shown flat (carving off) too: its own metal map, whole metal, the surroundings
  const V = (x, y) => ({ x, y }), rect = [V(0, 0), V(4, 0), V(4, 4), V(0, 4)];
  const fd = M.facetData({ key: 'l.front', name: 'Front', look: 'polished', w: 4, h: 4, pos: [0, 0, 0],
    items: [{ x: 0, w: 4, h: 4, x0: 0, y0: 0, src: { poly: rect, holes: [], cap: q => [q.x - 2, q.y, 1], n: [0, 0, 1] } }] });
  const G = new T.Group(), box = new T.Mesh(new T.BoxGeometry(4, 4, 0.0001), new T.MeshStandardMaterial()); box.position.set(0, 2, 1); box.userData = { key: 'l.front' }; G.add(box);
  const built = Object.assign({ group: G, faces: [fd] }, M.keyInfo(T, G));
  const canvas = () => {
    const c = { width: 0, height: 0 };
    const buf = () => { if (!c.data || c.data.length !== c.width * c.height * 4) c.data = new Uint8ClampedArray(c.width * c.height * 4); return c.data; };
    c.getContext = () => Object.assign(Object.create(cx), { clearRect() { buf().fill(0); }, getImageData(x, y, w, h) { return { data: buf().slice(0, w * h * 4) }; }, putImageData(im) { buf().set(im.data); },
      createImageData(w, h) { return { data: new Uint8ClampedArray(w * h * 4), width: w, height: h }; } });
    return c;
  };
  const vec = { v: 1, box: [0, 0, 4, 4], hash: 'leaf1', partial: false, skipped: {}, shapes: [leafShape], classes: [{ id: 1, cls: 'vcut', profile: 'v', depth: 0.125, metal: true }] };
  const plainVec = { v: 1, box: [0, 0, 4, 4], hash: 'leaf2', partial: false, skipped: {}, shapes: [{ d: leafShape.d, fill: '#ff0000', id: 1 }], classes: [{ id: 1, cls: 'vcut', profile: 'v', depth: 0.125, metal: false }] };
  const into = new T.Group(), into2 = new T.Group(), into3 = new T.Group();
  Promise.all([
    M.dress(built, [{ key: 'l.front', label: 'Front', face: [4, 4], vec }], { T, canvas, carve: false, into }),
    M.dress(built, [{ key: 'l.front', label: 'Front', face: [4, 4], vec: plainVec }], { T, canvas, carve: false, into: into2 }),
    M.dress(built, [{ key: 'l.front', label: 'Front', face: [4, 4], vec: Object.assign({}, vec, { hash: 'leaf3', skipped: { powerclip: 1 } }) }], { T, canvas, into: into3 })
  ]).then(([r1, r2, r3]) => {
    const mat = into.children[0] && into.children[0].material;
    check(r1.placed.length === 1 && !r1.carved.length && mat && mat.metalnessMap && mat.roughnessMap === mat.metalnessMap && mat.metalness === 1 && mat.envMap && mat.envMapIntensity > 0
      && into.children[0].userData.p3leaf && !into.children[0].userData.p3leaf.carved,
      'dress: leaf shown flat (carving off) is whole metal and reflects its surroundings');
    const pm = into2.children[0] && into2.children[0].material;
    check(pm && !pm.metalnessMap && pm.metalness === 0 && !pm.envMap && !into2.children[0].userData.p3leaf, 'dress: a design with no leaf is lit as before (no metal, no surroundings)');
    const fm3 = into3.children[0] && into3.children[0].material;
    check(r3.placed.length === 1 && !r3.carved.length && fm3 && fm3.metalnessMap && fm3.envMap, 'dress: leaf on a design shown flat because it was not read whole still shines');
    // review (2026-12-15): the surroundings light only the leaf, never the paint, polish or granite beside it (three.js
    // r128 lights a whole material by its envMap): the shader scales them by the pixel's metal
    const sh = { fragmentShader: T.ShaderLib.physical.fragmentShader };
    if (mat && typeof mat.onBeforeCompile === 'function') mat.onBeforeCompile(sh);
    const at = sh.fragmentShader.indexOf('radiance *= metalnessFactor'), mf = sh.fragmentShader.indexOf('#include <metalnessmap_fragment>');
    check(at > 0 && mf > 0 && mf < at && sh.fragmentShader.indexOf('iblIrradiance *= metalnessFactor') > 0 && mat.customProgramCacheKey && mat.customProgramCacheKey() === 'p3leafOnly'
      && fm3.customProgramCacheKey && fm3.customProgramCacheKey() === 'p3leafOnly' && pm.customProgramCacheKey() !== 'p3leafOnly',
      'dress: leaf\'s surroundings light only the leaf (scaled by its metal, after the metal is read), not the paint beside it');
  }).catch(e => check(false, 'dress (leaf) threw: ' + e.message));
}

// the dress checks above finish a moment later (promises): said once they are done
setTimeout(() => console.log(fails.length ? fails.map(f => '3D Proof page: ' + f).join('\n') : '3D Proof page OK'), 50);
