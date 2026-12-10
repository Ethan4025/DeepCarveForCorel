/* DeepCarve 3D Proof: the page (docs\Proof3D.md). Opens on every Shape Builder stone of the drawing, stacked as they will be
 * set. A viewer only: no settings. Turn, zoom, the set views, Load Again. Each face page's design is put on its side
 * (p3-map.js) when the page opens, and again by itself when the drawing changes (round 14, owner 2026-12-08: the add-on
 * says "changed" some time after the last edit; only a changed drawing mark loads again). Load Again still works.
 * Save Picture (batch p3c): the view as turned now, 2400 x 1800 on white with a caption (order, stones, "Colors are
 * approximate"), sent to the add-on in pieces and saved there as a new proof version of the order and uploaded
 * (Proof3DSave). Make AR file: a .glb and a .usdz of the stones at real size (p3-export.js, p3-glb.js, p3-usdz.js), saved
 * in the order's proofs\3D folder, which then opens.
 */
(function () {
  'use strict';
  const $ = s => document.querySelector(s);
  // the add-on's words for the refusals that hide the stones while reading the designs (Proof3DHost.DrawingChanged,
  // Proof3DStone.NoDrawing)
  const DRAWING_CHANGED = 'The drawing in front changed. Click Load Again.', NO_DRAWING = 'Open the order\'s drawing first.';
  let view = null, busy = false, shown = [], artWaiting = false, saving = false;
  // the drawing the stones on screen came from: its order (null: not saved from an order) and its mark (Proof3DStone.DrawingMark)
  let last = { order: null, drawing: null };

  function status(word, kind) {
    const s = $('#p3Status');
    s.className = 'p3status ' + (kind || '');
    s.lastChild.textContent = word;
  }

  function message(text, kind) {
    const m = $('#p3Msg');
    m.textContent = text || '';
    m.className = 'p3msg' + (kind ? ' ' + kind : '');
    m.hidden = !text;
  }

  function notes(list, flat) {
    const n = $('#p3Notes');
    n.textContent = '';
    (list || []).filter(Boolean).forEach(t => n.append(DCPage.el('p', null, t)));
    // design 2026-12-09: a face the vectors could not show whole gets its picture made the old way only on a click, after
    // a warning on the button itself (the first click asks, the second makes it)
    if (flat && flat.length && window.P3Vec) {
      const b = DCPage.el('button', '', 'Make picture the old way');
      b.type = 'button';
      let armed = false;
      b.addEventListener('click', () => {
        if (!armed) { armed = true; b.textContent = window.P3Vec.PICTURE_WARN + ' Click again to make it.'; return; }
        b.disabled = true;
        pictureOldWay(flat).finally(() => { if (b.isConnected) b.disabled = false; });
      });
      const p = DCPage.el('p'); p.appendChild(b); n.append(p);
    }
    n.hidden = !n.childNodes.length;
  }

  // design 2026-12-09: the pictures made the old way ('stone|key' -> { hash, art }), shown while the face's design is unchanged
  const PICS = new Map();
  async function pictureOldWay(flat) {
    if (busy || saving) return;
    const said1 = [];
    for (const f of flat) {
      try {
        const a = await window.P3Host.call('faceArtPicture', { drawing: last.drawing, stone: f.stone, key: f.key });
        const face = ((a && a.faces) || []).find(x => x.key === f.key);
        if (face && face.url) PICS.set(f.stone + '|' + f.key, { hash: f.hash, art: face });
        else said1.push(...(((a && a.notes) || []).length ? a.notes : ['The ' + f.label + ' picture could not be made.']));
      } catch (err) { said1.push(err && err.stop && err.message ? err.message : 'The ' + f.label + ' picture could not be made (details in the log).'); break; }
    }
    if (said1.length) said(said1.join(' '), 'bad');
    load({ art: true, auto: true });
  }

  function buttons(on) {
    document.querySelectorAll('[data-view]').forEach(b => { b.disabled = !on; });
    acts();
  }

  // Save Picture and Make AR file: only with stones on screen, never while the stones are read or a file is saved
  function acts() {
    const off = busy || saving || !view || !shown.length;
    $('#p3Save').disabled = off;
    $('#p3Ar').disabled = off;
    $('#p3Load').disabled = busy || saving;
  }

  // the outcome of Save Picture or Make AR file, under the view (a word and a color are in the status)
  function said(text, kind) {
    const s = $('#p3Said');
    s.textContent = text || '';
    s.className = 'p3said' + (kind ? ' ' + kind : '');
    s.hidden = !text;
  }

  // a file the page made, sent to the add-on in pieces (chunk {id, n, of, data}); its id for savePicture / saveAr
  async function send(bytes) {
    const id = (Math.random().toString(36).slice(2, 12) + Date.now().toString(36)).replace(/[^a-z0-9]/g, '').slice(0, 32);
    const step = 768 * 1024, of = Math.max(1, Math.ceil(bytes.length / step));
    for (let n = 0; n < of; n++)
      await window.P3Host.call('chunk', { id, n, of, data: window.P3Export.base64(bytes.subarray(n * step, (n + 1) * step)) });
    return id;
  }

  async function savePicture() {
    if (busy || saving || !view || !shown.length) return;
    saving = true; acts(); said('');
    status('Saving', 'wait');
    try {
      const shot = view.picture(2400, 1800);
      if (!shot) throw Object.assign(new Error('The 3D view stopped. Wait a moment, then try again.'), { stop: true });
      const png = await window.P3Export.picture(shot, window.P3Export.caption(last.order, shown.map(b => b.name)));
      const id = await send(png);
      const r = await window.P3Host.call('savePicture', { id, drawing: last.drawing, stones: shown.length });
      const up = !!(r && r.uploaded);
      status(up ? 'Saved' : 'Saved here', up ? 'good' : 'wait');
      said((r && r.message) || 'Saved.', up ? 'good' : 'warn');
    } catch (err) {
      console.error(err);
      status('Not saved', 'bad');
      said(err && err.stop ? err.message : 'The picture could not be saved (details in the log). Try again.', 'bad');
    } finally {
      saving = false; acts();
      if (artWaiting) { artWaiting = false; setTimeout(() => load({ art: true, fresh: true }), 0); }
      else if (changedWaiting) setTimeout(onChanged, 0);
    }
  }

  async function makeAr() {
    if (busy || saving || !view || !shown.length) return;
    saving = true; acts(); said('');
    status('Making', 'wait');
    try {
      const f = await window.P3Export.arFiles(view.root(), window.P3Engine.THREE());
      const glb = await send(f.glb), usdz = await send(f.usdz);
      const r = await window.P3Host.call('saveAr', { glb, usdz, drawing: last.drawing, stones: shown.length });
      status('Saved', 'good');
      said(((r && r.message) || 'AR files saved.') + (f.note ? ' ' + f.note : ''), 'good');
    } catch (err) {
      console.error(err);
      status('Not saved', 'bad');
      said(err && err.stop ? err.message : 'The AR files could not be made (details in the log). Try again.', 'bad');
    } finally {
      saving = false; acts();
      if (artWaiting) { artWaiting = false; setTimeout(() => load({ art: true, fresh: true }), 0); }
      else if (changedWaiting) setTimeout(onChanged, 0);
    }
  }

  // the face designs (faceArt) read as vectors (design 2026-12-09: Proof3DFaceVector.cs, drawn by p3-vec.js; no picture is
  // made unless the owner clicks Make picture the old way)
  async function faceArt(r, stones, more, fresh) {
    const want = stones.filter(s => (s.faces || []).some(f => f.design)).map(s => s.stone);
    if (!want.length) return {};
    status('Reading', 'wait');
    message(shown.length ? '' : 'Reading the face page designs.');
    try {
      const a = await window.P3Host.call('faceArt', { drawing: r.drawing, stones: want, fresh: !!fresh });
      more.push(...((a && a.notes) || []));
      const by = {};
      ((a && a.faces) || []).forEach(f => { (by[f.stone] = by[f.stone] || []).push(f); });
      return by;
    } catch (err) {
      console.error(err);
      // the drawing in front changed or was closed: its stones are not shown (Load Again); any other plain no (the
      // DeepCarve folder missing, locked ...) is a note and the stones show without their designs
      if (err && err.stop && (err.message === DRAWING_CHANGED || err.message === NO_DRAWING)) throw err;
      more.push(err && err.stop && err.message ? err.message : 'The face page designs could not be read (details in the log), so the stones show without them.');
      return {};
    }
  }

  async function load(opts) {
    /* fresh: the user's own click (Load Again, DeepCarve > 3D Proof, the page opening) makes every face picture again; auto:
       a reload by itself after an edit keeps the unchanged pictures and the view as turned; read: the stones onChanged has
       just read, so they are not read twice (round 14 review) */
    const art = !!(opts && opts.art), again = (opts && opts.again) || 0, fresh = !!(opts && opts.fresh), auto = !!(opts && opts.auto);
    let read = (opts && opts.read) || null;
    let retry = 0, kept = false;   // kept: an automatic reload failed and the stones shown were kept (round 14 review)
    // a DeepCarve > 3D Proof click while the stones are still being read is not lost: the designs load right after
    if (busy || saving) { if (art && !auto) artWaiting = true; else if (auto) changedWaiting = true; return; }
    if (art) artWaiting = false;
    busy = true;
    $('#p3Load').disabled = true;
    buttons(false);
    said('');
    notes([]);
    status('Reading', 'wait');
    message(shown.length ? '' : 'Reading the stones in the drawing.');
    try {
      const r = read || await window.P3Host.call('readStone', {});
      read = null;
      const stones = (r && r.stones) || [];
      const designs = stones.some(s => (s.faces || []).some(f => f.design));
      const preNotes = [];
      const arts = art ? await faceArt(r, stones, preNotes, fresh) : {};
      status('Building', 'wait');
      if (!shown.length) message('Building the stones in 3D.');
      await window.P3Engine.start();
      const T = window.P3Engine.THREE();
      if (!view) {
        view = window.P3View.create($('#p3Stage'), T);
        if (!view) throw Object.assign(new Error('The 3D view is not available on this PC: the graphics card gave no 3D. Restart CorelDRAW and try again.'), { stop: true });
        view.onLost = lost => { if (lost) { status('Stopped', 'bad'); message('The 3D view stopped. It comes back by itself in a moment; if it does not, close and open the 3D Proof.', 'bad'); } else { status('Shown', 'good'); message(''); } };
      }
      const built = [], more = [].concat((r && r.notes) || [], preNotes), flat = [];
      const many = stones.length > 1;
      for (const s of stones) {
        const vecs = arts[s.stone] || [];
        const mine = window.P3Vec ? window.P3Vec.withPictures(vecs, PICS, s.stone) : vecs;
        const b = await window.P3Engine.build(Object.assign({}, s, { wantFaces: mine.length > 0 }));
        if (b.skip) { more.push(b.skip); continue; }
        more.push(...(b.notes || []));
        if (mine.length) {
          const name = many ? (s.name || 'Stone') : null;
          if (!b.faces) more.push((name ? '"' + name + '": ' : '') + 'The face page designs could not be placed on this stone (details in the log).');
          else {
            const d = await window.P3Map.dress(b, mine, { T: window.P3Engine.THREE(), canvas: window.P3Engine.canvas, name });
            if (window.P3Vec) window.P3Vec.flatFaces(d.dropped, s.stone).forEach(x => {
              const v = vecs.find(a => a.key === x.key);
              if (v && v.vec) flat.push(Object.assign(x, { hash: v.vec.hash }));
            });
            if (d.placed.length) more.push((name ? '"' + name + '": d' : 'D') + 'esigns on ' + d.placed.join(', ') + '.');
            more.push(...d.notes);
          }
        }
        built.push({ id: s.stone, name: s.name, kind: [s.itemType, b.item && b.item.name, b.item && b.item.id].filter(Boolean).join(' '),
          tier: window.P3Stack.tierOf(s.tier, s.roles, b.item), group: b.group, min: b.box.min, max: b.box.max });
      }
      // round 14: the designs load by themselves (the page opens with them and loads again when the drawing changes), so
      // the old "Click Load Again" note is no longer given
      if (!built.length) {
        view.show([]); shown = [];
        // round 14 review: the drawing's mark is kept here too, so the next "changed" with the same mark does not load again
        last = { order: (r && r.order) || null, drawing: (r && r.drawing) || null };
        autoKept = 0;
        status('Not shown', 'bad');
        message('No stone could be shown.', 'bad');
        notes(more);
        return;
      }
      const lay = window.P3Stack.layout(built);
      view.show(built.map(b => ({ group: b.group, move: lay.moves[b.id] })), { keepView: auto && shown.length > 0 });
      shown = built;
      last = { order: (r && r.order) || null, drawing: (r && r.drawing) || null };
      autoKept = 0;
      const size = lay.max.map((v, k) => v - lay.min[k]);
      const inch = v => (Math.round(v * 8) / 8).toString();
      $('#p3What').textContent = (built.length === 1 ? built[0].name : built.length + ' stones: ' + built.map(b => b.name).join(', '))
        + ' · ' + inch(size[0]) + ' × ' + inch(size[2]) + ' × ' + inch(size[1]) + ' in';
      status('Shown', 'good');
      message('');
      notes(more, flat);
      buttons(true);
    } catch (err) {
      console.error(err);
      // round 14: the drawing changed between reading the stones and reading their designs (the owner is still editing):
      // read again quietly, a few times, instead of asking for Load Again
      if (err && err.stop && err.message === DRAWING_CHANGED && again < 3) {
        retry = again + 1;
        return;
      }
      // round 14 review: an automatic reload that fails while stones are on screen (the owner kept editing, or an error)
      // keeps the stones shown as they were and tries again later, instead of emptying the view. A plain no other than a
      // changed drawing (no drawing open, the stone deleted ...) still clears the view below, and a Load Again click that
      // fails behaves as before
      if (auto && shown.length && !(err && err.stop && err.message !== DRAWING_CHANGED)) {
        status('Shown', 'good');
        message('');
        buttons(true);
        changedWaiting = true;
        kept = true;
        return;
      }
      status('Not shown', 'bad');
      message(err && err.stop ? err.message : 'The stones could not be shown (details in the log). Click Load Again.', err && err.stop ? '' : 'bad');
      if (err && err.stop) {
        // refused (no drawing open, no stone ...): the last drawing's stones are not left on screen behind the words
        if (view) view.show([]);
        shown = [];
        last = { order: null, drawing: null };
        $('#p3What').textContent = '';
      } else if (shown.length) buttons(true);
    } finally {
      busy = false;
      acts();
      if (retry) { const n = retry; setTimeout(() => load({ art, again: n, fresh, auto }), 300); }
      else if (artWaiting) { artWaiting = false; setTimeout(() => load({ art: true, fresh: true }), 0); }
      else if (kept) {
        // a kept view is read again after a pause, at most a few times in a row (no endless loop when it keeps failing;
        // the docker's next "changed" tries again anyway)
        if (++autoKept <= 3) setTimeout(() => { if (changedWaiting) onChanged(); }, 2000);
      }
      else if (changedWaiting) setTimeout(onChanged, 0);
    }
  }

  // ------------------------------------------------------------------ round 14: the drawing changed (Proof3DDocker)
  // Owner, 2026-12-08: the face pages' designs (and designs drawn on the main page's face views, which link to them) show
  // on the 3D stone by themselves. Some time after the owner's last edit the add-on says "changed"; the stones are read
  // (no pictures made) and loaded again with their designs only when the drawing's mark changed. Skipped while the
  // stones are being read or a file saved, or while the page is not on screen; such a change is taken up afterwards.
  let changedWaiting = false, reading = false;
  // round 14 review: automatic reloads that failed in a row while the stones shown were kept (load)
  let autoKept = 0;
  async function onChanged() {
    const what = window.P3Stack.whenChanged({ busy: busy || reading, saving, hidden: document.hidden });
    if (what === 'skip') { changedWaiting = true; return; }
    changedWaiting = false;
    reading = true;
    let r = null, failed = false;
    try { r = await window.P3Host.call('readStone', {}); }
    catch (err) { failed = true; }
    finally { reading = false; }
    // a refusal (the drawing closed, its stone deleted): load again so the page says it, when something is on screen
    if (failed) { if (shown.length || last.drawing) load({ art: true, auto: true }); return; }
    // round 14 review: the stones just read are handed to load, so they are not read again
    if (window.P3Stack.afterRead(last.drawing, r && r.drawing)) load({ art: true, auto: true, read: r });
  }

  async function startPage() {
    document.querySelectorAll('[data-view]').forEach(b => b.addEventListener('click', () => { if (view) view.view(b.dataset.view); }));
    $('#p3Load').addEventListener('click', () => load({ art: true, fresh: true }));
    $('#p3Save').addEventListener('click', savePicture);
    $('#p3Ar').addEventListener('click', makeAr);
    $('#p3Help').addEventListener('click', () => window.P3Host.help());
    // the builder builds only while this page is on screen (a docker tab behind another gets no animation frames)
    window.P3Engine.setOnWait(off => {
      if (off) { status('Waiting', 'wait'); message('Waiting for the 3D Proof to be on screen.'); }
      else { status('Building', 'wait'); message(shown.length ? '' : 'Building the stones in 3D.'); }
    });
    window.P3Host.on('load', () => load({ art: true, fresh: true }));
    // round 14: the drawing changed (the add-on says so some time after the last edit); a change heard while the page was
    // not on screen is taken up when it is shown again
    window.P3Host.on('changed', () => onChanged());
    document.addEventListener('visibilitychange', () => { if (!document.hidden && changedWaiting) onChanged(); });
    window.P3Host.on('locked', p => DCPage.lockedNote(p.message || 'DeepCarve is locked.', () => window.P3Host.signIn(), 'sec'));
    buttons(false);
    if (!window.P3Host.inHost) { status('Not shown', 'bad'); message('The 3D Proof works inside CorelDRAW only.'); return; }
    window.P3Host.ready();
    let fromMenu = false;
    try {
      const h = await window.P3Host.call('hello', {});
      window.P3Engine.setSettings(h && h.settings);
      fromMenu = !!(h && h.fromMenu);
      if (h && h.locked) {
        status('Locked', 'bad');
        message('The 3D Proof needs an active DeepCarve subscription.');
        DCPage.lockedNote('DeepCarve is locked: no active subscription. Sign in to use the 3D Proof.', () => window.P3Host.signIn(), 'sec');
        $('#p3Load').disabled = false;
        return;
      }
    } catch (err) { console.error(err); }
    // round 14 (owner, 2026-12-08): the face designs load by themselves however the page was opened (by DeepCarve >
    // 3D Proof, or by CorelDRAW starting with the docker open); before, only the menu click read them
    load({ art: true, fresh: true });
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', startPage); else startPage();
})();
