/* DeepCarve exact 3D (OpenCascade, branch opencascade): a Shape Builder part as a plain stone spec for the OpenCascade
 * worker (ui\proof3d\occ\occ-worker.js). Pure, so it runs on the page and in node (occ-selftest.js).
 *   OccSpec.partSpec(e, pt, kit)  -> { spec }, { why }, or { spec, why } (in the STEP file, not shown)   kit: { capEdge(e, pt, cap, tag), lookForKey(e, key) }
 *   OccSpec.sig(spec)             -> FNV-1a hash of the spec's shape (not its finishes) and the module version (the caches' key)
 *   OccSpec.hasRock(spec)         -> true when a face or edge of the part is rock pitch (the part keeps the standard mesh)
 *   OccSpec.hasLettering(spec)    -> true when the solid has lettering or carving cut into it (spec.pockets, spec.lettering)
 *   OccSpec.shapeOnly(spec)       -> the spec without those cuts: the stone's shape alone (the same spec when it has none)
 *   OccSpec.stepItems(items, only)-> the parts of a STEP file; only: "Shape only (no lettering)" (each part through shapeOnly)
 *   OccSpec.PROFILES              -> the edge profiles as data (op and section nodes; see occ\occ-edges.js)
 *   OccSpec.profileOf(typeId)     -> the profile entry a Shape Builder edge type is built with
 * A part is a prism: its outline (the upright's front, the profile's end section) in its own x, y, pushed along t from 0
 * to T. The frame turns (x, y, t) into the piece group's x, y, z exactly as sb-3d.js places the same part. Parts this
 * first version does not build exactly (shaped-top slants and bevels, wings, diminishing edges) get { why } and keep the
 * standard mesh.
 */
(function (root) {
  'use strict';
  const VERSION = 'occ-1';
  const N = (x, y, hi, ho) => { const n = { x, y }; if (hi) n.hi = hi; if (ho) n.ho = ho; return n; };

  /* The edge profiles. A section runs from (1, 0) (the width on the face the edge is cut from) to (0, 1) (the depth down
     the side), in the Shape Builder's node format (hi / ho: the handles in and out). op: 'fillet' and 'chamfer' are
     OpenCascade's own fillet and chamfer on the edge; 'sweep' sweeps the section along the edge and cuts it away, so any
     section works. Adding a profile is one entry here; a Shape Builder edge type with no entry is swept from its own nodes. */
  const PROFILES = {
    chamfer:   { name: 'Chamfer',    op: 'chamfer', nodes: [N(1, 0), N(0, 1)] },
    roundover: { name: 'Round-over', op: 'fillet',  nodes: [N(1, 0, null, [-0.552, 0]), N(0, 1, [0, -0.552], null)] },
    bullnose:  { name: 'Bullnose',   op: 'fillet',  both: true, nodes: [N(1, 0, null, [-0.552, 0]), N(0, 1, [0, -0.552], null)] },
    ogee:      { name: 'Ogee',       op: 'sweep',   nodes: [N(1, 0, null, [-0.3, 0]), N(0.5, 0.5, [0.2, -0.22], [-0.2, 0.22]), N(0, 1, [0, -0.3], null)] },
    cove:      { name: 'Cove',       op: 'sweep',   nodes: [N(1, 0, null, [0, 0.552]), N(0, 1, [0.552, 0], null)] }
  };
  /* the Shape Builder's standard edge types (sb-data.js) that are a table profile; the others are swept from their nodes */
  const SB_EDGE = { 'edge:bevel': 'chamfer', 'edge:wash': 'chamfer', 'edge:pencil': 'roundover', 'edge:round': 'roundover', 'edge:bevelfront': 'chamfer' };
  const profileOf = typeId => PROFILES[SB_EDGE[typeId]] || null;

  const isJoin = tag => tag.startsWith('c_') || tag.startsWith('e_');
  const r6 = v => Math.round(v * 1e6) / 1e6;
  const pts = p => p.map(q => [r6(q.x), r6(q.y)]);
  const nodesOf = ns => (ns || []).map(n => { const o = { x: +n.x, y: +n.y }; if (n.hi) o.hi = [+n.hi[0], +n.hi[1]]; if (n.ho) o.ho = [+n.ho[0], +n.ho[1]]; return o; });

  /* one cap edge of a piece of the outline, as the worker builds it */
  function edgeSpec(ed, cap, maxDep) {
    if (!ed) return null;
    if (ed.taper) throw new Error('a diminishing edge');
    const t = ed.t || {}, other = ed.p1 === cap ? ed.p2 : ed.p1;
    const w = Math.max(+ed.on[cap] || 0, 0.02), d = Math.min(maxDep, +ed.on[other] || 0);
    if (!(d > 1e-4) || !t.nodes || t.nodes.length < 2) return null;
    const pf = profileOf(t.id);
    // OpenCascade's own fillet only for a true quarter round (as wide as it is deep)
    let op = pf ? pf.op : 'sweep';
    if (op === 'fillet' && Math.abs(w - d) > 1e-4) op = 'sweep';
    const o = { key: ed.key, type: t.id || '', op, w: r6(w), d: r6(d), nodes: nodesOf(t.nodes), look: ed.look || null };
    // owner, 2026-12-10: a profile with a finish per segment: each segment's key (the edge's, or '<edge key>#n' for one in
    // another finish), so occ-mesh.js keys each part of the cut by the segment it lies on. Only on such an edge
    if (ed.segs && ed.segs.length === o.nodes.length - 1) o.seg = ed.segs.map((f, i) => (f === ed.fin ? ed.key : ed.key + '#' + (i + 1)));
    return o;
  }

  function partSpec(e, pt, kit) {
    try {
      if (!pt || !pt.dims) return { why: 'no part' };
      if (pt.lift) return { why: 'shaped slant or bevel tops are not built exactly yet' };
      const L = +pt.dims.length, W = +pt.dims.width, px = +pt.pos[0] || 0, py = +pt.pos[1] || 0, pz = +pt.pos[2] || 0;
      let kind, pieces, T, frame, caps;
      if (pt.kind === 'upright') {
        if (pt.front && pt.front.wings) return { why: 'wings are not built exactly yet' };
        if (pt.front && pt.front.crown) return { why: 'ridge and apex tops are not built exactly yet' };
        kind = 'upright'; pieces = pt.front.pieces; T = W; caps = { hi: 'front', lo: 'back' };
        // x, y on the front; t from the back (0) to the front (W)
        frame = { ax: [1, 0, 0], ay: [0, 1, 0], at: [0, 0, 1], o: [px - L / 2, py, pz - W / 2] };
      } else if (pt.kind === 'profile') {
        kind = 'profile'; pieces = pt.prof && pt.prof.pieces; T = L; caps = { hi: 'right', lo: 'left' };
        // x: in from the front, y up; t from the left end (0) to the right end (L)
        frame = { ax: [0, 0, -1], ay: [0, 1, 0], at: [1, 0, 0], o: [px - L / 2, py, pz + W / 2] };
      } else return { why: 'a ' + pt.kind + ' part is not built exactly yet' };
      if (!pieces || pieces.length < 2 || !(T > 0)) return { why: 'no outline' };
      const K = k => pt.id + '.' + k, look = k => { try { return kit.lookForKey(e, K(k)); } catch (x) { return null; } };
      const maxDep = 0.4 * T, looks = {};
      let approx = null;
      const loop = pieces.map(pc => {
        const tag = pc.tag || '', join = isJoin(tag);
        const ed = {};
        ['hi', 'lo'].forEach(c => {
          const ce = join ? null : kit.capEdge(e, pt, caps[c], tag);
          // owner, 2026-12-10: a scalloped border's margin (a bevel that follows the scallops in) is not cut in the exact
          // solid yet: OpenCascade's chamfer refuses it at the low points between scallops and the sweep along them failed
          // inside OpenCascade. The solid is the scalloped stone without it (Save STEP has it, and says so), and the view
          // keeps the standard mesh, where the margin is built, with a note. Its finish is kept under its own key.
          if (ce && ce.margin) { approx = 'the scalloped border’s margin is not built exactly yet'; looks[ce.key] = ce.look || null; ed[c] = null; return; }
          // owner, 2026-12-10: an edge that runs part of its side is not cut in the exact solid yet (a sweep along the part it
          // runs, ending square or running out, is to come). As the margin: the solid without it is in the STEP file, and the
          // view keeps the standard mesh, where it is built, with a note
          if (ce && ce.run) { approx = 'an edge that runs part of its side is not built exactly yet'; looks[ce.key] = ce.look || null; ed[c] = null; return; }
          ed[c] = edgeSpec(ce, caps[c], maxDep); if (ed[c]) looks[ed[c].key] = ed[c].look;
          if (ed[c] && ed[c].seg) ed[c].seg.forEach((k, i) => { looks[k] = ce.segLooks[i] || null; });
          // a border's band on the face (Shell Rock; owner, 2026-12-10) has no depth, so it is not an edge of the solid: its
          // finish is kept under its own key. In rock pitch the part then stays on the standard mesh (hasRock), where the
          // band is drawn; in any other finish the page keeps the standard mesh because the band's face does not come out.
          else if (ce && ce.band) looks[ce.key] = ce.look || null;
        });
        looks[K(tag)] = look(tag);
        return { tag, p: pts(pc.p), ed };
      }).filter(pc => pc.p.length >= 2);
      looks[K(caps.hi)] = look(caps.hi); looks[K(caps.lo)] = look(caps.lo);
      const holes = kind === 'upright' ? (pt.holes || []).map(pts).filter(h => h.length >= 3) : [];
      if (holes.length) looks[K('front~hole')] = 'sawn';
      const spec = { v: VERSION, id: pt.id, kind, T: r6(T), frame, caps, loop, holes, looks, keys: { hi: K(caps.hi), lo: K(caps.lo), hole: K('front~hole') } };
      // a spec with a why (the margin above): in the STEP file, but not shown in place of the standard mesh
      return approx ? { spec, why: approx } : { spec };
    } catch (x) {
      return { why: String((x && x.message) || x) };
    }
  }

  /* FNV-1a, 32 bit, of the spec as JSON and the module version. (review 2026-12-09) The finishes (looks, an edge's look) are
     left out: they do not change the solid, so a finish change is put on the meshes the page already has and never builds
     the solid again in OpenCascade (sb-3d.js occSwap takes each face's finish from the spec of now). */
  const noLooks = (k, v) => (k === 'looks' || k === 'look' ? undefined : v);
  function sig(spec, extra) {
    const s = JSON.stringify(spec, noLooks) + '|' + VERSION + '|' + (extra || '');
    let h = 0x811c9dc5;
    for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 0x01000193) >>> 0; }
    return ('0000000' + h.toString(16)).slice(-8) + ':' + s.length;
  }

  /* rock pitch is the builder's own chipped surface, which bulges past the outline: a part with any rock face stays on the
     standard mesh as a whole (review 2026-12-09: an exact front next to a chipped side left the export open at the seam) */
  const hasRock = spec => !!spec && Object.keys(spec.looks || {}).some(k => spec.looks[k] === 'rock');

  /* Save STEP "Shape only (no lettering)" (owner, 2026-12-10). The stone's SHAPE is its outline, edge profiles and
     cut-outs (holes). What is carved INTO a face is not shape: the recessed cuts the worker makes from spec.pockets
     (occ-stone.js: "a recessed panel; phase 2: the lettering's real cuts"), and spec.lettering, kept for the lettering
     and artwork cuts to come. Today partSpec puts neither in a spec, so a STEP file holds the shape only either way;
     these are the one place that knows the fields, so a spec that carries cuts later is filtered here. */
  const CARVED = ['pockets', 'lettering'];
  const hasLettering = spec => !!spec && CARVED.some(k => (Array.isArray(spec[k]) ? spec[k].length > 0 : !!spec[k]));
  function shapeOnly(spec) {
    if (!hasLettering(spec)) return spec;
    const o = Object.assign({}, spec); CARVED.forEach(k => { delete o[k]; });
    return o;
  }
  /* the parts as OccClient.step takes them; a part whose cuts were taken out is a different solid, so it gets its own signature */
  function stepItems(items, only) {
    return (items || []).map(it => {
      const sp = only ? shapeOnly(it.spec) : it.spec;
      return { sig: sp === it.spec ? it.sig : sig(sp), spec: sp, off: it.off, name: it.name };
    });
  }

  root.OccSpec = { VERSION, PROFILES, SB_EDGE, profileOf, partSpec, sig, hasRock, isJoin, hasLettering, shapeOnly, stepItems };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.OccSpec;
})(typeof window !== 'undefined' ? window : globalThis);
