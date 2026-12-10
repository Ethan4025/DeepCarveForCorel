/* DeepCarve exact 3D: the OpenCascade worker (a module worker started by ..\occ-load.js). OpenCascade runs here, off the
 * page's own thread, so a slow solid never holds up the Shape Builder or the 3D Proof; nothing here talks to the add-on or
 * CorelDRAW. Messages in: { id, cmd: 'init' | 'build' | 'step' | 'free', ... }; each gets one reply { id, ok, ... }.
 *   init                      -> { ms, streaming, heapMB }        loads OpenCascade (replicad_single.wasm stays its own file)
 *   build { items: [{ sig, spec }] } -> { results: [{ sig, ok, why, notes, meshes, ms, ... }], heapMB }   arrays transferred
 *   step  { items: [{ sig, spec, off, name }] } -> { bytes: ArrayBuffer, skipped: [names] }               a STEP file, inch
 *   free                      -> {}                                frees every kept solid
 * (review 2026-12-09) When OpenCascade itself stops (an abort, out of memory) the answer says dead: true and this worker
 * lets go of OpenCascade; the page then stops it and starts a new one for the next build.
 */
const VENDOR = '../../shapebuilder/vendor/';
let core = null, oc = null;

async function init() {
  const t0 = performance.now();
  let streaming = true;
  const was = console.warn, fellBack = t => /ArrayBuffer instantiation|falling back/i.test(t);
  // Emscripten says so (through printErr, or console.warn) when the wasm did not come with its MIME type and was compiled
  // from an ArrayBuffer instead
  console.warn = (...a) => { if (fellBack(a.join(' '))) streaming = false; else was.apply(console, a); };
  try {
    const occ = await import(VENDOR + 'occ/replicad_single.js');
    const R = await import(VENDOR + 'replicad/replicad.js');
    const { createCore } = await import('./occ-core.js');
    oc = await occ.default({
      locateFile: f => new URL(VENDOR + 'occ/' + f, import.meta.url).href,
      // OpenCascade's own console words (the STEP writer's banner) are not wanted in the page's log
      print() {}, printErr(t) { if (fellBack(String(t))) streaming = false; }
    });
    R.setOC(oc);
    core = createCore(R, oc);
  } finally { console.warn = was; }
  return { ms: Math.round(performance.now() - t0), streaming, heapMB: heapMB() };
}
/* OpenCascade itself stopped (Emscripten's abort, out of memory, a wasm trap): nothing more can be built with it */
function fatal(x) {
  if (typeof WebAssembly !== 'undefined' && WebAssembly.RuntimeError && x instanceof WebAssembly.RuntimeError) return true;
  return /abort|out of memory|unreachable|memory access out of bounds/i.test(String((x && x.message) || x));
}
function heapMB() { try { return Math.round((oc.HEAPU8 ? oc.HEAPU8.length : oc.wasmMemory.buffer.byteLength) / 1048576); } catch (x) { return 0; } }

self.onmessage = async ev => {
  const m = ev.data || {}, reply = (o, transfer) => self.postMessage(Object.assign({ id: m.id }, o), transfer || []);
  try {
    if (m.cmd === 'init') { reply(Object.assign({ ok: true }, await init())); return; }
    if (!core) { reply({ ok: false, error: 'OpenCascade is not loaded' }); return; }
    if (m.cmd === 'build') {
      const results = [], transfer = [];
      for (const it of m.items || []) {
        const r = core.build(it.spec, it.sig);
        r.sig = it.sig;
        r.meshes.forEach(x => transfer.push(x.pos.buffer, x.nrm.buffer, x.uv.buffer, x.idx.buffer));
        results.push(r);
      }
      reply({ ok: true, results, heapMB: heapMB(), builds: core.builds }, transfer);
      return;
    }
    if (m.cmd === 'step') {
      const st = core.step(m.items || []), bytes = await st.blob.arrayBuffer();
      reply({ ok: true, bytes, skipped: st.skipped }, [bytes]);
      return;
    }
    if (m.cmd === 'free') { core.free(); reply({ ok: true }); return; }
    reply({ ok: false, error: 'unknown command ' + m.cmd });
  } catch (x) {
    const dead = fatal(x);
    if (dead) { core = null; oc = null; }
    reply({ ok: false, error: String((x && x.message) || x), dead });
  }
};
