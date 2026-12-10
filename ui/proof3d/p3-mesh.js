/* DeepCarve 3D: the stones' surfaces made clean and closed, for the Shape Builder's 3D view and for Export 3D / Make AR file
 * (owner, 2026-12-09: "the 3D export did not render right on the iPhone": half the faces pointed into the stone, empty
 * pieces, needle triangles, cracks where rock pitch meets polish, the tablet's bottom lying on the base's top).
 * Pure: no three.js, no page; works in inches. Used by sb-3d.js (every face turned to point out of its stone) and by
 * p3-export.js (one welded mesh per stone before P3Glb and P3Usdz write it). Checked in node by p3-selftest.js.
 *   P3Mesh.weld(xyz, tol)               -> { P: [[x, y, z]], map: Int32Array }   corner k -> its shared point
 *   P3Mesh.orient(P, F, opts)           -> [t ...] the triangles of F ([[a, b, c]]) to turn over so every face points out
 *   P3Mesh.fromParts(parts)             -> { P, T } one stone: zero-size triangles left out, points within TOL shared
 *   P3Mesh.orientMesh(M, opts), fixNormals(M), dropHidden([M ...]), splitTJunctions(M), retriangulateFlat(M), compact(M)
 *   P3Mesh.clean(pieces)                -> the whole pass on several stones ([{ parts }] -> [{ P, T }])
 *   P3Mesh.stats(M)                     -> { tris, inward, disagree, zero, slivers, maxAspect, open, sameDir, tJunctions, volume, closed }
 *   P3Mesh.triangulate(loops2d)         -> constrained Delaunay triangles of flat polygons with holes (for the self-test)
 * A triangle of a work mesh: { v: [a, b, c] point ids, n: [[x, y, z] x3] corner normals, uv: [[u, v] x3] | null, part, mat,
 * rock (a chipped rock pitch facet: never redrawn), smooth (its corner normals are a curved surface's) }.
 */
(function (root) {
  'use strict';
  const TOL = 0.0008;                 // 0.02 mm: points this close are one point
  const MIN_AREA = 1e-8, MIN_HEIGHT = 1e-5;
  const PLANE_TOL = 1e-4, HIDE_TOL = 0.002;
  const J1 = 1.2345671e-5, J2 = 2.3456789e-5;    // a ray's start is moved this little off the axis grid (inches)

  const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
  const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
  const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
  const len = a => Math.sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]);
  const unit = a => { const l = len(a); return l > 0 ? [a[0] / l, a[1] / l, a[2] / l] : [0, 0, 0]; };
  const lerp3 = (a, b, t) => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
  const lerp2 = (a, b, t) => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t];
  const triCross = (P, v) => cross(sub(P[v[1]], P[v[0]]), sub(P[v[2]], P[v[0]]));
  function aspectOf(A, B, C) {
    const l = Math.max(len(sub(B, A)), len(sub(C, B)), len(sub(A, C))), a = len(cross(sub(B, A), sub(C, A))) / 2;
    return a > 0 ? l * l / (2 * a) : Infinity;
  }

  /* ---------------------------------------------------------------- points within tol become one point */
  function hashKey(i, j, k) { return ((i * 73856093) ^ (j * 19349663) ^ (k * 83492791)) | 0; }
  function weld(xyz, tol) {
    const t = tol || TOL, flat = typeof xyz[0] === 'number', n = flat ? xyz.length / 3 : xyz.length;
    const at = i => flat ? [xyz[i * 3], xyz[i * 3 + 1], xyz[i * 3 + 2]] : xyz[i];
    const grid = new Map(), P = [], map = new Int32Array(n);
    for (let i = 0; i < n; i++) {
      const p = at(i), ix = Math.floor(p[0] / t), iy = Math.floor(p[1] / t), iz = Math.floor(p[2] / t);
      let found = -1;
      for (let dx = -1; dx <= 1 && found < 0; dx++) for (let dy = -1; dy <= 1 && found < 0; dy++) for (let dz = -1; dz <= 1 && found < 0; dz++) {
        const b = grid.get(hashKey(ix + dx, iy + dy, iz + dz));
        if (b) for (const id of b) { const q = P[id]; if (Math.abs(q[0] - p[0]) <= t && Math.abs(q[1] - p[1]) <= t && Math.abs(q[2] - p[2]) <= t && len(sub(q, p)) <= t) { found = id; break; } }
      }
      if (found < 0) {
        found = P.length; P.push([p[0], p[1], p[2]]);
        const k = hashKey(ix, iy, iz); let b = grid.get(k); if (!b) grid.set(k, b = []); b.push(found);
      }
      map[i] = found;
    }
    return { P, map };
  }

  /* ---------------------------------------------------------------- inside or outside: rays along the axes */
  // votes(p): how many of the 6 rays from p (+x, -x, +y, -y, +z, -z) cross the triangles an odd number of times (6: inside)
  function parityIndex(P, F, live) {
    const lo = [Infinity, Infinity, Infinity], hi = [-Infinity, -Infinity, -Infinity];
    const use = [];
    for (let t = 0; t < F.length; t++) {
      if (live && !live[t]) continue;
      use.push(t);
      for (const v of F[t]) { const p = P[v]; for (let k = 0; k < 3; k++) { if (p[k] < lo[k]) lo[k] = p[k]; if (p[k] > hi[k]) hi[k] = p[k]; } }
    }
    const G = Math.max(4, Math.min(64, Math.ceil(Math.sqrt(use.length) * 1.5)));
    const grids = [0, 1, 2].map(ax => {
      const u = (ax + 1) % 3, v = (ax + 2) % 3, cu = (hi[u] - lo[u]) / G || 1, cv = (hi[v] - lo[v]) / G || 1, cells = new Array(G * G);
      for (const t of use) {
        const a = P[F[t][0]], b = P[F[t][1]], c = P[F[t][2]];
        const i0 = Math.max(0, Math.floor((Math.min(a[u], b[u], c[u]) - lo[u]) / cu)), i1 = Math.min(G - 1, Math.floor((Math.max(a[u], b[u], c[u]) - lo[u]) / cu));
        const j0 = Math.max(0, Math.floor((Math.min(a[v], b[v], c[v]) - lo[v]) / cv)), j1 = Math.min(G - 1, Math.floor((Math.max(a[v], b[v], c[v]) - lo[v]) / cv));
        for (let i = i0; i <= i1; i++) for (let j = j0; j <= j1; j++) { const k = i * G + j; (cells[k] || (cells[k] = [])).push(t); }
      }
      return { u, v, cu, cv, cells };
    });
    function crossings(o, ax, sign) {
      const g = grids[ax], u = g.u, v = g.v, ou = o[u] + J1, ov = o[v] + J2;
      const i = Math.floor((ou - lo[u]) / g.cu), j = Math.floor((ov - lo[v]) / g.cv);
      if (i < 0 || j < 0 || i >= G || j >= G) return 0;
      let n = 0;
      for (const t of g.cells[i * G + j] || []) {
        const p = P[F[t][0]], q = P[F[t][1]], r = P[F[t][2]];
        const d1 = (q[u] - p[u]) * (ov - p[v]) - (q[v] - p[v]) * (ou - p[u]);
        const d2 = (r[u] - q[u]) * (ov - q[v]) - (r[v] - q[v]) * (ou - q[u]);
        const d3 = (p[u] - r[u]) * (ov - r[v]) - (p[v] - r[v]) * (ou - r[u]);
        if (!((d1 > 0 && d2 > 0 && d3 > 0) || (d1 < 0 && d2 < 0 && d3 < 0))) continue;
        const den = d1 + d2 + d3, h = (d2 * p[ax] + d3 * q[ax] + d1 * r[ax]) / den;
        if ((h - o[ax]) * sign > 0) n++;
      }
      return n;
    }
    // signed: +1 where the ray leaves through a triangle (it faces along the ray), -1 where it enters. With every face
    // pointing out this counts how many solids hold o (the same along every ray, even where solids overlap). flip[t]: the
    // triangle is taken turned over; own[t]: its count goes to the second sum. -> [[other, own] x6]
    function wind(o, flip, own) {
      const out = [];
      for (let ax = 0; ax < 3; ax++) for (const sign of [1, -1]) {
        const g = grids[ax], u = g.u, v = g.v, ou = o[u] + J1, ov = o[v] + J2;
        const i = Math.floor((ou - lo[u]) / g.cu), j = Math.floor((ov - lo[v]) / g.cv);
        let a = 0, b = 0;
        if (!(i < 0 || j < 0 || i >= G || j >= G)) for (const t of g.cells[i * G + j] || []) {
          const p = P[F[t][0]], q = P[F[t][1]], r = P[F[t][2]];
          const d1 = (q[u] - p[u]) * (ov - p[v]) - (q[v] - p[v]) * (ou - p[u]);
          const d2 = (r[u] - q[u]) * (ov - q[v]) - (r[v] - q[v]) * (ou - q[u]);
          const d3 = (p[u] - r[u]) * (ov - r[v]) - (p[v] - r[v]) * (ou - r[u]);
          if (!((d1 > 0 && d2 > 0 && d3 > 0) || (d1 < 0 && d2 < 0 && d3 < 0))) continue;
          const den = d1 + d2 + d3, h = (d2 * p[ax] + d3 * q[ax] + d1 * r[ax]) / den;
          if ((h - o[ax]) * sign <= 0) continue;
          let w = (d1 > 0 ? 1 : -1) * sign; if (flip && flip[t]) w = -w;
          if (own && own[t]) b += w; else a += w;
        }
        out.push([a, b]);
      }
      return out;
    }
    function votes(o) {
      if (o[0] < lo[0] || o[1] < lo[1] || o[2] < lo[2] || o[0] > hi[0] || o[1] > hi[1] || o[2] > hi[2]) return 0;
      let n = 0;
      for (let ax = 0; ax < 3; ax++) { if (crossings(o, ax, 1) % 2) n++; if (crossings(o, ax, -1) % 2) n++; }
      return n;
    }
    return { votes, wind };
  }
  // how badly the counts of wind() disagree when the own triangles are taken as they are (s = 1) or turned over (s = -1):
  // along one ray or another the count differs, or it is below 0 (a face pointing in breaks both)
  function windScore(ws, s) {
    const w = ws.map(x => x[0] + s * x[1]), c = new Map();
    w.forEach(x => c.set(x, (c.get(x) || 0) + 1));
    let mode = 0, best = -1; for (const [x, n] of c) if (n > best || (n === best && x < mode)) { best = n; mode = x; }
    let bad = 0; for (const x of w) { if (x !== mode) bad++; if (x < 0) bad += 2; }
    return bad;
  }
  // which way a set of triangles (list, wound as eff(t) gives) should face: rays from in front of and behind its largest few.
  // -> 1 keep, -1 turn over, 0 the rays cannot tell
  function windSide(P, list, area, eff, idx, flip, own, nsample) {
    const s = list.length <= nsample ? list : list.slice().sort((a, b) => area[b] - area[a]).slice(0, nsample);
    list.forEach(t => { own[t] = 1; });
    let keep = 0, turn = 0;
    for (const t of s) {
      const v = eff(t), c = triCross(P, v), l = len(c); if (!(l > 0)) continue;
      const n = [c[0] / l, c[1] / l, c[2] / l], m = [(P[v[0]][0] + P[v[1]][0] + P[v[2]][0]) / 3, (P[v[0]][1] + P[v[1]][1] + P[v[2]][1]) / 3, (P[v[0]][2] + P[v[1]][2] + P[v[2]][2]) / 3];
      for (const e of [1e-3, -1e-3]) { const ws = idx.wind([m[0] + n[0] * e, m[1] + n[1] * e, m[2] + n[2] * e], flip, own); keep += windScore(ws, 1); turn += windScore(ws, -1); }
    }
    list.forEach(t => { own[t] = 0; });
    return { keep, turn };
  }
  // turned over only when that is clearly better (a few odd rays, at a seam or a touching part, are no reason)
  const clearlyTurn = r => r.turn * 2 < r.keep && r.keep - r.turn >= 3;
  // 'in' when the face points into the stone, 'out' when it points out, null when the rays do not agree
  function faceSide(P, v, idx, eps) {
    const c = triCross(P, v), l = len(c); if (!(l > 0)) return null;
    const n = [c[0] / l, c[1] / l, c[2] / l], m = [(P[v[0]][0] + P[v[1]][0] + P[v[2]][0]) / 3, (P[v[0]][1] + P[v[1]][1] + P[v[2]][1]) / 3, (P[v[0]][2] + P[v[1]][2] + P[v[2]][2]) / 3];
    const e = eps || 1e-3;
    const f = idx.votes([m[0] + n[0] * e, m[1] + n[1] * e, m[2] + n[2] * e]), b = idx.votes([m[0] - n[0] * e, m[1] - n[1] * e, m[2] - n[2] * e]);
    if (f >= 4 && b <= 2) return { side: 'in', f, b };
    if (b >= 4 && f <= 2) return { side: 'out', f, b };
    return { side: null, f, b };
  }

  /* ---------------------------------------------------------------- every face turned to point out of its stone */
  // Pass 1: one winding spread over each patch (crossing only edges two triangles share). Pass 2 (review 2026-12-09: parts of
  // one stone may overlap, the columbarium's walls and shelf on a small unit, and rays through the whole stone then counted
  // them wrong): a patch that is closed on its own (every side shared by two of its own triangles) is turned by its own
  // volume, exact whatever overlaps it; every other patch by rays from a few of its triangles against the open patches only.
  // A patch the rays cannot judge (a loose sheet just off a face) agrees with opts.normals (per triangle, the way it
  // should face) when given. opts.each: in a patch whose samples disagree, any single triangle the rays clearly say points
  // in is turned too. A closed stone that still has a negative volume is turned over whole.
  function edgeMap(F, live, NP) {
    const E = new Map();
    for (let t = 0; t < F.length; t++) if (live[t]) for (let k = 0; k < 3; k++) {
      const a = F[t][k], b = F[t][(k + 1) % 3], key = a < b ? a * NP + b : b * NP + a;
      let u = E.get(key); if (!u) E.set(key, u = []); u.push(t * 3 + k);
    }
    return E;
  }
  // patches: triangles joined across sides exactly two triangles share. consistent: join only where the two run the side
  // opposite ways (then a patch is wound one way throughout). -> { patch: Int32Array, patches: [[t ...]], closed: [bool] }
  function patchesOf(F, live, E, NP, consistent, flip) {
    const nt = F.length, patch = new Int32Array(nt).fill(-1), patches = [], closed = [];
    for (let s = 0; s < nt; s++) {
      if (!live[s] || patch[s] >= 0) continue;
      const id = patches.length, list = [s], q = [s]; patch[s] = id; let shut = true;
      while (q.length) {
        const t = q.pop();
        for (let k = 0; k < 3; k++) {
          const a = F[t][k], b = F[t][(k + 1) % 3], us = E.get(a < b ? a * NP + b : b * NP + a);
          if (!us || us.length !== 2) { shut = false; continue; }
          const e = us[0] === t * 3 + k ? us[1] : us[0], u = Math.floor(e / 3), ku = e % 3;
          if (u === t) { shut = false; continue; }
          const same = F[u][ku] === a;            // u runs the side the same way as t
          if (consistent && same) { shut = false; continue; }
          if (patch[u] >= 0) continue;
          if (flip) flip[u] = same ? flip[t] ^ 1 : flip[t];
          patch[u] = id; list.push(u); q.push(u);
        }
      }
      patches.push(list); closed.push(shut);
    }
    return { patch, patches, closed };
  }
  function volumeOf(P, F, list, eff) {
    let vol = 0;
    for (const t of list) { const v = eff ? eff(t) : F[t]; vol += dot(P[v[0]], cross(P[v[1]], P[v[2]])) / 6; }
    return vol;
  }
  function orient(P, F, opts) {
    const o = opts || {}, nt = F.length, NP = P.length + 1;
    const live = new Uint8Array(nt), area = new Float64Array(nt);
    for (let t = 0; t < nt; t++) { const v = F[t]; if (v[0] === v[1] || v[1] === v[2] || v[0] === v[2]) continue; area[t] = len(triCross(P, v)) / 2; live[t] = area[t] > 1e-12 ? 1 : 0; }
    const E = edgeMap(F, live, NP);
    const flip = new Uint8Array(nt), R = patchesOf(F, live, E, NP, false, flip), patches = R.patches;
    const eff = t => flip[t] ? [F[t][0], F[t][2], F[t][1]] : F[t];
    // closed patches: their own volume
    const openLive = new Uint8Array(nt); let anyOpen = false;
    patches.forEach((list, i) => {
      if (R.closed[i]) { if (volumeOf(P, F, list, eff) < 0) for (const t of list) flip[t] ^= 1; }
      else { anyOpen = true; for (const t of list) openLive[t] = 1; }
    });
    if (anyOpen) {
      const idx = parityIndex(P, F, openLive), mixed = [];
      patches.forEach((list, i) => {
        if (R.closed[i]) return;
        const s = list.length <= 9 ? list : list.slice().sort((a, b) => area[b] - area[a]).slice(0, 9);
        let inn = 0, out = 0;
        for (const t of s) { const r = faceSide(P, eff(t), idx); if (r && r.side === 'in') inn++; else if (r && r.side === 'out') out++; }
        if (inn > out) for (const t of list) flip[t] ^= 1;
        else if (!inn && !out && o.normals) {
          // no answer from the rays (a loose sheet): the way its triangles are meant to face
          let s2 = 0; for (const t of list) { const nn = o.normals[t]; if (nn) s2 += dot(nn, triCross(P, eff(t))); }
          if (s2 < 0) for (const t of list) flip[t] ^= 1;
        }
        if (inn && out) mixed.push(list);
      });
      // then the signed counts, against every face of the stone (closed parts included, as they are now turned): where parts
      // overlap, the rays above count odd inside two of them, the signed counts still agree along every ray (review 2026-12-09,
      // the columbarium's walls and shelf on a narrow unit)
      const all = parityIndex(P, F, live), own = new Uint8Array(nt);
      for (let sweep = 0; sweep < 3; sweep++) {
        let changed = 0;
        patches.forEach((list, i) => {
          if (R.closed[i]) return;
          if (clearlyTurn(windSide(P, list, area, eff, all, flip, own, 9))) { for (const t of list) flip[t] ^= 1; changed++; }
        });
        if (!changed) break;
      }
      if (o.each) for (const list of mixed) for (const t of list) if (clearlyTurn(windSide(P, [t], area, eff, all, flip, own, 1))) flip[t] ^= 1;
    }
    // a closed stone (every edge shared by two faces) has a positive volume
    let open = false; for (const u of E.values()) if (u.length !== 2) { open = true; break; }
    if (!open) {
      const all = []; for (let t = 0; t < nt; t++) if (live[t]) all.push(t);
      if (volumeOf(P, F, all, eff) < 0) for (const t of all) flip[t] ^= 1;
    }
    const out = [];
    for (let t = 0; t < nt; t++) if (live[t] && flip[t]) out.push(t);
    return out;
  }

  /* ---------------------------------------------------------------- one stone as a work mesh */
  // parts: [{ pos, nrm, uv, idx, mat, rock, smooth }] (pos in inches; idx null: every 3 corners a triangle)
  function fromParts(parts) {
    const xyz = [], C = [];
    (parts || []).forEach((p, pi) => {
      if (!p || !p.pos) return;
      const n = p.pos.length / 3, nt = p.idx ? Math.floor(p.idx.length / 3) : Math.floor(n / 3);
      const at = i => [p.pos[i * 3], p.pos[i * 3 + 1], p.pos[i * 3 + 2]];
      for (let t = 0; t < nt; t++) {
        const ids = p.idx ? [p.idx[t * 3], p.idx[t * 3 + 1], p.idx[t * 3 + 2]] : [t * 3, t * 3 + 1, t * 3 + 2];
        if (ids.some(i => !(i >= 0 && i < n))) continue;
        const A = at(ids[0]), B = at(ids[1]), Cc = at(ids[2]);
        const cr = cross(sub(B, A), sub(Cc, A)), a2 = len(cr), l = Math.max(len(sub(B, A)), len(sub(Cc, B)), len(sub(A, Cc)));
        if (!(a2 / 2 >= MIN_AREA) || !(a2 / l >= MIN_HEIGHT)) continue;
        const fn = [cr[0] / a2, cr[1] / a2, cr[2] / a2];
        const nn = ids.map(i => p.nrm && p.nrm.length === p.pos.length ? [p.nrm[i * 3], p.nrm[i * 3 + 1], p.nrm[i * 3 + 2]] : fn.slice());
        const uu = p.uv && p.uv.length === n * 2 ? ids.map(i => [p.uv[i * 2], p.uv[i * 2 + 1]]) : null;
        C.push({ n: nn, uv: uu, part: p.part != null ? p.part : pi, mat: p.mat, rock: !!p.rock, smooth: !!p.smooth, k: xyz.length / 3 });
        xyz.push(A[0], A[1], A[2], B[0], B[1], B[2], Cc[0], Cc[1], Cc[2]);
      }
    });
    const w = weld(xyz, TOL), T = [];
    for (const c of C) {
      const v = [w.map[c.k], w.map[c.k + 1], w.map[c.k + 2]];
      if (v[0] === v[1] || v[1] === v[2] || v[0] === v[2]) continue;
      T.push({ v, n: c.n, uv: c.uv, part: c.part, mat: c.mat, rock: c.rock, smooth: c.smooth });
    }
    const M = { P: w.P, T };
    dropDegenerate(M);
    return M;
  }

  // a triangle with no size: two of its points the same, or all three in one line
  function noSize(P, v) {
    if (v[0] === v[1] || v[1] === v[2] || v[0] === v[2]) return true;
    const A = P[v[0]], B = P[v[1]], C = P[v[2]], a2 = len(cross(sub(B, A), sub(C, A)));
    const l = Math.max(len(sub(B, A)), len(sub(C, B)), len(sub(A, C)));
    return !(a2 / 2 >= MIN_AREA && a2 / l >= MIN_HEIGHT);
  }
  function dropDegenerate(M) {
    M.T = M.T.filter(t => !noSize(M.P, t.v));
    return M;
  }

  function flipTri(t) {
    t.v = [t.v[0], t.v[2], t.v[1]];
    t.n = [t.n[0], t.n[2], t.n[1]];
    if (t.uv) t.uv = [t.uv[0], t.uv[2], t.uv[1]];
  }
  function orientMesh(M, opts) {
    // the stored normals say which way a loose sheet faces when the rays cannot (review 2026-12-09)
    const normals = M.T.map(t => t.n ? [t.n[0][0] + t.n[1][0] + t.n[2][0], t.n[0][1] + t.n[1][1] + t.n[2][1], t.n[0][2] + t.n[1][2] + t.n[2][2]] : null);
    const fl = orient(M.P, M.T.map(t => t.v), Object.assign({ normals }, opts));
    fl.forEach(i => flipTri(M.T[i]));
    return fl.length;
  }

  // flat faces (and rock pitch facets) take their face's normal; a curved surface keeps its own, turned with its face
  function fixNormals(M) {
    for (const t of M.T) {
      const fn = unit(triCross(M.P, t.v));
      if (!t.smooth || t.rock) { t.n = [fn.slice(), fn.slice(), fn.slice()]; continue; }
      const s = dot(t.n[0], fn) + dot(t.n[1], fn) + dot(t.n[2], fn);
      t.n = t.n.map(n => { let m = s < 0 ? [-n[0], -n[1], -n[2]] : n; m = unit(m); return dot(m, fn) > 0.05 ? m : fn.slice(); });
    }
    return M;
  }

  /* ---------------------------------------------------------------- a face lying on another stone's face is left out */
  // A triangle goes when it lies in another stone's face plane (within HIDE_TOL), faces the other way, and its corners,
  // the middles of its sides and its middle all fall on that stone's triangles there (the tablet's bottom on the base top).
  function dropHidden(meshes) {
    const key = (n, d) => Math.round(n[0] * 20) + ',' + Math.round(n[1] * 20) + ',' + Math.round(n[2] * 20) + ',' + Math.round(d * 50);
    const info = meshes.map(M => M.T.map(t => { const c = triCross(M.P, t.v), l = len(c); if (!(l > 0)) return null; const n = [c[0] / l, c[1] / l, c[2] / l]; return { n, d: dot(n, M.P[t.v[0]]) }; }));
    const buckets = meshes.map((M, mi) => {
      const b = new Map();
      M.T.forEach((t, ti) => { const f = info[mi][ti]; if (!f) return; const k = key(f.n, f.d); let a = b.get(k); if (!a) b.set(k, a = []); a.push(ti); });
      return b;
    });
    // the open sides of a set of one stone's triangles in one plane (sides only one of them has)
    const rims = new Map();
    function rimOf(bi, cand, n) {
      const ck = bi + ':' + cand.slice().sort((x, y) => x - y).join(',');
      if (rims.has(ck)) return rims.get(ck);
      const B = meshes[bi], NP = B.P.length + 1, cnt = new Map();
      for (const si of cand) { const v = B.T[si].v; for (let k = 0; k < 3; k++) { const a = v[k], b = v[(k + 1) % 3], key = a < b ? a * NP + b : b * NP + a; cnt.set(key, (cnt.get(key) || 0) + 1); } }
      const out = [];
      const Q = cand.map(si => B.T[si].v.map(v => B.P[v])), on = p => Q.some((q, i) => inTri3(p, q, info[bi][cand[i]].n, HIDE_TOL / 4));
      for (const [key, c] of cnt) if (c === 1) {
        const a = Math.floor(key / NP), p = B.P[a], q = B.P[key - a * NP], m = lerp3(p, q, 0.5), side = unit(cross(n, sub(q, p)));
        // a seam between two of them that do not share their points (covered on both sides) is no rim
        const e = 4 * HIDE_TOL, l = [m[0] + side[0] * e, m[1] + side[1] * e, m[2] + side[2] * e], r = [m[0] - side[0] * e, m[1] - side[1] * e, m[2] - side[2] * e];
        if (on(l) && on(r)) continue;
        out.push([p, q]);
      }
      rims.set(ck, out);
      return out;
    }
    // every stone is looked at as it came (the faces left out are taken away after)
    // owner, 2026-12-10: each stone keeps the faces left out (M.left, their corners), so its report can tell the open edges
    // round them (meant: the bottom of a tablet on its base) from a gap (stats: leftOut, gaps)
    let dropped = 0;
    meshes.forEach(A => { A.left = A.left || []; });
    const kept = meshes.map((A, ai) => A.T.filter((t, ti) => {
        const f = info[ai][ti]; if (!f) return true;
        const nn = [-f.n[0], -f.n[1], -f.n[2]], dd = -f.d;
        const pts = t.v.map(v => A.P[v]);
        const probe = pts.concat([lerp3(pts[0], pts[1], 0.5), lerp3(pts[1], pts[2], 0.5), lerp3(pts[2], pts[0], 0.5),
          [(pts[0][0] + pts[1][0] + pts[2][0]) / 3, (pts[0][1] + pts[1][1] + pts[2][1]) / 3, (pts[0][2] + pts[1][2] + pts[2][2]) / 3]]);
        for (let bi = 0; bi < meshes.length; bi++) {
          if (bi === ai) continue;
          const B = meshes[bi], cand = [];
          for (const ddx of [-1, 0, 1]) {
            const k = key(nn, dd + ddx / 50), l = buckets[bi].get(k);
            if (l) for (const si of l) { const g = info[bi][si]; if (dot(g.n, nn) > 0.9999 && Math.abs(g.d - dd) < HIDE_TOL) cand.push(si); }
          }
          if (!cand.length) continue;
          const covered = probe.every(p => cand.some(si => inTri3(p, B.T[si].v.map(v => B.P[v]), info[bi][si].n, HIDE_TOL)));
          // (review 2026-12-09) and no side of the face it lies on runs through it: a hole or a niche in the base top under a
          // large triangle of the tablet's bottom would otherwise leave the tablet open to look into
          if (covered && !rimCrosses(pts, nn, rimOf(bi, cand, nn))) { dropped++; A.left.push({ p: pts.map(p => p.slice()), n: f.n }); return false; }
        }
        return true;
    }));
    meshes.forEach((A, ai) => { A.T = kept[ai]; });
    return dropped;
  }
  // does any of the segments [[p, q] ...] (lying in the plane of normal n) enter the inside of triangle Q (more than HIDE_TOL)?
  function rimCrosses(Q, n, segs) {
    if (!segs.length) return false;
    const ax = Math.abs(n[0]) < 0.9 ? [1, 0, 0] : [0, 1, 0], U = unit(cross(ax, n)), W = cross(n, U);
    const to2 = p => [dot(p, U), dot(p, W)];
    let A = to2(Q[0]), B = to2(Q[1]), C = to2(Q[2]);
    const o2 = (a, b, c) => (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]);
    if (o2(A, B, C) < 0) { const t = B; B = C; C = t; }
    const tri = [A, B, C], d = HIDE_TOL;
    const lo = [Math.min(A[0], B[0], C[0]) - d, Math.min(A[1], B[1], C[1]) - d], hi = [Math.max(A[0], B[0], C[0]) + d, Math.max(A[1], B[1], C[1]) + d];
    const dist = (a, b, p) => o2(a, b, p) / (Math.hypot(b[0] - a[0], b[1] - a[1]) || 1);   // signed, inside positive
    const inside = p => dist(A, B, p) > d && dist(B, C, p) > d && dist(C, A, p) > d;
    for (const sg of segs) {
      const p = to2(sg[0]), q = to2(sg[1]);
      if (Math.max(p[0], q[0]) < lo[0] || Math.min(p[0], q[0]) > hi[0] || Math.max(p[1], q[1]) < lo[1] || Math.min(p[1], q[1]) > hi[1]) continue;
      if (inside(p) || inside(q)) return true;
      for (let k = 0; k < 3; k++) {
        const a = tri[k], b = tri[(k + 1) % 3];
        const s1 = dist(a, b, p), s2 = dist(a, b, q), s3 = dist(p, q, a), s4 = dist(p, q, b);
        if (((s1 > d && s2 < -d) || (s1 < -d && s2 > d)) && ((s3 > d && s4 < -d) || (s3 < -d && s4 > d))) return true;
      }
    }
    return false;
  }
  function inTri3(p, Q, n, tol) {
    for (let k = 0; k < 3; k++) {
      const a = Q[k], b = Q[(k + 1) % 3], e = sub(b, a), el = len(e); if (!(el > 0)) return false;
      const s = dot(cross(e, sub(p, a)), n) / el;     // signed distance from the side, inward positive
      if (s < -tol) return false;
    }
    return Math.abs(dot(sub(p, Q[0]), n)) <= tol;
  }

  /* ---------------------------------------------------------------- points lying inside another triangle's side */
  // Every side that has another point of the stone lying on it (within TOL, not at its ends) is split there, and its
  // triangle split from the opposite corner. The new corners take the uv and normal along the side (the triangle's own).
  function pointGrid(P, used, cell) {
    const g = new Map();
    for (const i of used) { const p = P[i]; const k = hashKey(Math.floor(p[0] / cell), Math.floor(p[1] / cell), Math.floor(p[2] / cell)); let b = g.get(k); if (!b) g.set(k, b = []); b.push(i); }
    return g;
  }
  function splitTJunctions(M, tol, extra) {
    const t0 = tol || TOL, cell = 0.5, P = M.P;
    const used = new Set(extra || []); M.T.forEach(t => t.v.forEach(v => used.add(v)));
    // a point lies on a side (r: from the side's start, t: how far along) when it is within tol of the line, and close to
    // it for how far it is from the nearer end (owner, 2026-12-10). A point a hair from the end and off to one side is the
    // corner of something small there, not a point of this side: the 0.0019" chamfer of a Margin beside the hip line of an
    // Apex top lay 0.0007" from the hip, was split into the slope, and that edge then had four triangles on it
    const inLine = (r, AB, L, t) => { const off = len(sub(r, [AB[0] * t, AB[1] * t, AB[2] * t])); return off < t0 && off < 0.1 * L * Math.min(t, 1 - t); };
    const g = pointGrid(P, used, cell);
    function onSide(a, b) {
      const A = P[a], B = P[b], AB = sub(B, A), L = len(AB); if (!(L > 0)) return [];
      const out = [];
      const test = bucket => {
        for (const v of bucket) {
          if (v === a || v === b) continue;
          const r = sub(P[v], A), t = dot(r, AB) / (L * L);
          if (!(t > t0 / L && t < 1 - t0 / L)) continue;
          if (inLine(r, AB, L, t)) out.push([t, v]);
        }
      };
      if (L < 4 * cell) {
        // a short side (review 2026-12-09, a large rock pitch stone took seconds): only the cells its box (and tol) touches
        const c0 = [0, 1, 2].map(k => Math.floor((Math.min(A[k], B[k]) - t0) / cell)), c1 = [0, 1, 2].map(k => Math.floor((Math.max(A[k], B[k]) + t0) / cell));
        for (let ix = c0[0]; ix <= c1[0]; ix++) for (let iy = c0[1]; iy <= c1[1]; iy++) for (let iz = c0[2]; iz <= c1[2]; iz++) { const bucket = g.get(hashKey(ix, iy, iz)); if (bucket) test(bucket); }
        const u = new Map(); out.forEach(x => u.set(x[1], x[0]));
        return [...u.entries()].map(([v, t]) => [t, v]).sort((x, y) => x[0] - y[0]);
      }
      const steps = Math.max(1, Math.ceil(L / (cell * 0.5))), seen = new Set();
      for (let s = 0; s <= steps; s++) {
        const q = lerp3(A, B, s / steps), ix = Math.floor(q[0] / cell), iy = Math.floor(q[1] / cell), iz = Math.floor(q[2] / cell);
        for (let dx = -1; dx <= 1; dx++) for (let dy = -1; dy <= 1; dy++) for (let dz = -1; dz <= 1; dz++) {
          const k = hashKey(ix + dx, iy + dy, iz + dz); if (seen.has(k)) continue; seen.add(k);
          const bucket = g.get(k); if (!bucket) continue;
          for (const v of bucket) {
            if (v === a || v === b) continue;
            const r = sub(P[v], A), t = dot(r, AB) / (L * L);
            if (!(t > t0 / L && t < 1 - t0 / L)) continue;
            if (inLine(r, AB, L, t)) out.push([t, v]);
          }
        }
      }
      const u = new Map(); out.forEach(x => u.set(x[1], x[0]));
      return [...u.entries()].map(([v, t]) => [t, v]).sort((x, y) => x[0] - y[0]);
    }
    // thinner than tol, with the point across its longest side lying on that side (as onSide has it)
    const thin = v => {
      let k = 0, L = -1; for (let i = 0; i < 3; i++) { const l = len(sub(P[v[(i + 1) % 3]], P[v[i]])); if (l > L) { L = l; k = i; } }
      const A = P[v[k]], AB = sub(P[v[(k + 1) % 3]], A), r = sub(P[v[(k + 2) % 3]], A), s = dot(r, AB) / (L * L);
      return s > t0 / L && s < 1 - t0 / L && inLine(r, AB, L, s);
    };
    // (review 2026-12-09) past M.deadline (clean's time limit) the sides left are not split: a slow stone is never a hang
    let n = 0, guard = 0, late = false;
    // owner, 2026-12-10: how many times each triangle in the queue has come out of a split already (deep). Points that
    // lie within tol of one line, but not in it, could be on each other's sides in a ring: the same triangles then came
    // round again without end (Shell Rock along the top over OG corners with a Round-Over on the side arrises did not
    // finish at all). A side of a triangle is split once, so anything past DEEP splits is such a ring and is left as it is.
    const DEEP = 12;
    const queue = M.T.slice(), deep = queue.map(() => 0), out = [], dl = M.deadline || 0;
    while (queue.length) {
      const t = queue.pop(), dp = deep.pop();
      if (dl && !late && (guard & 255) === 0 && Date.now() > dl) late = true;
      if (late || ++guard > 2000000) { out.push(t); continue; }
      // owner, 2026-12-10: a triangle with no size is not split (seal leaves it out next), and one thinner than tol, its
      // three points in one line as far as sealing can tell, is left out here: the triangle across its long side is split
      // at its third point and meets the other two. Such triangles (the points splitLong puts along a side leave them)
      // were split at every other point of that line again and again: a Bevel on the top with a 2" Bevel on a side arris,
      // or Shell Rock with round corners, ran to the time limit and left the stone open (63 and 26 edges)
      if (noSize(P, t.v)) { out.push(t); continue; }
      if (thin(t.v)) { n++; continue; }
      if (dp >= DEEP) { out.push(t); continue; }
      let done = false;
      for (let k = 0; k < 3 && !done; k++) {
        const a = t.v[k], b = t.v[(k + 1) % 3], c = t.v[(k + 2) % 3], on = onSide(a, b);
        if (!on.length) continue;
        const seq = [[0, a]].concat(on, [[1, b]]);
        const nA = t.n[k], nB = t.n[(k + 1) % 3], nC = t.n[(k + 2) % 3];
        const uA = t.uv ? t.uv[k] : null, uB = t.uv ? t.uv[(k + 1) % 3] : null, uC = t.uv ? t.uv[(k + 2) % 3] : null;
        for (let i = 0; i < seq.length - 1; i++) {
          const [s0, i0] = seq[i], [s1, i1] = seq[i + 1];
          queue.push({ v: [i0, i1, c], n: [unit(lerp3(nA, nB, s0)), unit(lerp3(nA, nB, s1)), nC.slice()],
            uv: t.uv ? [lerp2(uA, uB, s0), lerp2(uA, uB, s1), uC.slice()] : null, part: t.part, mat: t.mat, rock: t.rock, smooth: t.smooth });
          deep.push(dp + 1);
        }
        n++; done = true;
      }
      if (!done) out.push(t);
    }
    M.T = out;
    return n;
  }

  // split at every point lying on a side, then leave out what has no size; again while that leaves a point on a side
  function seal(M, extra) {
    let n = 0;
    for (let i = 0; i < 6; i++) {
      n += splitTJunctions(M, TOL, extra);
      const before = M.T.length; dropDegenerate(M);
      if (M.T.length === before) break;
    }
    return n;
  }

  /* ---------------------------------------------------------------- flat faces drawn again with even triangles */
  // Flat regions: triangles of one part and finish, side by side, in one plane, with their corner normals the plane's
  // (a curved surface keeps its own strips), never rock pitch. h: the spacing of the new inside points.
  function regionsOf(M) {
    const P = M.P, NP = P.length + 1, E = new Map(), T = M.T;
    T.forEach((t, ti) => { for (let k = 0; k < 3; k++) { const a = t.v[k], b = t.v[(k + 1) % 3], key = a < b ? a * NP + b : b * NP + a; let u = E.get(key); if (!u) E.set(key, u = []); u.push(ti); } });
    const fn = T.map(t => unit(triCross(P, t.v)));
    // (rock pitch is left as the builder chipped it: parts of it lie in one plane, drawn again they would lose the chips' look)
    const flatTri = T.map((t, i) => !t.rock && t.n.every(n => dot(unit(n), fn[i]) > 0.9998));
    const reg = new Int32Array(T.length).fill(-1), regions = [];
    for (let s = 0; s < T.length; s++) {
      if (reg[s] >= 0) continue;
      const id = regions.length, list = [s]; reg[s] = id;
      if (flatTri[s]) {
        const n0 = fn[s], d0 = dot(n0, P[T[s].v[0]]), q = [s];
        while (q.length) {
          const t = q.pop();
          for (let k = 0; k < 3; k++) {
            const a = T[t].v[k], b = T[t].v[(k + 1) % 3], us = E.get(a < b ? a * NP + b : b * NP + a);
            if (!us) continue;
            for (const u of us) {
              if (reg[u] >= 0 || !flatTri[u] || T[u].part !== T[s].part || T[u].mat !== T[s].mat) continue;
              if (dot(fn[u], n0) < 0.99999 || T[u].v.some(v => Math.abs(dot(n0, P[v]) - d0) > PLANE_TOL)) continue;
              reg[u] = id; list.push(u); q.push(u);
            }
          }
        }
      }
      let area = 0; const nn = [0, 0, 0];
      for (const t of list) { const c = triCross(P, T[t].v); area += len(c) / 2; nn[0] += c[0]; nn[1] += c[1]; nn[2] += c[2]; }
      regions.push({ id, tris: list, flat: flatTri[s], n: unit(nn), area });
    }
    return { reg, regions, E, NP };
  }
  function loopsOf(M, tris) {
    const dir = new Map(), NP = M.P.length + 1;
    for (const ti of tris) { const v = M.T[ti].v; for (let k = 0; k < 3; k++) { const key = v[k] * NP + v[(k + 1) % 3]; dir.set(key, (dir.get(key) || 0) + 1); } }
    const next = new Map();
    for (const [key, c] of dir) {
      if (c > 1) return null;
      const a = Math.floor(key / NP), b = key - a * NP;
      if (dir.has(b * NP + a)) continue;
      if (next.has(a)) return null;          // two sides leave one point: a pinch, left as it is
      next.set(a, b);
    }
    const loops = [], seen = new Set();
    for (const s of next.keys()) {
      if (seen.has(s)) continue;
      const lp = []; let c = s, guard = 0;
      while (!seen.has(c)) { if (!next.has(c) || ++guard > 1e6) return null; seen.add(c); lp.push(c); c = next.get(c); }
      if (c !== s) return null;
      loops.push(lp);
    }
    return loops;
  }
  function regionH(area, perim) { const w = perim > 0 ? 2 * area / perim : 0; return Math.min(3, Math.max(0.5, w / 2)); }

  // long sides of flat regions get points every h, so the new inside points never meet a long side
  // with a needle; both triangles of a side get the same points, so the stone stays sealed
  function splitLong(M) {
    const R = regionsOf(M), P = M.P, NP = R.NP;
    const hOf = R.regions.map(r => {
      if (!r.flat) return 0;
      const lp = loopsOf(M, r.tris); if (!lp) return 0;
      let per = 0; for (const l of lp) for (let i = 0; i < l.length; i++) per += len(sub(P[l[(i + 1) % l.length]], P[l[i]]));
      return regionH(r.area, per);
    });
    let added = 0; const ids = [];
    for (const [key, us] of R.E) {
      // (an edge three or four faces meet at, where parts of one piece touch, is split as well: seal splits every one of them)
      const a = Math.floor(key / NP), b = key - a * NP;
      if (us.length === 2 && R.reg[us[0]] === R.reg[us[1]]) continue;      // inside one region: drawn again anyway
      // the finer of the flat sides (a curved or rock side takes the points too, split by seal)
      let h = Infinity;
      for (const u of us) { const hh = hOf[R.reg[u]]; if (hh) h = Math.min(h, hh); }
      if (!(h > 0) || !isFinite(h)) continue;
      const L = len(sub(P[b], P[a]));
      let k = Math.ceil(L / h - 0.25);
      // owner, 2026-12-10: never so close together that a triangle on this side comes out thinner than sealing can tell
      // from a line. Each triangle on the side is split from its far corner; on a long narrow face (the first band of a
      // rounded top, 0.035" x 36") a piece between two points 0.5" apart was 0.0005" thin, was taken for a line and left
      // out, and the stone was open along that side (55 to 60 edges). Both faces of the side still get the same points
      for (const u of us) {
        const c = M.T[u].v.find(v => v !== a && v !== b); if (c == null) continue;
        const ab = sub(P[b], P[a]), ac = sub(P[c], P[a]), H = L > 0 ? len(cross(ab, ac)) / L : 0, far = Math.max(len(ac), len(sub(P[c], P[b])));
        k = Math.min(k, H > 0 ? Math.floor(L * H / (4 * TOL * far)) : 0);
      }
      if (k < 2) continue;
      for (let i = 1; i < k; i++) { ids.push(P.length); P.push(lerp3(P[a], P[b], i / k)); added++; }
      // (never more new points than a stone can use: a Gable top with round corners and a Margin down both sides came
      // out of here with 2.8 million triangles and the export never finished)
      if (added > 60000) break;
    }
    if (added) seal(M, ids);
    return added;
  }

  // 2D helpers for one region (coordinates scaled to a unit box)
  const orient2 = (x, y, a, b, c) => (x[b] - x[a]) * (y[c] - y[a]) - (y[b] - y[a]) * (x[c] - x[a]);
  function incircle(x, y, a, b, c, d) {
    const adx = x[a] - x[d], ady = y[a] - y[d], bdx = x[b] - x[d], bdy = y[b] - y[d], cdx = x[c] - x[d], cdy = y[c] - y[d];
    const ad = adx * adx + ady * ady, bd = bdx * bdx + bdy * bdy, cd = cdx * cdx + cdy * cdy;
    return adx * (bdy * cd - bd * cdy) - ady * (bdx * cd - bd * cdx) + ad * (bdx * cdy - bdy * cdx);
  }
  function ringArea(x, y, r) { let s = 0; for (let i = 0; i < r.length; i++) { const a = r[i], b = r[(i + 1) % r.length]; s += x[a] * y[b] - x[b] * y[a]; } return s / 2; }
  function inRing(x, y, px, py, r) {
    let c = false;
    for (let i = 0, j = r.length - 1; i < r.length; j = i++) { const a = r[i], b = r[j]; if ((y[a] > py) !== (y[b] > py) && px < (x[b] - x[a]) * (py - y[a]) / (y[b] - y[a]) + x[a]) c = !c; }
    return c;
  }
  // one hole joined to the outline by a cut from its rightmost point (the outline CCW, the hole CW)
  function bridge(x, y, poly, hole) {
    let hi = 0; for (let i = 1; i < hole.length; i++) if (x[hole[i]] > x[hole[hi]] || (x[hole[i]] === x[hole[hi]] && y[hole[i]] < y[hole[hi]])) hi = i;
    const m = hole[hi], mx = x[m], my = y[m];
    let best = Infinity, bi = -1;
    for (let i = 0; i < poly.length; i++) {
      const a = poly[i], b = poly[(i + 1) % poly.length];
      if ((y[a] - my) * (y[b] - my) > 0 || y[a] === y[b]) continue;
      const ix = x[a] + (my - y[a]) / (y[b] - y[a]) * (x[b] - x[a]);
      if (ix >= mx - 1e-12 && ix < best) { best = ix; bi = x[a] > x[b] ? i : (i + 1) % poly.length; }
    }
    if (bi < 0) return null;
    // a corner of the outline nearer the ray, inside the triangle (m, hit, candidate), is seen better
    const P = poly[bi]; let pick = bi, ang = Infinity, dd = Infinity;
    const inT = (px, py) => { const s1 = (best - mx) * (py - my), s2 = (x[P] - best) * (py - my) - (y[P] - my) * (px - best), s3 = (mx - x[P]) * (py - y[P]) - (my - y[P]) * (px - x[P]); return (s1 >= 0 && s2 >= 0 && s3 >= 0) || (s1 <= 0 && s2 <= 0 && s3 <= 0); };
    for (let i = 0; i < poly.length; i++) {
      const v = poly[i]; if (v === P || x[v] < mx) continue;
      const pv = poly[(i - 1 + poly.length) % poly.length], nv = poly[(i + 1) % poly.length];
      if (orient2(x, y, pv, v, nv) >= 0) continue;          // not reflex
      if (!inT(x[v], y[v])) continue;
      const a = Math.abs(Math.atan2(y[v] - my, x[v] - mx)), d = Math.hypot(x[v] - mx, y[v] - my);
      if (a < ang - 1e-12 || (Math.abs(a - ang) <= 1e-12 && d < dd)) { ang = a; dd = d; pick = i; }
    }
    return poly.slice(0, pick + 1).concat(hole.slice(hi), hole.slice(0, hi + 1), [poly[pick]], poly.slice(pick + 1));
  }
  function earClip(x, y, ring) {
    const L = ring.slice(), out = [];
    const same = (a, b) => a === b || (x[a] === x[b] && y[a] === y[b]);
    let guard = 0, i = 0; const limit = 4 * L.length * L.length + 100;
    while (L.length > 3) {
      if (++guard > limit) return null;
      let found = -1;
      for (let s = 0; s < L.length; s++) {
        const k = (i + s) % L.length, p = L[(k - 1 + L.length) % L.length], c = L[k], q = L[(k + 1) % L.length];
        if (orient2(x, y, p, c, q) <= 1e-14) continue;
        let ok = true;
        for (const r of L) {
          if (same(r, p) || same(r, c) || same(r, q)) continue;
          if (orient2(x, y, p, c, r) >= 0 && orient2(x, y, c, q, r) >= 0 && orient2(x, y, q, p, r) >= 0) { ok = false; break; }
        }
        if (ok) { found = k; break; }
      }
      if (found < 0) return null;
      const p = L[(found - 1 + L.length) % L.length], c = L[found], q = L[(found + 1) % L.length];
      out.push([p, c, q]); L.splice(found, 1); i = found % L.length;
    }
    if (orient2(x, y, L[0], L[1], L[2]) > 1e-14) out.push([L[0], L[1], L[2]]);
    else if (Math.abs(orient2(x, y, L[0], L[1], L[2])) > 1e-14) return null;
    return out;
  }
  // constrained Delaunay: flips of every side that is not on the outline; insert(p) adds an inside point
  function cdt(x, y, tris, fixed) {
    const K = x.length + 1, T = tris.map(t => t.slice()), alive = T.map(() => true), E = new Map();
    const ek = (a, b) => a < b ? a * K + b : b * K + a;
    const link = t => { const v = T[t]; for (let k = 0; k < 3; k++) { const key = ek(v[k], v[(k + 1) % 3]); let u = E.get(key); if (!u) E.set(key, u = []); u.push(t); } };
    const unlink = t => { const v = T[t]; for (let k = 0; k < 3; k++) { const key = ek(v[k], v[(k + 1) % 3]), u = E.get(key); if (u) { const i = u.indexOf(t); if (i >= 0) u.splice(i, 1); } } };
    T.forEach((_, t) => link(t));
    let budget = 0;
    function legalize(stack) {
      while (stack.length) {
        if (++budget > 400000) return;
        const [a, b] = stack.pop(), key = ek(a, b);
        if (fixed.has(key)) continue;
        const us = E.get(key); if (!us || us.length !== 2) continue;
        let t1 = us[0], t2 = us[1];
        const third = t => T[t].find(v => v !== a && v !== b);
        let c = third(t1), d = third(t2);
        if (orient2(x, y, a, b, c) < 0) { const s = t1; t1 = t2; t2 = s; const s2 = c; c = d; d = s2; }
        if (!(orient2(x, y, a, b, c) > 0 && orient2(x, y, a, b, d) < 0)) continue;
        if (!(incircle(x, y, a, b, c, d) > 1e-12)) continue;
        if (!(orient2(x, y, a, d, c) > 1e-15 && orient2(x, y, d, b, c) > 1e-15)) continue;   // the quad must be convex
        unlink(t1); unlink(t2);
        T[t1] = [a, d, c]; T[t2] = [d, b, c];
        link(t1); link(t2);
        stack.push([a, d], [d, b], [b, c], [c, a]);
      }
    }
    const st = []; for (const key of E.keys()) { const a = Math.floor(key / K); st.push([a, key - a * K]); }
    legalize(st);
    function insert(p) {
      for (let t = 0; t < T.length; t++) {
        if (!alive[t]) continue;
        const [a, b, c] = T[t];
        const o1 = orient2(x, y, a, b, p), o2 = orient2(x, y, b, c, p), o3 = orient2(x, y, c, a, p);
        if (o1 < 0 || o2 < 0 || o3 < 0) continue;
        if (o1 < 1e-12 || o2 < 1e-12 || o3 < 1e-12) return false;      // on a side: left out
        unlink(t); alive[t] = false;
        [[a, b, p], [b, c, p], [c, a, p]].forEach(v => { T.push(v); alive.push(true); link(T.length - 1); });
        legalize([[a, b], [b, c], [c, a]]);
        return true;
      }
      return false;
    }
    return { insert, tris: () => T.filter((_, t) => alive[t]) };
  }
  // loops: [[[x, y] ...] ...] outlines CCW, holes CW -> { pts: [[x, y]], tris: [[i, j, k]] } (i < count of the outline
  // points: the given points, in order; after them the inside points added), or null when it cannot be done
  function triangulate(loops, opts) {
    const o = opts || {}, x = [], y = [], rings = [];
    loops.forEach(lp => { const r = []; lp.forEach(p => { r.push(x.length); x.push(p[0]); y.push(p[1]); }); rings.push(r); });
    return triangulateIds(x, y, rings, o);
  }
  function triangulateIds(x0, y0, rings, o) {
    // a unit box, so the tolerances above mean the same on every face
    let x1 = Infinity, y1 = Infinity, x2 = -Infinity, y2 = -Infinity;
    for (let i = 0; i < x0.length; i++) { x1 = Math.min(x1, x0[i]); y1 = Math.min(y1, y0[i]); x2 = Math.max(x2, x0[i]); y2 = Math.max(y2, y0[i]); }
    const sc = Math.max(x2 - x1, y2 - y1); if (!(sc > 0)) return null;
    const x = x0.map(v => (v - x1) / sc), y = y0.map(v => (v - y1) / sc);
    const outers = [], holes = [];
    for (const r of rings) { if (r.length < 3) continue; const a = ringArea(x, y, r); if (a > 0) outers.push({ r, a }); else if (a < 0) holes.push(r); }
    if (!outers.length) return null;
    const own = outers.map(() => []);
    for (const h of holes) {
      let best = -1;
      outers.forEach((ou, i) => { if (inRing(x, y, x[h[0]], y[h[0]], ou.r) && (best < 0 || ou.a < outers[best].a)) best = i; });
      if (best < 0) return null;
      own[best].push(h);
    }
    let tris = [];
    for (let i = 0; i < outers.length; i++) {
      let poly = outers[i].r;
      const hs = own[i].slice().sort((p, q) => Math.max(...q.map(v => x[v])) - Math.max(...p.map(v => x[v])));
      for (const h of hs) { poly = bridge(x, y, poly, h); if (!poly) return null; }
      const t = earClip(x, y, poly); if (!t) return null;
      tris = tris.concat(t);
    }
    // the inside points: a staggered grid every h (in the face's own inches), at least h/2 from every side
    const h = o.h > 0 ? o.h / sc : 0, xs = x.slice(), ys = y.slice();
    const segs = []; for (const r of rings) for (let i = 0; i < r.length; i++) segs.push([r[i], r[(i + 1) % r.length]]);
    let added = [];
    if (h > 0) {
      let hh = h;
      for (let tries = 0; tries < 6; tries++) {
        added = [];
        for (let row = 0, py = hh * 0.5 + hh * 0.0137; py < 1 + 1e-9; py += hh * 0.866, row++) {
          for (let px = (row % 2 ? hh * 0.5 : 0) + hh * 0.0291; px < 1 + 1e-9; px += hh) {
            let ins = false; for (const r of rings) if (inRing(x, y, px, py, r)) ins = !ins;
            if (!ins) continue;
            let dmin = Infinity;
            for (const [a, b] of segs) {
              const dx = x[b] - x[a], dy = y[b] - y[a], l2 = dx * dx + dy * dy, t = l2 ? Math.max(0, Math.min(1, ((px - x[a]) * dx + (py - y[a]) * dy) / l2)) : 0;
              dmin = Math.min(dmin, Math.hypot(px - x[a] - dx * t, py - y[a] - dy * t)); if (dmin < hh * 0.5) break;
            }
            if (dmin >= hh * 0.5) added.push([px, py]);
          }
        }
        if (added.length <= (o.max || 1500)) break;
        hh *= 1.35;
      }
      if (added.length > (o.max || 1500)) added = [];
    }
    const nBase = xs.length;
    added.forEach(p => { xs.push(p[0]); ys.push(p[1]); });
    const K = xs.length + 1, fixed = new Set();
    for (const r of rings) for (let i = 0; i < r.length; i++) { const a = r[i], b = r[(i + 1) % r.length]; fixed.add(a < b ? a * K + b : b * K + a); }
    const C = cdt(xs, ys, tris, fixed);
    for (let i = 0; i < added.length; i++) C.insert(nBase + i);
    const out = C.tris();
    // check: every triangle turns the right way and together they cover the faces exactly
    let want = 0; for (const r of rings) want += ringArea(x, y, r);
    let got = 0;
    for (const t of out) { const a = orient2(xs, ys, t[0], t[1], t[2]); if (!(a > 0)) return null; got += a / 2; }
    if (Math.abs(got - want) > 1e-9 + 1e-7 * Math.abs(want)) return null;
    return { pts: xs.map((v, i) => [v * sc + x1, ys[i] * sc + y1]), tris: out, base: nBase };
  }
  // UVs of a point in a flat region: from the original triangle it falls in (exact for the builder's flat uv maps)
  function retriangulateFlat(M, opts) {
    const o = opts || {}, R = regionsOf(M), P = M.P, T = M.T, drop = new Set(), add = [];
    let redone = 0;
    for (const r of R.regions) {
      if (!r.flat || r.tris.length < 2) continue;
      // owner, 2026-12-10: past clean's time limit the faces left keep the triangles they have (each face is drawn again
      // on its own, between the same points on its sides, so the stone stays sealed). Only sealing looked at the limit
      if (M.deadline && Date.now() > M.deadline) break;
      let worst = 0; for (const ti of r.tris) { const v = T[ti].v; worst = Math.max(worst, aspectOf(P[v[0]], P[v[1]], P[v[2]])); }
      if (worst <= (o.aspect || 6)) continue;
      const loops = loopsOf(M, r.tris); if (!loops || !loops.length) continue;
      // one uv per point in the region (a seam inside it: left as it is; points welded together differ by a hair, 1e-3)
      const uvOf = new Map(); let seam = false;
      const t0 = T[r.tris[0]], hasUv = !!t0.uv;
      for (const ti of r.tris) {
        const t = T[ti]; if (!!t.uv !== hasUv) { seam = true; break; }
        if (!hasUv) continue;
        for (let k = 0; k < 3; k++) { const q = uvOf.get(t.v[k]); if (!q) uvOf.set(t.v[k], t.uv[k]); else if (Math.abs(q[0] - t.uv[k][0]) > 1e-3 || Math.abs(q[1] - t.uv[k][1]) > 1e-3) { seam = true; break; } }
        if (seam) break;
      }
      if (seam) continue;
      const n = r.n, ax = Math.abs(n[0]) < 0.9 ? [1, 0, 0] : [0, 1, 0], U = unit(cross(ax, n)), W = cross(n, U), O = P[loops[0][0]];
      const ids = [], local = new Map(), x = [], y = [];
      const lid = v => { if (!local.has(v)) { local.set(v, ids.length); ids.push(v); const d = sub(P[v], O); x.push(dot(d, U)); y.push(dot(d, W)); } return local.get(v); };
      const rings = loops.map(lp => lp.map(lid));
      let per = 0; for (const lp of loops) for (let i = 0; i < lp.length; i++) per += len(sub(P[lp[(i + 1) % lp.length]], P[lp[i]]));
      const h = regionH(r.area, per);
      const res = triangulateIds(x, y, rings, { h, max: o.max || 1500 });
      if (!res) continue;
      // uv of the new inside points from the triangle of the region they fall in
      const ot = r.tris.map(ti => T[ti].v.map(v => { const d = sub(P[v], O); return [dot(d, U), dot(d, W)]; }));
      const newId = [];
      let lost = false;
      for (let i = res.base; i < res.pts.length; i++) {
        const [px, py] = res.pts[i];
        let uv = null;
        if (hasUv) {
          for (let j = 0; j < ot.length && !uv; j++) {
            const [A, B, C] = ot[j], d = (B[0] - A[0]) * (C[1] - A[1]) - (B[1] - A[1]) * (C[0] - A[0]); if (!d) continue;
            const l1 = ((B[0] - px) * (C[1] - py) - (B[1] - py) * (C[0] - px)) / d, l2 = ((C[0] - px) * (A[1] - py) - (C[1] - py) * (A[0] - px)) / d, l3 = 1 - l1 - l2;
            if (l1 >= -1e-7 && l2 >= -1e-7 && l3 >= -1e-7) { const q = T[r.tris[j]].uv; uv = [l1 * q[0][0] + l2 * q[1][0] + l3 * q[2][0], l1 * q[0][1] + l2 * q[1][1] + l3 * q[2][1]]; }
          }
          if (!uv) { lost = true; break; }
        }
        newId.push({ p: [O[0] + U[0] * px + W[0] * py, O[1] + U[1] * px + W[1] * py, O[2] + U[2] * px + W[2] * py], uv });
      }
      if (lost) continue;
      const base = P.length;
      newId.forEach(q => P.push(q.p));
      const gid = i => i < res.base ? ids[i] : base + (i - res.base);
      const uvAt = i => !hasUv ? null : i < res.base ? uvOf.get(ids[i]).slice() : newId[i - res.base].uv.slice();
      for (const t of res.tris) add.push({ v: t.map(gid), n: [n.slice(), n.slice(), n.slice()], uv: hasUv ? t.map(uvAt) : null, part: t0.part, mat: t0.mat, rock: false, smooth: false });
      r.tris.forEach(ti => drop.add(ti));
      redone++;
    }
    M.T = T.filter((_, i) => !drop.has(i)).concat(add);
    return redone;
  }

  // points no triangle uses are taken out, and the ids made 0..n-1
  function compact(M) {
    const map = new Int32Array(M.P.length).fill(-1), P = [];
    for (const t of M.T) t.v = t.v.map(v => { if (map[v] < 0) { map[v] = P.length; P.push(M.P[v]); } return map[v]; });
    M.P = P;
    return M;
  }

  /* ---------------------------------------------------------------- the whole pass */
  // pieces: [{ parts, name }] in inches -> [{ P, T, name }] (stones with no triangle left are not returned)
  // (review 2026-12-09) a stone of exact OpenCascade faces (pc.exact) is closed already and keeps its own triangles; the
  // even triangles stop after o.budgetMs (12 s) of the whole pass and sealing a little after (M.deadline), so a stone
  // that would take minutes is left as it is (the export's report then says what is wrong with it) instead of freezing
  function clean(pieces, opts) {
    const o = opts || {}, t0 = Date.now(), budget = o.budgetMs || 12000, now = () => Date.now();
    const ms = pieces.map(pc => { const M = fromParts(pc.parts); M.name = pc.name; M.exact = !!pc.exact; M.deadline = t0 + 2.5 * budget; orientMesh(M, { each: true }); fixNormals(M); return M; });
    const dropped = o.keepHidden ? 0 : dropHidden(ms);
    ms.forEach(M => {
      dropDegenerate(M);
      // an exact stone's faces already share every point of their common edges: nothing to seal (on its long thin fillet
      // triangles sealing split on and on, minutes for a thin stone)
      if (!M.exact) seal(M);
      if (o.even !== false && !M.exact && now() - t0 < budget) { splitLong(M); retriangulateFlat(M, o); seal(M); }
      delete M.deadline;
      fixNormals(M);
      compact(M);
    });
    const out = ms.filter(M => M.T.length);
    out.hidden = dropped;
    return out;
  }

  // the stone's triangles sorted by finish: groups [{ mat, start, count }] (start and count in triangles)
  function groupByMaterial(M) {
    const order = M.T.map((t, i) => i).sort((a, b) => (M.T[a].mat - M.T[b].mat) || (a - b));
    M.T = order.map(i => M.T[i]);
    const groups = [];
    M.T.forEach((t, i) => { const g = groups[groups.length - 1]; if (g && g.mat === t.mat) g.count++; else groups.push({ mat: t.mat, start: i, count: 1 }); });
    return groups;
  }

  /* ---------------------------------------------------------------- what is wrong with a stone (the self-tests, the log) */
  function stats(M, opts) {
    const o = opts || {}, P = M.P, T = M.T, NP = P.length + 1, F = T.map(t => t.v);
    const live = new Uint8Array(T.length);
    let zero = 0, slivers = 0, maxAspect = 0, disagree = 0, cornerBad = 0, vol = 0;
    T.forEach((t, i) => {
      const v = t.v, c = triCross(P, v), a = len(c) / 2;
      if (v[0] === v[1] || v[1] === v[2] || v[0] === v[2] || !(a >= MIN_AREA)) { zero++; return; }
      live[i] = 1;
      const as = aspectOf(P[v[0]], P[v[1]], P[v[2]]); if (as > (o.sliver || 20)) slivers++; maxAspect = Math.max(maxAspect, as);
      const fn = unit(c);
      if (t.n) { const s = unit([t.n[0][0] + t.n[1][0] + t.n[2][0], t.n[0][1] + t.n[1][1] + t.n[2][1], t.n[0][2] + t.n[1][2] + t.n[2][2]]); if (dot(s, fn) < 0) disagree++; if (t.n.some(n => dot(unit(n), fn) <= 0)) cornerBad++; }
      vol += dot(P[v[0]], cross(P[v[1]], P[v[2]])) / 6;
    });
    const dirE = new Map(), und = new Map();
    T.forEach((t, i) => { if (!live[i]) return; for (let k = 0; k < 3; k++) { const a = t.v[k], b = t.v[(k + 1) % 3]; dirE.set(a * NP + b, (dirE.get(a * NP + b) || 0) + 1); const key = a < b ? a * NP + b : b * NP + a; und.set(key, (und.get(key) || 0) + 1); } });
    let open = 0, nonManifold = 0, sameDir = 0; const bnd = [];
    for (const [k, n] of und) { if (n === 1) { open++; bnd.push(k); } else if (n > 2) nonManifold++; }
    // owner, 2026-12-10: open edges that lie on a face left out on purpose (dropHidden: M.left) are meant (leftOut). The rest
    // are faults: gaps is how many places they make (edges that touch, one place)
    let leftOut = 0; const bad = [];
    const box = (M.left || []).map(f => [0, 1, 2].map(k => [Math.min(f.p[0][k], f.p[1][k], f.p[2][k]) - HIDE_TOL, Math.max(f.p[0][k], f.p[1][k], f.p[2][k]) + HIDE_TOL]));
    for (const k of bnd) {
      const a = Math.floor(k / NP), m = lerp3(P[a], P[k - a * NP], 0.5);
      if (box.length && M.left.some((f, i) => box[i].every((r, j) => m[j] >= r[0] && m[j] <= r[1]) && inTri3(m, f.p, f.n, HIDE_TOL))) leftOut++; else bad.push(k);
    }
    // owner, 2026-12-10 (third review): an edge more than two faces share is not a gap. The stone is closed there; its
    // surface touches itself (a 2" Ogee on a plain tablet has 2 such edges, as it did before). It is counted as nonManifold
    // and not said to the person (P3Export.gaps), so an ordinary Ogee stone is not called "not quite closed"
    let gaps = 0;
    if (bad.length) {
      const up = new Map(), find = v => { let r = v; while (up.has(r) && up.get(r) !== r) r = up.get(r); return r; };
      for (const k of bad) { const a = Math.floor(k / NP), b = k - a * NP; if (!up.has(a)) up.set(a, a); if (!up.has(b)) up.set(b, b); const ra = find(a), rb = find(b); if (ra !== rb) up.set(ra, rb); }
      const roots = new Set(); for (const v of up.keys()) roots.add(find(v)); gaps = roots.size;
    }
    for (const n of dirE.values()) if (n > 1) sameDir++;
    // T-junctions: a point of the stone lying inside an open side
    let tj = 0;
    if (bnd.length) {
      const used = new Set(); T.forEach((t, i) => { if (live[i]) t.v.forEach(v => used.add(v)); });
      const g = pointGrid(P, used, 0.5);
      for (const k of bnd) {
        const a = Math.floor(k / NP), b = k - a * NP, A = P[a], B = P[b], AB = sub(B, A), L = len(AB);
        const steps = Math.max(1, Math.ceil(L / 0.25)), seen = new Set(); let hit = false;
        for (let s = 0; s <= steps && !hit; s++) {
          const q = lerp3(A, B, s / steps), ix = Math.floor(q[0] / 0.5), iy = Math.floor(q[1] / 0.5), iz = Math.floor(q[2] / 0.5);
          for (let dx = -1; dx <= 1 && !hit; dx++) for (let dy = -1; dy <= 1 && !hit; dy++) for (let dz = -1; dz <= 1 && !hit; dz++) {
            const kk = hashKey(ix + dx, iy + dy, iz + dz); if (seen.has(kk)) continue; seen.add(kk);
            for (const v of g.get(kk) || []) {
              if (v === a || v === b) continue;
              const r = sub(P[v], A), t = dot(r, AB) / (L * L); if (!(t > 1e-9 && t < 1 - 1e-9)) continue;
              if (len(sub(r, [AB[0] * t, AB[1] * t, AB[2] * t])) < TOL) { hit = true; break; }
            }
          }
        }
        if (hit) tj++;
      }
    }
    // pointing in (review 2026-12-09, done per surface so parts that overlap inside one stone are not miscounted and a large
    // stone is quick): the triangles are joined into surfaces wound one way throughout. A surface closed on its own points in
    // when its volume is negative; any other by the signed counts of rays from just in front of and behind its largest
    // triangles (windSide), against every face of the stone
    let inward = 0;
    if (o.rays !== false && T.length) {
      const E = edgeMap(F, live, NP), R = patchesOf(F, live, E, NP, true, null), openLive = new Uint8Array(T.length), todo = [];
      R.patches.forEach((list, i) => {
        if (R.closed[i]) { if (volumeOf(P, F, list) < 0) inward += list.length; }
        else { todo.push(list); for (const t of list) openLive[t] = 1; }
      });
      if (todo.length) {
        // the signed counts along the 6 rays, against every face of the stone: a surface points in when turning it over
        // makes them clearly agree better (parts that overlap are counted right, review 2026-12-09)
        const all = parityIndex(P, F, live), own = new Uint8Array(T.length), area = new Float64Array(T.length), eff = t => F[t];
        T.forEach((t, i) => { if (live[i]) area[i] = len(triCross(P, F[i])); });
        for (const list of todo) if (clearlyTurn(windSide(P, list, area, eff, all, null, own, 15))) inward += list.length;
      }
    }
    return { tris: T.length, points: P.length, inward, disagree, cornerBad, zero, slivers, maxAspect: Math.round(maxAspect * 10) / 10, open, leftOut, gaps, nonManifold, sameDir, tJunctions: tj, volume: vol, closed: open === 0 };
  }

  // soup stats of plain parts ({ pos, idx } in inches): all of them welded as one stone (for "before" numbers)
  function statsOfParts(parts, opts) {
    const xyz = [], F = [];
    parts.forEach(p => {
      const n = p.pos.length / 3, nt = p.idx ? p.idx.length / 3 : n / 3, base = xyz.length / 3;
      for (let i = 0; i < p.pos.length; i++) xyz.push(p.pos[i]);
      for (let t = 0; t < nt; t++) F.push(p.idx ? [base + p.idx[t * 3], base + p.idx[t * 3 + 1], base + p.idx[t * 3 + 2]] : [base + t * 3, base + t * 3 + 1, base + t * 3 + 2]);
    });
    const w = weld(xyz, TOL), T = F.map(f => ({ v: f.map(i => w.map[i]), n: null }));
    return stats({ P: w.P, T }, opts);
  }

  // which way a loose overlay (a face design, a cut-out shade) faces: away from the stone it sits on. tris: [[A, B, C]]
  // points; stone: { P, T } -> true when the overlay's winding points into the stone (it should be turned over)
  function facesIntoStone(A, B, C, stoneIdx, reach) {
    const c = cross(sub(B, A), sub(C, A)), l = len(c); if (!(l > 0)) return false;
    const n = [c[0] / l, c[1] / l, c[2] / l], m = [(A[0] + B[0] + C[0]) / 3, (A[1] + B[1] + C[1]) / 3, (A[2] + B[2] + C[2]) / 3];
    const r = reach || 0.3;
    // inside the stone a short way behind (the face design's side), or a short way in front (it was turned in)
    const behind = stoneIdx.votes([m[0] - n[0] * r, m[1] - n[1] * r, m[2] - n[2] * r]), ahead = stoneIdx.votes([m[0] + n[0] * r, m[1] + n[1] * r, m[2] + n[2] * r]);
    return ahead >= 4 && behind <= 2;
  }
  function solidIndex(meshes) {
    const P = [], F = [];
    meshes.forEach(M => { const b = P.length; M.P.forEach(p => P.push(p)); M.T.forEach(t => F.push([t.v[0] + b, t.v[1] + b, t.v[2] + b])); });
    return parityIndex(P, F);
  }

  // parts that share a point (within TOL) are one stone: [[part ...] ...] (for parts with no piece group)
  function components(parts) {
    const xyz = [], owner = [];
    parts.forEach((p, pi) => { for (let i = 0; i < p.pos.length; i += 3) { xyz.push(p.pos[i], p.pos[i + 1], p.pos[i + 2]); owner.push(pi); } });
    const w = weld(xyz, TOL), up = parts.map((_, i) => i), find = i => up[i] === i ? i : (up[i] = find(up[i]));
    const first = new Map();
    owner.forEach((pi, k) => { const id = w.map[k]; if (!first.has(id)) first.set(id, pi); else { const a = find(first.get(id)), b = find(pi); if (a !== b) up[a] = b; } });
    const out = new Map();
    parts.forEach((p, i) => { const r = find(i); if (!out.has(r)) out.set(r, []); out.get(r).push(p); });
    return [...out.values()];
  }

  root.P3Mesh = { TOL, weld, orient, parityIndex, fromParts, dropDegenerate, orientMesh, fixNormals, dropHidden, splitTJunctions, splitLong, regionsOf,
    retriangulateFlat, compact, clean, seal, groupByMaterial, stats, statsOfParts, triangulate, facesIntoStone, solidIndex, aspectOf, flipTri, components };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.P3Mesh;
})(typeof window !== 'undefined' ? window : globalThis);
