/* The Band window (ui/band/band.html; Tools\Bands\BandDocker.cs and BandWindow.cs; docs\BandBuilder-Plan.md B5 step 6,
 * 2026-12-14). Select the die or tablet (or its face page) and the window works on it; select a band and the window opens it
 * to be changed. Every change of a setting asks the add-on for a new preview: an SVG worked out in pure C#, so CorelDRAW
 * is never called while a box is typed in. While a section is drawn in its frame, the add-on sends a new preview by itself
 * (after the drawing settles). Show on drawing puts a temporary preview on the stone; Build band draws the real band (one
 * undo step).
 * Owner, 2026-12-14: the pattern finish and the fitting are chosen per band; "After placing the band we will add in the
 * name", so there is no name gap and no name command here.
 */
(function () {
  'use strict';
  const host = window.chrome && window.chrome.webview;
  const $ = id => document.getElementById(id);

  const calls = DCCall.create({
    post: text => host.postMessage(text),
    offline: () => { if (host) return null; const e = new Error('The Band window works inside CorelDRAW only.'); e.stop = true; return e; },
    noAnswer: 'The add-on did not answer.',
    onLocked: message => DCPage.lockedNote(message, () => post({ type: 'signIn' }))
  });
  function call(action, args) { return calls.call('bd', action, args); }
  function post(o) { if (host) { try { host.postMessage(JSON.stringify(o)); } catch (e) { /* closing */ } } }

  const OWN = '__own';
  const state = {
    s: null,            // the window's settings (BandPreview.RecordFrom reads them)
    target: null,       // { kind: 'piece' | 'band', name, key } or null
    editing: false,     // the target is a band: Build changes it
    busy: false,
    showOn: false
  };

  // ------------------------------------------------------------------ words

  function say(text, kind) {
    const n = $('bdSaid');
    n.textContent = text || ''; n.hidden = !text; n.className = 'bdsaid' + (kind ? ' ' + kind : '');
  }

  function notes(list) {
    const n = $('bdNotes');
    n.textContent = '';
    (list || []).forEach(t => n.appendChild(DCPage.el('li', null, t)));
    n.hidden = !(list && list.length);
  }

  function showTarget() {
    const t = state.target;
    $('bdTarget').textContent = t ? t.name : 'No stone selected';
    $('bdBuild').textContent = state.editing ? 'Change band' : 'Build band';
    $('bdBuild').disabled = !t || state.busy;
  }

  // ------------------------------------------------------------------ the settings in the boxes

  const NUMBERS = [['bdOffset', 'offset', 0, 48], ['bdY', 'y', 0, 240], ['bdHeight', 'height', 0.05, 96],
                   ['bdGap', 'gap', 0, 48], ['bdLength', 'sectionLength', 0.25, 240],
                   ['bdWrapFront', 'wrapFront', 0, 240], ['bdWrapBack', 'wrapBack', 0, 240]];

  function radio(name) { const r = document.querySelector('input[name="' + name + '"]:checked'); return r ? r.value : null; }
  function setRadio(name, value) { document.querySelectorAll('input[name="' + name + '"]').forEach(r => { r.checked = r.value === value; }); }
  function num(v) { return (Math.round(Number(v) * 10000) / 10000).toString(); }

  function fill(s) {
    setRadio('place', s.place === 'straight' ? 'straight' : 'top');
    setRadio('fill', s.fill === 'pattern' ? 'pattern' : 'plain');
    setRadio('fit', s.fit === 'exact' ? 'exact' : 'whole');
    setRadio('finish', s.finish === 'sunk' ? 'sunk' : 'raised');
    setRadio('wrap', s.wrap === 'part' || s.wrap === 'all' ? s.wrap : 'none');
    NUMBERS.forEach(([id, key]) => { const n = $(id); n.value = s[key] == null ? '' : num(s[key]); n.classList.remove('bad'); });
    $('bdMirror').checked = !!s.mirror;
    $('bdShapeCarved').checked = !!s.shapeCarved;
    $('bdSource').value = s.source === 'own' ? OWN : (s.builtin || '');
    arrange();
  }

  // reads the boxes into state.s; false (and the box marked) when a box holds no good number
  function read() {
    const s = state.s;
    let ok = true;
    s.place = radio('place') || 'top';
    s.fill = radio('fill') || 'plain';
    s.fit = radio('fit') || 'whole';
    s.finish = radio('finish') || 'raised';
    // a band wraps only from a tablet's end face page (B5 step 8): elsewhere the choice is hidden and the band does not wrap
    s.wrap = state.target && state.target.end ? (radio('wrap') || 'none') : 'none';
    s.mirror = $('bdMirror').checked;
    s.shapeCarved = $('bdShapeCarved').checked;
    const src = $('bdSource').value;
    if (src === OWN) s.source = 'own'; else { s.source = 'builtin'; s.builtin = src; }
    for (const [id, key, min, max] of NUMBERS) {
      const n = $(id);
      if (n.closest('[hidden]')) { n.classList.remove('bad'); continue; }
      const v = DCLength.parse(n.value);
      const good = v != null && v >= min && v <= max;
      n.classList.toggle('bad', !good);
      if (good) s[key] = v;
      else { ok = false; say((v == null ? DCLength.MESSAGE : 'Type a number from ' + min + ' to ' + max + '.') + ' (' + n.parentNode.firstChild.textContent.trim() + ')', 'bad'); }
    }
    return ok;
  }

  // shows only what the choices need
  function arrange() {
    const place = radio('place');
    document.querySelectorAll('[data-when]').forEach(n => { n.hidden = n.getAttribute('data-when') !== place; });
    const pattern = radio('fill') === 'pattern';
    $('bdPattern').hidden = !pattern;
    const own = $('bdSource').value === OWN;
    $('bdOwn').hidden = !own;
    const s = state.s || {};
    $('bdShowSection').hidden = !(own && s.sectionId);
    $('bdNewSection').textContent = own && s.sectionId ? 'Design a new section' : 'Design my own section';
    const end = !!(state.target && state.target.end), wrap = radio('wrap') || 'none';
    $('bdWrapBox').hidden = !end;
    document.querySelectorAll('[data-wrap]').forEach(n => {
      const w = n.getAttribute('data-wrap');
      n.hidden = !(w === wrap || (w === 'wrap' && wrap !== 'none'));
    });
    const hasCentre = !!s.centreId;
    $('bdNewCentre').hidden = hasCentre;
    $('bdShowCentre').hidden = !hasCentre;
    $('bdNoCentre').hidden = !hasCentre;
  }

  // ------------------------------------------------------------------ the preview

  let previewTimer = null, showTimer = null, previewSeq = 0;

  function changed() {
    arrange();
    clearTimeout(previewTimer);
    previewTimer = setTimeout(preview, 120);
  }

  async function preview() {
    if (!state.s) return;
    if (!read()) return;
    const seq = ++previewSeq;
    try {
      const r = await call('preview', { settings: state.s });
      if (seq !== previewSeq) return;      // an older answer
      render(r);
      if (state.showOn) showSoon();
    } catch (e) { say(e.message, 'bad'); }
  }

  function render(r) {
    if (!r) return;
    const box = $('bdPreview');
    box.textContent = '';
    if (r.svg) { const n = DCPage.svg(r.svg); if (n) box.appendChild(n); }
    const sum = $('bdSummary');
    sum.textContent = r.refusal || r.summary || '';
    sum.className = 'bdsummary' + (r.refusal ? ' bad' : '');
    notes(r.notes);
    // owner, 2026-12-14 (answer 6): a band is priced by its running length (a wrapped band once, round the faces it covers)
    $('bdRun').textContent = typeof r.length === 'number' && r.length > 0
      ? 'Priced by its running length: ' + (Math.round(r.length / 12 * 100) / 100).toFixed(2) + ' ft (' + (Math.round(r.length * 100) / 100) + ' in).'
      : 'Priced by its running length.';
    $('bdBuild').disabled = !state.target || state.busy || !!r.refusal;
    if (!r.refusal && $('bdSaid').classList.contains('bad')) say('');
  }

  // Show on drawing: drawn again a little after the last change (each one is an undo step in CorelDRAW)
  function showSoon() {
    clearTimeout(showTimer);
    showTimer = setTimeout(async () => {
      if (!state.showOn || !state.target) return;
      try { await call('show', { settings: state.s, on: true }); }
      catch (e) { say(e.message, 'bad'); }
    }, 600);
  }

  // ------------------------------------------------------------------ the selection

  async function look() {
    try { took(await call('look', {})); }
    catch (e) { say(e.message, 'bad'); }
  }

  function took(r) {
    if (!r) return;
    const before = state.target ? state.target.key : null;
    state.target = r.target || null;
    if (r.settings && (!state.editing || before !== (state.target && state.target.key))) {
      state.s = Object.assign({}, state.s, r.settings);
      fill(state.s);
    }
    state.editing = !!(r.edit && state.target && state.target.kind === 'band');
    showTarget();
    arrange();
    if (r.said) say(r.said, r.old ? 'bad' : null);
    else if ($('bdSaid').textContent && !$('bdSaid').classList.contains('good')) say('');
    if (!state.target || before !== state.target.key || r.settings) changed();
  }

  // ------------------------------------------------------------------ the buttons

  async function newFrame(centre) {
    if (!state.target) { say('Select the die or tablet the band goes on first.', 'bad'); return; }
    if (!read()) return;
    try {
      const r = await call('section', { centre, length: centre ? Math.max(0.25, state.s.height) : state.s.sectionLength, height: state.s.height });
      if (centre) state.s.centreId = r.id;
      else { state.s.sectionId = r.id; state.s.source = 'own'; $('bdSource').value = OWN; }
      say(r.said, 'good');
      changed();
    } catch (e) { say(e.message, 'bad'); }
  }

  async function selectFrame(id) {
    try { await call('selectFrame', { id }); }
    catch (e) { say(e.message, 'bad'); }
  }

  async function build() {
    if (!state.target || state.busy) return;
    if (!read()) return;
    state.busy = true; showTarget();
    try {
      const r = await call('build', { settings: state.s });
      say(r.said, 'good');
      notes(r.notes);
      if (state.showOn) { state.showOn = false; $('bdShowOn').checked = false; }   // the build took the preview off the drawing
    } catch (e) { say(e.message, 'bad'); }
    finally { state.busy = false; showTarget(); }
  }

  async function toggleShow() {
    state.showOn = $('bdShowOn').checked;
    clearTimeout(showTimer);
    if (state.showOn) {
      if (!read()) { $('bdShowOn').checked = state.showOn = false; return; }
      try { await call('show', { settings: state.s, on: true }); }
      catch (e) { say(e.message, 'bad'); $('bdShowOn').checked = state.showOn = false; }
    } else {
      try { await call('show', { settings: state.s, on: false }); } catch (e) { say(e.message, 'bad'); }
    }
  }

  // ------------------------------------------------------------------ start

  function wire() {
    document.querySelectorAll('input[type=radio], #bdMirror, #bdShapeCarved').forEach(n => n.addEventListener('change', changed));
    NUMBERS.forEach(([id]) => $(id).addEventListener('input', changed));
    $('bdSource').addEventListener('change', changed);
    $('bdNewSection').addEventListener('click', () => newFrame(false));
    $('bdNewCentre').addEventListener('click', () => newFrame(true));
    $('bdShowSection').addEventListener('click', () => selectFrame(state.s.sectionId));
    $('bdShowCentre').addEventListener('click', () => selectFrame(state.s.centreId));
    $('bdNoCentre').addEventListener('click', () => { state.s.centreId = ''; changed(); });
    $('bdBuild').addEventListener('click', build);
    $('bdShowOn').addEventListener('change', toggleShow);
    $('bdHelp').addEventListener('click', () => post({ type: 'openHelp' }));
  }

  function fillSources(builtins) {
    const sel = $('bdSource');
    sel.textContent = '';
    (builtins || []).forEach(b => sel.appendChild(DCPage.h('option', { value: b.key }, b.name)));
    sel.appendChild(DCPage.h('option', { value: OWN }, 'My own section'));
  }

  async function start() {
    wire();
    if (host) host.addEventListener('message', e => {
      const m = DCCall.parse(e.data);
      if (!m || calls.reply(m)) return;
      if (m.type !== 'event' || m.panel !== 'bd') return;
      if (m.name === 'selection') look();
      else if (m.name === 'preview') { render(m.payload); if (state.showOn) showSoon(); }
    });
    try {
      const r = await call('hello', {});
      fillSources(r.builtins);
      state.s = Object.assign({}, r.defaults);
      fill(state.s);
      post({ type: 'ready' });
      took(r.look);
    } catch (e) {
      say(e.message, 'bad');
      showTarget();
    }
  }

  start();
})();
