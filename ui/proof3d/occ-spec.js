/* DeepCarve exact 3D (OpenCascade, branch opencascade): a Shape Builder part as a plain stone spec for the OpenCascade
 * worker (ui\proof3d\occ\occ-worker.js). Pure, so it runs on the page and in node (occ-selftest.js).
 *   OccSpec.partSpec(e, pt, kit)  -> { spec }, { why }, or { spec, why } (in the STEP file, not shown)
 *                                    kit: { capEdge(e, pt, cap, tag), lookForKey(e, key), crownSide, crownFaces, bandLine }
 *                                    (crownSide, crownFaces: SB.crownSide and SB.crownFaces of sb-flatten.js, for a ridge or
 *                                    apex top; bandLine(e, pt, cap):
 *                                    the interior contour of a border's band as sb-3d.js draws it; owner, 2026-12-10)
 *   OccSpec.sig(spec)             -> FNV-1a hash of the spec's shape (not its finishes) and the module version (the caches' key)
 *   OccSpec.hasRock(spec)         -> true when a face or edge of the part is rock pitch (spec.rock: the faces drawn chipped)
 *   OccSpec.hasLettering(spec)    -> true when the solid has lettering or carving cut into it (spec.pockets, spec.lettering)
 *   OccSpec.shapeOnly(spec)       -> the spec without those cuts: the stone's shape alone (the same spec when it has none)
 *   OccSpec.stepItems(items, only)-> the parts of a STEP file; only: "Shape only (no lettering)" (each part through shapeOnly)
 *   OccSpec.PROFILES              -> the edge profiles as data (op and section nodes; see occ\occ-edges.js)
 *   OccSpec.profileOf(typeId)     -> the profile entry a Shape Builder edge type is built with
 * A part is a prism: its outline (the upright's front, the profile's end section) in its own x, y, pushed along t from 0
 * to T. The frame turns (x, y, t) into the piece group's x, y, z exactly as sb-3d.js places the same part. Parts this
 * first version does not build exactly (shaped-top slants and bevels, wings, diminishing edges) get { why } and keep the
 * standard mesh.
 * owner, 2026-12-10: a ridge or apex top (a crown: sb-app.js crownOf) is built exactly. spec.crowns has one entry per piece
 * of the top it sits on (a Notch cuts it in two): its front line and its side line as the builder samples them, so the
 * solid (occ\occ-crown.js), the standard mesh (sb-3d.js crownGeo), the Engraving pages (SB.crownFaces) and the CorelDRAW
 * drawing all have the same top. Wings with a crown are still refused.
 * owner, 2026-12-10: rock pitch is built exactly too. A rock pitch face is its flat face at its nominal plane in the solid
 * and in Save STEP (where it is named and coloured "rock pitch"): shops saw to those planes and pitch by hand, and the
 * builder's chips are a random picture, not a cut. spec.rock lists those faces, so the exact view draws them chipped
 * (occ\occ-rock.js, on the exact face's own edges, so the stone stays closed). A border's band (Shell Rock) is a real line
 * on the face: spec.bands has its interior contour as the builder draws it, and the solid's face is split along it into
 * the band and the panel (occ\occ-band.js).
 */
(function (root) {
  'use strict';
  const VERSION = 'occ-5';   // owner, 2026-12-10: occ-2, crown tops; occ-3, rock pitch and the band's contour; occ-4, the band below the polish; occ-5, its cut fixed on curves and OG corners (kept solids are built again)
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
      const maxDep = 0.4 * T, looks = {}, bands = {};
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
          // a border's band on the face (Shell Rock; owner, 2026-12-10) has no depth, so it is not an edge of the solid: it is
          // a line on the face (its interior contour, spec.bands below) that splits the face into the band and the panel
          // owner, 2026-12-10: a band below the polish (ce.sink) is cut down by that much (occ-band.js)
          else if (ce && ce.band) { looks[ce.key] = ce.look || null; bands[c] = { key: ce.key, w: r6(+ce.on[caps[c]] || 0), depth: r6(Math.max(0, Math.min(maxDep, +ce.sink || 0))) }; }
        });
        looks[K(tag)] = look(tag);
        return { tag, p: pts(pc.p), ed };
      }).filter(pc => pc.p.length >= 2);
      looks[K(caps.hi)] = look(caps.hi); looks[K(caps.lo)] = look(caps.lo);
      const holes = kind === 'upright' ? (pt.holes || []).map(pts).filter(h => h.length >= 3) : [];
      if (holes.length) looks[K('front~hole')] = 'sawn';
      const spec = { v: VERSION, id: pt.id, kind, T: r6(T), frame, caps, loop, holes, looks, keys: { hi: K(caps.hi), lo: K(caps.lo), hole: K('front~hole') } };
      if (Object.keys(bands).length) {
        const b = bandsOf(e, pt, kit, caps, bands);
        if (b.why) return { why: b.why };
        spec.bands = b.bands;
      }
      if (kind === 'upright' && pt.front.crown) {
        const c = crownsOf(e, pt, kit, T, maxDep, look('top'));
        if (c.why) return { why: c.why };
        spec.crowns = c.crowns; CROWN_FACES.forEach(f => { looks[K(f)] = c.look; });
      }
      const rock = rockOf(spec);
      if (rock) spec.rock = rock;
      // a spec with a why (the scalloped margin, a part run above): in the STEP file, but not shown in place of the standard mesh
      return approx ? { spec, why: approx } : { spec };
    } catch (x) {
      return { why: String((x && x.message) || x) };
    }
  }

  /* owner, 2026-12-10: a ridge or apex top (sb-app.js crownOf) as data for the worker, one entry per piece of the top it
     sits on (SB.crownPart: a Notch cuts the crown with the top). In the part's own x, y, t (t from the back, 0, to the
     front, T), as sb-3d.js crownGeo places the standard mesh's crown:
       xa, xb   the piece of the top it covers; y0 the shoulder (the level top under the crown)
       tB, tF   where its slopes start at the back and the front: inside the top's own edge on that face (capRing's own:
                0 with no edge, else the edge's depth down the top), so the edge is cut first and the crown sits on what
                is left of the top
       R        its rise; front [[x, h]]: the line seen from the front (h over the shoulder); side [[t, h]]: the line
                seen from the end (SB.crownSide, the same points the standard mesh and the Engraving pages use), from the
                front edge (t = tF) to the back edge (t = tB); m1, m2 its first and last point at full rise
       runs     owner, 2026-12-10: [[x0, h0, x1, h1, 'left' | 'right' | 'flat'] ...]: each piece of the front line and the
                face the builder names it (SB.crownFaces groups the pieces into runs and names a whole run by its net climb,
                or by where it is when it climbs none), so a slope, a level run along the shoulder and a valley take the
                standard mesh's and the Engraving pages' names (occ-crown.js crownKeyOf)
       keys     the faces' keys (main.t_front ...); all carry the Top's finish (one finish, priced once) */
  const CROWN_FACES = ['t_front', 't_back', 't_left', 't_right', 't_flat'];
  function crownsOf(e, pt, kit, T, maxDep, look) {
    const cr = pt.front.crown, side = (kit && kit.crownSide) || (root.SB && root.SB.crownSide);
    const faces = (kit && kit.crownFaces) || (root.SB && root.SB.crownFaces);
    if (!side) return { why: 'ridge and apex tops need the builder\'s side profile (SB.crownSide)' };
    if (!(+cr.R > 0)) return { why: 'the ridge or apex top has no rise' };
    // the top's own edge on the front and on the back: how deep it is down the top (capRing in sb-3d.js: r.own)
    const own = cap => {
      const ce = kit.capEdge(e, pt, cap, 'top'); if (!ce || !ce.on) return 0;
      // (merge, 2026-12-10) a part run or a scalloped margin is not cut in the solid (partSpec: approx), so the crown
      // starts at the top's own outline there, as it does with no edge, and the STEP solid has no level strip left uncut
      if (ce.run || ce.margin) return 0;
      // owner, 2026-12-10: a border's band below the polish along the top: the crown starts that far in (sb-3d.js sinkOf)
      if (ce.band) return Math.max(0, Math.min(maxDep, +ce.sink || 0));
      if (ce.taper) throw new Error('a diminishing edge');
      const other = ce.p1 === cap ? ce.p2 : ce.p1;
      return Math.max(0, Math.min(maxDep, +ce.on[other] || 0));
    };
    const tF = T - own('front'), tB = own('back');
    if (!(tF - tB > 0.05)) return { why: 'the edges on the top leave no room for the ridge or apex top' };
    const parts = cr.parts || [cr], crowns = [];
    for (const pc of pt.front.pieces) {
      if (pc.tag !== 'top' || pc.wing || !pc.p || pc.p.length < 2) continue;
      let a = 1e9, b = -1e9; pc.p.forEach(q => { a = Math.min(a, q.x); b = Math.max(b, q.x); });
      const c = parts.find(q => Math.abs(q.xa - a) < 1e-4 && Math.abs(q.xb - b) < 1e-4);
      if (!c) continue;
      const y0 = +c.y0;
      if (pc.p.some(q => Math.abs(q.y - y0) > 1e-5)) return { why: 'the top under the ridge or apex top is not level' };
      const R = +c.R, S = (c.sil || []).map(q => [r6(c.xa + (c.xb - c.xa) * q.x), r6(R * Math.max(0, Math.min(1, q.s)))]);
      if (S.length < 2) return { why: 'the ridge or apex top has no front line' };
      for (let i = 1; i < S.length; i++) if (S[i][0] < S[i - 1][0] - 1e-6) return { why: 'the ridge or apex top\'s front line turns back on itself' };
      // the side line across the thickness: z from the middle of the stone (sb-3d.js crownGeo: zF = W/2 - own, zB = -W/2 + own)
      const zF = T / 2 - (T - tF), zB = -T / 2 + tB, G = side(c, zF, zB);
      const sd = G.pts.map(q => [r6(q.z + T / 2), r6(R * q.t)]);
      for (let i = 1; i < sd.length; i++) if (sd[i][0] > sd[i - 1][0] + 1e-6) return { why: 'the ridge or apex top\'s side line turns back on itself' };
      /* owner, 2026-12-10 (review): where a line runs along the shoulder the crown has no face and the stone's top shows; it
         takes the name of the face the builder has there (occ-crown.js crownKeyOf). Where both lines do, that top is one
         face under a slope of each line with no edge between them, so it cannot be named as the builder names it: refused */
      const along = L => L.some((q, i) => i && q[1] <= 1e-6 && L[i - 1][1] <= 1e-6 && Math.abs(q[0] - L[i - 1][0]) > 1e-6);
      if (along(S) && along(sd)) return { why: 'a ridge or apex top whose front line and side line both run along the shoulder is not built exactly yet' };
      const runs = faces ? runsOf(faces(c, zF, zB)) : null;
      crowns.push({ xa: r6(c.xa), xb: r6(c.xb), y0: r6(y0), R: r6(R), tB: r6(tB), tF: r6(tF), front: S, side: sd, m1: G.m1, m2: G.m2, runs,
        keys: { front: pt.id + '.t_front', back: pt.id + '.t_back', left: pt.id + '.t_left', right: pt.id + '.t_right', flat: pt.id + '.t_flat' } });
    }
    if (!crowns.length) return { why: 'the ridge or apex top is on no piece of the top' };
    return { crowns, look };
  }
  /* owner, 2026-12-10: the pieces of the front line and their faces, from the builder's own faces (SB.crownFaces: each
     piece under the front line is a quad [x0, h0, zF], [x1, h1, zF], [x1, h1, zB], [x0, h0, zB] of its face) */
  function runsOf(out) {
    const runs = [];
    (out || []).forEach(f => {
      const tag = { t_left: 'left', t_right: 'right', t_flat: 'flat' }[f.tag]; if (!tag) return;
      (f.quads || []).forEach(q => { const a = q.p[0], b = q.p[1]; runs.push([r6(a[0]), r6(a[1]), r6(b[0]), r6(b[1]), tag]); });
    });
    return runs;
  }

  /* owner, 2026-12-10: the faces of the part the builder draws chipped in rock pitch, and how (sb-3d.js: wallGeo and
     rockCap 'out', the chips standing out of the face; a band's rockCap 'sink', the chips going back into the stone by a
     share of the band's width). The sides and top (not a profile's edge pieces, e_), the two ends, and a band. An edge or a
     ridge or apex top's slope in rock pitch is drawn flat, as on the standard mesh. Part of the spec's shape (in its
     signature): turning a face to or from rock pitch makes the exact view again. -> { key: { mode, w } } or null */
  function rockOf(spec) {
    const L = spec.looks || {}, o = {}, isRock = k => L[k] === 'rock';
    spec.loop.forEach(pc => { const k = spec.id + '.' + pc.tag; if (isRock(k) && !(spec.kind === 'profile' && pc.tag.startsWith('e_'))) o[k] = { mode: 'out' }; });
    [spec.keys.hi, spec.keys.lo].forEach(k => { if (isRock(k)) o[k] = { mode: 'out' }; });
    (spec.bands || []).forEach(b => { if (isRock(b.key)) o[b.key] = { mode: 'sink', w: b.w }; });
    return Object.keys(o).length ? o : null;
  }

  /* owner, 2026-12-10: a border's band (Shell Rock) on the front or back as data for the worker: each run of it as its
     interior contour [[x, y] ...] from where it leaves the outline to where it comes back (or round to its start, a band
     all the way round), and the panel inside it (the whole interior contour), as sb-3d.js draws them (kit.bandLine).
     owner, 2026-12-10: "Shell rock also needs to be below the surface of the polish 1/4" to 3/8"". depth: how far below
     the polish the band lies (0: a line on the face, as before); areas: each run's band as one loop [[x, y] ...] to cut
     down by depth (bandArea) */
  const BAND_OUT = 0.05;   // inches: how far past the stone's sides a band's cut reaches (no skin of stone is left on a curve)
  const BAND_NUDGE = 0.001;   // inches: an end of the cut set toward the panel where the contour leaves the outline along it (bandArea)
  /* a run's band as a loop to cut: outer (the outline it takes) pushed out past the stone's sides, its ends carried on
     along the contour (or along the line that closes the band at that end), then the contour back */
  function bandArea(outer, line) {
    const dd = p => p.filter((q, i) => !i || Math.hypot(q[0] - p[i - 1][0], q[1] - p[i - 1][1]) > 1e-6);
    const O = dd(outer), Lc = dd(line); if (O.length < 2 || Lc.length < 2) return null;
    const loop = O.concat(Lc.slice().reverse()); let a = 0;
    for (let i = 0; i < loop.length; i++) { const p = loop[i], q = loop[(i + 1) % loop.length]; a += p[0] * q[1] - q[0] * p[1]; }
    if (Math.abs(a) < 1e-6) return null;
    const s = a > 0 ? 1 : -1, unit = v => { const l = Math.hypot(v[0], v[1]) || 1; return [v[0] / l, v[1] / l]; };
    const nOf = (p, q) => { const d = unit([q[0] - p[0], q[1] - p[1]]); return [s * d[1], -s * d[0]]; };   // away from the band
    const E = BAND_OUT, same = (p, q) => Math.hypot(p[0] - q[0], p[1] - q[1]) < 1e-6, n = O.length;
    const ext = (at, from) => { const d = unit([at[0] - from[0], at[1] - from[1]]); return [r6(at[0] + d[0] * E), r6(at[1] + d[1] * E)]; };
    const m0 = same(O[0], Lc[0]), m1 = same(O[n - 1], Lc[Lc.length - 1]);
    let start = m0 ? ext(Lc[0], Lc[1]) : ext(O[0], Lc[0]), end = m1 ? ext(Lc[Lc.length - 1], Lc[Lc.length - 2]) : ext(O[n - 1], Lc[Lc.length - 1]);
    /* review, 2026-12-10: where the contour leaves the outline along it (the band along the top ending where OG corners
       start: the corner's curve sets off level, along the contour), the cut's wall would only touch the corner's face, and
       OpenCascade then cut nothing. The end carried past the side is set BAND_NUDGE toward the panel, so the wall crosses
       the stone's side just under that point instead of touching the curve there */
    const tangent = (p, q, a2, b2) => { const u = unit([q[0] - p[0], q[1] - p[1]]), v = unit([b2[0] - a2[0], b2[1] - a2[1]]); return Math.abs(u[0] * v[1] - u[1] * v[0]) < 0.1 && u[0] * v[0] + u[1] * v[1] > 0; };
    const nudge = (pt, p, q) => { const m = nOf(p, q); return [r6(pt[0] + m[0] * BAND_NUDGE), r6(pt[1] + m[1] * BAND_NUDGE)]; };
    if (m0 && n > 1 && tangent(O[0], O[1], Lc[0], Lc[1])) start = nudge(start, Lc[1], Lc[0]);
    if (m1 && n > 1 && tangent(O[n - 1], O[n - 2], Lc[Lc.length - 1], Lc[Lc.length - 2])) end = nudge(end, Lc[Lc.length - 1], Lc[Lc.length - 2]);
    const mid = [];
    for (let i = 1; i < n - 1; i++) {
      const a1 = nOf(O[i - 1], O[i]), b1 = nOf(O[i], O[i + 1]), v = unit([a1[0] + b1[0], a1[1] + b1[1]]), c = Math.max(0.35, v[0] * a1[0] + v[1] * a1[1]);
      mid.push([r6(O[i][0] + v[0] * E / c), r6(O[i][1] + v[1] * E / c)]);
    }
    const back = Lc.slice(0, m1 ? Lc.length - 1 : Lc.length).reverse(), tail = m0 ? back.slice(0, back.length - 1) : back;
    return dd([start].concat(mid, [end], tail));
  }
  function bandsOf(e, pt, kit, caps, bands) {
    if (!kit || !kit.bandLine) return { why: 'a band on the face needs the builder\'s band line (bandLine)' };
    const out = [];
    for (const c of Object.keys(bands)) {
      const bl = kit.bandLine(e, pt, caps[c]);
      if (!bl || !bl.runs || !bl.runs.length || !bl.panel || bl.panel.length < 3) return { why: 'the band on the ' + caps[c] + ' has no interior contour' };
      const runs = bl.runs.map(r => pts(r.line || r)).filter(r => r.length >= 2);
      if (!runs.length) return { why: 'the band on the ' + caps[c] + ' has no interior contour' };
      const b = { cap: c, key: bands[c].key, w: bands[c].w, runs, panel: pts(bl.panel) };
      if (bands[c].depth > 0) {
        const areas = bl.runs.map(r => r.outer && r.line ? bandArea(pts(r.outer), pts(r.line)) : null);
        if (areas.some(x => !x || x.length < 3)) return { why: 'the band on the ' + caps[c] + ' below the polish has no outline to cut' };
        b.depth = bands[c].depth; b.areas = areas;
      }
      out.push(b);
    }
    return { bands: out };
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

  /* (review 2026-12-09) a part with a rock pitch face stayed on the standard mesh as a whole: the chipped surface bulges past
     the outline, and an exact front next to a chipped side left the export open at the seam. owner, 2026-12-10: no longer
     refused; the exact view chips the exact face itself on its own edges (occ\occ-rock.js), so the seam is shared. Kept
     to say whether a part has any rock pitch (a finish only: the solid and Save STEP are its nominal faces). */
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
