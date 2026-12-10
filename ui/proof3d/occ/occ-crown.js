/* DeepCarve exact 3D: a ridge or apex top (a crown; owner, 2026-12-10) on a stone solid. ES module, used by occ-stone.js
 * and occ-mesh.js. spec.crowns (..\occ-spec.js crownsOf) has one entry per piece of the top it sits on.
 * The top is the lower of its two drawn lines at every point (sb-flatten.js SB.crownFaces): height(x, t) =
 * min(front(x), side(t)). So the crown is exactly what two prisms have in common: the area under the front line pushed
 * through the thickness, and the area under the side line pushed along the length. That gives every slope, the level
 * strip on top and an upright end where a line does not come down to the shoulder, each a flat face cut along the line
 * where the two lines meet, from the same points the standard mesh, the Engraving pages and the CorelDRAW drawing use.
 * The crown is put on after the edges are cut (occ-edges.js), on what is left of the top between the top's own edges on
 * the front and the back (tF, tB), so an edge on the top or on a side arris is cut as it is without a crown; where a
 * bigger edge on a side arris cuts the corner lower, the crown stands over it with a small level face under it, as the
 * standard mesh's crownUnder and crownStep do. A crown that does not build leaves the part with a note (geo.failed),
 * so the part keeps the standard mesh and is left out of Save STEP.
 * owner, 2026-12-10 (review): each face is named as the builder names it (spec.crowns[].runs: SB.crownFaces names a whole
 * run of the front line by its net climb), and a level run of the front line along the shoulder, where the crown has no
 * face of its own and the stone's top shows, takes its run's name too, so no face of the top is named main.top. The time
 * OpenCascade takes grows faster than the lines' points, so a top drawn with more than MAX_PTS points (after the points
 * on a straight line are taken out) is not built exactly: the part keeps the standard mesh with that note, in time.
 */

const E = 0.01;   // inches: how far each prism reaches past the other's ends (the crown is only what both have)
/* owner, 2026-12-10 (review): the most points of a crown's two lines built exactly. Measured in node: 400 points 1.0 s,
   1000 2.9 s, 2000 8.2 s for the crown alone; the page stops a piece at 5 s (occ-load.js PIECE_MS), on a slower PC sooner */
export const MAX_PTS = 600;

function free(...xs) { for (const x of xs) { if (Array.isArray(x)) free(...x); else if (x && typeof x.delete === 'function') { try { x.delete(); } catch (e) { /* freed */ } } } }

/* a line's points over the shoulder, with only one point left of a run along the shoulder at each end (the closing line
   along the shoulder would run back over it) and no repeats: [[u, h] ...], from h 0 at both ends */
export function lineOf(pts) {
  let p = pts.map(q => [+q[0], Math.max(0, +q[1])]);
  const up = q => q[1] > 1e-7;
  let a = p.findIndex(up), b = p.length - 1; while (b >= 0 && !up(p[b])) b--;
  if (a < 0) return [];
  p = p.slice(Math.max(0, a - 1), Math.min(p.length, b + 2));
  if (up(p[0])) p.unshift([p[0][0], 0]);
  if (up(p[p.length - 1])) p.push([p[p.length - 1][0], 0]);
  p = p.filter((q, i) => !i || Math.hypot(q[0] - p[i - 1][0], q[1] - p[i - 1][1]) > 1e-7);
  // owner, 2026-12-10 (review): a point on the straight line between its neighbours is no corner (the same faces, fewer of them)
  const o = [];
  p.forEach((q, i) => {
    const l = o[o.length - 1], n = p[i + 1];
    if (l && n) {
      const dx = n[0] - l[0], dy = n[1] - l[1], L = Math.hypot(dx, dy);
      if (L > 1e-9 && Math.abs((q[0] - l[0]) * dy - (q[1] - l[1]) * dx) / L < 1e-7 && (q[0] - l[0]) * dx + (q[1] - l[1]) * dy > 0 && (n[0] - q[0]) * dx + (n[1] - q[1]) * dy > 0) return;
    }
    o.push(q);
  });
  return o;
}

/* a closed polygon of 3D points as a face, wound so it points along dir (the way it is pushed) */
function polyFace(R, P, dir, made) {
  const n = [0, 0, 0];
  P.forEach((a, k) => { const b = P[(k + 1) % P.length]; n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1]); });
  const pts = n[0] * dir[0] + n[1] * dir[1] + n[2] * dir[2] < 0 ? P.slice().reverse() : P;
  const edges = [];
  for (let k = 0; k < pts.length; k++) { const a = pts[k], b = pts[(k + 1) % pts.length]; edges.push(R.makeLine(a, b)); }
  made.push(...edges);
  const w = R.assembleWire(edges); made.push(w);
  const f = R.makeFace(w); made.push(f);
  return f;
}

/* the crown c as its own solid (the caller frees it) */
export function crownSolid(R, c) {
  const made = [];
  try {
    const F = lineOf(c.front), S = lineOf(c.side);
    if (F.length < 3) throw new Error('its front line does not rise');
    if (S.length < 3) throw new Error('its side line does not rise');
    if (F.length + S.length > MAX_PTS) throw new Error('its lines have ' + (F.length + S.length) + ' points, more than the ' + MAX_PTS + ' the exact view builds in time');
    // the front line from the shoulder at one end over the top to the shoulder at the other; pushed through the thickness
    const d1 = [0, 0, c.tF - c.tB + 2 * E], f1 = polyFace(R, F.map(q => [q[0], c.y0 + q[1], c.tB - E]), d1, made);
    const v1 = new R.Vector(d1); made.push(v1);
    const P1 = R.basicFaceExtrusion(f1, v1); made.push(P1);
    // the side line from the front edge over the top to the back edge; pushed along the length
    const d2 = [c.xb - c.xa + 2 * E, 0, 0], f2 = polyFace(R, S.map(q => [c.xa - E, c.y0 + q[1], q[0]]), d2, made);
    const v2 = new R.Vector(d2); made.push(v2);
    const P2 = R.basicFaceExtrusion(f2, v2); made.push(P2);
    // what both have: the top. Its flat pieces in one plane are one face (a slope, the level strip)
    return P1.intersect(P2);
  } finally { free(made); }
}

/* every crown of the spec put on the solid -> the solid (the one passed in is freed when a new one is made) */
export function applyCrowns(R, oc, shape, spec, geo, notes) {
  for (const c of spec.crowns || []) {
    let top = null;
    try {
      top = crownSolid(R, c);
      // not simplified: the crown's faces stay faces of their own (a slope or an upright end can lie in the plane of a
      // face of the stone below it, the front or an end), so each is keyed on its own (occ-mesh.js crownKeyOf)
      const next = shape.fuse(top, { simplify: false });
      const n = next.solids ? next.solids.length : 1;
      if (n !== 1) { free(next); throw new Error('it came out as ' + n + ' solids'); }
      shape.delete(); shape = next;
    } catch (x) {
      notes.push('the ridge or apex top was not built (' + ((x && x.message) || x) + ')'); geo.failed = true;
    } finally { free(top); }
  }
  return shape;
}

/* the height of a line [[u, h] ...] at u (u rising or falling along it) */
function at(L, u) {
  for (let i = 0; i < L.length - 1; i++) {
    const a = L[i], b = L[i + 1], lo = Math.min(a[0], b[0]), hi = Math.max(a[0], b[0]);
    if (u >= lo - 1e-9 && u <= hi + 1e-9) return hi - lo < 1e-9 ? Math.max(a[1], b[1]) : a[1] + (b[1] - a[1]) * (u - a[0]) / (b[0] - a[0]);
  }
  return 0;
}

/* a level face under a crown, at the shoulder, pointing down: where an edge on a side arris (or on the top, cut deeper
   by a bigger one on the side arris) cuts the corner lower than the crown's slope starts (sb-3d.js crownUnder, crownStep) */
export function crownUnder(spec, cen, nrm) {
  return nrm[1] < -0.9 && (spec.crowns || []).some(c => cen[0] > c.xa - 1e-4 && cen[0] < c.xb + 1e-4 && Math.abs(cen[1] - c.y0) < 1e-4);
}

/* the key of a face of the solid that is part of a crown, or null (a face of the stone below it: the usual rules).
   cen: the face's centre, nrm: its normal (out), both in the spec's x, y, t. The crown's faces are flat, and each comes
   from one prism: one under the front line has no lean through the thickness (normal t 0), one under the side line none
   along the length (normal x 0). As SB.crownFaces names them:
     under the front line   climbing to the right (normal to -x) t_left, falling t_right; an upright end t_left at the
                            left end, t_right at the right
     under the side line    facing the front t_front, the back t_back
     level                  at full rise t_flat; lower: a level run of the front line by which half it is in, a level step
                            of the side line by which side of the top it is on */
export function crownKeyOf(spec, cen, nrm) {
  for (const c of spec.crowns || []) {
    const [x, y, t] = cen;
    if (x < c.xa - 1e-4 || x > c.xb + 1e-4 || t < c.tB - 1e-4 || t > c.tF + 1e-4 || y < c.y0 - 1e-4) continue;
    const k = c.keys, nx = nrm[0], nt = nrm[2], h = y - c.y0, mid = (c.xa + c.xb) / 2;
    const tMid = (c.side[c.m1][0] + c.side[c.m2][0]) / 2, run = (u, v) => { const r = runOf(c, u, v); return r ? k[r] : null; };
    if (h < 1e-5) {
      // owner, 2026-12-10 (review): the stone's top showing at the shoulder, where a line runs along it: a level run of the
      // front line is its run's face (the builder's level piece there is), else a level step of the side line its slope's
      if (nrm[1] < 0.99) continue;
      if (at(c.front, x) < 1e-6) return run(x, 0) || (x <= mid ? k.left : k.right);
      return t >= tMid ? k.front : k.back;
    }
    if (nrm[1] < -0.5) return null;   // a level face under the crown (a corner cut lower by a side arris's edge)
    if (Math.abs(nx) < 1e-3 && Math.abs(nt) < 1e-3) {
      if (h >= c.R - 1e-4) return k.flat;
      if (Math.abs(h - at(c.front, x)) <= Math.abs(h - at(c.side, t))) return run(x, h) || (x <= mid ? k.left : k.right);
      return t >= tMid ? k.front : k.back;
    }
    if (Math.abs(nt) <= Math.abs(nx)) return run(x, h) || (nx < 0 ? k.left : k.right);
    return nt > 0 ? k.front : k.back;
  }
  return null;
}

/* owner, 2026-12-10 (review): the name the builder gives the piece of the front line that (u, h) lies on (c.runs), or null
   (a spec without runs: the face is named by its lean, as before) */
function runOf(c, u, h) {
  let best = null, bd = 1e-3;
  for (const r of c.runs || []) {
    const dx = r[2] - r[0], dy = r[3] - r[1], L2 = dx * dx + dy * dy;
    const k = L2 > 1e-18 ? Math.max(0, Math.min(1, ((u - r[0]) * dx + (h - r[1]) * dy) / L2)) : 0;
    const d = Math.hypot(r[0] + dx * k - u, r[1] + dy * k - h);
    if (d < bd) { bd = d; best = r[4]; }
  }
  return best;
}

/* owner, 2026-12-10 (review): a level face at a crown's shoulder, pointing up (the stone's top showing where a line runs
   along the shoulder): keyed a triangle at a time (occ-mesh.js), as one such face can lie under two runs */
export function crownShoulder(spec, cen, nrm) {
  return nrm[1] > 0.99 && (spec.crowns || []).some(c => Math.abs(cen[1] - c.y0) < 1e-5);
}
