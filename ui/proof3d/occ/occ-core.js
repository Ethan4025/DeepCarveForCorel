/* DeepCarve exact 3D: the OpenCascade side, shared by the worker (occ-worker.js) and the node self-test (occ-selftest.js).
 *   const core = createCore(R, oc)        R: replicad (setOC already called), oc: the OpenCascade module
 *   core.build(spec, sig)  -> { ok, why, notes, meshes: [{ key, look, pos, nrm, uv, idx }], ms, check, tris, zero }
 *   core.step(items)       -> { blob: a STEP file (inch), skipped: [names] }; items: [{ sig, spec, off: [x, y, z], name }]
 *                             a part that is not exact (an edge left sharp, a cut-out not cut) or does not build is left
 *                             out and named in skipped (review 2026-12-09); none left: it throws
 *   core.free()            -> frees every kept solid
 * owner, 2026-12-10: in the STEP file a rock pitch face is the flat face at its nominal plane, named "rock pitch (nominal
 * plane): <key>" and coloured brown (ROCK_COLOR), so a CAD/CAM user sees which faces are pitched by hand afterwards; the
 * chipped surface is only the view's (occ-rock.js). Written through XCAF here (writeSTEP), as replicad's exportSTEP does,
 * with each such face added as a named, coloured sub-shape of its part.
 * Solids are kept by their spec's signature (12, the oldest freed first), so a stone that did not change is not built again.
 */
import { normalise, buildSolid, checkSolid } from './occ-stone.js';
import { tessellate } from './occ-mesh.js';

const KEEP = 12;
const ROCK_COLOR = '#8a6a4a', PART_COLOR = '#8c8c8c';
/* OpenCascade itself stopped (Emscripten's abort, out of memory, a wasm trap): passed on, so the worker starts again */
export function isFatal(x) {
  if (typeof WebAssembly !== 'undefined' && WebAssembly.RuntimeError && x instanceof WebAssembly.RuntimeError) return true;
  return /abort|out of memory|unreachable|memory access out of bounds/i.test(String((x && x.message) || x));
}
const now = () => (typeof performance !== 'undefined' ? performance.now() : Date.now());

export function createCore(R, oc) {
  const kept = new Map();   // sig -> { shape, result }
  let builds = 0;

  function keep(sig, entry) {
    kept.delete(sig); kept.set(sig, entry);
    while (kept.size > KEEP) { const [k, v] = kept.entries().next().value; kept.delete(k); try { v.shape && v.shape.delete(); } catch (x) { /* freed */ } }
  }

  function solidOf(spec, sig) {
    const k = kept.get(sig);
    if (k && k.shape) { kept.delete(sig); kept.set(sig, k); return k; }
    const ns = normalise(spec), b = buildSolid(R, oc, ns);
    const entry = { shape: b.shape, geo: b.geo, spec: ns, notes: b.notes, result: null };
    keep(sig, entry); builds++;
    return entry;
  }

  function build(spec, sig) {
    const t0 = now();
    try {
      const s = solidOf(spec, sig);
      if (s.result) return Object.assign({}, s.result, { cached: true, meshes: s.result.meshes.map(copyMesh) });
      const check = checkSolid(R, oc, s.shape);
      let why = null;
      if (s.geo.failed) why = s.notes[s.notes.length - 1] || 'an edge or cut-out was not cut';
      else if (!check.valid) why = 'OpenCascade found the solid not valid';
      else if (check.solids !== 1) why = 'the stone came out as ' + check.solids + ' solids';
      else if (!(check.volume > 0)) why = 'the solid has no volume';
      const tm = now();
      const mesh = why ? { meshes: [], tris: 0, zero: 0 } : tessellate(R, s.shape, s.spec, s.geo);
      if (mesh.faceKeys) s.faceKeys = mesh.faceKeys;
      const res = { ok: !why, why, notes: s.notes, meshes: mesh.meshes, check, tris: mesh.tris, zero: mesh.zero, flipped: !!mesh.flipped, ms: { build: Math.round(tm - t0), mesh: Math.round(now() - tm) } };
      s.result = res;
      return Object.assign({}, res, { meshes: res.meshes.map(copyMesh) });
    } catch (x) {
      // (review 2026-12-09) the solid is freed with its entry, not only forgotten
      const k = kept.get(sig); kept.delete(sig);
      if (k && k.shape) { try { k.shape.delete(); } catch (e) { /* freed */ } }
      if (isFatal(x)) throw x;
      return { ok: false, why: String((x && x.message) || x), notes: [], meshes: [], ms: { build: Math.round(now() - t0), mesh: 0 } };
    }
  }

  function okSolid(shape) { const c = checkSolid(R, oc, shape); return c.valid && c.solids === 1 && c.volume > 0; }

  /* one STEP file of the stone's pieces, in inches, Z up (the builder's y up turned to CAD's z up) */
  function step(items) {
    const list = [], skipped = [];
    try {
      for (const it of items) {
        const name = it.name || (it.spec && it.spec.id) || 'part';
        let sh = null;
        try {
          const s = solidOf(it.spec, it.sig), F = s.spec.frame, off = it.off || [0, 0, 0];
          // not exact (an edge left sharp, a cut-out not cut): left out of the file, and said so
          if (s.geo.failed) { skipped.push(name); continue; }
          // owner, 2026-12-10 (review): nor one the view found not valid, or not one solid (built again here: checked here)
          if (s.result ? !s.result.ok : !okSolid(s.shape)) { skipped.push(name); continue; }
          // the faces in rock pitch, by their place in the solid's order of faces (the same after the move below)
          if (!s.faceKeys) s.faceKeys = tessellate(R, s.shape, s.spec, s.geo, { keysOnly: true }).faceKeys;
          const looks = (it.spec && it.spec.looks) || s.spec.looks || {}, rock = [];
          (s.faceKeys || []).forEach((k, i) => { if (k && looks[k] === 'rock') rock.push({ i, name: 'rock pitch (nominal plane): ' + k, color: ROCK_COLOR }); });
          sh = s.shape.clone();
          // the frame: the upright's is a move; the profile's turns x (in from the front) to -z and t (along) to x
          if (F.at[0] === 1) sh = sh.rotate(90, [0, 0, 0], [0, 1, 0]);
          sh = sh.translate([F.o[0] + off[0], F.o[1] + off[1], F.o[2] + off[2]]).rotate(90, [0, 0, 0], [1, 0, 0]);
          list.push({ shape: sh, name, color: PART_COLOR, faces: rock }); sh = null;
        } catch (x) {
          if (sh) { try { sh.delete(); } catch (e) { /* freed */ } }
          if (isFatal(x)) throw x;
          const k = kept.get(it.sig); kept.delete(it.sig);
          if (k && k.shape) { try { k.shape.delete(); } catch (e) { /* freed */ } }
          skipped.push(name);
        }
      }
      if (!list.length) throw new Error('no part of the stone could be made exactly');
      return { blob: writeSTEP(R, oc, list), skipped, rockFaces: list.reduce((n, x) => n + x.faces.length, 0) };
    } finally {
      list.forEach(x => { try { x.shape.delete(); } catch (e) { /* freed */ } });
    }
  }

  function free() { kept.forEach(v => { try { v.shape && v.shape.delete(); } catch (x) { /* freed */ } }); kept.clear(); }

  return { build, step, free, get builds() { return builds; }, get kept() { return kept.size; } };
}

/* owner, 2026-12-10: a STEP file (inch) of parts [{ shape, name, color, faces: [{ i, name, color }] }]: replicad's own
   exportSTEP (createAssembly, STEPCAFControl_Writer) with each listed face (its place in shape.faces) added to its part
   as a named, coloured sub-shape. -> a Blob */
function writeSTEP(R, oc, list) {
  const made = [], keep = x => { made.push(x); return x; };
  const str = t => keep(new oc.TCollection_ExtendedString(t, true));
  const rgb = hex => { const h = hex.replace('#', ''); return keep(new oc.Quantity_ColorRGBA(parseInt(h.slice(0, 2), 16) / 255, parseInt(h.slice(2, 4), 16) / 255, parseInt(h.slice(4, 6), 16) / 255, 1)); };
  try {
    const doc = keep(new oc.TDocStd_Document(str('XmlOcaf')));
    oc.XCAFDoc_ShapeTool.SetAutoNaming(false);
    const main = doc.Main(), tool = oc.XCAFDoc_DocumentTool.ShapeTool(main), ctool = oc.XCAFDoc_DocumentTool.ColorTool(main);
    for (const it of list) {
      const node = tool.NewShape(); tool.SetShape(node, it.shape.wrapped);
      oc.TDataStd_Name.Set(node, str(it.name || 'part'));
      ctool.SetColor(node, rgb(it.color || PART_COLOR), oc.XCAFDoc_ColorType.XCAFDoc_ColorSurf);
      if (it.faces && it.faces.length) {
        const faces = it.shape.faces;
        it.faces.forEach(f => {
          const fc = faces[f.i]; if (!fc) return;
          const sub = tool.AddSubShape(node, fc.wrapped);
          if (sub && !sub.IsNull()) { oc.TDataStd_Name.Set(sub, str(f.name)); ctool.SetColor(sub, rgb(f.color), oc.XCAFDoc_ColorType.XCAFDoc_ColorSurf); }
        });
        faces.forEach(x => { try { x.delete(); } catch (e) { /* freed */ } });
      }
    }
    tool.UpdateAssemblies();
    keep(new oc.STEPCAFControl_Writer());
    oc.Interface_Static.SetCVal('xstep.cascade.unit', 'INCH');
    oc.Interface_Static.SetCVal('write.step.unit', 'INCH');
    const session = keep(new oc.XSControl_WorkSession()), writer = keep(new oc.STEPCAFControl_Writer(session, false));
    writer.SetColorMode(true); writer.SetLayerMode(true); writer.SetNameMode(true);
    oc.Interface_Static.SetIVal('write.surfacecurve.mode', 1);
    oc.Interface_Static.SetIVal('write.precision.mode', 0);
    oc.Interface_Static.SetIVal('write.step.assembly', 2);
    oc.Interface_Static.SetIVal('write.step.schema', 5);
    oc.Interface_Static.SetIVal('write.stepcaf.subshapes.name', 1);   // the faces' names in the file
    const progress = keep(new oc.Message_ProgressRange());
    if (!writer.Perform(doc, 'deepcarve.step', progress)) throw new Error('the STEP file was not written');
    const file = oc.FS.readFile('/deepcarve.step'); oc.FS.unlink('/deepcarve.step');
    return new Blob([file], { type: 'application/STEP' });
  } finally { made.reverse().forEach(x => { try { x.delete(); } catch (e) { /* freed */ } }); }
}

function copyMesh(m) {
  return { key: m.key, look: m.look, rock: !!m.rock, pos: m.pos.slice(), nrm: m.nrm.slice(), uv: m.uv.slice(), idx: m.idx.slice() };
}
