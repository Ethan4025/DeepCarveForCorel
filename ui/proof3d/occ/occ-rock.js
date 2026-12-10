/* DeepCarve exact 3D: rock pitch faces of an exact stone drawn chipped (owner, 2026-12-10). ES module, used by
 * occ-mesh.js. The solid keeps a rock pitch face as the flat face at its nominal plane (that is what Save STEP has and
 * what a shop saws to); only the view's triangles of it are chipped, as the builder chips its own (sb-3d.js wallGeo and
 * rockCap: the same noise, tight to the face's edges, standing out in between; a band's chips go back into the stone).
 * spec.rock (..\occ-spec.js rockOf) names those faces.
 * The triangles of a rock pitch face are split until no side is longer than the chips' size, and every side split is split
 * in the triangle on the other side of it too, the exact face beside it included, so the stone stays one closed mesh (the
 * seam the standard mesh left open beside an exact face, review 2026-12-09, cannot open here). A point is moved only when
 * every triangle round it is of the same rock pitch face, so each face stays tight along its edges and its neighbours do
 * not move at all.
 */

const BIG = 67108864;        // 2^26: two point numbers in one Map key
const MAXT = 150000;         // triangles: no more splitting past this

/* the builder's own noise and chip height (sb-3d.js rockNoise, rockDisp) */
function rockNoise(seed) {
  const hsh = (x, y) => { let h = Math.imul(x, 374761393) + Math.imul(y, 668265263) + Math.imul(seed | 0, 1274126177); h = Math.imul(h ^ (h >>> 13), 1274126177); return ((h ^ (h >>> 16)) >>> 0) / 4294967296; };
  return (x, y) => {
    const xi = Math.floor(x), yi = Math.floor(y), fx = x - xi, fy = y - yi, sx = fx * fx * (3 - 2 * fx), sy = fy * fy * (3 - 2 * fy);
    const a = hsh(xi, yi), b = hsh(xi + 1, yi), c = hsh(xi, yi + 1), d = hsh(xi + 1, yi + 1); return a + (b - a) * sx + (c - a) * sy + (a - b - c + d) * sx * sy;
  };
}
function rockDisp(nz, u, v, edge) {
  const big = nz(u / 3.6, v / 3.6), mid = nz(u / 1.5 + 31.7, v / 1.5 + 11.3), fine = nz(u / 0.55 + 7.1, v / 0.55 + 53.9);
  const ridge = 1 - Math.abs(2 * big - 1), chip = 1 - Math.abs(2 * mid - 1);
  return Math.max(0, Math.pow(edge, 0.6) * (0.25 + 0.9 * ridge + 0.4 * chip) + Math.pow(edge, 0.3) * 0.18 * (fine - 0.35));
}
const hashOf = s => { let h = 0x811c9dc5; for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 0x01000193) >>> 0; } return h; };

/* a small binary heap of [distance, point] */
function heap() {
  const a = [];
  return {
    get size() { return a.length; },
    push(d, p) { a.push([d, p]); let i = a.length - 1; while (i) { const j = (i - 1) >> 1; if (a[j][0] <= a[i][0]) break; [a[i], a[j]] = [a[j], a[i]]; i = j; } },
    pop() {
      const top = a[0], last = a.pop();
      if (a.length) { a[0] = last; let i = 0; for (;;) { const l = i * 2 + 1, r = l + 1; let m = i; if (l < a.length && a[l][0] < a[m][0]) m = l; if (r < a.length && a[r][0] < a[m][0]) m = r; if (m === i) break; [a[i], a[m]] = [a[m], a[i]]; i = m; } }
      return top;
    }
  };
}

/* V, N, I: the solid's mesh (points, normals, triangles); key, face: each triangle's key and face of the solid; flip: the
   mesh points in. -> null when no triangle is of a rock pitch face, else { V, N, I, key, face, chipped: Set of keys } with
   the triangles pointing out and the normals turned with them */
export function chipRock(V, N, I, key, face, spec, flip) {
  const RK = spec.rock || {}, nt = I.length / 3;
  let any = false; for (let t = 0; t < nt && !any; t++) any = !!RK[key[t]];
  if (!any) return null;
  // the points, one for each place (a face's own copy of a point on its edge is the same point)
  const nv = V.length / 3, pid = new Int32Array(nv), P = [], at = new Map();
  for (let v = 0; v < nv; v++) {
    const k = Math.round(V[v * 3] * 1e5) + ',' + Math.round(V[v * 3 + 1] * 1e5) + ',' + Math.round(V[v * 3 + 2] * 1e5);
    let i = at.get(k); if (i === undefined) { i = P.length / 3; at.set(k, i); P.push(V[v * 3], V[v * 3 + 1], V[v * 3 + 2]); }
    pid[v] = i;
  }
  // the corners: one for each point of each face, with that face's normal there
  const rp = [], rn = [], rmap = new Map(), s = flip ? -1 : 1;
  const rec = (f, p, n) => { const k = f * BIG + p; let i = rmap.get(k); if (i === undefined) { i = rp.length; rmap.set(k, i); rp.push(p); rn.push(n[0], n[1], n[2]); } return i; };
  let TA = [], TK = [], TF = [];
  for (let t = 0; t < nt; t++) {
    const c = flip ? [I[t * 3], I[t * 3 + 2], I[t * 3 + 1]] : [I[t * 3], I[t * 3 + 1], I[t * 3 + 2]], f = face[t] + 1;
    c.forEach(v => TA.push(rec(f, pid[v], [s * N[v * 3], s * N[v * 3 + 1], s * N[v * 3 + 2]])));
    TK.push(key[t]); TF.push(face[t]);
  }
  const d3 = (a, b) => Math.hypot(P[a * 3] - P[b * 3], P[a * 3 + 1] - P[b * 3 + 1], P[a * 3 + 2] - P[b * 3 + 2]);
  const triArea = (a, b, c) => {
    const u = [P[b * 3] - P[a * 3], P[b * 3 + 1] - P[a * 3 + 1], P[b * 3 + 2] - P[a * 3 + 2]], w = [P[c * 3] - P[a * 3], P[c * 3 + 1] - P[a * 3 + 1], P[c * 3 + 2] - P[a * 3 + 2]];
    return [u[1] * w[2] - u[2] * w[1], u[2] * w[0] - u[0] * w[2], u[0] * w[1] - u[1] * w[0]];
  };
  // the size of the chips of each face (sb-3d.js: wallGeo and rockCap about 1 in, bigger on a big face; a band's by its width)
  const areaBy = new Map();
  for (let t = 0; t < TK.length; t++) if (RK[TK[t]]) { const n = triArea(rp[TA[t * 3]], rp[TA[t * 3 + 1]], rp[TA[t * 3 + 2]]); areaBy.set(TK[t], (areaBy.get(TK[t]) || 0) + Math.hypot(...n) / 2); }
  const hOf = new Map(); areaBy.forEach((a, k) => { const r = RK[k]; hOf.set(k, r.mode === 'sink' ? Math.max(0.35, Math.min(1.05, (+r.w || 1) / 3)) : Math.max(1.0, Math.sqrt(a / 700))); });
  // split every side of a rock pitch triangle longer than its chips (1.4 times: the sides come out 0.7 to 1.4 times the
  // chips, about the builder's spacing), in both triangles beside it, until none is
  const ek = (a, b) => (a < b ? a * BIG + b : b * BIG + a);
  for (let it = 0; it < 10 && TK.length < MAXT; it++) {
    const lim = new Map();
    for (let t = 0; t < TK.length; t++) {
      const h = hOf.get(TK[t]); if (h === undefined) continue;
      for (let k = 0; k < 3; k++) { const e = ek(rp[TA[t * 3 + k]], rp[TA[t * 3 + (k + 1) % 3]]), l = lim.get(e); if (l === undefined || h < l) lim.set(e, h); }
    }
    const mid = new Map();
    lim.forEach((h, e) => { const a = Math.floor(e / BIG), b = e - a * BIG; if (d3(a, b) > 1.4 * h) { mid.set(e, P.length / 3); P.push((P[a * 3] + P[b * 3]) / 2, (P[a * 3 + 1] + P[b * 3 + 1]) / 2, (P[a * 3 + 2] + P[b * 3 + 2]) / 2); } });
    if (!mid.size) break;
    const A2 = [], K2 = [], F2 = [];
    const half = (f, m, r1, r2) => { const n = [rn[r1 * 3] + rn[r2 * 3], rn[r1 * 3 + 1] + rn[r2 * 3 + 1], rn[r1 * 3 + 2] + rn[r2 * 3 + 2]], l = Math.hypot(...n) || 1; return rec(f, m, [n[0] / l, n[1] / l, n[2] / l]); };
    for (let t = 0; t < TK.length; t++) {
      const c = [TA[t * 3], TA[t * 3 + 1], TA[t * 3 + 2]], f = TF[t] + 1, k = TK[t];
      const m = [0, 1, 2].map(i => { const p = mid.get(ek(rp[c[i]], rp[c[(i + 1) % 3]])); return p === undefined ? -1 : half(f, p, c[i], c[(i + 1) % 3]); });
      const put = (a, b, d) => { A2.push(a, b, d); K2.push(k); F2.push(TF[t]); };
      const n = m.filter(x => x >= 0).length;
      if (!n) put(c[0], c[1], c[2]);
      else if (n === 3) { put(c[0], m[0], m[2]); put(m[0], c[1], m[1]); put(m[2], m[1], c[2]); put(m[0], m[1], m[2]); }
      else if (n === 1) { const i = m.findIndex(x => x >= 0); put(c[i], m[i], c[(i + 2) % 3]); put(m[i], c[(i + 1) % 3], c[(i + 2) % 3]); }
      else {
        // the side not split runs from Cc to A; A to B and B to Cc are split (mAB, mBC)
        const i = m.findIndex(x => x < 0), Cc = c[i], Ac = c[(i + 1) % 3], Bc = c[(i + 2) % 3], mAB = m[(i + 1) % 3], mBC = m[(i + 2) % 3];
        put(mAB, Bc, mBC);
        if (d3(rp[Ac], rp[mBC]) <= d3(rp[mAB], rp[Cc])) { put(Ac, mAB, mBC); put(Ac, mBC, Cc); } else { put(Ac, mAB, Cc); put(mAB, mBC, Cc); }
      }
    }
    TA = A2; TK = K2; TF = F2;
  }
  // which points move: every triangle round them of one rock pitch face (else 0: on an edge of the face, or of another face)
  const np = P.length / 3, own = new Array(np);
  for (let t = 0; t < TK.length; t++) {
    const k = RK[TK[t]] ? TK[t] : null;
    for (let j = 0; j < 3; j++) { const p = rp[TA[t * 3 + j]]; if (k === null) own[p] = null; else if (own[p] === undefined) own[p] = k; else if (own[p] !== k) own[p] = null; }
  }
  // how far each point is from the face's edges, along the face (the chips are full size from 2.2 in in, as the builder's)
  const dist = new Float64Array(np).fill(Infinity), adj = new Map(), H = heap();
  const link = (a, b, l) => { if (!adj.has(a)) adj.set(a, []); adj.get(a).push(b, l); };
  for (let t = 0; t < TK.length; t++) {
    if (!RK[TK[t]]) continue;
    for (let j = 0; j < 3; j++) { const a = rp[TA[t * 3 + j]], b = rp[TA[t * 3 + (j + 1) % 3]], l = d3(a, b); link(a, b, l); link(b, a, l); }
  }
  adj.forEach((_, p) => { if (typeof own[p] !== 'string') { dist[p] = 0; H.push(0, p); } });
  while (H.size) {
    const [d, p] = H.pop(); if (d > dist[p]) continue;
    const L = adj.get(p) || [];
    for (let i = 0; i < L.length; i += 2) { const q = L[i], nd = d + L[i + 1]; if (nd < dist[q]) { dist[q] = nd; H.push(nd, q); } }
  }
  // each moving point's way out (its face's normal there), each face's plane (u, v for the noise) and depth
  const pn = new Float64Array(np * 3), kn = new Map(), kd = new Map();
  for (let t = 0; t < TK.length; t++) {
    const k = TK[t]; if (!RK[k]) continue;
    const a = rp[TA[t * 3]], b = rp[TA[t * 3 + 1]], c = rp[TA[t * 3 + 2]], n = triArea(a, b, c);
    [a, b, c].forEach(p => { pn[p * 3] += n[0]; pn[p * 3 + 1] += n[1]; pn[p * 3 + 2] += n[2]; });
    if (!kn.has(k)) kn.set(k, [0, 0, 0]); const s3 = kn.get(k); s3[0] += n[0]; s3[1] += n[1]; s3[2] += n[2];
  }
  for (let p = 0; p < np; p++) if (typeof own[p] === 'string' && isFinite(dist[p])) kd.set(own[p], Math.max(kd.get(own[p]) || 0, dist[p]));
  const frame = new Map();
  kn.forEach((n, k) => {
    const l = Math.hypot(...n) || 1, z = [n[0] / l, n[1] / l, n[2] / l], up = Math.abs(z[1]) < 0.9 ? [0, 1, 0] : [1, 0, 0];
    let e1 = [up[1] * z[2] - up[2] * z[1], up[2] * z[0] - up[0] * z[2], up[0] * z[1] - up[1] * z[0]]; const l1 = Math.hypot(...e1) || 1; e1 = e1.map(x => x / l1);
    const e2 = [z[1] * e1[2] - z[2] * e1[1], z[2] * e1[0] - z[0] * e1[2], z[0] * e1[1] - z[1] * e1[0]];
    frame.set(k, { e1, e2, nz: rockNoise(hashOf(spec.id + '|' + k) % 100000), thin: Math.min(1, 2 * (kd.get(k) || 0) / 3) });
  });
  const Q = P.slice();
  for (let p = 0; p < np; p++) {
    const k = own[p]; if (typeof k !== 'string' || !(dist[p] > 1e-6) || !isFinite(dist[p])) continue;
    const r = RK[k], F = frame.get(k); if (!F) continue;
    const l = Math.hypot(pn[p * 3], pn[p * 3 + 1], pn[p * 3 + 2]); if (!(l > 0)) continue;
    const x = P[p * 3], y = P[p * 3 + 1], z = P[p * 3 + 2], u = x * F.e1[0] + y * F.e1[1] + z * F.e1[2], v = x * F.e2[0] + y * F.e2[1] + z * F.e2[2];
    const sink = r.mode === 'sink', w = +r.w || 1, reach = sink ? Math.max(0.5, 0.5 * w) : 2.2;
    const dsp = sink ? -Math.min(0.35, 0.18 * w) * rockDisp(F.nz, u, v, Math.min(1, dist[p] / reach)) : rockDisp(F.nz, u, v, Math.min(1, dist[p] / reach) * F.thin);
    Q[p * 3] += pn[p * 3] / l * dsp; Q[p * 3 + 1] += pn[p * 3 + 1] / l * dsp; Q[p * 3 + 2] += pn[p * 3 + 2] / l * dsp;
  }
  const VO = new Float64Array(rp.length * 3), NO = new Float64Array(rp.length * 3);
  for (let i = 0; i < rp.length; i++) { const p = rp[i]; VO[i * 3] = Q[p * 3]; VO[i * 3 + 1] = Q[p * 3 + 1]; VO[i * 3 + 2] = Q[p * 3 + 2]; NO[i * 3] = rn[i * 3]; NO[i * 3 + 1] = rn[i * 3 + 1]; NO[i * 3 + 2] = rn[i * 3 + 2]; }
  return { V: VO, N: NO, I: TA, key: TK, face: TF, chipped: new Set(hOf.keys()) };
}
