/* DeepCarve exact 3D: the OpenCascade side, shared by the worker (occ-worker.js) and the node self-test (occ-selftest.js).
 *   const core = createCore(R, oc)        R: replicad (setOC already called), oc: the OpenCascade module
 *   core.build(spec, sig)  -> { ok, why, notes, meshes: [{ key, look, pos, nrm, uv, idx }], ms, check, tris, zero }
 *   core.step(items)       -> Uint8Array of a STEP file (inch); items: [{ sig, spec, off: [x, y, z], name }]
 *   core.free()            -> frees every kept solid
 * Solids are kept by their spec's signature (12, the oldest freed first), so a stone that did not change is not built again.
 */
import { normalise, buildSolid, checkSolid } from './occ-stone.js';
import { tessellate } from './occ-mesh.js';

const KEEP = 12;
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
      const res = { ok: !why, why, notes: s.notes, meshes: mesh.meshes, check, tris: mesh.tris, zero: mesh.zero, flipped: !!mesh.flipped, ms: { build: Math.round(tm - t0), mesh: Math.round(now() - tm) } };
      s.result = res;
      return Object.assign({}, res, { meshes: res.meshes.map(copyMesh) });
    } catch (x) {
      kept.delete(sig);
      return { ok: false, why: String((x && x.message) || x), notes: [], meshes: [], ms: { build: Math.round(now() - t0), mesh: 0 } };
    }
  }

  /* one STEP file of the stone's pieces, in inches, Z up (the builder's y up turned to CAD's z up) */
  function step(items) {
    const list = [];
    for (const it of items) {
      const s = solidOf(it.spec, it.sig), F = s.spec.frame, off = it.off || [0, 0, 0];
      let sh = s.shape.clone();
      // the frame: the upright's is a move; the profile's turns x (in from the front) to -z and t (along) to x
      if (F.at[0] === 1) sh = sh.rotate(90, [0, 0, 0], [0, 1, 0]);
      sh = sh.translate([F.o[0] + off[0], F.o[1] + off[1], F.o[2] + off[2]]).rotate(90, [0, 0, 0], [1, 0, 0]);
      list.push({ shape: sh, name: it.name || s.spec.id, color: '#8c8c8c' });
    }
    const blob = R.exportSTEP(list, { unit: 'inch' });
    list.forEach(x => { try { x.shape.delete(); } catch (e) { /* freed */ } });
    return blob;
  }

  function free() { kept.forEach(v => { try { v.shape && v.shape.delete(); } catch (x) { /* freed */ } }); kept.clear(); }

  return { build, step, free, get builds() { return builds; }, get kept() { return kept.size; } };
}

function copyMesh(m) {
  return { key: m.key, look: m.look, pos: m.pos.slice(), nrm: m.nrm.slice(), uv: m.uv.slice(), idx: m.idx.slice() };
}
