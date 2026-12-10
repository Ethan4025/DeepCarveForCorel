/* DeepCarve exact 3D: a stone spec (..\occ-spec.js) -> an exact OpenCascade solid. ES module, used by occ-core.js.
 * The outline is pushed along t from 0 to T; each piece of it is split where it turns sharply, a straight run is a line,
 * a curved run one B-spline through its points (so a serpentine or oval side is one smooth face). Holes go through, then
 * the edge profiles are cut (occ-edges.js). The edges of the outline at any t come from the same runs, so a sweep follows
 * the stone's own edge exactly.
 * owner, 2026-12-10: a ridge or apex top (spec.crowns) is put on last, on what the edges leave of the top (occ-crown.js).
 * owner, 2026-12-10: a border's band (spec.bands) is a line on the face, cut into it after the edges (occ-band.js).
 */
import { applyEdges } from './occ-edges.js';
import { applyCrowns } from './occ-crown.js';
import { applyBands } from './occ-band.js';

const TURN = Math.cos(25 * Math.PI / 180);   // a sharper turn than 25 degrees starts a new run

function area(loop) {
  let a = 0; const all = [];
  loop.forEach(pc => pc.p.forEach((q, k) => { if (k || !all.length) all.push(q); else all.push(q); }));
  for (let i = 0; i < all.length; i++) { const p = all[i], q = all[(i + 1) % all.length]; a += p[0] * q[1] - q[0] * p[1]; }
  return a / 2;
}

/* the spec's outline counter-clockwise (inside on the left), its pieces' points with no repeats */
export function normalise(spec) {
  const loop = spec.loop.map(pc => {
    const p = []; pc.p.forEach(q => { const l = p[p.length - 1]; if (!l || Math.hypot(q[0] - l[0], q[1] - l[1]) > 1e-7) p.push(q); });
    return Object.assign({}, pc, { p });
  }).filter(pc => pc.p.length >= 2);
  if (area(loop) < 0) { loop.reverse(); loop.forEach(pc => { pc.p = pc.p.slice().reverse(); }); }
  // every piece starts where the one before it ends
  for (let i = 0; i < loop.length; i++) {
    const a = loop[i], b = loop[(i + 1) % loop.length], e = a.p[a.p.length - 1], s = b.p[0];
    if (Math.hypot(e[0] - s[0], e[1] - s[1]) > 1e-4) throw new Error('the outline is not closed between ' + a.tag + ' and ' + b.tag);
    b.p[0] = e;
  }
  return Object.assign({}, spec, { loop });
}

/* a piece's points cut where they turn sharply: [[p ...] ...] */
function runsOf(p) {
  const runs = []; let cur = [p[0]];
  for (let i = 1; i < p.length; i++) {
    cur.push(p[i]);
    if (i < p.length - 1) {
      const a = [p[i][0] - p[i - 1][0], p[i][1] - p[i - 1][1]], b = [p[i + 1][0] - p[i][0], p[i + 1][1] - p[i][1]];
      const c = (a[0] * b[0] + a[1] * b[1]) / (Math.hypot(...a) * Math.hypot(...b) || 1);
      if (c < TURN) { runs.push(cur); cur = [p[i]]; }
    }
  }
  runs.push(cur);
  return runs.filter(r => r.length >= 2);
}
function straight(r) {
  const a = r[0], b = r[r.length - 1], L = Math.hypot(b[0] - a[0], b[1] - a[1]);
  if (r.length === 2) return true;
  if (L < 1e-9) return false;
  return r.every(q => Math.abs((b[0] - a[0]) * (q[1] - a[1]) - (b[1] - a[1]) * (q[0] - a[0])) / L < 1e-5);
}

/* the geometry helpers of a normalised spec: the runs, edges at any t, distance to each piece */
export function geometryOf(R, spec) {
  const runs = spec.loop.map(pc => runsOf(pc.p));
  const segs = [];
  spec.loop.forEach((pc, i) => { for (let k = 0; k < pc.p.length - 1; k++) segs.push(segment(pc.p[k], pc.p[k + 1], i)); });
  const holeSegs = [];
  (spec.holes || []).forEach((h, j) => { for (let k = 0; k < h.length; k++) holeSegs.push(segment(h[k], h[(k + 1) % h.length], j)); });
  const runEdge = (r, t) => straight(r)
    ? R.makeLine([r[0][0], r[0][1], t], [r[r.length - 1][0], r[r.length - 1][1], t])
    : R.makeBSplineApproximation(r.map(q => [q[0], q[1], t]), { tolerance: 1e-3 });
  const tangent = (a, b) => { const d = [b[0] - a[0], b[1] - a[1]], l = Math.hypot(d[0], d[1]) || 1; return [d[0] / l, d[1] / l]; };
  const pocketSegs = [];
  (spec.pockets || []).forEach((h, j) => { for (let k = 0; k < h.p.length; k++) pocketSegs.push(segment(h.p[k], h.p[(k + 1) % h.p.length], j)); });
  return {
    runs, segs, holeSegs, pocketSegs,
    /* the edges of pieces ids (in order) at t; a: the start point and tangent, b: the end point and tangent */
    edgesOf(ids, t) {
      const edges = [];
      ids.forEach(i => runs[i].forEach(r => edges.push(runEdge(r, t))));
      const f = spec.loop[ids[0]].p, l = spec.loop[ids[ids.length - 1]].p;
      return { edges, a: [[f[0][0], f[0][1], t], tangent(f[0], f[1])], b: [[l[l.length - 1][0], l[l.length - 1][1], t], tangent(l[l.length - 2], l[l.length - 1])] };
    }
  };
}
function segment(a, b, i) {
  const dx = b[0] - a[0], dy = b[1] - a[1], L2 = dx * dx + dy * dy;
  return { i, a, b, dist(x, y) { const k = L2 ? Math.max(0, Math.min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / L2)) : 0; return Math.hypot(x - a[0] - dx * k, y - a[1] - dy * k); } };
}

/* frees OpenCascade objects (faces, edges, wires, tools) once they are used; one already freed or null is passed over */
function free(...xs) { for (const x of xs) { if (Array.isArray(x)) free(...x); else if (x && typeof x.delete === 'function') { try { x.delete(); } catch (e) { /* freed */ } } } }
/* a closed loop of points as a face at height z (its edges, wire and face freed by the caller through free) */
function loopFace(R, pts, z, made) {
  const r = pts.concat([pts[0]]);
  for (let k = 0; k < r.length - 1; k++) if (Math.hypot(r[k + 1][0] - r[k][0], r[k + 1][1] - r[k][1]) > 1e-7) made.push(R.makeLine([r[k][0], r[k][1], z], [r[k + 1][0], r[k + 1][1], z]));
  const w = R.assembleWire(made.slice()); made.push(w);
  const face = R.makeFace(w); made.push(face);
  return face;
}

/* the exact solid of a normalised spec: { shape, geo, notes }
 * (review 2026-12-09) every face, edge, wire and cutting tool is freed once used, also when a cut throws, and the solid
 * itself when a later step throws, so a long session does not keep OpenCascade memory it no longer needs */
export function buildSolid(R, oc, spec) {
  const notes = [], geo = geometryOf(R, spec), T = spec.T;
  const all = spec.loop.map((_, i) => i);
  let shape = null;
  {
    const edges = geo.edgesOf(all, 0).edges, made = [];
    try {
      const wire = R.assembleWire(edges); made.push(wire);
      const face = R.makeFace(wire); made.push(face);
      const v = new R.Vector([0, 0, T]); made.push(v);
      shape = R.basicFaceExtrusion(face, v);
    } finally { free(made, edges); }
  }
  try {
    // cut-outs (wire saw shapes): through the whole stone
    for (const h of spec.holes || []) {
      const made = [];
      try {
        const face = loopFace(R, h, -0.1, made), v = new R.Vector([0, 0, T + 0.2]); made.push(v);
        const tool = R.basicFaceExtrusion(face, v); made.push(tool);
        const next = shape.cut(tool); shape.delete(); shape = next;
      } catch (x) { notes.push('a cut-out was not cut (' + ((x && x.message) || x) + ')'); geo.failed = true; } finally { free(made); }
    }
    // pockets: flat-bottom cuts down from the hi cap (a recessed panel; phase 2: the lettering's real cuts), depth in inches
    for (const pk of spec.pockets || []) {
      const made = [];
      try {
        const face = loopFace(R, pk.p, T - pk.depth, made), v = new R.Vector([0, 0, pk.depth + 0.1]); made.push(v);
        const tool = R.basicFaceExtrusion(face, v); made.push(tool);
        const next = shape.cut(tool); shape.delete(); shape = next;
      } catch (x) { notes.push('a pocket was not cut (' + ((x && x.message) || x) + ')'); geo.failed = true; } finally { free(made); }
    }
    shape = applyEdges(R, oc, shape, spec, geo, notes);
    if (spec.bands && spec.bands.length && !geo.failed) shape = applyBands(R, oc, shape, spec, geo, notes);
    if (spec.crowns && spec.crowns.length && !geo.failed) shape = applyCrowns(R, oc, shape, spec, geo, notes);
  } catch (x) { free(shape); throw x; }
  return { shape, geo, notes };
}

/* OpenCascade's own check of a solid, its volume, and how many solids it is */
export function checkSolid(R, oc, shape) {
  let valid = false, volume = 0, solids = 0;
  try { const a = new oc.BRepCheck_Analyzer(shape.wrapped, true, false, false); valid = a.IsValid(); a.delete(); } catch (x) { valid = false; }
  try { volume = R.measureVolume(shape); } catch (x) { volume = 0; }
  try { solids = shape.solids ? shape.solids.length : 0; } catch (x) { solids = 0; }
  return { valid, volume, solids };
}
