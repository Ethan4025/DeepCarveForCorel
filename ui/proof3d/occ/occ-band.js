/* DeepCarve exact 3D: a border's band (Shell Rock; owner, 2026-12-10) on a stone solid. ES module, used by occ-stone.js
 * and occ-mesh.js. spec.bands (..\occ-spec.js bandsOf) has, for the front or the back, each run of the band as its interior
 * contour, as the builder draws it (sb-3d.js bandLine: capRing and bandRuns, with the band's ends against a plain side and
 * its cuts round a cut-out), and the panel inside it.
 * The band has no depth: it is a line on the face, not a cut. The solid's face is split along that line
 * (BRepAlgoAPI_Splitter, the lines as its tools), so the band and the panel are two faces of the solid with the line
 * between them as a real edge, the volume the same. Each face then takes its key whole (bandKeyOf), and Save STEP has the
 * band as a face of its own (named and coloured rock pitch when it is). A band that does not split leaves the part with a
 * note (geo.failed), so the part keeps the standard mesh and is left out of Save STEP.
 * owner, 2026-12-10: "Shell rock also needs to be below the surface of the polish 1/4" to 3/8"". A band with a depth
 * (b.depth, b.areas: ..\occ-spec.js bandsOf) is cut down by that much instead: each run's band, reaching a little past the
 * stone's sides, is taken out of the solid from the face to the depth. The panel stays at the face, the band's face is at
 * its nominal plane that far down (named rock pitch in Save STEP when it is), and the step along the interior contour is
 * the band's too (occ-mesh.js keys it by bandStepKeyOf). The volume is the stone's less the band's area times its depth.
 */

const FUZZY = 1e-5;   // inches: how close the line must lie to the face to split it
const CUT_FUZZY = 1e-4;   // inches: how close the band's cut and the stone's faces are taken as one (fuzzyCut)

function free(...xs) { for (const x of xs) { if (Array.isArray(x)) free(...x); else if (x && typeof x.delete === 'function') { try { x.delete(); } catch (e) { /* freed */ } } } }

/* every band's interior contour cut into the solid's face -> the solid (the one passed in is freed when a new one is made) */
export function applyBands(R, oc, shape, spec, geo, notes) {
  const made = [], tools = [];
  for (const b of spec.bands || []) {
    if (b.depth > 0) { shape = cutBand(R, oc, shape, spec, b, geo, notes); continue; }
    const t = b.cap === 'hi' ? spec.T : 0;
    for (const run of b.runs) {
      const edges = [];
      for (let k = 0; k < run.length - 1; k++) {
        const a = run[k], c = run[k + 1];
        if (Math.hypot(c[0] - a[0], c[1] - a[1]) > 1e-6) edges.push(R.makeLine([a[0], a[1], t], [c[0], c[1], t]));
      }
      made.push(...edges);
      if (!edges.length) continue;
      // each line on its own: a run is one wire only where its points follow on, and the splitter takes edges as they are
      tools.push(...edges);
    }
  }
  if (!tools.length) return shape;
  let sp = null, A = null, Tl = null, pr = null;
  try {
    sp = new oc.BRepAlgoAPI_Splitter();
    A = new oc.NCollection_List_TopoDS_Shape(); A.Append(shape.wrapped);
    Tl = new oc.NCollection_List_TopoDS_Shape(); tools.forEach(e => Tl.Append(e.wrapped));
    sp.SetArguments(A); sp.SetTools(Tl);
    if (sp.SetFuzzyValue) sp.SetFuzzyValue(FUZZY);
    pr = new oc.Message_ProgressRange();
    sp.Build(pr);
    if (!sp.IsDone() || (sp.HasErrors && sp.HasErrors())) throw new Error('OpenCascade did not split the face');
    const res = R.cast(sp.Shape());
    const solids = res.solids ? res.solids : [];
    if (solids.length !== 1) { free(res); throw new Error('it came out as ' + solids.length + ' solids'); }
    const next = res.constructor && res.constructor.name === 'Solid' ? res : solids[0].clone();
    if (next !== res) free(res);
    shape.delete();
    return next;
  } catch (x) {
    notes.push('the band\'s interior contour was not cut (' + ((x && x.message) || x) + ')'); geo.failed = true;
    return shape;
  } finally { free(made, sp, A, Tl, pr); }
}

/* a band below the polish: each run's band (b.areas) cut out of the solid from the face down to b.depth */
function cutBand(R, oc, shape, spec, b, geo, notes) {
  // from the depth to past the face (hi: the front, at T), or from past the back to the depth (lo: the back, at 0)
  const lo = b.cap === 'hi' ? spec.T - b.depth : -0.5, h = b.depth + 0.5;
  for (const area of b.areas || []) {
    const made = [];
    try {
      const r = area.concat([area[0]]);
      for (let k = 0; k < r.length - 1; k++) if (Math.hypot(r[k + 1][0] - r[k][0], r[k + 1][1] - r[k][1]) > 1e-7) made.push(R.makeLine([r[k][0], r[k][1], lo], [r[k + 1][0], r[k + 1][1], lo]));
      const w = R.assembleWire(made.slice()); made.push(w);
      const face = R.makeFace(w); made.push(face);
      const v = new R.Vector([0, 0, h]); made.push(v);
      const tool = R.basicFaceExtrusion(face, v); made.push(tool);
      let next = shape.cut(tool);
      if (!valid(oc, next)) { free(next); next = fuzzyCut(R, oc, shape, tool, made); }
      const n = next.solids ? next.solids.length : 1;
      if (n !== 1) { free(next); throw new Error('it came out as ' + n + ' solids'); }
      shape.delete(); shape = next;
    } catch (x) { notes.push('the band below the polish was not cut (' + ((x && x.message) || x) + ')'); geo.failed = true; } finally { free(made); }
  }
  return shape;
}

function valid(oc, s) { try { const a = new oc.BRepCheck_Analyzer(s.wrapped, true, false, false), ok = a.IsValid(); a.delete(); return ok; } catch (x) { return false; } }

/* shape less tool, with a fuzzy value (review, 2026-12-10): the band's contour is a run of short lines close to the
   outline's curve (an Oval top, round corners), and a plain cut there gave a solid OpenCascade found not valid. Only
   where the plain cut is not valid: the fuzzy one makes a larger STEP file */
function fuzzyCut(R, oc, shape, tool, made) {
  const op = new oc.BRepAlgoAPI_Cut(), A = new oc.NCollection_List_TopoDS_Shape(), B = new oc.NCollection_List_TopoDS_Shape(), pr = new oc.Message_ProgressRange();
  made.push(op, A, B, pr);
  A.Append(shape.wrapped); B.Append(tool.wrapped);
  op.SetArguments(A); op.SetTools(B);
  if (op.SetFuzzyValue) op.SetFuzzyValue(CUT_FUZZY);
  op.Build(pr);
  if (!op.IsDone() || (op.HasErrors && op.HasErrors())) throw new Error('OpenCascade did not cut it');
  return R.cast(op.Shape());
}

/* the band's key for a point (x, y, t) on the step down along its interior contour: on a face across the face of the
   stone, no deeper than the band, on the panel's edge and not on the stone's outline (dOut: how far it is from it), else null */
export function bandStepKeyOf(spec, x, y, t, dOut) {
  if (!(dOut > 2e-3)) return null;
  for (const b of spec.bands || []) {
    if (!(b.depth > 0)) continue;
    const d = b.cap === 'hi' ? spec.T - t : t; if (d < -1e-4 || d > b.depth + 1e-3) continue;
    const p = b.panel;
    for (let k = 0; k < p.length; k++) {
      const a = p[k], c = p[(k + 1) % p.length], dx = c[0] - a[0], dy = c[1] - a[1], l = dx * dx + dy * dy, s = l ? Math.max(0, Math.min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / l)) : 0;
      if (Math.hypot(x - a[0] - dx * s, y - a[1] - dy * s) < 2e-3) return b.key;
    }
  }
  return null;
}

function inside(poly, x, y) {
  let c = false;
  for (let i = 0, j = poly.length - 1; i < poly.length; j = i++) { const a = poly[i], b = poly[j]; if ((a[1] > y) !== (b[1] > y) && x < (b[0] - a[0]) * (y - a[1]) / ((b[1] - a[1]) || 1e-12) + a[0]) c = !c; }
  return c;
}

/* the band's key for a point (x, y) on the face of cap ('hi' or 'lo') outside its panel, else null */
export function bandKeyOf(spec, cap, x, y) {
  for (const b of spec.bands || []) if (b.cap === cap && !inside(b.panel, x, y)) return b.key;
  return null;
}
