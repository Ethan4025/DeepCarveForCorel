/* DeepCarve exact 3D (OpenCascade): the self-test, run under node by tools\check-build.ps1:
 *   node ui\proof3d\occ\occ-selftest.js
 * Loads OpenCascade from the ui vendor copies (the wasm read from disk), builds the builder's own sample stones through
 * the real sb-3d.js path with exact solids swapped in, and checks: every solid closed and valid, every triangle pointing
 * out, no zero-size triangles or slivers, the fillet there, a pocket's depth, the tablet bottom dropped from the export,
 * the face keys of the standard mesh all there, every edge profile and Shape Builder edge type, a polish band's area, the
 * STEP file, and the fallback when OpenCascade does not load.
 * (review 2026-12-09) Also: every exported stone closed (no open side), a rock pitch stone kept whole on the standard mesh,
 * a finish change not building the solid again, the 3D Proof's hold let go only by its own request, the STEP file
 * leaving out a part that is not exact, and the worker client's limits (a slow load counted as failed, one request at a
 * time, a stopped request asked again, a slow piece kept as failed, OpenCascade stopping). Prints one line per problem and the times; exit code 1 on
 * a problem. The last line is "exact 3D OK" or "exact 3D: N problems".
 * owner, 2026-12-10: also ridge and apex tops (2b): each built on the standard mesh and exact, the volumes and every slope's
 * area the same, the faces keyed as the Engraving pages have them, the export closed, and a STEP file read back.
 * owner, 2026-12-10: also rock pitch and Shell Rock (2c): built exactly (no longer kept on the standard mesh), the volume
 * the polished stone's, the rock pitch faces chipped in the view and closed against their exact neighbours, the band's
 * interior contour a real edge (the band and the panel two faces, the volume unchanged), and in the STEP file each rock
 * pitch face named and coloured at its nominal plane, read back as one solid of the same volume.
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
  // (review 2026-12-09) only the page's own limit (15 s) fails the check: a cold disk or a busy PC is slower than usual
  check(t < 15000 || !core, 'OpenCascade took ' + t + ' ms to load (over 15 s, the page\'s limit)');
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
      builds: 0,
      build(items) {
        this.builds += items.length;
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
  const POL = P => ['top', 'left', 'right', 'bottom', 'front', 'back'].forEach(f => { P.faces['main.' + f] = { finish: 'polished', billing: 'granite' }; });
  // every exported stone is one closed mesh: no open side, no face pointing in, none of no size
  // the open sides of an exported stone that are not the rim of its bottom left out (lying on the stone below): must be none
  const openOffBottom = (sc, name) => {
    const m = sc.meshes.find(x => x.name === name); if (!m) return -1;
    const id = new Map(), key = i => { const k = [0, 1, 2].map(j => Math.round(m.pos[i * 3 + j] * 1e4)).join(','); if (!id.has(k)) id.set(k, id.size); return id.get(k); };
    let ymin = Infinity; for (let i = 1; i < m.pos.length; i += 3) ymin = Math.min(ymin, m.pos[i]);
    const E = new Map(), Y = new Map();
    for (let t = 0; t < m.idx.length; t += 3) for (let k = 0; k < 3; k++) {
      const a = m.idx[t + k], b = m.idx[t + (k + 1) % 3], A = key(a), B = key(b), e = A < B ? A + ':' + B : B + ':' + A;
      E.set(e, (E.get(e) || 0) + 1); Y.set(e, Math.max(Math.abs(m.pos[a * 3 + 1] - ymin), Math.abs(m.pos[b * 3 + 1] - ymin)));
    }
    let n = 0; E.forEach((c, e) => { if (c === 1 && Y.get(e) > 1e-3) n++; });
    return n;
  };
  const exportClosed = (label, C, T) => {
    const root = new T.Group(); root.add(C.T3.group);
    const c = X.collect(root, T), t0 = performance.now();
    const sc = X.finish(c.parts, c.textures.map(() => ({ mime: 'image/jpeg', bytes: new Uint8Array([0xff, 0xd8, 0xff]) })));
    const t = ms(t0);
    sc.report.stones.forEach(s => check(s.inward === 0 && s.zero === 0 && (s.closed === true || openOffBottom(sc, s.name) === 0), label + ': export ' + s.name + ' is not one closed mesh: ' + JSON.stringify(s)));
    // (merge, 2026-12-10) Export 3D's note for a stone that is not quite closed (P3Export.gaps, borders branch) is not said of
    // a stone built exactly (crowns, rock pitch, bands: exact3d branch)
    check(X.gaps(sc.report) === '', label + ': Export 3D says: ' + X.gaps(sc.report));
    check(t < 20000, label + ': the export took ' + t + ' ms');
    return { sc, t };
  };
  /* owner, 2026-12-10 (review): a model's parts are stones of their own in the export (as a die on a base is): each is sound
     (no side shared by three faces, none pointing in, none of no size), and with the faces where parts touch kept (they are
     left out of the AR file) each part is one closed solid */
  const exportParts = (label, S0) => {
    const { C, T, win } = S0, root = new T.Group(); root.add(C.T3.group);
    const c = X.collect(root, T), t0 = performance.now();
    const sc = X.finish(c.parts, c.textures.map(() => ({ mime: 'image/jpeg', bytes: new Uint8Array([0xff, 0xd8, 0xff]) })));
    const by = new Map(); c.parts.filter(p => p.kind === 'stone').forEach(p => { const k = p.piece == null ? 'auto' : p.piece; if (!by.has(k)) by.set(k, { name: p.pieceName, parts: [] }); by.get(k).parts.push({ pos: p.pos, nrm: p.nrm, uv: null, idx: p.idx, mat: 0, rock: p.rock, smooth: p.smooth, exact: p.exact }); });
    const kept = win.P3Mesh.clean([...by.values()], { keepHidden: true }).map(M => win.P3Mesh.stats(M)), n = C.LAST.parts.length, t = ms(t0);
    check(sc.report.stones.length === n && kept.length === n, label + ': ' + sc.report.stones.length + ' stones exported for its ' + n + ' parts');
    sc.report.stones.forEach(s => check(s.inward === 0 && s.zero === 0 && s.nonManifold === 0, label + ': export ' + s.name + ' is not sound: ' + JSON.stringify(s)));
    check(X.gaps(sc.report) === '', label + ': Export 3D says: ' + X.gaps(sc.report));
    kept.forEach(s => check(s.closed === true && s.open === 0 && s.nonManifold === 0 && s.inward === 0 && s.zero === 0, label + ': a part is not one closed solid: ' + JSON.stringify(s)));
    check(t < 20000, label + ': the export took ' + t + ' ms');
  };
  const occMeshes = C => { const o = []; C.T3.group.traverse(m => { if (m.isMesh && m.userData && m.userData.occ) o.push(m); }); return o; };
  const keysOf = C => { const o = new Set(); C.T3.group.traverse(m => { if (m.isMesh && m.userData && m.userData.key) o.add(m.userData.key); }); return o; };

  // ---- 0. owner, 2026-12-10: the edge, border and model builder: a scalloped tablet and a base with the Bevel Front, all
  //         polished so they are built exactly (Shell Rock is a band on the face now, not an outline: its own case below)
  for (const [label, make] of [
    ['scalloped tablet', C => { const P = C.newPiece('tablet'); P.top = 'top:serp'; P.border = { type: 'border:scallop', where: 'all', pitch: '', depth: '', margin: 0 }; return P; }],
    ['bevel front base', C => { const P = C.newPiece('base'); P.edges['main.front~top'] = { type: 'edge:bevelfront', size: '', finish: 'polished' }; return P; }]
  ]) {
    const S0 = await builder(C => { const P = make(C); POL(P); C.P = P; C.refresh(true); }, label);
    check(S0.log.length >= 1, label + ': not sent to OpenCascade');
    S0.log.forEach(x => {
      check(x.r.ok, label + ': not built: ' + x.r.why);
      if (x.r.check) check(x.r.check.valid && x.r.check.solids === 1 && x.r.check.volume > 0, label + ': the solid is not closed and valid: ' + JSON.stringify(x.r.check));
    });
    check(!S0.C.T3.occNotes.length, label + ': notes: ' + S0.C.T3.occNotes.join(' | '));
    if (label === 'bevel front base') check(occMeshes(S0.C).some(m => m.userData.key === 'main.e_front~top'), label + ': the bevel is not an exact face');
  }
  // owner, 2026-12-10: the model builder. A columbarium is one exact solid per part (base, walls, shelves, dividers, doors,
  // cap), each closed and valid; a bevelled cap's bevels and a serp cap (an upright part shaped by a top) are built too
  for (const [label, st] of [['columbarium 2 x 1, bevelled cap', { nx: 2, ny: 1, cap: 'bevel' }], ['columbarium 1 x 1, serp cap, double doors', { nx: 1, ny: 1, cap: 'serp', doors: 'double' }]]) {
    const S0 = await builder(C => { const P = C.newPiece('columbarium'); Object.assign(P.model.params, st); C.P = P; C.refresh(true); }, label);
    const n = S0.C.LAST.parts.length;
    check(n > 8 && S0.log.length === n, label + ': ' + S0.log.length + ' of its ' + n + ' parts sent to OpenCascade');
    S0.log.forEach(x => {
      check(x.r.ok, label + ': ' + x.id + ' not built: ' + x.r.why);
      if (x.r.check) check(x.r.check.valid && x.r.check.solids === 1 && x.r.check.volume > 0, label + ': ' + x.id + ' is not closed and valid: ' + JSON.stringify(x.r.check));
    });
    check(!S0.C.T3.occNotes.length, label + ': notes: ' + S0.C.T3.occNotes.join(' | '));
    if (st.cap === 'bevel') check(occMeshes(S0.C).some(m => m.userData.key === 'cap.e_front~top'), label + ': the cap\'s bevel is not an exact face');
    exportParts(label, S0);
  }
  // owner, 2026-12-10: the bench units are models too: one exact solid per part (seat, legs, back, pedestals, the walls,
  // floor and niche doors of an urn compartment), each closed and valid; a seat edge is an exact face
  for (const [label, type, st] of [['bench on two legs, bevelled seat', 'model:bench', { edge: 'bevel' }], ['bench with a back on its own legs', 'model:benchback', { backOn: 'legs' }],
    ['cremation bench, doors on the end', 'model:benchcrem', { door: 'end' }], ['bench with the seat between end pedestals', 'model:benchped', { seatAt: 'between', pedH: 24, drop: 6 }]]) {
    const S0 = await builder(C => { const P = C.newPiece('bench'); P.model = { type, params: st }; C.P = P; C.refresh(true); }, label);
    const n = S0.C.LAST.parts.length;
    check(n >= 3 && S0.log.length === n, label + ': ' + S0.log.length + ' of its ' + n + ' parts sent to OpenCascade');
    S0.log.forEach(x => {
      check(x.r.ok, label + ': ' + x.id + ' not built: ' + x.r.why);
      if (x.r.check) check(x.r.check.valid && x.r.check.solids === 1 && x.r.check.volume > 0, label + ': ' + x.id + ' is not closed and valid: ' + JSON.stringify(x.r.check));
    });
    check(!S0.C.T3.occNotes.length, label + ': notes: ' + S0.C.T3.occNotes.join(' | '));
    if (st.edge === 'bevel') check(occMeshes(S0.C).some(m => m.userData.key === 'seat.e_front~top'), label + ': the seat\'s bevel is not an exact face');
    exportParts(label, S0);
  }
  // owner, 2026-12-10: a scalloped border is "a row of scallops with a bevelled margin". The margin is not cut in the exact
  // solid yet (OccSpec.partSpec): the part is not sent to OpenCascade for the view, keeps the standard mesh (where the
  // margin is built) with a note that says so, nothing throws, and Save STEP still has its solid. Its export is closed.
  for (const [where, faces] of [['top', 'front'], ['all', 'both']]) {
    const label = 'scalloped tablet with its margin (' + where + ', ' + faces + ')';
    const S0 = await builder(C => { const P = C.newPiece('tablet'); P.top = 'top:serp'; P.border = { type: 'border:scallop', where, pitch: '', depth: '', faces }; POL(P); C.P = P; C.refresh(true); }, label);
    const ks = keysOf(S0.C), notes = S0.C.T3.occNotes, it = S0.C.T3.occItems[0];
    check(S0.log.length === 0 && !occMeshes(S0.C).length, label + ': sent to OpenCascade for the view, or shown with exact faces');
    check(notes.length === 1 && /margin is not built exactly yet/.test(notes[0]) && /shown with the standard mesh/.test(notes[0]), label + ': the note is not the margin one: ' + notes.join(' | '));
    check(ks.has('main.b_front') && ks.has('main.front') && ks.has('main.b_back') === (faces === 'both'), label + ': the margin is not drawn on the right faces: ' + [...ks].join());
    check(S0.C.T3.occItems.length === 1 && !!it && !!it.spec && it.spec.looks['main.b_front'] === 'polished' && !it.spec.loop.some(pc => pc.ed && ((pc.ed.hi && /b_/.test(pc.ed.hi.key)) || (pc.ed.lo && /b_/.test(pc.ed.lo.key)))), label + ': Save STEP has no solid for it, or the margin is in it as an edge');
    if (it && it.spec) { const r = core.build(it.spec, 'margin step'); check(r.ok && r.check && r.check.valid && r.check.solids === 1, label + ': the STEP solid does not build: ' + (r.why || JSON.stringify(r.check))); }
    exportClosed(label, S0.C, S0.T);
  }
  // owner, 2026-12-10: an edge that runs part of its side is not cut in the exact solid yet: as the margin, the view keeps
  // the standard mesh (where the edge is built only where it runs) with a note, Save STEP has the solid without it, and
  // the export is closed
  {
    const label = 'a 1" Round-Over on the top from 6" to 24"';
    const S0 = await builder(C => { const P = C.newPiece('tablet'); P.top = 'top:flat'; P.edges = { 'main.front~top': { type: 'edge:round', size: '1', finish: 'polished', run: { from: 6, to: 24, out: 0 } } }; POL(P); C.P = P; C.refresh(true); }, label);
    const notes = S0.C.T3.occNotes, it = S0.C.T3.occItems[0];
    check(S0.log.length === 0 && !occMeshes(S0.C).length, label + ': sent to OpenCascade for the view, or shown with exact faces');
    check(notes.length === 1 && /runs part of its side is not built exactly yet/.test(notes[0]) && /shown with the standard mesh/.test(notes[0]), label + ': the note is not the part run one: ' + notes.join(' | '));
    check(keysOf(S0.C).has('main.e_front~top'), label + ': the edge is not drawn');
    check(!!it && !!it.spec && it.spec.looks['main.e_front~top'] === 'polished' && !it.spec.loop.some(pc => pc.ed && ((pc.ed.hi && /e_/.test(pc.ed.hi.key)) || (pc.ed.lo && /e_/.test(pc.ed.lo.key)))), label + ': Save STEP has no solid for it, or the edge is in it whole');
    if (it && it.spec) { const r = core.build(it.spec, 'part run step'); check(r.ok && r.check && r.check.valid && r.check.solids === 1, label + ': the STEP solid does not build: ' + (r.why || JSON.stringify(r.check))); }
    exportClosed(label, S0.C, S0.T);
  }
  // owner, 2026-12-10: a profile with a finish per segment is built exactly, each segment's face under its own key
  // ('<edge key>#n' for one in another finish) in its own finish
  {
    const label = 'a 2" Ogee on the top, its second segment steeled';
    const S0 = await builder(C => { const P = C.newPiece('tablet'); P.top = 'top:flat'; P.edges = { 'main.front~top': { type: 'edge:ogee', size: '2', finish: 'polished', segs: { 2: 'steeled' } } }; POL(P); C.P = P; C.refresh(true); }, label);
    S0.log.forEach(x => check(x.r.ok, label + ': not built: ' + x.r.why));
    const om = occMeshes(S0.C), seg = om.filter(m => m.userData.key === 'main.e_front~top#2'), own = om.filter(m => m.userData.key === 'main.e_front~top');
    check(S0.log.length >= 1 && !S0.C.T3.occNotes.length, label + ': not built exactly: ' + S0.C.T3.occNotes.join(' | '));
    check(seg.length > 0 && own.length > 0 && seg.every(m => m.userData.look === 'steeled') && own.every(m => m.userData.look === 'polished'), label + ': the segments are not their own exact faces: ' + om.map(m => m.userData.key + '/' + m.userData.look).join());
    exportClosed(label, S0.C, S0.T);
  }
  // (merge, 2026-12-10) where the borders branch (scalloped margin, part runs, a finish per segment) meets the exact3d
  // branch (crowns, rock pitch, bands built exactly) and the model branch (parts of a model built exactly). A margin or a
  // part run still keeps the standard mesh with its own note (one note, not the rock pitch one, which is gone), and Save
  // STEP's solid for it builds with the crown, the rock pitch faces or the band in it; a model's parts in rock pitch or
  // with a segment in another finish are built exactly with no note; none is said to be not quite closed on export.
  {
    const run = (k, from, to) => ({ type: 'edge:bevel', size: '1', finish: 'polished', run: { from, to, out: 0 } });
    for (const [label, set, note, want] of [
      ['scalloped margin, rock pitch sides', P => { P.top = 'top:serp'; P.border = { type: 'border:scallop', where: 'all', pitch: '', depth: '' }; }, /margin is not built exactly yet/, sp => !!sp.rock],
      ['scalloped margin under a Ridge top (on the sides)', P => { P.top = 'top:ridge'; P.rise = 4; P.border = { type: 'border:scallop', where: 'all', pitch: '', depth: '' }; POL(P); }, /margin is not built exactly yet/, sp => !!(sp.crowns && sp.crowns.length)],
      ['Apex top, a part run on the left side', P => { P.top = 'top:apex'; P.rise = 4; P.edges = { 'main.front~left': run('left', 2, 12) }; POL(P); }, /runs part of its side is not built exactly yet/, sp => !!(sp.crowns && sp.crowns.length)],
      ['Shell Rock along the top, a part run on the left side', P => { P.border = { type: 'border:shell', where: 'top', pitch: '', depth: '', band: '', faces: 'front' }; P.edges = { 'main.front~left': run('left', 2, 12) }; POL(P); }, /runs part of its side is not built exactly yet/, sp => !!(sp.bands && sp.bands.length && sp.rock)]
    ]) {
      const S0 = await builder(C => { const P = C.newPiece('tablet'); set(P); C.P = P; C.refresh(true); }, label);
      const notes = S0.C.T3.occNotes, it = S0.C.T3.occItems[0];
      check(S0.log.length === 0 && !occMeshes(S0.C).length, label + ': sent to OpenCascade for the view, or shown with exact faces');
      check(notes.length === 1 && note.test(notes[0]) && !/rock pitch faces/.test(notes[0]), label + ': the notes are: ' + notes.join(' | '));
      check(!!it && !!it.spec && want(it.spec), label + ': Save STEP\'s spec lacks the crown, rock pitch or band: ' + (it && it.spec && Object.keys(it.spec).join()));
      if (it && it.spec) { const r = core.build(it.spec, 'merge ' + label); check(r.ok && r.check && r.check.valid && r.check.solids === 1, label + ': the STEP solid does not build: ' + (r.why || JSON.stringify(r.check))); }
      exportClosed(label, S0.C, S0.T);
    }
    for (const [label, type, set, k] of [
      ['columbarium, rock pitch walls, a flat cap with a 2" Ogee on its front, its second segment steeled', 'columbarium', P => { Object.assign(P.model.params, { nx: 1, ny: 1, cap: 'flat' }); P.faces['lwall.left'] = { finish: 'rock', billing: 'finishing' }; P.faces['rwall.right'] = { finish: 'rock', billing: 'finishing' }; P.edges = { 'cap.front~top': { type: 'edge:ogee', size: '2', finish: 'polished', segs: { 2: 'steeled' } } }; }, 'cap.e_front~top#2'],
      ['bench on two legs, a 2" Ogee on the seat, its second segment steeled', 'bench', P => { P.model = { type: 'model:bench', params: {} }; P.edges = { 'seat.front~top': { type: 'edge:ogee', size: '2', finish: 'polished', segs: { 2: 'steeled' } } }; }, 'seat.e_front~top#2']
    ]) {
      const S0 = await builder(C => { const P = C.newPiece(type); set(P); C.P = P; C.refresh(true); }, label);
      const n = S0.C.LAST.parts.length;
      check(S0.log.length === n && !S0.C.T3.occNotes.length, label + ': ' + S0.log.length + ' of its ' + n + ' parts built exactly; notes: ' + S0.C.T3.occNotes.join(' | '));
      S0.log.forEach(x => check(x.r.ok && x.r.check && x.r.check.valid && x.r.check.solids === 1, label + ': ' + x.id + ' not built: ' + (x.r.why || JSON.stringify(x.r.check))));
      const om = occMeshes(S0.C);
      check(om.some(m => m.userData.key === k && m.userData.look === 'steeled'), label + ': the segment is not an exact face in its finish: ' + om.map(m => m.userData.key).filter(x => /e_/.test(x)).join());
      if (type === 'columbarium') check(S0.log.some(x => x.id === 'lwall' && x.r.meshes && x.r.meshes.some(m => m.key === 'lwall.left' && m.rock)) && om.some(m => m.userData.key === 'lwall.left' && m.userData.look === 'rock'), label + ': the rock pitch wall is not drawn chipped on the exact face');
      exportParts(label, S0);
    }
  }
  // owner, 2026-12-10: "Shell rock is where the rock pitch comes onto the face of the granite by x amount, it would be an
  // interior contour of the shape that would be rock pitch". A shell rock tablet is built exactly now: see 2c.

  // ---- 1. the builder's sample: a French-top tablet (round-over front edges, polished top) on a base with a polish margin
  {
    const t0 = performance.now();
    const S = await builder((C, win) => {
      const P = C.newPiece('tablet'); P.top = 'top:french'; P.dims.length = 36; P.dims.height = 24; P.dims.width = 8;
      ['top', 'left', 'right'].forEach(s => { P.edges['main.front~' + s] = { type: 'edge:pencil', size: '0.5', finish: 'polished' }; });
      POL(P);
      C.P = P; C.refresh(true);
      const b = C.newPiece('base'); b.dims.length = 48; b.dims.width = 14; b.dims.height = 8;
      POL(b);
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
    sc.report.stones.forEach(s => { check(s.inward === 0 && s.zero === 0 && s.volume > 0 && (s.closed === true || openOffBottom(sc, s.name) === 0), 'sample: export ' + s.name + ' is not clean and closed (open off the bottom: ' + openOffBottom(sc, s.name) + '): ' + JSON.stringify(s)); times.push('export ' + s.name + ': ' + s.tris + ' triangles, ' + s.slivers + ' long thin ones (aspect over 20, none of no size)'); });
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
    const S = await builder(C => { const P = C.newPiece('tablet'); set(P); POL(P); ['top', 'left', 'right'].forEach(s => { P.edges['main.front~' + s] = { type: 'edge:bevel', size: '1', finish: 'polished' }; }); C.P = P; C.refresh(true); });
    times.push(label + ' ' + ms(t0) + ' ms');
    { const e = exportClosed(label, S.C, S.T); times.push(label + ' export ' + e.t + ' ms'); }
    check(S.log.length >= 1 && S.log.every(x => x.r.ok && x.r.check && x.r.check.valid), label + ': not built exact: ' + S.log.map(x => x.r.why || JSON.stringify(x.r.check)).join(' | '));
    check(!S.C.T3.occNotes.length && occMeshes(S.C).length > 0, label + ': kept the standard mesh: ' + S.C.T3.occNotes.join(' | '));
  }

  // ---- 2b. owner, 2026-12-10: ridge and apex tops (crowns) built exactly (occ-crown.js). Each stone is built twice through
  //          the page path, on the standard mesh and exact: the exact solid is closed and valid, its volume is the standard
  //          mesh's, every slope (main.t_front ...) comes out as an exact face of the same area (so the Engraving pages,
  //          laid out from the same points, land on it), every face key of the builder's faces has a mesh, and the
  //          export is one closed mesh. Then a STEP file of a crown read back is one solid of the same volume.
  {
    const N2 = (x, y, hi, ho) => ({ x, y, s: false, hi: hi ? { dx: hi[0], dy: hi[1] } : null, ho: ho ? { dx: ho[0], dy: ho[1] } : null });
    const TRI = [N2(0, 0), N2(0.5, 1), N2(1, 0)], RIDGE = [N2(0, 0), N2(0.2, 1), N2(0.8, 1), N2(1, 0)];
    const mk = (id, nodes, side) => Object.assign({ id, kind: 'top', name: id, crown: true, nodes }, side ? { side } : {});
    const pol = () => { const o = {}; ['top', 'left', 'right', 'bottom', 'front', 'back'].forEach(f => { o['main.' + f] = { finish: 'polished', billing: 'granite' }; }); return o; };
    const job = (t, extra) => C => C.loadAsset({ itemType: 'tablet', piece: Object.assign({ top: t.id, rise: 4, dims: { length: 36, width: 8, height: 24 }, faces: pol() }, extra || {}), types: [t] });
    const std = (top, more) => C => { const P = C.newPiece('tablet'); P.top = top; POL(P); if (more) more(P); C.P = P; C.refresh(true); };
    const edge = (P, k, type, size) => { P.edges['main.' + k] = { type, size, finish: 'polished' }; };
    const notch = [{ uid: 'a1', def: 'notch', variant: 'center', finish: 'steeled', qty: 1, face: null, dx: 0, dy: 0 }];
    // the area of each face key, and the volume of the stones, of what the 3D view shows
    const areas = C => {
      const a = {}; C.T3.group.traverse(m => {
        if (!m.isMesh || !m.userData || !m.userData.key) return;
        const p = m.geometry.attributes.position, ix = m.geometry.index, n = ix ? ix.count : p.count, I = k => ix ? ix.getX(k) : k; let s = 0;
        for (let t = 0; t < n; t += 3) {
          const A = [p.getX(I(t)), p.getY(I(t)), p.getZ(I(t))], B = [p.getX(I(t + 1)), p.getY(I(t + 1)), p.getZ(I(t + 1))], D = [p.getX(I(t + 2)), p.getY(I(t + 2)), p.getZ(I(t + 2))];
          const u = [B[0] - A[0], B[1] - A[1], B[2] - A[2]], v = [D[0] - A[0], D[1] - A[1], D[2] - A[2]];
          s += Math.hypot(u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]) / 2;
        }
        a[m.userData.key] = (a[m.userData.key] || 0) + s;
      });
      return a;
    };
    const volumeOf = (C, T) => { const root = new T.Group(); root.add(C.T3.group); const c = X.collect(root, T), v = M.statsOfParts(c.parts.filter(p => p.kind === 'stone')).volume; C.T3.scene.add(C.T3.group); return v; };
    async function standard(setup) {
      const K = kit.loadBuilder({ real: true, pictures: true }), { C } = K;
      setup(C); for (let i = 0; i < 4; i++) await tick();
      return { a: areas(C), v: volumeOf(C, K.THREE) };
    }
    const cases = [
      ['ridge top', std('top:ridge'), ['t_front', 't_back', 't_left', 't_right']],
      ['apex top', std('top:apex'), ['t_front', 't_back', 't_left', 't_right']],
      ['ridge top, bevel on the front top', std('top:ridge', P => edge(P, 'front~top', 'edge:bevel', '1')), ['t_front', 't_back', 't_left', 't_right', 'e_front~top']],
      ['ridge top, 2" bevel on a side arris', std('top:ridge', P => edge(P, 'front~left', 'edge:bevel', '2')), ['t_front', 't_back', 't_left', 't_right', 'e_front~left']],
      ['ridge top, round-overs on the front', std('top:ridge', P => ['top', 'left', 'right'].forEach(k => edge(P, 'front~' + k, 'edge:pencil', '0.5'))), ['t_front', 'e_front~top', 'e_front~left']],
      ['apex top, OG front and cove back', std('top:apex', P => { edge(P, 'front~top', 'edge:og', '1'); edge(P, 'back~top', 'edge:cove', '1'); }), ['t_front', 't_back', 'e_front~top', 'e_back~top']],
      ['ridge top, rounded and check corners', std('top:ridge', P => { Object.assign(P.corners.tl, { type: 'corner:round', r: 3 }); Object.assign(P.corners.tr, { type: 'corner:check', w: 2, d: 2 }); }), ['t_front', 't_left', 't_right']],
      ['notched ridge top', std('top:ridge', P => { P.additions = notch; }), ['t_front', 't_back', 't_left', 't_right'], 2],
      ['flat-topped ridge', job(mk('job:oc-flat', RIDGE, [N2(0, 0), N2(0.25, 1), N2(0.75, 1), N2(1, 0)])), ['t_front', 't_back', 't_left', 't_right', 't_flat']],
      ['rounded side profile', job(mk('job:oc-round', RIDGE, [N2(0, 0, null, [0, 0.55]), N2(0.5, 1, [-0.28, 0], [0.28, 0]), N2(1, 0, [0, 0.55], null)])), ['t_front', 't_back', 't_left', 't_right']],
      ['off-centre ridge', job(mk('job:oc-offr', [N2(0, 0), N2(0.1, 1), N2(0.4, 1), N2(1, 0)])), ['t_front', 't_back', 't_left', 't_right']],
      ['off-centre apex (side)', job(mk('job:oc-offa', TRI, [N2(0, 0), N2(0.25, 1), N2(1, 0)])), ['t_front', 't_back', 't_left', 't_right']],
      ['apex, side to half rise', job(mk('job:oc-half', TRI, [N2(0, 0), N2(0.5, 0.5), N2(1, 0)])), ['t_front', 't_back', 't_left', 't_right']],
      ['curved front line', job(mk('job:oc-curve', [N2(0, 0, null, [0.2, 0.6]), N2(0.5, 1, [-0.2, 0], [0.2, 0]), N2(1, 0, [-0.2, 0.6], null)])), ['t_front', 't_back', 't_left', 't_right']],
      ['gable (an upright end)', job(mk('job:oc-gable', [N2(0, 0.5), N2(0.3, 1), N2(1, 1)])), ['t_front', 't_back', 't_left', 't_right']],
      ['side over the shoulder', job(mk('job:oc-over', RIDGE, [N2(0, 0.5), N2(0.5, 1), N2(1, 0.25)])), ['t_front', 't_back']],
      ['side with a level step', job(mk('job:oc-step', RIDGE, [N2(0, 0), N2(0.2, 0.5), N2(0.4, 0.5), N2(0.5, 1), N2(1, 0)])), ['t_front', 't_back']],
      // owner, 2026-12-10 (review): the faces named as the builder names them (a whole run of the front line by its net
      // climb), and the shoulder where a line runs along it named for the builder's face there, never main.top
      ['pediment (level shoulders)', job(mk('job:oc-ped', [N2(0, 0), N2(0.3, 0), N2(0.5, 1), N2(0.7, 0), N2(1, 0)])), ['t_front', 't_back', 't_left', 't_right']],
      ['double peak (a valley)', job(mk('job:oc-dbl', [N2(0, 0), N2(0.25, 1), N2(0.5, 0.3), N2(0.75, 1), N2(1, 0)])), ['t_front', 't_back', 't_left', 't_right']],
      ['two humps down to the shoulder', job(mk('job:oc-hump', [N2(0, 0), N2(0.2, 1), N2(0.4, 0), N2(0.6, 0), N2(0.8, 1), N2(1, 0)])), ['t_front', 't_back', 't_left', 't_right']],
      ['a narrow front peak', job(mk('job:oc-tiny', [N2(0, 0), N2(0.49, 0), N2(0.5, 1), N2(0.51, 0), N2(1, 0)])), ['t_front', 't_back', 't_left', 't_right']],
      ['side along the shoulder', job(mk('job:oc-sshd', TRI, [N2(0, 0), N2(0.2, 0), N2(0.5, 1), N2(1, 0)])), ['t_front', 't_back', 't_left', 't_right']]
    ];
    const crownSpecs = {};
    for (const [label, setup, want, parts] of cases) {
      const t0 = performance.now();
      const s = await standard(setup), S = await builder(setup, label);
      const t = ms(t0);
      check(S.log.length === 1, label + ': not sent to OpenCascade once: ' + S.log.length + ' ' + S.C.T3.occNotes.join(' | '));
      const x = S.log[0]; if (!x) continue;
      times.push(label + ' ' + t + ' ms (exact build ' + (x.r.ms ? x.r.ms.build + ' + mesh ' + x.r.ms.mesh : '?') + ' ms)');
      const sp = S.C.T3.occItems[0] && S.C.T3.occItems[0].spec;
      check(sp && sp.crowns && sp.crowns.length === (parts || 1), label + ': the spec has ' + (sp && sp.crowns ? sp.crowns.length : 0) + ' crowns, expected ' + (parts || 1));
      if (sp) crownSpecs[label] = { spec: sp, sig: S.C.T3.occItems[0].sig, v: x.r.check && x.r.check.volume };
      check(x.r.ok && x.r.check && x.r.check.valid && x.r.check.solids === 1 && !(x.r.notes || []).length, label + ': not built exact: ' + (x.r.why || JSON.stringify(x.r.check)) + ' ' + (x.r.notes || []).join(' '));
      check(!S.C.T3.occNotes.length, label + ': notes: ' + S.C.T3.occNotes.join(' | '));
      check(x.r.check && Math.abs(x.r.check.volume - s.v) / s.v < 0.005, label + ': the exact volume ' + (x.r.check && x.r.check.volume.toFixed(3)) + ' is not the standard mesh\'s ' + s.v.toFixed(3));
      const om = new Set(occMeshes(S.C).map(m => m.userData.key)), a = areas(S.C);
      want.forEach(k => check(om.has('main.' + k), label + ': main.' + k + ' is not an exact face: ' + [...om].join(' ')));
      // each face of the top has the standard mesh's area: the same slope under the same key
      Object.keys(s.a).filter(k => /\.t_/.test(k)).forEach(k => check(Math.abs((a[k] || 0) - s.a[k]) <= 0.005 * s.a[k] + 1e-6, label + ': ' + k + ' is ' + (a[k] || 0).toFixed(3) + ' sq in exact, ' + s.a[k].toFixed(3) + ' on the standard mesh'));
      Object.keys(a).filter(k => /\.t_/.test(k)).forEach(k => check(s.a[k] > 0, label + ': ' + k + ' is a face the standard mesh does not have'));
      check(!om.has('main.top'), label + ': the top under the crown came out as a face of its own');
      try {
        const facets = (S.C.facesSVG(S.C.LAST.e, S.C.LAST.parts).facets || []).map(f => f.key || f.id).filter(Boolean), ks = keysOf(S.C);
        const miss = facets.filter(k => !ks.has(k));
        check(!miss.length && facets.some(k => /\.t_front$/.test(k)), label + ': face keys of facesSVG with no mesh: ' + miss.join(' '));
      } catch (e) { check(false, label + ': facesSVG not read: ' + e.message); }
      exportClosed(label, S.C, S.T);
    }
    // still refused, with the reason: a crown with wings (a crown with a rock pitch top, the builder's default, is built: 2c)
    {
      const S = await builder(std('top:ridge', P => { P.wings.on = true; }), 'ridge with wings');
      check(S.log.length === 0 && S.C.T3.occNotes.some(n => /wings are not built exactly/.test(n)), 'ridge with wings: not refused with its reason: ' + S.C.T3.occNotes.join(' | '));
    }
    // owner, 2026-12-10 (review): both lines along the shoulder (one face of the stone's top under a slope of each, which
    // cannot be named as the builder names it) is refused with its reason, before OpenCascade is asked
    {
      const S = await builder(job(mk('job:oc-both', [N2(0, 0), N2(0.3, 0), N2(0.5, 1), N2(1, 0)], [N2(0, 0), N2(0.2, 0), N2(0.5, 1), N2(1, 0)])), 'both lines along the shoulder');
      check(S.log.length === 0 && S.C.T3.occNotes.some(n => /both run along the shoulder/.test(n)) && !S.C.T3.occItems.length, 'both lines along the shoulder: not refused with its reason: ' + S.C.T3.occNotes.join(' | '));
    }
    // owner, 2026-12-10 (review): a top drawn with more points than the exact view builds in time is not built, quickly, with
    // its note (the standard mesh), and left out of STEP; one just under the limit is built
    {
      const many = n => { const a = []; for (let i = 0; i < n; i++) { const x = i / (n - 1); a.push(N2(x, Math.sin(Math.PI * x) * (0.85 + 0.15 * Math.cos(9 * Math.PI * x)), [-0.3 / n, 0], [0.3 / n, 0])); } a[0].y = 0; a[n - 1].y = 0; return a; };
      const S = await builder(job(mk('job:oc-many', many(60))), 'a top of 60 curved nodes'), x = S.log[0];
      check(x && !x.r.ok && /more than the 600/.test(x.r.why || '') && x.r.ms.build < 2000, 'a top of 60 curved nodes: not refused in time: ' + (x && (x.r.why + ' ' + JSON.stringify(x.r.ms))));
      check(S.C.T3.occNotes.some(n => /more than the 600/.test(n) && /standard mesh/.test(n)) && !occMeshes(S.C).length, 'a top of 60 curved nodes: no note, or exact meshes shown: ' + S.C.T3.occNotes.join(' | '));
      const it = S.C.T3.occItems[0];
      if (it) { const st = core.step([{ sig: it.sig, spec: it.spec, name: 'Many' }, { sig: 'many-ok', spec: crownSpecs['ridge top'].spec, name: 'Ridge' }]); check(st.skipped.length === 1 && st.skipped[0] === 'Many', 'a top of 60 curved nodes: not left out of STEP: ' + JSON.stringify(st.skipped)); }
      const S2 = await builder(job(mk('job:oc-some', many(26))), 'a top of 26 curved nodes'), y = S2.log[0];
      check(y && y.r.ok && !S2.C.T3.occNotes.length, 'a top of 26 curved nodes: not built exactly: ' + (y && y.r.why) + ' ' + S2.C.T3.occNotes.join(' | '));
      if (y) times.push('a top of 26 curved nodes: exact build ' + y.r.ms.build + ' + mesh ' + y.r.ms.mesh + ' ms');
    }
    // a crown the worker cannot build (its side line does not rise) is refused with a precise note, and left out of STEP
    {
      const ok = crownSpecs['ridge top'];
      if (ok) {
        const flat = JSON.parse(JSON.stringify(ok.spec)); flat.crowns[0].side = flat.crowns[0].side.map(q => [q[0], 0]);
        const r = core.build(flat, 'crown-flat');
        check(!r.ok && /ridge or apex top was not built/.test(r.why || ''), 'a crown that cannot be built: not refused with a note: ' + r.why);
        const st = core.step([{ sig: ok.sig, spec: ok.spec, name: 'Ridge' }, { sig: 'crown-flat', spec: flat, name: 'Flat' }]);
        check(st.skipped.length === 1 && st.skipped[0] === 'Flat', 'a crown that cannot be built: not left out of STEP: ' + JSON.stringify(st.skipped));
      }
    }
    // STEP: a crown written and read back is one solid of the same volume
    for (const label of ['ridge top', 'rounded side profile', 'notched ridge top']) {
      const c = crownSpecs[label]; if (!c || !c.v) continue;
      const t0 = performance.now();
      try {
        const st = core.step([{ sig: c.sig, spec: c.spec, off: [0, 0, 0], name: 'Tablet' }]);
        const txt = await st.blob.text(), back = await R.importSTEP(st.blob);
        const n = back.solids ? back.solids.length : 0, v = R.measureVolume(back); back.delete();
        times.push('STEP ' + label + ' ' + ms(t0) + ' ms, ' + Math.round(txt.length / 1024) + ' KB');
        check(!st.skipped.length && n === 1 && Math.abs(v - c.v) / c.v < 0.001, 'STEP ' + label + ': read back as ' + n + ' solids of ' + v.toFixed(3) + ' cu in, built ' + c.v.toFixed(3));
      } catch (e) { check(false, 'STEP ' + label + ': ' + ((e && e.message) || e)); }
    }
  }

  // ---- 2c. owner, 2026-12-10: rock pitch and Shell Rock built exactly. A rock pitch face is the flat face at its nominal
  //          plane in the solid (and in STEP, named and coloured), drawn chipped in the view on the exact face's own edges
  //          (occ-rock.js). Each stone is built through the page path: the solid is closed and valid with no notes, its
  //          volume is the same stone's polished on the standard mesh, every rock pitch face is an exact mesh drawn chipped
  //          (it stands off its plane) and flagged rock, every face key of the builder's faces has a mesh, the export is one
  //          closed mesh (the chipped faces meet their exact neighbours point for point), and the STEP file names each rock
  //          pitch face and reads back as one solid of the same volume. A Shell Rock band is a line on the face: the band
  //          and the panel are two faces, the volume the stone's without the band, the band's area the face's less the
  //          panel's.
  //          owner, 2026-12-10: "Shell rock also needs to be below the surface of the polish 1/4" to 3/8"". A band below
  //          the polish (3/8" unless another depth is typed) is cut down: the panel stays at the face, the band's face is
  //          that far below it (chipped between that and a little deeper), the volume is the stone's less the band's area
  //          times the depth, and the band's area seen from the front plus the panel's is still the face's. A band typed
  //          level with the face (0) is the line on the face, as before.
  {
    const meshArea = m => { let a = 0; for (let t = 0; t < m.idx.length; t += 3) { const P = i => [m.pos[i * 3], m.pos[i * 3 + 1], m.pos[i * 3 + 2]], A = P(m.idx[t]), B = P(m.idx[t + 1]), D = P(m.idx[t + 2]), u = [B[0] - A[0], B[1] - A[1], B[2] - A[2]], v = [D[0] - A[0], D[1] - A[1], D[2] - A[2]]; a += Math.hypot(u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]) / 2; } return a; };
    // how far a mesh stands off a plane: the smallest side of its box (a flat face of the stone: 0)
    const thick = m => { const lo = [1e9, 1e9, 1e9], hi = [-1e9, -1e9, -1e9]; for (let i = 0; i < m.pos.length; i += 3) for (let k = 0; k < 3; k++) { lo[k] = Math.min(lo[k], m.pos[i + k]); hi[k] = Math.max(hi[k], m.pos[i + k]); } return Math.min(hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]); };
    // the volume inside a closed set of meshes (exact for flat faces: the same surfaces give the same volume)
    const meshVolume = ms => { let v = 0; ms.forEach(m => { for (let t = 0; t < m.idx.length; t += 3) { const a = m.idx[t] * 3, b = m.idx[t + 1] * 3, c = m.idx[t + 2] * 3, P = m.pos; v += (P[a] * (P[b + 1] * P[c + 2] - P[b + 2] * P[c + 1]) - P[a + 1] * (P[b] * P[c + 2] - P[b + 2] * P[c]) + P[a + 2] * (P[b] * P[c + 1] - P[b + 1] * P[c])) / 6; } }); return Math.abs(v); };
    const shoelace = p => { let a = 0; for (let i = 0; i < p.length; i++) { const q = p[i], r = p[(i + 1) % p.length]; a += q[0] * r[1] - r[0] * q[1]; } return Math.abs(a) / 2; };
    const stdVolume = async setup => { const K = kit.loadBuilder({ real: true, pictures: true }), { C } = K; setup(C); for (let i = 0; i < 4; i++) await tick(); const root = new K.THREE.Group(); root.add(C.T3.group); const c = X.collect(root, K.THREE); return M.statsOfParts(c.parts.filter(p => p.kind === 'stone')).volume; };
    const tab = (more, pol) => C => { const P = C.newPiece('tablet'); if (more) more(P); if (pol) POL(P); C.P = P; C.refresh(true); };
    const shell = (where, faces, top, below) => P => { if (top) P.top = top; P.border = { type: 'border:shell', where, pitch: '', depth: '', band: '', faces }; if (below != null) P.border.below = below; };
    // the area of a mesh seen along z (the front): a step across the face counts nothing
    const zArea = m => { let a = 0; for (let t = 0; t < m.idx.length; t += 3) { const P = i => [m.pos[i * 3], m.pos[i * 3 + 1]], A = P(m.idx[t]), B = P(m.idx[t + 1]), D = P(m.idx[t + 2]); a += Math.abs((B[0] - A[0]) * (D[1] - A[1]) - (B[1] - A[1]) * (D[0] - A[0])) / 2; } return a; };
    const inPoly = (poly, x, y) => { let c = false; for (let i = 0, j = poly.length - 1; i < poly.length; j = i++) { const a = poly[i], b = poly[j]; if ((a[1] > y) !== (b[1] > y) && x < (b[0] - a[0]) * (y - a[1]) / ((b[1] - a[1]) || 1e-12) + a[0]) c = !c; } return c; };
    const toPoly = (poly, x, y) => { let d = 1e9; for (let i = 0; i < poly.length; i++) { const a = poly[i], b = poly[(i + 1) % poly.length], dx = b[0] - a[0], dy = b[1] - a[1], l = dx * dx + dy * dy, s = l ? Math.max(0, Math.min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / l)) : 0; d = Math.min(d, Math.hypot(x - a[0] - dx * s, y - a[1] - dy * s)); } return d; };
    const RC = P => ['tl', 'tr'].forEach(k => { P.corners[k].type = 'corner:round'; P.corners[k].r = 3; }), OG = P => ['tl', 'tr'].forEach(k => { P.corners[k].type = 'corner:og'; });
    const cases = [
      // label, setup, the same stone polished with no band (its volume), the faces built polished (the rest of the builder's default is rock pitch)
      ['rock pitch tablet', tab(), tab(null, true)],
      ['rock pitch base', C => { const P = C.newPiece('base'); C.P = P; C.refresh(true); }, C => { const P = C.newPiece('base'); POL(P); C.P = P; C.refresh(true); }],
      ['rock pitch tablet, bevel on the front top', tab(P => { P.edges['main.front~top'] = { type: 'edge:bevel', size: '1', finish: 'polished' }; }), tab(P => { P.edges['main.front~top'] = { type: 'edge:bevel', size: '1', finish: 'polished' }; }, true)],
      ['rock pitch serpentine, bevels on the front', tab(P => { P.top = 'top:serp'; ['top', 'left', 'right'].forEach(k => { P.edges['main.front~' + k] = { type: 'edge:bevel', size: '1', finish: 'polished' }; }); }), tab(P => { P.top = 'top:serp'; ['top', 'left', 'right'].forEach(k => { P.edges['main.front~' + k] = { type: 'edge:bevel', size: '1', finish: 'polished' }; }); }, true)],
      ['rock pitch apex', tab(P => { P.top = 'top:apex'; }), tab(P => { P.top = 'top:apex'; }, true)],
      ['shell rock tablet (front)', C => { const P = C.newPiece('tablet'); shell('all', 'front', 'top:oval')(P); POL(P); C.P = P; C.refresh(true); }, tab(P => { P.top = 'top:oval'; }, true)],
      ['shell rock tablet (both)', C => { const P = C.newPiece('tablet'); shell('all', 'both', 'top:oval')(P); POL(P); C.P = P; C.refresh(true); }, tab(P => { P.top = 'top:oval'; }, true)],
      ['shell rock along the top, rock pitch sides', tab(shell('top', 'front')), tab(null, true)],
      ['shell rock tablet (front, 1/4" below the polish)', C => { const P = C.newPiece('tablet'); shell('all', 'front', 'top:serp', 0.25)(P); POL(P); C.P = P; C.refresh(true); }, tab(P => { P.top = 'top:serp'; }, true)],
      ['shell rock tablet (front, level with the face)', C => { const P = C.newPiece('tablet'); shell('all', 'front', 'top:oval', 0)(P); POL(P); C.P = P; C.refresh(true); }, tab(P => { P.top = 'top:oval'; }, true)],
      ['shell rock along the top, a notch, rock pitch sides', tab(P => { P.top = 'top:flat'; P.additions = [{ uid: 'a1', def: 'notch', variant: 'center', finish: 'steeled', qty: 1, face: null, dx: 0, dy: 0 }]; shell('top', 'front', null)(P); P.border.band = 5; }), tab(P => { P.top = 'top:flat'; P.additions = [{ uid: 'a1', def: 'notch', variant: 'center', finish: 'steeled', qty: 1, face: null, dx: 0, dy: 0 }]; }, true)],
      // review, 2026-12-10: the band's contour close to a curved outline (the plain Oval, round corners) gave a solid not
      // valid, and a contour that leaves the outline along it (where OG corners start) cut nothing
      ['shell rock along the top of an Oval (below the polish)', C => { const P = C.newPiece('tablet'); shell('top', 'front', 'top:oval')(P); POL(P); C.P = P; C.refresh(true); }, tab(P => { P.top = 'top:oval'; }, true)],
      ['shell rock all round, round corners (below the polish)', C => { const P = C.newPiece('tablet'); shell('all', 'front', 'top:flat')(P); RC(P); POL(P); C.P = P; C.refresh(true); }, tab(P => { P.top = 'top:flat'; RC(P); }, true)],
      ['shell rock along the top, OG corners (below the polish)', C => { const P = C.newPiece('tablet'); shell('top', 'front', 'top:flat')(P); OG(P); POL(P); C.P = P; C.refresh(true); }, tab(P => { P.top = 'top:flat'; OG(P); }, true)]
    ];
    for (const [label, setup, polished] of cases) {
      const t0 = performance.now();
      const S = await builder(setup, label), v0 = await stdVolume(polished);
      const t = ms(t0), x = S.log[0];
      check(S.log.length === 1, label + ': not sent to OpenCascade once: ' + S.log.length + ' ' + S.C.T3.occNotes.join(' | '));
      if (!x) continue;
      times.push(label + ' ' + t + ' ms (exact build ' + (x.r.ms ? x.r.ms.build + ' + mesh and chips ' + x.r.ms.mesh : '?') + ' ms)');
      const it = S.C.T3.occItems[0], sp = it && it.spec;
      check(x.r.ok && x.r.check && x.r.check.valid && x.r.check.solids === 1 && !(x.r.notes || []).length, label + ': not built exact: ' + (x.r.why || JSON.stringify(x.r.check)) + ' ' + (x.r.notes || []).join(' '));
      check(!S.C.T3.occNotes.length, label + ': notes: ' + S.C.T3.occNotes.join(' | '));
      check(sp && sp.rock && Object.keys(sp.rock).length > 0, label + ': no rock pitch face in the spec');
      // (a band below the polish takes its area times its depth off: checked against the same solid without the band below)
      const sunk = sp && sp.bands ? sp.bands.reduce((s, b) => s + (b.depth > 0 ? (shoelace([].concat(...sp.loop.map(pc => pc.p.slice(0, -1)))) - shoelace(b.panel)) * b.depth : 0), 0) : 0;
      check(x.r.check && Math.abs(x.r.check.volume + sunk - v0) / v0 < 0.005, label + ': the exact volume ' + (x.r.check && x.r.check.volume.toFixed(3)) + ' and the band below the polish ' + sunk.toFixed(3) + ' are not the polished stone\'s ' + v0.toFixed(3));
      // every rock pitch face that comes out is drawn chipped, and the view has an exact mesh for it
      const om = occMeshes(S.C), byKey = new Map(om.map(m => [m.userData.key, m]));
      const rockOut = x.r.meshes.filter(m => sp && sp.rock && sp.rock[m.key]);
      check(rockOut.length > 0 && rockOut.every(m => m.rock && thick(m) > 0.05), label + ': a rock pitch face is not chipped: ' + rockOut.map(m => m.key + (m.rock ? '' : ' (not flagged)') + ' ' + thick(m).toFixed(3)).join(', '));
      check(rockOut.every(m => byKey.has(m.key) && byKey.get(m.key).geometry.userData.rock && byKey.get(m.key).userData.look === 'rock'), label + ': a chipped face is not drawn as rock pitch on the page');
      check(x.r.meshes.filter(m => !m.rock && sp.kind === 'upright' && (m.key === sp.keys.hi || m.key === sp.keys.lo)).every(m => thick(m) < 1e-4), label + ': a polished face is not flat');
      try {
        const facets = (S.C.facesSVG(S.C.LAST.e, S.C.LAST.parts).facets || []).map(f => f.key || f.id).filter(Boolean), ks = keysOf(S.C);
        const miss = facets.filter(k => !ks.has(k));
        check(!miss.length, label + ': face keys of facesSVG with no mesh: ' + miss.join(' '));
      } catch (e) { check(false, label + ': facesSVG not read: ' + e.message); }
      exportClosed(label, S.C, S.T);
      // the band: a real edge on the face, the band and the panel two faces, the volume the stone's without it
      if (sp && sp.bands) {
        sp.bands.forEach(b => check(byKey.has(b.key) && byKey.has(b.cap === 'hi' ? sp.keys.hi : sp.keys.lo), label + ': the band ' + b.key + ' or its panel is not an exact face'));
        const plain = JSON.parse(JSON.stringify(sp)); delete plain.bands; delete plain.rock;
        const flat = JSON.parse(JSON.stringify(sp)); delete flat.rock; flat.bands.forEach(b => { flat.looks[b.key] = 'polished'; });
        const p = core.build(plain, it.sig + '-plain'), f = core.build(flat, it.sig + '-flat');
        // the same surfaces: the meshes' volumes the same (OpenCascade's own measure of a face cut in two differs by its rounding,
        // 1e-5). A band below the polish: the volume is the plain stone's less the band's area times its depth (the band's
        // outline is the stone's own drawn points, its curves a B-spline through them in the solid: within 2% of what is cut)
        const pv = p.ok ? meshVolume(p.meshes) : 0, fv = f.ok ? meshVolume(f.meshes) : 0;
        if (sunk > 0) check(p.ok && f.ok && Math.abs(f.check.volume - x.r.check.volume) <= 1e-5 * f.check.volume && Math.abs(p.check.volume - sunk - x.r.check.volume) <= 0.02 * sunk, label + ': the band below the polish took ' + (p.check && (p.check.volume - x.r.check.volume).toFixed(3)) + ' cu in off, not its area times its depth ' + sunk.toFixed(3) + ' (mesh ' + fv.toFixed(3) + ', solid ' + x.r.check.volume.toFixed(3) + ')');
        else check(p.ok && f.ok && Math.abs(fv - pv) <= 1e-6 * pv && Math.abs(x.r.check.volume - p.check.volume) <= 1e-5 * p.check.volume, label + ': the band changed the volume: ' + pv + ' / ' + fv + ' (measured ' + (p.check && p.check.volume) + ' / ' + x.r.check.volume + ')');
        if (p.ok && f.ok) sp.bands.forEach(b => {
          const cap = b.cap === 'hi' ? sp.keys.hi : sp.keys.lo, A = (ms, k, fn) => ms.filter(m => m.key === k).reduce((s, m) => s + fn(m), 0);
          const whole = A(p.meshes, cap, meshArea), band = A(f.meshes, b.key, zArea), panel = A(f.meshes, cap, meshArea);
          check(Math.abs(band + panel - whole) <= 1e-3 * whole && Math.abs(panel - shoelace(b.panel)) <= 0.01 * shoelace(b.panel) && band > 0, label + ': the band ' + band.toFixed(3) + ' and the panel ' + panel.toFixed(3) + ' sq in are not the face ' + whole.toFixed(3) + ' (panel drawn ' + shoelace(b.panel).toFixed(3) + ')');
          if (!(b.depth > 0)) return;
          // the panel at the face; the band's face (built flat) at the depth, its step from the face down to it, nothing
          // deeper; drawn chipped, its points well inside the band between the depth and a little deeper
          const z0 = sp.frame.o[2] + (b.cap === 'hi' ? sp.T : 0), sg = b.cap === 'hi' ? 1 : -1, x0 = sp.frame.o[0], y0 = sp.frame.o[1];
          const below = (ms, k) => { const o = []; ms.filter(m => m.key === k).forEach(m => { for (let i = 0; i < m.pos.length; i += 3) o.push({ x: m.pos[i] - x0, y: m.pos[i + 1] - y0, d: sg * (z0 - m.pos[i + 2]) }); }); return o; };
          const fb = below(f.meshes, b.key), fp = below(f.meshes, cap), cb = below(x.r.meshes, b.key);
          check(fp.length && fp.every(q => Math.abs(q.d) < 1e-4), label + ': the panel is not at the face');
          check(fb.length && fb.every(q => q.d > -1e-4 && q.d < b.depth + 1e-4) && fb.some(q => Math.abs(q.d - b.depth) < 1e-4) && fb.filter(q => q.d < b.depth - 1e-4).every(q => toPoly(b.panel, q.x, q.y) < 3e-3), label + ': the band is not ' + b.depth + '" below the polish with its step on the interior contour');
          const deep = cb.filter(q => !inPoly(b.panel, q.x, q.y) && toPoly(b.panel, q.x, q.y) > 0.5);
          // (the chips go back in by up to 0.35" times the builder's chip height, about 1.6 at most: sb-3d.js rockCap)
          check(deep.length > 10 && deep.every(q => q.d > b.depth - 1e-4 && q.d < b.depth + 0.6), label + ': the chipped band is not between ' + b.depth + '" and a little deeper below the polish (' + (deep.length ? Math.min(...deep.map(q => q.d)).toFixed(3) + ' to ' + Math.max(...deep.map(q => q.d)).toFixed(3) : 'no points') + ')');
        });
      }
      // STEP: each rock pitch face named at its nominal plane, read back as one solid of the same volume
      try {
        const t1 = performance.now(), st = core.step([{ sig: it.sig, spec: sp, off: [0, 0, 0], name: 'Tablet' }]);
        const txt = await st.blob.text(), back = await R.importSTEP(st.blob);
        const n = back.solids ? back.solids.length : 0, v = R.measureVolume(back); back.delete();
        const named = new Set((txt.match(/rock pitch \(nominal plane\): [^']+/g) || []).map(q => q.replace(/.*: /, '')));
        times.push('STEP ' + label + ' ' + ms(t1) + ' ms, ' + Math.round(txt.length / 1024) + ' KB, ' + st.rockFaces + ' rock pitch faces');
        check(!st.skipped.length && n === 1 && Math.abs(v - x.r.check.volume) / x.r.check.volume < 0.001, 'STEP ' + label + ': read back as ' + n + ' solids of ' + v.toFixed(3) + ' cu in, built ' + x.r.check.volume.toFixed(3));
        check(st.rockFaces > 0 && rockOut.every(m => named.has(m.key)), 'STEP ' + label + ': the rock pitch faces are not named: ' + [...named].join(', ') + ' (' + st.rockFaces + ')');
        check(txt.length < 400 * 1024, 'STEP ' + label + ': ' + Math.round(txt.length / 1024) + ' KB (the chips are not in the file)');
      } catch (e) { check(false, 'STEP ' + label + ': ' + ((e && e.message) || e)); }
    }
  }

  // ---- 3. every Shape Builder edge type (sb-data.js), on the front top edge of a tablet
  {
    const SB = (() => { const ctx = vm.createContext({ window: {} }); ctx.window.window = ctx.window; vm.runInContext(fs.readFileSync(path.join(ui, 'shapebuilder', 'sb-data.js'), 'utf8'), ctx); return ctx.window.SB || ctx.window.SBData || null; })();
    const src = fs.readFileSync(path.join(ui, 'shapebuilder', 'sb-data.js'), 'utf8');
    const types = [...src.matchAll(/\{id:'(edge:[a-z]+)',kind:'edge'[^\n]*/g)].map(m => ({ id: m[1], taper: /taper:true/.test(m[0]) }));
    check(types.length >= 6 || !SB, 'edge types: fewer than 6 read from sb-data.js: ' + types.length);
    for (const ty of types) {
      const t0 = performance.now();
      const S = await builder(C => { const P = C.newPiece('tablet'); P.top = 'top:flat'; POL(P); P.edges['main.front~top'] = { type: ty.id, size: '', finish: 'polished' }; C.P = P; C.refresh(true); });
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
    // owner, 2026-12-10, Save STEP "Shape only (no lettering)": the pocket (the lettering's cut) is left out, the cut-out
    // (shape) stays; a spec with no cuts is passed on as it is, with its signature
    {
      const both = rect(null, false, { pockets: spec.pockets, holes: [[[8, 2], [16, 2], [16, 6], [8, 6]]] });
      const only = OccSpec.shapeOnly(both), plain = rect(null, false);
      check(OccSpec.hasLettering(both) && !OccSpec.hasLettering(only) && !only.pockets && only.holes.length === 1 && both.pockets.length === 1,
        'shape only: the pocket is taken out of a copy, the cut-out stays');
      check(OccSpec.shapeOnly(plain) === plain && !OccSpec.hasLettering(plain) && !OccSpec.hasLettering(Object.assign({}, plain, { pockets: [] })),
        'shape only: a spec with no lettering is not changed');
      const its = [{ sig: 'a', spec: both, off: [1, 2, 3], name: 'Tablet' }, { sig: 'b', spec: plain, off: [0, 0, 0], name: 'Base' }];
      const all = OccSpec.stepItems(its, false), so = OccSpec.stepItems(its, true);
      check(all[0].spec === both && all[0].sig === 'a' && all[1].sig === 'b', 'step items: as they are without shape only');
      check(so[0].spec !== both && !so[0].spec.pockets && so[0].sig === OccSpec.sig(only) && so[0].sig !== 'a' && so[0].name === 'Tablet' && so[0].off[2] === 3 && so[1].spec === plain && so[1].sig === 'b',
        'step items: shape only takes the cuts out and signs the part again');
      const b = core.build(both, 'so-both'), o = core.build(so[0].spec, so[0].sig);
      check(b.ok && o.ok && Math.abs((b.check.volume - (24 * 30 * 6 - 8 * 4 * 6 - 30))) < 1e-3 && Math.abs(o.check.volume - (24 * 30 * 6 - 8 * 4 * 6)) < 1e-3 && !o.meshes.some(x => x.key === 'main.front~pocket'),
        'shape only: the solid is the stone with its cut-out and no pocket (' + (b.check && b.check.volume) + ', ' + (o.check && o.check.volume) + ')');
    }
    // and a cut-out through the stone
    const h = core.build(rect(null, false, { holes: [[[8, 8], [16, 8], [16, 16], [8, 16]]] }), 'hole');
    check(h.ok && h.meshes.some(x => x.key === 'main.front~hole') && Math.abs(h.check.volume - (24 * 30 - 64) * 6) < 1e-3, 'cut-out: ' + (h.why || JSON.stringify(h.check)));
  }

  // ---- 6b. (owner, 2026-12-10) rock pitch, the builder's default sides, is built exactly: see 2c
  // ---- 6c. a margin 0.5 in on a base with a polished tablet (a polish band 0.004 in wide): the export closed and quick
  {
    const S = await builder((C, win) => {
      const P = C.newPiece('tablet'); POL(P); C.P = P; C.refresh(true);
      const b = C.newPiece('base'); b.dims.length = 30; b.dims.width = 10; b.dims.height = 2; POL(b);
      ['top', 'left', 'right'].forEach(s => { b.edges['main.front~' + s] = { type: 'edge:margin', size: '0.5', finish: 'polished' }; });
      win.SBPlace.addPiece(C.ROOT, 'base', b); C.refresh(true);
    });
    check(S.log.length >= 2 && S.log.every(x => x.r.ok), 'margin base: not built: ' + S.log.map(x => x.r.why).join(' | '));
    const e = exportClosed('margin base', S.C, S.T); times.push('margin base export ' + e.t + ' ms');
  }
  // ---- 6d. a finish change: the solid is not built again, the face takes the new finish
  {
    const S = await builder(C => { const P = C.newPiece('tablet'); POL(P); C.P = P; C.refresh(true); });
    const before = S.win.OccClient.builds;
    S.C.P.faces['main.front'] = { finish: 'sawn', billing: 'granite' }; S.C.refresh(true);
    for (let i = 0; i < 4; i++) await tick();
    check(S.win.OccClient.builds === before, 'finish change: the solid was built again (' + before + ' -> ' + S.win.OccClient.builds + ')');
    const fr = occMeshes(S.C).find(m => m.userData.key === 'main.front');
    check(fr && fr.userData.look !== 'polished', 'finish change: the front still has the old finish: ' + (fr && fr.userData.look));
    // owner, 2026-12-10: a face turned to rock pitch is a different view (spec.rock is in the signature): drawn chipped
    S.C.P.faces['main.left'] = { finish: 'rock', billing: 'granite' }; S.C.refresh(true);
    for (let i = 0; i < 4; i++) await tick();
    const lf = occMeshes(S.C).find(m => m.userData.key === 'main.left');
    check(S.win.OccClient.builds === before + 1 && lf && lf.geometry.userData.rock && lf.userData.look === 'rock', 'finish change to rock pitch: not drawn chipped (' + (lf && lf.userData.look) + ', builds ' + S.win.OccClient.builds + ')');
  }
  // ---- 6e. the 3D Proof's hold: a request lets go of only its own hold (a newer build still running keeps the page waiting)
  {
    const K = kit.loadBuilder({ real: true, pictures: true }), { C, win } = K, waiting = [];
    win.OccSpec = OccSpec; win.OccThree = require(path.join(p3, 'occ-three.js'));
    const cache = new Map();
    win.OccClient = { enabled: () => true, note: '', state: 'ready', cached: s => cache.get(s) || null,
      build(items) { return new Promise(res => waiting.push(() => { items.forEach(it => { const r = core.build(it.spec, it.sig); r.sig = it.sig; cache.set(it.sig, r); }); res([]); })); } };
    win.__p3 = { pending: 0 };
    const P = C.newPiece('tablet'); POL(P); C.P = P; C.refresh(true);
    for (let i = 0; i < 3; i++) await tick();
    P.dims.height = 30; C.refresh(true);
    for (let i = 0; i < 3; i++) await tick();
    check(waiting.length === 2 && win.__p3.pending === 2, 'hold: two builds should hold the 3D Proof twice: ' + waiting.length + ' / ' + win.__p3.pending);
    waiting[0]();
    for (let i = 0; i < 6; i++) await tick();
    check(win.__p3.pending === 1, 'hold: the older build let go of the newer one\'s hold: pending ' + win.__p3.pending);
    waiting[1]();
    for (let i = 0; i < 6; i++) await tick();
    check(win.__p3.pending === 0, 'hold: not let go after the newer build: pending ' + win.__p3.pending);
    check(occMeshes(C).length > 0, 'hold: the newer stone was not swapped in');
    const n = waiting.length; C.refresh(true); for (let i = 0; i < 3; i++) await tick();
    check(waiting.length === n && win.__p3.pending === 0, 'hold: a refresh with nothing to build held the 3D Proof');
  }

  // ---- 7. STEP: the stones in one file
  {
    const t0 = performance.now();
    const st = core.step([{ sig: 'profile-roundover1', spec: rect(null), off: [0, 8, 0], name: 'Tablet' }]);
    const txt = await st.blob.text();
    times.push('STEP ' + ms(t0) + ' ms, ' + Math.round(txt.length / 1024) + ' KB');
    check(txt.startsWith('ISO-10303-21;') && /Tablet/.test(txt), 'STEP: not a STEP file of the tablet: ' + txt.slice(0, 40));
    check(st.skipped.length === 0, 'STEP: left out ' + st.skipped.join(', '));
    // a part not exact (a cut-out that cannot be cut) and one that does not build (outline not closed) are left out, named
    const notCut = rect(null, false, { holes: [[[8, 8], [8, 8.00000001], [8, 8]]] });
    const open = rect(null); open.loop[1] = Object.assign({}, open.loop[1], { p: [[24, 0.5], [24, 30]] });
    const st2 = core.step([{ sig: 'step-ok', spec: rect(null), name: 'Tablet' }, { sig: 'step-notcut', spec: notCut, name: 'Not cut' }, { sig: 'step-open', spec: open, name: 'Open' }]);
    const t2 = await st2.blob.text();
    check(/Tablet/.test(t2) && st2.skipped.includes('Open'), 'STEP: a part that does not build is not left out and named: ' + JSON.stringify(st2.skipped));
    let none = null; try { core.step([{ sig: 'step-open2', spec: open, name: 'Open' }]); } catch (e) { none = e; }
    check(none && /no part/.test(none.message), 'STEP: a file with no part made exactly did not stop with a reason');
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
  const P = C.newPiece('tablet'); ['top', 'left', 'right', 'bottom', 'front', 'back'].forEach(f => { P.faces['main.' + f] = { finish: 'polished', billing: 'granite' }; }); C.P = P; C.refresh(true);
  for (let i = 0; i < 20 && !C.T3.occNotes.length; i++) await new Promise(r => setTimeout(r, 5));
  let occ = 0; C.T3.group.traverse(m => { if (m.isMesh && m.userData.occ) occ++; });
  check(C.T3.occNotes.some(x => /off \(/.test(x) && /standard mesh/.test(x)), 'fallback: no note when OpenCascade does not load: ' + JSON.stringify(C.T3.occNotes));
  check(occ === 0 && C.T3.meshes.length > 0, 'fallback: the standard mesh is not what is shown');
}

// ---- 9. the worker client (occ-load.js) with a stand-in worker: its limits (review 2026-12-09)
{
  const runClient = (behave, limits) => {
    const ctx = { console: { log() {}, info() {}, warn() {}, error() {} }, performance, setTimeout, clearTimeout, URL, Promise, Map, Set, Object, Error, Math, Array, document: { baseURI: 'https://deepcarve.local/shapebuilder.html' }, WebAssembly: {} };
    ctx.window = ctx; let made = 0;
    ctx.Worker = class { constructor() { made++; this.n = made; } postMessage(m) { const r = behave(m, this); if (r) setTimeout(() => this.onmessage && this.onmessage({ data: Object.assign({ id: m.id }, r) }), r.after || 0); } terminate() { this.dead = true; } };
    vm.createContext(ctx);
    let src = fs.readFileSync(path.join(p3, 'occ-load.js'), 'utf8');
    src = src.replace('const LOAD_MS = 15000, PIECE_MS = 5000', 'const LOAD_MS = ' + limits.load + ', PIECE_MS = ' + limits.piece);
    vm.runInContext(src, ctx, { filename: 'occ-load.js' });
    return { O: ctx.OccClient, made: () => made };
  };
  const res = sig => ({ ok: true, results: [{ sig, ok: true, meshes: [] }], heapMB: 10 });
  const it = sig => ({ sig, spec: {} });
  // a load too slow: counted as failed (the note), the second one keeps it off
  {
    const { O, made } = runClient(m => m.cmd === 'init' ? null : res('x'), { load: 40, piece: 50 });
    let e1 = null; try { await O.build([it('a')]); } catch (e) { e1 = e; }
    check(e1 && O.state === 'off' && /longer/.test(O.note), 'client: a slow load was not counted as failed: ' + O.state + ' ' + O.note);
    try { await O.build([it('a')]); } catch (e) { /* the second */ }
    check(O.state === 'failed' && !O.enabled() && made() === 2, 'client: after two slow loads exact 3D is not off: ' + O.state + ' workers ' + made());
    check(!O.cached('a'), 'client: a piece was kept as failed because the load was slow');
  }
  // one request at a time: three pieces of 30 ms each with a 50 ms limit all come back
  {
    let busy = 0, most = 0;
    const { O } = runClient(m => { if (m.cmd === 'init') return { ok: true, ms: 1, heapMB: 1 }; busy++; most = Math.max(most, busy); setTimeout(() => busy--, 30); return Object.assign(res(m.items[0].sig), { after: 30 }); }, { load: 200, piece: 50 });
    const r = await O.build([it('a'), it('b'), it('c')]);
    check(r.length === 3 && most === 1 && ['a', 'b', 'c'].every(s => O.cached(s) && O.cached(s).ok), 'client: pieces waiting their turn were timed out: ' + r.length + ' at once ' + most);
  }
  // a slow piece is kept as failed, the next piece is built by a new worker; OpenCascade stopping starts a new worker too
  {
    const { O, made } = runClient(m => {
      if (m.cmd === 'init') return { ok: true, ms: 1, heapMB: 1 };
      const s = m.items[0].sig;
      if (s === 'slow') return null;
      if (s === 'dead') return { ok: false, error: 'Aborted(OOM)', dead: true };
      return res(s);
    }, { load: 200, piece: 40 });
    const r = await O.build([it('slow'), it('b')]);
    check(r.length === 1 && O.cached('slow') && O.cached('slow').ok === false && /too long/.test(O.cached('slow').why) && made() === 2, 'client: a slow piece: ' + JSON.stringify(O.cached('slow')) + ' workers ' + made());
    let e = null; try { await O.build([it('dead')]); } catch (x) { e = x; }
    check(e && O.cached('dead') && O.cached('dead').ok === false && O.state === 'off', 'client: OpenCascade stopping: ' + O.state + ' ' + JSON.stringify(O.cached('dead')));
    await O.build([it('c')]);
    check(made() === 3 && O.cached('c') && O.cached('c').ok, 'client: no new worker after OpenCascade stopped: workers ' + made());
  }
  // owner, 2026-12-10 (review): Save STEP leaves out a part this page has as failed (too slow) and names it; the worker is
  // not asked to build it again. With no part left it stops with the reason, without asking the worker
  {
    let sent = null;
    const { O } = runClient(m => {
      if (m.cmd === 'init') return { ok: true, ms: 1, heapMB: 1 };
      if (m.cmd === 'step') { sent = m.items.map(x => x.sig); return { ok: true, bytes: new ArrayBuffer(4), skipped: [] }; }
      return m.items[0].sig === 'slow' ? null : res(m.items[0].sig);
    }, { load: 200, piece: 40 });
    await O.build([it('slow'), it('b')]);
    const st = await O.step([{ sig: 'slow', spec: {}, name: 'Slow' }, { sig: 'b', spec: {}, name: 'B' }]);
    check(sent && sent.join() === 'b' && st.skipped.join() === 'Slow', 'client: Save STEP sent a part the view gave up on: sent ' + JSON.stringify(sent) + ' skipped ' + JSON.stringify(st.skipped));
    sent = null; let e = null; try { await O.step([{ sig: 'slow', spec: {}, name: 'Slow' }]); } catch (x) { e = x; }
    check(e && /no part/.test(e.message) && /Slow/.test(e.message) && sent === null, 'client: Save STEP with only a failed part: ' + (e && e.message) + ' sent ' + JSON.stringify(sent));
  }
  // a request stopped because the setting was turned off is not kept as failed (asked again later)
  {
    const { O } = runClient(m => m.cmd === 'init' ? { ok: true, ms: 1, heapMB: 1 } : Object.assign(res(m.items[0].sig), { after: 30 }), { load: 200, piece: 200 });
    await O.build([it('warm')]);
    const p = O.build([it('a')]); setTimeout(() => O.setEnabled(false), 5);
    let e = null; try { await p; } catch (x) { e = x; }
    check(e && e.stopped && !O.cached('a'), 'client: a stopped request was kept as failed: ' + JSON.stringify(O.cached('a')));
  }
}

times.forEach(t => console.log('exact 3D time: ' + t));
bad.forEach(b => console.log('exact 3D: ' + b));
console.log(bad.length ? 'exact 3D: ' + bad.length + ' problems' : 'exact 3D OK');
if (bad.length) process.exitCode = 1;
