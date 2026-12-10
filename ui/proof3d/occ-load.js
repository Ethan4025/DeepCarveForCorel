/* DeepCarve exact 3D (OpenCascade, branch opencascade): the page's side of the OpenCascade worker (occ\occ-worker.js).
 * Loaded by shapebuilder.html (also inside the 3D Proof's hidden Shape Builder frame). Nothing here talks to the add-on
 * or CorelDRAW: the worker runs OpenCascade off the page's thread.
 *   OccClient.enabled()            -> true when the setting "Exact 3D (OpenCascade)" is on and the page can run a worker
 *   OccClient.setEnabled(on)       -> the setting (the add-on's page settings: exact3d)
 *   OccClient.warm()               -> starts loading OpenCascade while the page is idle (the wasm is compiled once, then cached)
 *   OccClient.build(items)         -> Promise of [{ sig, ok, why, meshes ... }]; items: [{ sig, spec }]; every result is kept
 *   OccClient.cached(sig)          -> a result already built (or null)
 *   OccClient.step(items)          -> Promise of a Uint8Array (a STEP file); items: [{ sig, spec, off, name }]
 *   OccClient.state / note         -> 'off' | 'loading' | 'ready' | 'failed', and why it is off (for the note under the view)
 * Limits: loading 15 s, a build 5 s a piece (then the worker is stopped and started again for the next build), the
 * worker is renewed after 200 builds or a 600 MB heap. A failed load is tried once more, then the setting stays off for
 * this page with a note; the standard mesh is always there.
 */
(function (root) {
  'use strict';
  const LOAD_MS = 15000, PIECE_MS = 5000, KEEP = 60, RENEW_BUILDS = 200, RENEW_MB = 600;
  const S = { state: 'off', note: '', on: true, worker: null, starting: null, wait: new Map(), id: 0, fails: 0, cache: new Map(), info: null, builds: 0, heapMB: 0 };

  const can = () => typeof root.Worker === 'function' && typeof root.WebAssembly === 'object' && typeof root.document !== 'undefined';
  function workerUrl() {
    // relative to the page: shapebuilder.html and the 3D Proof's written copy (proof3d.html) are both at the site's root
    return new URL('proof3d/occ/occ-worker.js', root.document.baseURI).href;
  }
  function stop(why) {
    if (S.worker) { try { S.worker.terminate(); } catch (e) { /* gone */ } }
    S.worker = null; S.starting = null;
    S.wait.forEach(w => { clearTimeout(w.timer); w.reject(new Error(why || 'stopped')); });
    S.wait.clear();
    if (S.state !== 'failed') S.state = 'off';
  }
  function call(cmd, data, ms, transfer) {
    return new Promise((resolve, reject) => {
      if (!S.worker) { reject(new Error('OpenCascade is not running')); return; }
      const id = ++S.id;
      const timer = setTimeout(() => { S.wait.delete(id); reject(Object.assign(new Error('took longer than ' + Math.round(ms / 1000) + ' s'), { slow: true })); stop('slow'); }, ms);
      S.wait.set(id, { resolve, reject, timer });
      S.worker.postMessage(Object.assign({ id, cmd }, data || {}), transfer || []);
    });
  }
  function onMessage(ev) {
    const m = ev.data || {}, w = S.wait.get(m.id);
    if (!w) return;
    S.wait.delete(m.id); clearTimeout(w.timer);
    if (m.ok) w.resolve(m); else w.reject(new Error(m.error || 'OpenCascade did not answer'));
  }
  function start() {
    if (S.state === 'ready' && S.worker) return Promise.resolve(S.info);
    if (S.starting) return S.starting;
    if (!can()) { S.state = 'failed'; S.note = 'this page cannot run OpenCascade (no Web Worker or WebAssembly)'; return Promise.reject(new Error(S.note)); }
    S.state = 'loading';
    try {
      S.worker = new root.Worker(workerUrl(), { type: 'module' });
      S.worker.onmessage = onMessage;
      S.worker.onerror = ev => { try { ev.preventDefault(); } catch (e) { /* old */ } const why = (ev && ev.message) || 'the OpenCascade worker did not start'; failed(why); };
    } catch (e) { failed((e && e.message) || String(e)); return Promise.reject(e); }
    const t0 = performance.now();
    S.starting = call('init', {}, LOAD_MS).then(r => {
      S.state = 'ready'; S.fails = 0; S.note = '';
      S.info = { ms: r.ms, streaming: r.streaming, heapMB: r.heapMB, wall: Math.round(performance.now() - t0) };
      S.builds = 0;
      try { console.info('Exact 3D: OpenCascade loaded in ' + S.info.wall + ' ms (' + (r.streaming ? 'streamed' : 'from an ArrayBuffer') + ', heap ' + r.heapMB + ' MB)'); } catch (e) { /* no console */ }
      return S.info;
    }, err => { if (S.state === 'loading') failed((err && err.message) || String(err)); throw err; });
    return S.starting;
  }
  function failed(why) {
    S.fails++;
    stop('failed');
    // a second failure keeps it off for this page (the standard mesh is shown, with this note)
    if (S.fails >= 2) { S.state = 'failed'; }
    S.note = 'OpenCascade did not load (' + why + ')';
    try { console.warn('Exact 3D: ' + S.note); } catch (e) { /* no console */ }
  }
  function keep(sig, r) {
    S.cache.delete(sig); S.cache.set(sig, r);
    while (S.cache.size > KEEP) S.cache.delete(S.cache.keys().next().value);
  }

  async function build(items) {
    if (!S.on) throw new Error('Exact 3D is off');
    await start();
    if (S.builds >= RENEW_BUILDS || S.heapMB >= RENEW_MB) { stop('renew'); await start(); }
    let r;
    try {
      r = await call('build', { items }, PIECE_MS * Math.max(1, items.length));
    } catch (err) {
      // too slow or broken: these stones keep the standard mesh (kept as such, so the page does not ask again)
      const why = err && err.slow ? 'OpenCascade took too long' : 'OpenCascade stopped (' + ((err && err.message) || err) + ')';
      items.forEach(it => keep(it.sig, { sig: it.sig, ok: false, why, meshes: [] }));
      throw err;
    }
    S.builds += items.length; S.heapMB = r.heapMB || 0;
    (r.results || []).forEach(x => keep(x.sig, x));
    return r.results || [];
  }
  async function step(items) {
    await start();
    const r = await call('step', { items }, Math.max(15000, PIECE_MS * items.length * 2));
    return new Uint8Array(r.bytes);
  }

  root.OccClient = {
    enabled: () => S.on && can() && S.state !== 'failed',
    setEnabled(on) { S.on = on !== false; if (!S.on) stop('off'); },
    warm() {
      if (!S.on || !can() || S.state !== 'off') return;
      const go = () => { start().catch(() => { /* the note says it */ }); };
      if (typeof root.requestIdleCallback === 'function') root.requestIdleCallback(go, { timeout: 4000 }); else setTimeout(go, 500);
    },
    build, step,
    cached: sig => S.cache.get(sig) || null,
    get state() { return S.state; },
    get note() { return S.note; },
    get info() { return S.info; },
    // for the self-test: put a result in as if the worker had built it
    _keep: keep
  };
})(typeof window !== 'undefined' ? window : globalThis);
