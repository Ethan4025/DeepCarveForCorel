/* DeepCarve exact 3D (OpenCascade): the self-test, run under node by tools\check-build.ps1:
 *   node ui\proof3d\occ\occ-selftest.js
 * Loads OpenCascade from the ui vendor copies (the wasm read from disk), builds the builder's own sample stones through
 * the real sb-3d.js path with exact solids swapped in, and checks: every solid closed and valid, every triangle pointing
 * out, no zero-size triangles or slivers, the fillet there, a pocket's depth, the tablet bottom dropped from the export,
 * the face keys of the standard mesh all there, every edge profile and Shape Builder edge type, a polish band's area, the
 * STEP file, and the fallback when OpenCascade does not load. Prints one line per problem and the times; exit code 1 on
 * a problem. The last line is "exact 3D OK" or "exact 3D: N problems".
 */
import { createRequire } from 'node:module';
import { fileURLToPath, pathToFileURL } from 'node:url';
import path from 'node:path';
import vm from 'node:vm';
import fs from 'node:fs';

const require = createRequire(import.meta.url);
const here = path.dirname(fileURLToPath(import.meta.url)), p3 = path.dirname(here), ui = path.dirname(p3);
const bad = [], times = [];
const check = (ok, what) => { if (!ok) bad.push(what); };
const trace = (...a) => { if (process.env.OCC_TRACE) console.log('..', ...a); };
const ms = t => Math.round(performance.now() - t);

// ---- OpenCascade from the vendor folder
let R = null, oc = null, core = null;
{
  const t0 = performance.now();
  try {
    const occ = await import(pathToFileURL(path.join(ui, 'shapebuilder', 'vendor', 'occ', 'replicad_single.js')).href);
    R = await import(pathToFileURL(path.join(ui, 'shapebuilder', 'vendor', 'replicad', 'replicad.js')).href);
    oc = await occ.default({ print() {}, printErr() {} });
    R.setOC(oc);
    const { createCore } = await import('./occ-core.js');
    core = createCore(R, oc);
  } catch (e) { check(false, 'OpenCascade did not load from ui\\shapebuilder\\vendor: ' + ((e && e.message) || e)); }
  const t = ms(t0); times.push('load ' + t + ' ms');
  check(t < 3000 || !core, 'OpenCascade took ' + t + ' ms to load (over 3 s)');
}
const OccSpec = require(path.join(p3, 'occ-spec.js'));
const { checkSolid, normalise, buildSolid } = await import('./occ-stone.js');

if (core) {
  const M = require(path.join(p3, 'p3-mesh.js')), X = require(path.join(p3, 'p3-export.js'));
  const kit = require(path.join(ui, 'shapebuilder', 'sb-nodekit.js'));

  // an OccClient for node: the same core the worker runs, answered at once
  const client = (log) => {
    const cache = new Map();
    return {
      enabled: () => true, note: '', state: 'ready',
      cached: sig => cache.get(sig) || null,
      build(items) {
        const t0 = performance.now();
        items.forEach(it => { trace('build', it.spec.kind, it.sig); const r = core.build(it.spec, it.sig); trace('built', r.ok, r.why || '', JSON.stringify(r.ms)); r.sig = it.sig; cache.set(it.sig, r); log.push({ id: it.spec.id, kind: it.spec.kind, r }); });
        times.push('build ' + items.length + ' part(s) ' + ms(t0) + ' ms (' + items.map(it => it.spec.kind).join(', ') + ')');
        return Promise.resolve([]);
      }
    };
  };
  const tick = () => new Promise(r => setTimeout(r, 0));
  async function builder(setup, label) {
    trace('builder', label || '');
    const K = kit.loadBuilder({ real: true, pictures: true });
    const { C, win } = K, log = [];
    win.OccSpec = OccSpec; win.OccThree = require(path.join(p3, 'occ-three.js')); win.OccClient = client(log);
    setup(C, win);
    for (let i = 0; i < 4; i++) { await tick(); }
    return { C, win, T: K.THREE, log };
  }
  const occMeshes = C => { const o = []; C.T3.group.traverse(m => { if (m.isMesh && m.userData && m.userData.occ) o.push(m); }); return o; };
  const keysOf = C => { const o = new Set(); C.T3.group.traverse(m => { if (m.isMesh && m.userData && m.userData.key) o.add(m.userData.key); }); return o; };

  // ---- 1. the builder's sample: a French-top tablet (round-over front edges, polished top) on a base with a polish margin
  {
    const t0 = performance.now();
    const S = await builder((C, win) => {
      const P = C.newPiece('tablet'); P.top = 'top:french'; P.dims.length = 36; P.dims.height = 24; P.dims.width = 8;
      ['top', 'left', 'right'].forEach(s => { P.edges['main.front~' + s] = { type: 'edge:pencil', size: '0.5', finish: 'polished' }; });
      P.faces['main.top'] = { finish: 'polished', billing: 'granite' };
      C.P = P; C.refresh(true);
      const b = C.newPiece('base'); b.dims.length = 48; b.dims.width = 14; b.dims.height = 8;
      b.faces['main.front'] = { finish: 'polished', billing: 'granite' };
      win.SBPlace.addPiece(C.ROOT, 'base', b); C.refresh(true);
    });
    times.push('sample tablet + base (page path) ' + ms(t0) + ' ms');
    const { C, T, log } = S;
    check(log.length >= 2, 'sample: the parts were not sent to OpenCascade: ' + log.length);
    log.forEach(x => {
      check(x.r.ok, 'sample: ' + x.kind + ' ' + x.id + ' not built: ' + x.r.why);
      if (x.r.check) check(x.r.check.valid && x.r.check.solids === 1 && x.r.check.volume > 0, 'sample: ' + x.kind + ' solid not closed and valid: ' + JSON.stringify(x.r.check));
      check(!x.r.zero, 'sample: ' + x.kind + ' has zero-size triangles: ' + x.r.zero);
    });
    check(!C.T3.occNotes.length, 'sample: notes: ' + C.T3.occNotes.join(' | '));
    const om = occMeshes(C);
    check(om.length >= 6, 'sample: the exact meshes were not swapped in: ' + om.length);
    const keys = keysOf(C);
    check(keys.has('main.e_front~top') && om.some(m => m.userData.key === 'main.e_front~top'), 'sample: the round-over edge of the tablet is not an exact mesh: ' + [...keys].join(' '));
    // the fillet is there: a curved surface (its normals turn through about 90 degrees)
    const fil = om.find(m => m.userData.key === 'main.e_front~top');
    if (fil) {
      const n = fil.geometry.attributes.normal; let lo = 1, hi = -1;
      for (let i = 0; i < n.count; i++) { lo = Math.min(lo, n.getZ(i)); hi = Math.max(hi, n.getZ(i)); }
      check(hi > 0.95 && lo < 0.2, 'sample: the round-over is not round (normal z from ' + lo.toFixed(2) + ' to ' + hi.toFixed(2) + ')');
    }
    // base volume: the stone's own size (no edges cut on the base)
    const bv = log.find(x => x.kind === 'profile');
    if (bv && bv.r.check) check(Math.abs(bv.r.check.volume - 48 * 14 * 8) / (48 * 14 * 8) < 0.005, 'sample: base volume ' + bv.r.check.volume + ' is not 48 x 14 x 8');
    // every face key the builder's faces have (facesSVG) is a mesh of the 3D view
    try {
      const facets = (C.facesSVG(C.LAST.e, C.LAST.parts).facets || []).map(f => f.key || f.id).filter(Boolean);
      const has = k => keys.has(k) || keys.has(k.replace(/^([^.|]+)\.(?!.*\|)/, '$1|main.')) || [...keys].some(x => x.endsWith('|' + k));
      const missing = facets.filter(k => !has(k));
      check(!missing.length, 'sample: face keys of facesSVG with no mesh: ' + missing.join(' '));
    } catch (e) { check(false, 'sample: facesSVG not read: ' + e.message); }
    // the faces point out and the export is one clean mesh a stone, the tablet bottom dropped
    trace('tris', om.map(m => m.userData.key + ':' + m.geometry.index.count / 3).join(' '));
    const root = new T.Group(); root.add(C.T3.group);
    const c = X.collect(root, T), stones = c.parts.filter(p => p.kind === 'stone');
    trace('stats');
    for (const k of [0, 1]) {
      const st = M.statsOfParts(stones.filter(p => p.piece === k));
      check(st.inward === 0 && st.zero === 0 && st.volume > 0, 'sample: piece ' + k + ' has faces pointing in or with no size: ' + JSON.stringify(st));
    }
    trace('finish');
    const sc = X.finish(c.parts, c.textures.map(() => ({ mime: 'image/jpeg', bytes: new Uint8Array([0xff, 0xd8, 0xff]) })));
    check(X.problems(sc.report) === null, 'sample: export problems: ' + X.problems(sc.report));
    sc.report.stones.forEach(s => { check(s.inward === 0 && s.zero === 0 && s.volume > 0, 'sample: export ' + s.name + ' is not clean: ' + JSON.stringify(s)); times.push('export ' + s.name + ': ' + s.tris + ' triangles, ' + s.slivers + ' long thin ones (aspect over 20, none of no size)'); });
    check(sc.report.hidden >= 1, 'sample: the tablet bottom (on the base) was not dropped from the export: ' + sc.report.hidden);
    const tb = sc.meshes.find(m => m.name === 'Tablet');
    if (tb) {
      // no flat triangle is left at the tablet's lowest level (its bottom, lying on the base)
      let ymin = Infinity; for (let i = 1; i < tb.pos.length; i += 3) ymin = Math.min(ymin, tb.pos[i]);
      let flat = 0;
      for (let t = 0; t < tb.idx.length; t += 3) if ([0, 1, 2].every(k => Math.abs(tb.pos[tb.idx[t + k] * 3 + 1] - ymin) < 1e-6)) flat++;
      check(flat === 0, 'sample: the export still has ' + flat + ' triangles on the tablet bottom');
    } else check(false, 'sample: no Tablet mesh in the export');
  }

  // ---- 2. outlines: serpentine and oval tops, a heart and a circle (special outline), each built exact
  for (const [label, set] of [['serpentine', P => { P.top = 'top:serp'; }], ['oval', P => { P.top = 'top:oval'; }],
    ['heart', P => { P.outlineMode = 'special'; P.outline = 'outline:heart'; }], ['circle', P => { P.outlineMode = 'special'; P.outline = 'outline:circle'; }]]) {
    const t0 = performance.now();
    const S = await builder(C => { const P = C.newPiece('tablet'); set(P); ['top', 'left', 'right'].forEach(s => { P.edges['main.front~' + s] = { type: 'edge:bevel', size: '1', finish: 'polished' }; }); C.P = P; C.refresh(true); });
    times.push(label + ' ' + ms(t0) + ' ms');
    check(S.log.length >= 1 && S.log.every(x => x.r.ok && x.r.check && x.r.check.valid), label + ': not built exact: ' + S.log.map(x => x.r.why || JSON.stringify(x.r.check)).join(' | '));
    check(!S.C.T3.occNotes.length && occMeshes(S.C).length > 0, label + ': kept the standard mesh: ' + S.C.T3.occNotes.join(' | '));
  }

  // ---- 3. every Shape Builder edge type (sb-data.js), on the front top edge of a tablet
  {
    const SB = (() => { const ctx = vm.createContext({ window: {} }); ctx.window.window = ctx.window; vm.runInContext(fs.readFileSync(path.join(ui, 'shapebuilder', 'sb-data.js'), 'utf8'), ctx); return ctx.window.SB || ctx.window.SBData || null; })();
    const src = fs.readFileSync(path.join(ui, 'shapebuilder', 'sb-data.js'), 'utf8');
    const types = [...src.matchAll(/\{id:'(edge:[a-z]+)',kind:'edge'[^\n]*/g)].map(m => ({ id: m[1], taper: /taper:true/.test(m[0]) }));
    check(types.length >= 6 || !SB, 'edge types: fewer than 6 read from sb-data.js: ' + types.length);
    for (const ty of types) {
      const t0 = performance.now();
      const S = await builder(C => { const P = C.newPiece('tablet'); P.top = 'top:flat'; P.faces['main.top'] = { finish: 'polished', billing: 'granite' }; P.edges['main.front~top'] = { type: ty.id, size: '', finish: 'polished' }; C.P = P; C.refresh(true); });
      times.push(ty.id + ' ' + ms(t0) + ' ms');
      if (ty.taper) { check(S.C.T3.occNotes.some(n => /diminishing/.test(n)), ty.id + ': a diminishing edge is not noted as kept on the standard mesh: ' + S.C.T3.occNotes.join(' | ')); continue; }
      check(S.log.length && S.log.every(x => x.r.ok), ty.id + ': not built: ' + S.log.map(x => x.r.why).join(' | '));
      check(keysOf(S.C).has('main.e_front~top') && occMeshes(S.C).some(m => m.userData.key === 'main.e_front~top'), ty.id + ': no exact edge face ' + S.C.T3.occNotes.join(' | '));
    }
  }

  // ---- 4. the profile table (OccSpec.PROFILES): each on a 24 x 30 x 6 tablet's front top, left and right edges
  const rect = (edge, both, extra) => {
    const ed = (k, cap) => edge ? Object.assign({ key: 'main.e_' + cap + '~' + k, type: 'test', look: 'polished' }, edge) : null;
    const pc = (tag, p, has) => ({ tag, p, ed: { hi: has ? ed(tag, 'front') : null, lo: has && both ? ed(tag, 'back') : null } });
    return Object.assign({ v: 't', id: 'main', kind: 'upright', T: 6, frame: { ax: [1, 0, 0], ay: [0, 1, 0], at: [0, 0, 1], o: [-12, 0, -3] }, caps: { hi: 'front', lo: 'back' },
      loop: [pc('bottom', [[0, 0], [24, 0]], false), pc('right', [[24, 0], [24, 30]], true), pc('top', [[24, 30], [0, 30]], true), pc('left', [[0, 30], [0, 0]], true)],
      holes: [], looks: {}, keys: { hi: 'main.front', lo: 'main.back', hole: 'main.front~hole', pocket: 'main.front~pocket' } }, extra || {});
  };
  let n = 0;
  for (const [name, pf] of Object.entries(OccSpec.PROFILES)) {
    const s = pf.both ? 2.999 : 1;
    const spec = rect({ op: pf.op, w: s, d: s, nodes: pf.nodes }, !!pf.both);
    trace('profile', name);
    const t0 = performance.now(), r = core.build(spec, 'profile-' + name + (n++));
    times.push('profile ' + name + ' ' + ms(t0) + ' ms');
    check(r.ok && r.check.valid && r.check.solids === 1, 'profile ' + name + ': ' + (r.why || JSON.stringify(r.check)) + ' ' + (r.notes || []).join(' '));
    check(r.meshes.some(m => m.key === 'main.e_front~top'), 'profile ' + name + ': no edge face');
    check(r.check && r.check.volume < 24 * 30 * 6 - 0.5, 'profile ' + name + ': nothing was cut (volume ' + (r.check && r.check.volume) + ')');
  }

  // ---- 5. a polish margin's band: its area is the section's length times the edge's length (top edge only, 24 in)
  {
    const mg = { op: 'sweep', w: 0.0625, d: 2, nodes: [{ x: 1, y: 0 }, { x: 0.03, y: 0 }, { x: 0, y: 0.03 }, { x: 0, y: 1 }] };
    const spec = rect(null); spec.loop[2].ed.hi = Object.assign({ key: 'main.e_front~top', type: 'edge:margin' }, mg);
    const r = core.build(spec, 'band');
    check(r.ok, 'band: not built: ' + r.why);
    const m = r.meshes.find(x => x.key === 'main.e_front~top');
    let a = 0;
    if (m) for (let t = 0; t < m.idx.length; t += 3) {
      const P = i => [m.pos[i * 3], m.pos[i * 3 + 1], m.pos[i * 3 + 2]], A = P(m.idx[t]), B = P(m.idx[t + 1]), Cc = P(m.idx[t + 2]);
      const u = [B[0] - A[0], B[1] - A[1], B[2] - A[2]], v = [Cc[0] - A[0], Cc[1] - A[1], Cc[2] - A[2]];
      a += Math.hypot(u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]) / 2;
    }
    const want = 24 * (0.97 * 0.0625 + Math.hypot(0.03 * 0.0625, 0.03 * 2) + 0.97 * 2);
    check(m && Math.abs(a - want) / want < 0.005, 'band: area ' + a.toFixed(4) + ' sq in, expected ' + want.toFixed(4));
  }

  // ---- 6. a pocket (a recessed panel; the lettering's real cut later): its floor is exactly as deep as asked
  {
    const spec = rect(null, false, { pockets: [{ p: [[6, 10], [18, 10], [18, 20], [6, 20]], depth: 0.25 }] });
    const r = core.build(spec, 'pocket');
    check(r.ok, 'pocket: not built: ' + r.why);
    const m = r.meshes.find(x => x.key === 'main.front~pocket');
    let zmin = 1e9; if (m) for (let i = 2; i < m.pos.length; i += 3) zmin = Math.min(zmin, m.pos[i]);
    check(m && Math.abs((3 - zmin) - 0.25) < 1e-4, 'pocket: the floor is ' + (3 - zmin) + ' in deep, expected 0.25');
    check(r.check && Math.abs((24 * 30 * 6 - r.check.volume) - 12 * 10 * 0.25) < 1e-3, 'pocket: the volume cut is ' + (r.check && (24 * 30 * 6 - r.check.volume)) + ', expected 30');
    // and a cut-out through the stone
    const h = core.build(rect(null, false, { holes: [[[8, 8], [16, 8], [16, 16], [8, 16]]] }), 'hole');
    check(h.ok && h.meshes.some(x => x.key === 'main.front~hole') && Math.abs(h.check.volume - (24 * 30 - 64) * 6) < 1e-3, 'cut-out: ' + (h.why || JSON.stringify(h.check)));
  }

  // ---- 7. STEP: the stones in one file
  {
    const t0 = performance.now();
    const blob = core.step([{ sig: 'profile-roundover1', spec: rect(null), off: [0, 8, 0], name: 'Tablet' }]);
    const txt = await blob.text();
    times.push('STEP ' + ms(t0) + ' ms, ' + Math.round(txt.length / 1024) + ' KB');
    check(txt.startsWith('ISO-10303-21;') && /Tablet/.test(txt), 'STEP: not a STEP file of the tablet: ' + txt.slice(0, 40));
  }
  core.free();
}

// ---- 8. OpenCascade does not load (the worker fails): the stone keeps the standard mesh, with a note
{
  const kit = require(path.join(ui, 'shapebuilder', 'sb-nodekit.js'));
  const K = kit.loadBuilder({ real: true, pictures: true }), { C, win } = K;
  win.OccSpec = OccSpec; win.OccThree = require(path.join(p3, 'occ-three.js'));
  win.Worker = class { constructor() { setTimeout(() => this.onerror && this.onerror({ message: 'test: no worker', preventDefault() {} }), 0); } postMessage() {} terminate() {} };
  win.WebAssembly = {}; win.URL = URL;
  try { Object.defineProperty(win.document, 'baseURI', { value: 'https://deepcarve.local/shapebuilder.html', configurable: true }); } catch (e) { /* kept */ }
  win.performance = performance; win.setTimeout = setTimeout; win.clearTimeout = clearTimeout;
  vm.runInContext(fs.readFileSync(path.join(p3, 'occ-load.js'), 'utf8'), win, { filename: 'occ-load.js' });
  const P = C.newPiece('tablet'); C.P = P; C.refresh(true);
  for (let i = 0; i < 20 && !C.T3.occNotes.length; i++) await new Promise(r => setTimeout(r, 5));
  let occ = 0; C.T3.group.traverse(m => { if (m.isMesh && m.userData.occ) occ++; });
  check(C.T3.occNotes.some(x => /off \(/.test(x) && /standard mesh/.test(x)), 'fallback: no note when OpenCascade does not load: ' + JSON.stringify(C.T3.occNotes));
  check(occ === 0 && C.T3.meshes.length > 0, 'fallback: the standard mesh is not what is shown');
}

times.forEach(t => console.log('exact 3D time: ' + t));
bad.forEach(b => console.log('exact 3D: ' + b));
console.log(bad.length ? 'exact 3D: ' + bad.length + ' problems' : 'exact 3D OK');
if (bad.length) process.exitCode = 1;
