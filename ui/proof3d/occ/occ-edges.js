/* DeepCarve exact 3D: edge profiles on a stone solid (OpenCascade through replicad). ES module, used by occ-core.js.
 * The profiles themselves are data (OccSpec.PROFILES in ..\occ-spec.js, and each Shape Builder edge type's own nodes):
 *   op 'chamfer'  OpenCascade's chamfer, the width on the cap and the depth down the side (asymmetric)
 *   op 'fillet'   OpenCascade's fillet (a true quarter round)
 *   op 'sweep'    the section swept along the edge (fixed binormal, right corners) and cut away: any section
 * A fillet or chamfer that OpenCascade refuses is swept instead (the same section), and a sweep that fails leaves that
 * edge sharp with a note (the caller then keeps the standard mesh for the part).
 */

export const EPS = 0.05;          // how far a cutter reaches outside the stone (in)
export const BAND = 0.004;   // inches: how far a band's nodes on a face go in

const sub = (a, b) => [a[0] - b[0], a[1] - b[1]];
const len = a => Math.hypot(a[0], a[1]);

/* the section's signature: two edges with the same one are swept as one chain */
const secSig = ed => ed ? JSON.stringify([ed.op, ed.w, ed.d, ed.nodes]) : '';

/* every piece's edge on one cap ('hi' or 'lo'). A corner piece (c_..) or a cut length edge (e_..) carries no edge of its own:
   it takes the edge of the pieces either side when they have the same section, so the edge runs round the corner. */
export function capEdges(loop, cap) {
  const n = loop.length, E = loop.map(pc => pc.ed && pc.ed[cap] ? pc.ed[cap] : null);
  const own = loop.map(pc => !(pc.tag.startsWith('c_') || pc.tag.startsWith('e_')));
  return E.map((ed, i) => {
    if (ed || own[i]) return ed;
    let a = (i - 1 + n) % n, b = (i + 1) % n, g = 0;
    while (!own[a] && g++ < n) a = (a - 1 + n) % n;
    g = 0; while (!own[b] && g++ < n) b = (b + 1) % n;
    return E[a] && E[b] && secSig(E[a]) === secSig(E[b]) ? E[a] : null;
  });
}

/* runs of consecutive pieces with the same section: [{ ids, ed, closed }] */
export function chainsOf(loop, cap) {
  const E = capEdges(loop, cap), n = loop.length, sg = E.map(secSig);
  if (sg.every(s => s && s === sg[0])) return [{ ids: loop.map((_, i) => i), ed: E[0], closed: true }];
  let start = sg.findIndex((s, i) => s !== sg[(i - 1 + n) % n]);
  if (start < 0) return [];
  const out = [];
  for (let k = 0; k < n; k++) {
    const i = (start + k) % n;
    if (!sg[i]) continue;
    const last = out[out.length - 1];
    if (last && last.sig === sg[i] && last.ids[last.ids.length - 1] === (i - 1 + n) % n) last.ids.push(i);
    else out.push({ ids: [i], ed: E[i], closed: false, sig: sg[i] });
  }
  return out;
}

/* the 3D point of a section point (u in from the outline, v down from the cap) at S, with tangent tau */
function sectionPoint(S, tau, depthDir, u, v) {
  const nu = [-tau[1], tau[0]];
  return [S[0] + nu[0] * u, S[1] + nu[1] * u, S[2] + depthDir * v];
}

/* the cutter's section: the region between the stone's corner and the profile, reaching EPS outside the stone */
function sectionWire(R, ed, S, tau, depthDir) {
  const w = ed.w, d = ed.d, P = (u, v) => sectionPoint(S, tau, depthDir, u, v), sc0 = q => [q[0] * w, q[1] * d];
  const ns = ed.nodes, edges = [], last = ns.length - 1;
  // a node lying on the cap or the side (a margin's polish band) goes BAND in, so the band is a face of its own
  // (else it would be part of the cap or side, keyed and finished with it); BAND is far below what can be seen
  const sc = (q, i) => { const r = sc0(q); if (i > 0 && i < last) { if (r[1] < BAND) r[1] = BAND; if (r[0] < BAND) r[0] = BAND; } return r; };
  for (let i = 0; i < ns.length - 1; i++) {
    const a = ns[i], b = ns[i + 1], A = sc([a.x, a.y], i), B = sc([b.x, b.y], i + 1);
    if (len(sub(A, B)) < 1e-9) continue;
    if (a.ho || b.hi) {
      const c1 = a.ho ? sc0([a.x + a.ho[0], a.y + a.ho[1]]) : A, c2 = b.hi ? sc0([b.x + b.hi[0], b.y + b.hi[1]]) : B;
      edges.push(R.makeBezierCurve([P(...A), P(...c1), P(...c2), P(...B)]));
    } else edges.push(R.makeLine(P(...A), P(...B)));
  }
  const first = sc0([ns[0].x, ns[0].y]), end = sc0([ns[last].x, ns[last].y]);
  // round the outside: (0, d) -> (-EPS, d) -> (-EPS, -EPS) -> (w, -EPS) -> (w, 0)
  const ring = [end, [-EPS, end[1]], [-EPS, -EPS], [first[0], -EPS], first];
  for (let i = 0; i < ring.length - 1; i++) if (len(sub(ring[i], ring[i + 1])) > 1e-9) edges.push(R.makeLine(P(...ring[i]), P(...ring[i + 1])));
  return R.assembleWire(edges);
}

/* sweep a section along a spine with a fixed binormal (the cap's normal), so the section keeps its tilt to the cap */
function sweepSolid(R, oc, profile, spine) {
  const b = new oc.BRepOffsetAPI_MakePipeShell(spine.wrapped);
  try {
    const z = R.asDir([0, 0, 1]);
    b.SetMode(z);
    b.SetTransitionMode(oc.BRepBuilderAPI_TransitionMode.BRepBuilderAPI_RightCorner);
    b.Add(profile.wrapped, false, false);
    b.Build();
    if (!b.IsDone()) throw new Error('the sweep did not build');
    b.MakeSolid();
    return R.cast(b.Shape());
  } finally { b.delete(); }
}

/* apply every edge of both caps. geo: { T, loop, edgesOf(ids, t) -> { edges, a: [start point, tangent], b: [end point, tangent] } }.
   Returns the new shape (the old one is deleted when it changed). */
export function applyEdges(R, oc, shape, spec, geo, notes) {
  const T = spec.T;
  const owner = (x, y) => { let best = -1, bd = 1e9; geo.segs.forEach(s => { const d = s.dist(x, y); if (d < bd) { bd = d; best = s.i; } }); return { i: best, d: bd }; };
  for (const cap of ['hi', 'lo']) {
    const t = cap === 'hi' ? T : 0, depthDir = cap === 'hi' ? -1 : 1, E = capEdges(spec.loop, cap);
    let chains = chainsOf(spec.loop, cap);
    if (!chains.length) continue;
    // 1. OpenCascade's own fillets and chamfers, all edges of the cap at once
    for (const op of ['chamfer', 'fillet']) {
      const mine = chains.filter(c => c.ed.op === op);
      if (!mine.length) continue;
      const inChain = new Set(); mine.forEach(c => c.ids.forEach(i => inChain.add(i)));
      const cfg = e => {
        try {
          const a = e.startPoint, b = e.endPoint, m = e.pointAt(0.5);
          if (Math.abs(a.z - t) > 1e-4 || Math.abs(b.z - t) > 1e-4 || Math.abs(m.z - t) > 1e-4) return null;
          const o = owner(m.x, m.y); if (o.d > 2e-3 || !inChain.has(o.i)) return null;
          const ed = E[o.i];
          if (op === 'fillet') return ed.w;
          return { distances: [ed.w, ed.d], selectedFace: f => f.inPlane('XY', t) };
        } catch (x) { return null; }
      };
      try {
        const next = op === 'fillet' ? shape.fillet(cfg) : shape.chamfer(cfg);
        if (next !== shape) { shape.delete(); shape = next; }
        chains = chains.filter(c => c.ed.op !== op);
      } catch (x) {
        notes.push(op + ' on the ' + spec.caps[cap] + ' edge was swept instead (' + ((x && x.message) || x) + ')');
        mine.forEach(c => { c.swept = true; });
      }
    }
    // 2. sweeps: the section along the chain, the open ends carried straight on out of the stone
    for (const c of chains) {
      const ed = c.ed, ext = Math.max(ed.w, ed.d) * 1.5 + 0.1;
      let spine = null, sec = null, cutter = null;
      try {
        const g = geo.edgesOf(c.ids, t, c.closed);
        const edges = g.edges.slice();
        let S = g.a[0], tau = g.a[1];
        if (!c.closed) {
          const s0 = [S[0] - tau[0] * ext, S[1] - tau[1] * ext, t];
          edges.unshift(R.makeLine(s0, S)); S = s0;
          const e1 = g.b[0], tb = g.b[1];
          edges.push(R.makeLine(e1, [e1[0] + tb[0] * ext, e1[1] + tb[1] * ext, t]));
        }
        spine = R.assembleWire(edges);
        sec = sectionWire(R, ed, S, tau, depthDir);
        cutter = sweepSolid(R, oc, sec, spine);
        const next = shape.cut(cutter);
        shape.delete(); shape = next;
      } catch (x) {
        notes.push('the ' + (ed.type || ed.op) + ' edge on the ' + spec.caps[cap] + ' was not cut (' + ((x && x.message) || x) + ')');
        geo.failed = true;
      } finally {
        try { if (cutter) cutter.delete(); } catch (x) { /* freed */ }
        try { if (sec) sec.delete(); } catch (x) { /* freed */ }
        try { if (spine) spine.delete(); } catch (x) { /* freed */ }
      }
    }
  }
  return shape;
}
