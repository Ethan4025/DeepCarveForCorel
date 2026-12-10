/* DeepCarve exact 3D: a border's band (Shell Rock; owner, 2026-12-10) on a stone solid. ES module, used by occ-stone.js
 * and occ-mesh.js. spec.bands (..\occ-spec.js bandsOf) has, for the front or the back, each run of the band as its interior
 * contour, as the builder draws it (sb-3d.js bandLine: capRing and bandRuns, with the band's ends against a plain side and
 * its cuts round a cut-out), and the panel inside it.
 * The band has no depth: it is a line on the face, not a cut. The solid's face is split along that line
 * (BRepAlgoAPI_Splitter, the lines as its tools), so the band and the panel are two faces of the solid with the line
 * between them as a real edge, the volume the same. Each face then takes its key whole (bandKeyOf), and Save STEP has the
 * band as a face of its own (named and coloured rock pitch when it is). A band that does not split leaves the part with a
 * note (geo.failed), so the part keeps the standard mesh and is left out of Save STEP.
 */

const FUZZY = 1e-5;   // inches: how close the line must lie to the face to split it

function free(...xs) { for (const x of xs) { if (Array.isArray(x)) free(...x); else if (x && typeof x.delete === 'function') { try { x.delete(); } catch (e) { /* freed */ } } } }

/* every band's interior contour cut into the solid's face -> the solid (the one passed in is freed when a new one is made) */
export function applyBands(R, oc, shape, spec, geo, notes) {
  const made = [], tools = [];
  for (const b of spec.bands || []) {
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
