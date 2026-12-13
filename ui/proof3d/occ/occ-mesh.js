/* DeepCarve exact 3D: an exact solid -> triangles keyed by the Shape Builder's face keys, in the piece group's inches.
 * ES module, used by occ-core.js. Each triangle is keyed by where it is (the cap it lies on, the piece of the outline it
 * is beside, how deep it is down the side) against the spec's own outline and edges, so the keys are exactly those the
 * standard mesh uses (front, back, top, left, the edges' e_ keys, front~hole). A face of the solid that is one key for
 * nearly all its area takes that key whole. uv: inches on the face's main plane, as the builder's own faces.
 * owner, 2026-12-10: a face of a ridge or apex top is keyed whole by its centre and normal (occ-crown.js crownKeyOf), and
 * the level face under a crown's corner as the standard mesh keys it (underKey).
 * owner, 2026-12-10: a face split by a border's band's interior contour (occ-band.js) is the band outside the panel, else the
 * face; the rock pitch faces (spec.rock) are drawn chipped (occ-rock.js; flagged rock, so the page draws them as the
 * builder's chips). faceKeys: each face of the solid's key, in the solid's order of faces (Save STEP names them).
 * owner, 2026-12-10: a band below the polish is cut down (occ-band.js); its face at that depth is the band outside the
 * panel, and the step along its interior contour is the band's too (bandStepKeyOf).
 *   tessellate(R, shape, spec, geo, { keysOnly }) -> { meshes, tris, zero, flipped, volume, faceKeys } (keysOnly: faceKeys alone)
 */
import { capEdges } from './occ-edges.js';
import { crownKeyOf, crownUnder, crownShoulder } from './occ-crown.js';
import { bandKeyOf, bandStepKeyOf } from './occ-band.js';
import { chipRock } from './occ-rock.js';

function inside(poly, x, y) {
  let c = false;
  for (let i = 0, j = poly.length - 1; i < poly.length; j = i++) { const a = poly[i], b = poly[j]; if ((a[1] > y) !== (b[1] > y) && x < (b[0] - a[0]) * (y - a[1]) / ((b[1] - a[1]) || 1e-12) + a[0]) c = !c; }
  return c;
}

/* owner, 2026-12-10: the key of a point on an edge whose profile has a finish per segment (ed.seg: each segment's key): the
   segment of the section nearest the point, u inches in from the outline on the cap and v inches down from it. The edge's
   own key for any other edge */
const SEGS = new WeakMap();
function segPolys(ed) {
  let s = SEGS.get(ed); if (s) return s;
  const ns = ed.nodes, P = (x, y) => [x * ed.w, y * ed.d];
  s = [];
  for (let i = 0; i < ns.length - 1; i++) {
    const a = ns[i], b = ns[i + 1], pts = [];
    if (a.ho || b.hi) {
      const c1 = a.ho ? [a.x + a.ho[0], a.y + a.ho[1]] : [a.x, a.y], c2 = b.hi ? [b.x + b.hi[0], b.y + b.hi[1]] : [b.x, b.y];
      for (let k = 0; k <= 16; k++) { const t = k / 16, m = 1 - t; pts.push(P(m * m * m * a.x + 3 * m * m * t * c1[0] + 3 * m * t * t * c2[0] + t * t * t * b.x, m * m * m * a.y + 3 * m * m * t * c1[1] + 3 * m * t * t * c2[1] + t * t * t * b.y)); }
    } else pts.push(P(a.x, a.y), P(b.x, b.y));
    s.push(pts);
  }
  SEGS.set(ed, s); return s;
}
function segKeyOf(ed, u, v) {
  if (!ed || !ed.seg) return ed ? ed.key : null;
  let best = 0, bd = 1e9;
  segPolys(ed).forEach((pts, i) => {
    for (let k = 0; k < pts.length - 1; k++) {
      const a = pts[k], b = pts[k + 1], dx = b[0] - a[0], dy = b[1] - a[1], l = dx * dx + dy * dy, t = l ? Math.max(0, Math.min(1, ((u - a[0]) * dx + (v - a[1]) * dy) / l)) : 0;
      const d = Math.hypot(u - a[0] - dx * t, v - a[1] - dy * t); if (d < bd) { bd = d; best = i; }
    }
  });
  return ed.seg[best] || ed.key;
}

export function tessellate(R, shape, spec, geo, opts) {
  const o = opts || {};
  const m = shape.mesh({ tolerance: o.tolerance || 0.02, angularTolerance: o.angularTolerance || 0.3 });
  const V = m.vertices, Nn = m.normals, I = m.triangles, nt = I.length / 3, T = spec.T;
  // the solid's triangles point out (replicad turns reversed faces); the signed volume says so, else all are turned
  let vol = 0;
  for (let t = 0; t < nt; t++) {
    const a = I[t * 3] * 3, b = I[t * 3 + 1] * 3, c = I[t * 3 + 2] * 3;
    vol += (V[a] * (V[b + 1] * V[c + 2] - V[b + 2] * V[c + 1]) - V[a + 1] * (V[b] * V[c + 2] - V[b + 2] * V[c]) + V[a + 2] * (V[b] * V[c + 1] - V[b + 1] * V[c])) / 6;
  }
  const flip = vol < 0;
  const E = { hi: capEdges(spec.loop, 'hi'), lo: capEdges(spec.loop, 'lo') }, n = spec.loop.length;
  const side = i => spec.id + '.' + spec.loop[i].tag;
  const near = (x, y) => { let i = -1, d = 1e9; for (const s of geo.segs) { const q = s.dist(x, y); if (q < d) { d = q; i = s.i; } } return { i, d }; };
  const nearHole = (x, y) => { let d = 1e9; for (const s of geo.holeSegs) d = Math.min(d, s.dist(x, y)); return d; };
  const nearPocket = (x, y) => { let d = 1e9; for (const s of geo.pocketSegs || []) d = Math.min(d, s.dist(x, y)); return d; };
  const inPocket = (x, y, t) => (spec.pockets || []).some(pk => T - t > 1e-4 && T - t <= pk.depth + 1e-4 && inside(pk.p, x, y));
  const keyOf = (c, nz) => {
    const dHi = T - c[2], dLo = c[2], o = near(c[0], c[1]);
    if (spec.pockets && spec.pockets.length && (inPocket(c[0], c[1], c[2]) || (Math.abs(nz) < 0.05 && dHi < 1e-3 + Math.max(...spec.pockets.map(p => p.depth)) && nearPocket(c[0], c[1]) < o.d && nearPocket(c[0], c[1]) < 1e-3))) return spec.keys.pocket || spec.keys.hi;
    if (Math.abs(nz) > 0.995) {
      const cap = dHi <= dLo ? 'hi' : 'lo', ed = E[cap][o.i];
      if (ed && o.d < ed.w - 1e-3) return segKeyOf(ed, o.d, 0);
      return (spec.bands && bandKeyOf(spec, cap, c[0], c[1])) || spec.keys[cap];
    }
    if (Math.abs(nz) < 0.05) {
      if (geo.holeSegs.length && nearHole(c[0], c[1]) < o.d) return spec.keys.hole;
      // owner, 2026-12-10: the step down along a band below the polish is the band's
      if (spec.bands) { const bk = bandStepKeyOf(spec, c[0], c[1], c[2], o.d); if (bk) return bk; }
      const h = E.hi[o.i], l = E.lo[o.i];
      if (h && dHi < h.d - 1e-3) return segKeyOf(h, 0, dHi);
      if (l && dLo < l.d - 1e-3) return segKeyOf(l, 0, dLo);
      return side(o.i);
    }
    const cap = nz > 0 ? 'hi' : 'lo', ed = E[cap][o.i] || E[cap][(o.i - 1 + n) % n] || E[cap][(o.i + 1) % n];
    return ed ? segKeyOf(ed, o.d, cap === 'hi' ? dHi : dLo) : side(o.i);
  };
  /* the face under a crown's corner takes the key the standard mesh gives it: the top's own edge on that face when it
     has one (crownStep), else the edge of the side beside it, or that side (crownUnder) */
  const underKey = c => {
    const cap = T - c[2] <= c[2] ? 'hi' : 'lo', o = near(c[0], c[1]);
    if (spec.loop[o.i].tag === 'top' && E[cap][o.i]) return E[cap][o.i].key;
    let j = -1, d = 1e9; for (const s of geo.segs) { if (spec.loop[s.i].tag === 'top') continue; const q = s.dist(c[0], c[1]); if (q < d) { d = q; j = s.i; } }
    return j < 0 ? spec.keys[cap] : E[cap][j] ? E[cap][j].key : side(j);
  };
  // each triangle's key and area
  const key = new Array(nt), ar = new Float64Array(nt), tn = spec.crowns && spec.crowns.length ? new Float64Array(nt * 3) : null;
  let zero = 0;
  for (let t = 0; t < nt; t++) {
    const a = I[t * 3] * 3, b = I[t * 3 + 1] * 3, c = I[t * 3 + 2] * 3;
    const u = [V[b] - V[a], V[b + 1] - V[a + 1], V[b + 2] - V[a + 2]], w = [V[c] - V[a], V[c + 1] - V[a + 1], V[c + 2] - V[a + 2]];
    const cr = [u[1] * w[2] - u[2] * w[1], u[2] * w[0] - u[0] * w[2], u[0] * w[1] - u[1] * w[0]], L = Math.hypot(...cr);
    ar[t] = L / 2; if (L < 1e-12) zero++;
    const nz = (flip ? -1 : 1) * (L ? cr[2] / L : 0);
    if (tn && L) { const s = flip ? -1 : 1; tn[t * 3] = s * cr[0] / L; tn[t * 3 + 1] = s * cr[1] / L; tn[t * 3 + 2] = s * cr[2] / L; }
    key[t] = keyOf([(V[a] + V[b] + V[c]) / 3, (V[a + 1] + V[b + 1] + V[c + 1]) / 3, (V[a + 2] + V[b + 2] + V[c + 2]) / 3], nz);
  }
  // a face of the solid that is one key for 90 % of its area is that key whole (no ragged line across a smooth face)
  const groups = m.faceGroups || [];
  groups.forEach(g => {
    const t0 = g.start / 3, t1 = t0 + g.count / 3, by = new Map(); let all = 0;
    for (let t = t0; t < t1; t++) { by.set(key[t], (by.get(key[t]) || 0) + ar[t]); all += ar[t]; }
    let best = null, bv = -1; by.forEach((v, k) => { if (v > bv) { bv = v; best = k; } });
    if (by.size > 1 && all > 0 && bv / all >= 0.9) for (let t = t0; t < t1; t++) key[t] = best;
  });
  /* owner, 2026-12-10: a face of a ridge or apex top is keyed whole by where it is and which way it faces (occ-crown.js
     crownKeyOf): its centre and its normal, weighed by area (every face of a crown is flat) */
  if (tn) groups.forEach(g => {
    const t0 = g.start / 3, t1 = t0 + g.count / 3, c = [0, 0, 0], nn = [0, 0, 0]; let all = 0;
    for (let t = t0; t < t1; t++) {
      const a = ar[t]; all += a;
      for (let k = 0; k < 3; k++) { const v = I[t * 3 + k] * 3; c[0] += a * V[v] / 3; c[1] += a * V[v + 1] / 3; c[2] += a * V[v + 2] / 3; }
      nn[0] += a * tn[t * 3]; nn[1] += a * tn[t * 3 + 1]; nn[2] += a * tn[t * 3 + 2];
    }
    if (!(all > 0)) return;
    const nl = Math.hypot(nn[0], nn[1], nn[2]) || 1, cen = [c[0] / all, c[1] / all, c[2] / all], nrm = [nn[0] / nl, nn[1] / nl, nn[2] / nl];
    // owner, 2026-12-10 (review): the stone's top showing at a crown's shoulder, a triangle at a time (crownShoulder)
    if (crownShoulder(spec, cen, nrm)) {
      for (let t = t0; t < t1; t++) {
        const a = I[t * 3] * 3, b = I[t * 3 + 1] * 3, d = I[t * 3 + 2] * 3;
        const kt = crownKeyOf(spec, [(V[a] + V[b] + V[d]) / 3, (V[a + 1] + V[b + 1] + V[d + 1]) / 3, (V[a + 2] + V[b + 2] + V[d + 2]) / 3], nrm);
        if (kt) key[t] = kt;
      }
      return;
    }
    const k = crownUnder(spec, cen, nrm) ? underKey(cen) : crownKeyOf(spec, cen, nrm);
    if (k) for (let t = t0; t < t1; t++) key[t] = k;
  });
  /* each face of the solid's key (the most of its area), in the solid's order of faces: Save STEP names its rock pitch faces */
  const faceKeys = groups.map(g => {
    const t0 = g.start / 3, t1 = t0 + g.count / 3, by = new Map();
    for (let t = t0; t < t1; t++) by.set(key[t], (by.get(key[t]) || 0) + ar[t]);
    let best = null, bv = -1; by.forEach((v, k) => { if (v > bv) { bv = v; best = k; } });
    return best;
  });
  if (o.keysOnly) return { faceKeys, tris: nt, zero, flipped: flip };
  // into the piece group's frame
  const F = spec.frame, X = (x, y, t) => [F.o[0] + F.ax[0] * x + F.ay[0] * y + F.at[0] * t, F.o[1] + F.ax[1] * x + F.ay[1] * y + F.at[1] * t, F.o[2] + F.ax[2] * x + F.ay[2] * y + F.at[2] * t];
  const D = (x, y, t) => [F.ax[0] * x + F.ay[0] * y + F.at[0] * t, F.ax[1] * x + F.ay[1] * y + F.at[1] * t, F.ax[2] * x + F.ay[2] * y + F.at[2] * t];
  // each face's main plane for its uv
  const faceOf = new Int32Array(nt).fill(-1), axisOf = [];
  groups.forEach((g, gi) => {
    const t0 = g.start / 3, t1 = t0 + g.count / 3, s = [0, 0, 0];
    for (let t = t0; t < t1; t++) {
      faceOf[t] = gi;
      for (let k = 0; k < 3; k++) { const v = I[t * 3 + k] * 3, d = D(Nn[v], Nn[v + 1], Nn[v + 2]); s[0] += d[0]; s[1] += d[1]; s[2] += d[2]; }
    }
    const ab = s.map(Math.abs); axisOf.push(ab[1] >= ab[0] && ab[1] >= ab[2] ? 1 : ab[0] >= ab[2] ? 0 : 2);
  });
  const uvOf = (p, ax) => ax === 1 ? [p[0], p[2]] : ax === 0 ? [p[2], p[1]] : [p[0], p[1]];
  /* owner, 2026-12-10: the rock pitch faces chipped, their triangles split (and the sides they share split in the faces
     beside them), so the drawing is new triangles; the solid is not changed */
  const ch = spec.rock ? chipRock(V, Nn, I, key, faceOf, spec, flip) : null;
  const VV = ch ? ch.V : V, NV = ch ? ch.N : Nn, IV = ch ? ch.I : I, KV = ch ? ch.key : key, FV = ch ? ch.face : faceOf, FL = ch ? false : flip, n3 = IV.length / 3;
  const area3 = t => { const a = IV[t * 3] * 3, b = IV[t * 3 + 1] * 3, c = IV[t * 3 + 2] * 3, u = [VV[b] - VV[a], VV[b + 1] - VV[a + 1], VV[b + 2] - VV[a + 2]], w = [VV[c] - VV[a], VV[c + 1] - VV[a + 1], VV[c + 2] - VV[a + 2]]; return Math.hypot(u[1] * w[2] - u[2] * w[1], u[2] * w[0] - u[0] * w[2], u[0] * w[1] - u[1] * w[0]) / 2; };
  const out = new Map();
  for (let t = 0; t < n3; t++) {
    if ((ch ? area3(t) : ar[t]) < 5e-13) continue;   // nothing to draw: left out (none are expected; counted in zero)
    const k = KV[t];
    if (!out.has(k)) out.set(k, { key: k, map: new Map(), pos: [], nrm: [], uv: [], idx: [] });
    const M = out.get(k), ax = FV[t] >= 0 ? axisOf[FV[t]] : 2;
    const ids = [IV[t * 3], IV[t * 3 + 1], IV[t * 3 + 2]]; if (FL) ids.reverse();
    ids.forEach(v => {
      let j = M.map.get(v);
      if (j === undefined) {
        j = M.pos.length / 3; M.map.set(v, j);
        const p = X(VV[v * 3], VV[v * 3 + 1], VV[v * 3 + 2]), d = D(NV[v * 3], NV[v * 3 + 1], NV[v * 3 + 2]), s = FL ? -1 : 1;
        M.pos.push(p[0], p[1], p[2]); M.nrm.push(d[0] * s, d[1] * s, d[2] * s); const uv = uvOf(p, ax); M.uv.push(uv[0], uv[1]);
      }
      M.idx.push(j);
    });
  }
  const meshes = [...out.values()].map(M => ({
    key: M.key, look: spec.looks ? spec.looks[M.key] || null : null, rock: !!(ch && ch.chipped.has(M.key)),
    pos: new Float32Array(M.pos), nrm: new Float32Array(M.nrm), uv: new Float32Array(M.uv), idx: new Uint32Array(M.idx)
  }));
  return { meshes, tris: nt, zero, flipped: flip, volume: Math.abs(vol), faceKeys };
}
