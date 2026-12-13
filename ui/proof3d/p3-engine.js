/* DeepCarve 3D Proof: the stone builder (docs\Proof3D.md).
 * The unchanged Shape Builder page (shapebuilder.html) runs in a hidden frame of this page. p3-hook.js, run there before
 * its own scripts, sends its calls here (fromFrame) and lets this file reach its 3D group. Each stone the add-on read is
 * opened in it the way Edit selected opens one (SBCore.loadAsset), shown in its 3D view, and when the build has settled
 * its meshes are copied (the builder rebuilds and frees its own on every change), for the viewer (p3-view.js).
 *   await P3Engine.start();                       // the frame, once per docker life
 *   const r = await P3Engine.build(stone);        // { group, box, notes, item, faces, keyBoxes, rough } or { skip: 'words' }
 *                                                 // faces (the laid-flat faces, p3-map.js) only when stone.wantFaces
 *   P3Engine.THREE()                              // the frame's three.js: the viewer draws with it, so every copy is one three.js
 */
(function () {
  'use strict';
  const ENGINE = 'shapebuilder.html';
  const NOT_STARTED = 'The 3D Proof could not start its stone builder. Close and open the 3D Proof, then try again.';
  const NO_MATCH = 'The 3D Proof does not match this Shape Builder. Tell DeepCarve support.';
  const NO_3D = 'The 3D view is not available on this PC: the graphics card gave no 3D. Restart CorelDRAW and try again.';
  // a build is stamped within a frame of loadAsset; none within this long while the page is on screen: the Shape Builder
  // no longer builds the way the 3D Proof expects
  const NO_STAMP_MS = 3000;
  // onWait(true): the page is off screen (a docker tab behind another), so the builder cannot build (no animation frames);
  // onWait(false): it is back on screen
  let onWait = null;
  // inFlight: add-on calls of the frame not answered yet; lastReply: when the last one was answered (the builder rebuilds
  // after a granites or fills answer); granitesIn: the granite library list has been answered
  let frame = null, fwin = null, starting = null, settings = {}, storeReplies = 0, written = false;
  let inFlight = 0, lastReply = 0, granitesIn = false;

  const stop = text => { const e = new Error(text); e.stop = true; return e; };
  const wait = ms => new Promise(r => setTimeout(r, ms));

  /* ---------------------------------------------------------------- the frame's calls (sb-host.js, through the hook) */
  function fromFrame(text) {
    const m = DCCall.parse(text);
    if (!m || m.type !== 'call') return;            // ready, dockMode, openHelp, openSettings, signIn: dropped
    const answer = (ok, value) => setTimeout(() => deliver(ok
      ? { type: 'reply', id: m.id, ok: true, result: value }
      : { type: 'reply', id: m.id, ok: false, error: value, stop: true }), 0);
    const kind = m.panel === 'sb' ? P3Relay.route(m.action) : 'refuse';
    if (kind === 'refuse') { answer(false, P3Relay.ONLY); return; }
    if (kind === 'host') {
      const counted = () => {
        if (m.action === 'store.list') storeReplies++;
        if (m.action === 'granites') granitesIn = true;
        inFlight = Math.max(0, inFlight - 1); lastReply = performance.now();
      };
      inFlight++;
      window.P3Host.call('sb', { action: m.action, args: m.args || {} })
        .then(r => { counted(); answer(true, r); }, err => { counted(); answer(false, (err && err.message) || P3Relay.ONLY); });
      return;
    }
    answer(true, P3Relay.local(kind, settings));
  }

  function deliver(o) {
    try { if (fwin && fwin.__p3) fwin.__p3.deliver(JSON.stringify(o)); } catch (e) { /* the frame is gone */ }
  }

  /* ---------------------------------------------------------------- the frame */
  function newFrame() {
    if (frame) frame.remove();
    frame = document.createElement('iframe');
    frame.className = 'p3engine';
    frame.title = 'Stone builder';
    frame.setAttribute('aria-hidden', 'true');
    frame.tabIndex = -1;
    document.body.append(frame);
    storeReplies = 0; fwin = null; inFlight = 0; lastReply = 0; granitesIn = false;
    return frame;
  }

  function loaded(f) { return new Promise(res => f.addEventListener('load', () => res(), { once: true })); }

  // when the injected hook did not run in the frame: the Shape Builder page is written into an empty frame with the hook
  // loaded first (the file itself is not changed). The granite library pictures may then be left out (their address
  // check needs the page's own address): the stones keep the builder's granite look.
  async function writeFrame() {
    const res = await fetch(ENGINE, { cache: 'no-store' });
    if (!res.ok) throw stop(NOT_STARTED);
    const html = (await res.text()).replace(/<head>/i, '<head><base href="' + location.origin + '/"><script src="proof3d/p3-hook.js"></script>');
    const f = newFrame();
    const d = f.contentDocument;
    f.contentWindow.__p3Written = true;   // the hook's mark (p3-hook.js): the window outlives document.open
    d.open(); d.write(html); d.close();
    fwin = f.contentWindow; written = true;
  }

  function start() {
    if (!starting) {
      starting = (async () => {
        const f = newFrame();
        const done = loaded(f);
        f.src = ENGINE;
        await done;
        fwin = f.contentWindow;
        if (!(fwin && fwin.__p3 && fwin.__p3.hooked && fwin.__p3.shim)) {
          console.warn('3D Proof: the hook did not run in the frame; the page is written instead');
          await writeFrame();
        }
        // ready: the builder has started, listed the shared folder (shapes, lists, rules) and has the granite library list,
        // or 12 s have passed
        const t0 = performance.now();
        for (;;) {
          const ok = fwin && fwin.SBCore && fwin.__p3 && fwin.__p3.T3;
          if (ok && ((storeReplies >= 3 && granitesIn) || performance.now() - t0 > 12000)) break;
          if (performance.now() - t0 > 30000) throw stop(NOT_STARTED);
          await wait(100);
        }
        await wait(400);   // the engraving rules are read after the lists
        // no WebGL (remote desktop, a blocked graphics card): the builder made no 3D group; say so, not "tell support"
        if (fwin.__p3 && fwin.__p3.T3 && fwin.__p3.T3.ok === false) throw stop(NO_3D);
        const missing = contract();
        if (missing.length) { console.error('3D Proof: the Shape Builder no longer gives ' + missing.join(', ')); throw stop(NO_MATCH); }
        return true;
      })();
      starting.catch(() => { starting = null; });
    }
    return starting;
  }

  // the Shape Builder names the 3D Proof relies on (docs\Proof3D.md); empty when all are there
  function contract() {
    const w = fwin || {}, C = w.SBCore, P = w.__p3 || {}, T = w.THREE, missing = [];
    if (!P.shim) missing.push('the add-on stand-in (window.chrome)');
    if (!C) missing.push('SBCore');
    else {
      ['loadAsset', 'refresh', 'itemOf'].forEach(n => { if (typeof C[n] !== 'function') missing.push('SBCore.' + n); });
      if (!('LAST' in C)) missing.push('SBCore.LAST');
    }
    // T3.ok false (no WebGL) has no group: start() stops with the graphics card words before this
    if (!P.T3 || (!P.T3.group && P.T3.ok !== false)) missing.push('the 3D group (SB.make3D T3)');
    if (!P.LIVE || !('VIEW' in P.LIVE)) missing.push('LIVE.VIEW');
    else {
      // LIVE.VIEW must be the builder's own view switch (a getter and setter), not a copied value
      try {
        const was = P.LIVE.VIEW;
        P.LIVE.VIEW = '3d';
        if (P.LIVE.VIEW !== '3d') missing.push('LIVE.VIEW as a switch');
        P.LIVE.VIEW = was;
      } catch (e) { missing.push('LIVE.VIEW as a switch'); }
    }
    if (!T || typeof T.WebGLRenderer !== 'function') missing.push('THREE');
    return missing;
  }

  /* ---------------------------------------------------------------- one stone */
  function meshes(group) { const out = []; group.traverse(o => { if (o.isMesh) out.push(o); }); return out; }

  function picturesIn(group) {
    return meshes(group).every(m => {
      const img = m.material && m.material.map && m.material.map.image;
      return !img || img.complete === undefined || img.complete;
    });
  }

  // the build has settled: there are meshes of this item type, nothing was rebuilt for 0.8 s, no add-on call of the frame
  // (granites, fills) is waiting and none was answered in the last 0.8 s, and no granite library picture is still loading;
  // at most 20 s (then what is there is shown, with a note)
  async function settle(itemType) {
    const P = fwin.__p3, C = fwin.SBCore;
    let t0 = performance.now();
    for (;;) {
      // off screen: nothing is built (no animation frames); wait, then time from when it is back
      if (await onScreen()) t0 = performance.now();
      const L = C.LAST, g = P.T3.group, now = performance.now();
      if (!(P.builtAt > 0) && now - t0 > NO_STAMP_MS) {
        console.error('3D Proof: no build within ' + NO_STAMP_MS + ' ms of opening the stone, with the page on screen');
        throw stop(NO_MATCH);
      }
      const ok = g && meshes(g).length > 0 && L && L.e && L.e.itemType === itemType && P.builtAt > 0 && now - P.builtAt > 800;
      const quiet = inFlight === 0 && now - lastReply > 800 && !(P.pics > 0) && !(P.pending > 0);
      if (ok && quiet && picturesIn(g)) return true;
      if (performance.now() - t0 > 20000) return !!ok && 'late';
      await wait(100);
    }
  }

  // resolves when the page is on screen: false at once when it already is, true after waiting for it
  function onScreen() {
    if (document.visibilityState !== 'hidden') return Promise.resolve(false);
    try { if (onWait) onWait(true); } catch (e) { /* the page's words only */ }
    return new Promise(res => {
      const seen = () => {
        if (document.visibilityState === 'hidden') return;
        document.removeEventListener('visibilitychange', seen);
        try { if (onWait) onWait(false); } catch (e) { /* the page's words only */ }
        res(true);
      };
      document.addEventListener('visibilitychange', seen);
    });
  }

  function copy(o, T) {
    let c;
    if (o.isMesh) {
      c = new T.Mesh(o.geometry.clone(), o.material.clone());
      const u = o.userData || {};
      c.userData = { key: u.key, look: u.look, lib: u.lib, gray: u.gray };
    } else if (o.isLineSegments) c = new T.LineSegments(o.geometry.clone(), o.material.clone());
    else if (o.isLine) c = new T.Line(o.geometry.clone(), o.material.clone());
    else if (o.isGroup || o.type === 'Object3D' || o.type === 'Group') {
      c = new T.Group();
      // owner, 2026-12-09: which piece of the stone a group is (sb-3d.js rebuild3D), so Make AR file makes one mesh of each
      if (o.userData && o.userData.piece !== undefined) c.userData = { piece: o.userData.piece, name: o.userData.name };
    }
    else return null;
    c.position.copy(o.position); c.quaternion.copy(o.quaternion); c.scale.copy(o.scale);
    c.visible = o.visible; c.renderOrder = o.renderOrder;
    o.children.forEach(k => { const kc = copy(k, T); if (kc) c.add(kc); });
    return c;
  }

  const close = (a, b) => Math.abs(a - b) <= 1 / 64 + 1e-9;

  async function build(s) {
    await start();
    const C = fwin.SBCore, P = fwin.__p3, T = fwin.THREE;
    if (!P.T3.ok) throw stop(NO_3D);
    const label = '"' + (s.name || 'Stone') + '"';
    let known = null;
    try { known = C.itemOf(s.itemType); } catch (e) { known = null; }
    if (!known || known.id !== s.itemType)
      return { skip: 'The ' + label + ' stone uses the item type "' + s.itemType + '", which is not in this PC\'s Shape Builder library.' };
    await onScreen();
    P.builtAt = 0;
    try {
      C.loadAsset({ itemType: s.itemType, piece: s.piece || {}, types: Array.isArray(s.types) ? s.types : [] });
      P.LIVE.VIEW = '3d';
      C.refresh(true);
    } catch (e) {
      console.error('3D Proof: the stone was not opened', e);
      return { skip: 'The ' + label + ' stone could not be rebuilt (details in the log).' };
    }
    const settled = await settle(s.itemType);
    if (!settled) return { skip: 'The ' + label + ' stone could not be rebuilt in 3D.' };
    const notes = [];
    if (settled === 'late') notes.push('Granite pictures are still loading for the ' + label + ' stone: it shows its plain finish colors.');
    // branch opencascade: a part shown with the standard mesh instead of its exact solid (sb-3d.js occBuild)
    ((P.T3 && P.T3.occNotes) || []).forEach(n => { try { console.info('Exact 3D, the ' + label + ' stone: ' + n); } catch (e) { /* no console */ } });
    const d = s.piece && s.piece.dims, e = C.LAST.e;
    if (d && e && e.dims && ['length', 'width', 'height'].some(k => typeof d[k] === 'number' && typeof e.dims[k] === 'number' && !close(d[k], e.dims[k]))) {
      console.warn('3D Proof: saved size', JSON.stringify(d), 'built size', JSON.stringify(e.dims));
      notes.push('The ' + label + ' stone was rebuilt at a size other than its saved size. Check it in the Shape Builder.');
    }
    const group = copy(P.T3.group, T);
    group.updateMatrixWorld(true);
    const box = new T.Box3().setFromObject(group);
    // the item type, so the page can stack a shop's own base under the die (P3Stack.tierOf)
    const item = { id: String(known.id || ''), name: String(known.name || ''), family: String(known.family || '') };
    // for the face designs (p3-map.js): the stone's laid-flat faces, read now while the builder still holds this stone,
    // and each face's box and roughness on the copy (before the stack moves it)
    // faces: null when the builder could not give them (the Shape Builder no longer has facesSVG, or it failed)
    let faces = [];
    if (s.wantFaces) {
      try {
        if (typeof C.facesSVG !== 'function') throw new Error('the Shape Builder no longer gives SBCore.facesSVG');
        // round 14 (owner, 2026-12-08): for an assembly (a die on a base, maybe on a sub-base: one stone) the Shape Builder
        // gives every piece's faces here, each keyed by the stone's part ids ("p2.front") and placed where the owner typed it
        faces = (C.facesSVG(C.LAST.e, C.LAST.parts).facets || []).map(f => window.P3Map.facetData(f)).filter(Boolean);
      } catch (e) { console.error('3D Proof: the faces were not read', e); faces = null; }
    }
    // keyParts: how many meshes make each key (a winged back is its main face and the set-in wing backs, all one key)
    // an assembly's meshes are keyed "uid|key" by the builder (round 14): turned into the face pages' keys (P3Map.keyInfo,
    // shared with the Shape Builder's own 3D view since owner, 2026-12-08)
    const { keyBoxes, rough, keyParts } = window.P3Map.keyInfo(T, group);
    return { group, box: { min: box.min.toArray(), max: box.max.toArray() }, notes, item, faces, keyBoxes, keyParts, rough, quote: quoteOf(C) };
  }

  /* Add to Display's finishing details (owner, 2026-12-12: "send everything that is not standard"): each piece of the stone
     the builder holds now, as Request Quote reads it (SBCore.exportAll: sizes, item type, granite, and only the faces that
     are not at the shop's standard finish, every edge, border and addition, the services). A plain copy; null when this
     builder has no exportAll or it fails (the monument is still sent, without details). */
  function quoteOf(C) {
    try {
      if (typeof C.exportAll !== 'function') return null;
      const ex = C.exportAll(), G = C.GRANITE || {};
      const parts = (ex.parts || []).map(p => ({
        id: String(p.id || ''), name: String(p.name || ''), piece: p.piece == null ? null : String(p.piece),
        role: p.pieceRole ? String(p.pieceRole) : null, item: p.item ? String(p.item.name || p.item.id || '') : '',
        granite: p.granite ? String(G[p.granite] || p.granite) : '',
        dims: p.dims ? { length: +p.dims.length || 0, width: +p.dims.width || 0, height: +p.dims.height || 0 } : null
      }));
      return JSON.parse(JSON.stringify({ many: !!ex.many, parts, asks: ex.asks || {} }));
    } catch (e) { console.warn('3D Proof: the finishing was not read', e); return null; }
  }

  window.P3Engine = {
    fromFrame, start, build, contract,
    setSettings(s) { settings = s || {}; },
    setOnWait(fn) { onWait = typeof fn === 'function' ? fn : null; },
    THREE: () => (fwin && fwin.THREE) || null,
    // a canvas made in the frame's own page, so the frame's three.js knows it as a canvas (the face designs)
    canvas: () => ((fwin && fwin.document) || document).createElement('canvas'),
    get written() { return written; }
  };
})();
