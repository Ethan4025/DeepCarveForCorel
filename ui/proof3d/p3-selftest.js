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

const html = fs.readFileSync(path.join(ui, 'proof3d.html'), 'utf8');
for (const m of html.matchAll(/<script src="([^"]+)"/g)) check(fs.existsSync(path.join(ui, m[1])), 'proof3d.html names a missing script: ' + m[1]);
check(/data-view="reset"/.test(html) && (html.match(/class="primary"/g) || []).length === 1, 'one navy button and a Reset View');

// the dress checks above finish a moment later (promises): said once they are done
setTimeout(() => console.log(fails.length ? fails.map(f => '3D Proof page: ' + f).join('\n') : '3D Proof page OK'), 50);
