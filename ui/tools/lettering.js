/* Lettering tab of the DeepCarve Tools docker (C#: Tools/Lettering/LetteringPanel.cs).
 *   Letter Size: pick or type a size (inches), the key character (H), Apply. The size list is editable and remembered.
 *   Quick edit: select one line of an inscription, Find lines; each line of that column gets a box, and typing in it
 *   updates the line in the drawing (about 300 ms after you stop typing; each edit is one undo step).
 *   Lettering styles (round 11): Save from selection, Check for merged letters, and the saved styles (Apply, Rename,
 *   Delete with a confirm box from C#). C#: Tools/Lettering/LetteringStyleTools.cs.
 */
(function () {
  'use strict';
  const { h, call, note, act, sec, tip } = DCT;
  const P = 'lettering';
  const DEBOUNCE = 300;

  let sizes = [], picked = null;
  let sizeInput, keyInput, curvesBox, sizeRow, readout, linesBox, lineIds = [];

  function inches(v) { return (Math.round(v * 1000) / 1000) + ' in'; }

  // ------------------------------------------------------------ Letter Size

  function drawSizes() {
    sizeRow.textContent = '';
    const seg = h('div', { class: 'tseg', role: 'group', 'aria-label': 'Letter sizes' });
    for (const v of sizes) {
      seg.append(h('button', {
        type: 'button', 'aria-pressed': String(picked === v),
        onclick: () => { picked = v; sizeInput.value = String(v); sizeInput.classList.remove('bad'); drawSizes(); }
      }, String(v)));
    }
    sizeRow.append(seg);
  }

  async function saveSizes(list) {
    try { const s = await call(P, 'sizes', { sizes: list.map(String) }); sizes = s.sizes; drawSizes(); return true; }
    catch (e) { note(e.message, e.stop ? '' : 'error'); return false; }
  }

  async function addSize() {
    const text = sizeInput.value.trim();
    if (!text) { note('Type a size first, then click Add to list.'); return; }
    if (DCLength.parse(text) == null) { sizeInput.classList.add('bad'); note('Letter Size: ' + DCLength.MESSAGE, 'error'); return; }
    const list = sizes.map(String).concat([text]);
    if (await saveSizes(list)) note('Added to the size list.');
  }

  async function removeSize() {
    if (picked == null) { note('Click a size in the list first, then Remove.'); return; }
    if (sizes.length <= 1) { note('Keep at least one size in the list.'); return; }
    const list = sizes.filter(v => v !== picked).map(String);
    if (await saveSizes(list)) { picked = null; drawSizes(); note('Removed from the size list.'); }
  }

  async function apply(button) {
    const size = sizeInput.value.trim();
    if (!size) { sizeInput.classList.add('bad'); note('Type or pick a letter size first.'); return; }
    if (DCLength.parse(size) == null) { sizeInput.classList.add('bad'); note('Letter Size: ' + DCLength.MESSAGE, 'error'); return; }
    const key = keyInput.value.trim();
    if (key.length !== 1) { keyInput.classList.add('bad'); note('The key character must be one letter, for example H.'); return; }
    keyInput.classList.remove('bad'); sizeInput.classList.remove('bad');
    await act(button, P, 'apply', { size, key, curves: curvesBox.checked }, r => { note(r.note); measure(); });
  }

  async function measure() {
    let m;
    try { m = await call(P, 'measure'); } catch (e) { readout.textContent = ''; return; }
    if (!m || m.kind === 'none') readout.textContent = 'Nothing selected.';
    else if (m.kind === 'curves') readout.textContent = 'No text selected. Selection height: ' + inches(m.height) + '.';
    else if (m.cap != null) readout.textContent = (m.count === 1 ? 'Selected text' : m.count + ' texts') + ': letter size about ' + inches(m.cap) + '.';
    else if (m.mixed) readout.textContent = m.count + ' texts with different letter sizes selected.';
    else readout.textContent = (m.count === 1 ? 'Selected text' : m.count + ' texts') + ': letter size not known until sized.';
  }

  function sizeSection() {
    sizeRow = h('div', { class: 'lettering-sizes' });
    sizeInput = h('input', { class: 'tinput', 'aria-label': 'Letter Size', placeholder: '1',
      oninput: () => { picked = null; drawSizes(); },
      onkeydown: e => { if (e.key === 'Enter') apply(applyBtn); } });
    keyInput = h('input', { class: 'tinput lettering-key', maxlength: '1', 'aria-label': 'Key character' });
    curvesBox = h('input', { type: 'checkbox' });
    readout = h('p', { class: 'thelp', 'aria-live': 'polite' });
    const applyBtn = h('button', { class: 'btn-navy', type: 'button', onclick: () => apply(applyBtn) }, 'Apply');
    return sec('Letter Size', {
      tip: 'Select the lettering, pick or type a size, then Apply. The capital H (or your key character) is made exactly this tall (its capital height). Sizes are inches, typed as whole numbers or decimals, like 1 or 1.25.',
      article: 'lettering' },
      sizeRow,
      h('div', { class: 'trow' }, h('label', {}, 'Letter Size'), sizeInput, h('span', { class: 'tunit' }, 'in')),
      h('div', { class: 'trow' }, h('label', {}, 'Key character'), keyInput, h('span', { class: 'tunit' }),
        tip('The letter that is measured. H unless you change it.')),
      h('label', { class: 'tcheck' }, curvesBox, h('span', {}, 'One line of capitals already in curves'),
        tip('For lettering that is no longer text: the whole selection is scaled together so its tallest letter is the chosen height.')),
      h('div', { class: 'tbtns' }, applyBtn),
      h('div', { class: 'tbtns two' },
        h('button', { class: 'btn-sec', type: 'button', title: 'Add the typed size to the list above.', onclick: addSize }, 'Add to list'),
        h('button', { class: 'btn-sec', type: 'button', title: 'Remove the picked size from the list.', onclick: removeSize }, 'Remove from list')),
      readout);
  }

  // ------------------------------------------------------------ add lettering (tools in Tools/Lettering, run by id)

  function roleSection() {
    return sec('Add lettering', {
      tip: 'With text selected, puts the shop font for that kind of lettering on it. With nothing or a panel selected, asks for the words and places them. Fonts and heights are in Settings, Lettering. Each one is a single Ctrl+Z.',
      article: 'lettering' },
      h('div', { class: 'tbtns' },
        DCT.toolButton('lettering.role-family', 'Family name lettering in the shop font.'),
        DCT.toolButton('lettering.role-names', 'First names and dates in the shop fonts.')),
      h('div', { class: 'tbtns' },
        DCT.toolButton('lettering.role-epitaph', 'Epitaph lettering in the shop font.')));
  }

  // ------------------------------------------------------------ quick edit

  function lineBox(line) {
    const multi = line.text.includes('\n');
    const box = multi
      ? h('textarea', { class: 'tinput wide', rows: String(line.text.split('\n').length), 'aria-label': 'Line text' })
      : h('input', { class: 'tinput wide', 'aria-label': 'Line text' });
    box.value = line.text;
    const state = h('span', { class: 'lettering-state' });
    let timer = null, chain = Promise.resolve(), sent = line.text;

    function show(word, kind) { state.textContent = word; state.className = 'lettering-state ' + kind; }

    function send() {
      const text = box.value;
      if (text === sent) return;
      if (!text.trim()) { box.classList.add('bad'); show('Not updated: empty', 'bad'); return; }
      show('Updating…', 'busy');
      chain = chain.then(async () => {
        try { await call(P, 'set', { id: line.id, text }); sent = text; box.classList.remove('bad'); show('Updated', 'ok'); }
        catch (e) { box.classList.add('bad'); show('Not updated', 'bad'); note(e.message, e.stop ? '' : 'error'); }
      });
    }

    box.addEventListener('input', () => { clearTimeout(timer); timer = setTimeout(send, DEBOUNCE); });
    box.addEventListener('blur', () => { clearTimeout(timer); send(); });
    return h('div', { class: 'lettering-line' }, box, h('div', { class: 'lettering-meta' }, h('span', {}, line.font || ''), state));
  }

  function drawLines(lines) {
    linesBox.textContent = '';
    lineIds = lines.map(l => l.id);
    if (!lines.length) { linesBox.append(h('p', { class: 'thelp' }, 'No lines found.')); return; }
    linesBox.append(h('p', { class: 'thelp' }, lines.length === 1 ? '1 line found.' : lines.length + ' lines found, top to bottom.'));
    for (const l of lines) linesBox.append(lineBox(l));
  }

  function editSection() {
    linesBox = h('div', {});
    const find = h('button', { class: 'btn-sec', type: 'button', title: 'Select one line of an inscription first.', onclick: () => act(find, P, 'find', {}, drawLines) }, 'Find lines');
    const refresh = h('button', { class: 'btn-sec', type: 'button', title: 'Read the lines again from the drawing.', onclick: () => act(refresh, P, 'refresh', { ids: lineIds }, drawLines) }, 'Refresh');
    return sec('Quick edit', {
      tip: 'Select one line of an inscription, then click Find lines. Type in a box to change that line in the drawing; it stays centered and keeps its font, size and baseline. Each change is one Ctrl+Z. An empty box is never sent.',
      article: 'lettering' },
      h('div', { class: 'tbtns two' }, find, refresh),
      linesBox);
  }

  // ------------------------------------------------------------ lettering styles (C#: Tools/Lettering/LetteringStyleTools.cs)

  let stylesBox = null;

  function drawStyles(r) {
    if (!stylesBox || !r) return;
    stylesBox.textContent = '';
    const list = r.styles || [];
    if (!list.length) {
      stylesBox.append(h('p', { class: 'thelp' }, 'No lettering styles saved yet.'));
    } else {
      const ul = h('div', { class: 'tlist lettering-styles', role: 'list' });
      for (const s of list) ul.append(styleRow(s));
      stylesBox.append(ul);
    }
    if (r.bad && r.bad.length) stylesBox.append(h('p', { class: 'thelp' }, 'Not read: ' + r.bad.join(', ')));
  }

  function styleRow(s) {
    const row = h('div', { class: 'titem lettering-style', role: 'listitem', title: s.about + (s.saved ? '\nSaved ' + s.saved : '') });
    const name = h('span', { class: 'lettering-style-name' }, s.name);
    const applyBtn = h('button', { class: 'btn-sec', type: 'button', title: 'Put this style on the selected lettering.',
      onclick: () => act(applyBtn, P, 'style-apply', { name: s.name }, r => { if (r && r.note) note(r.note); }) }, 'Apply');
    const renameBtn = h('button', { class: 'btn-sec', type: 'button', title: 'Give this style another name.', onclick: () => rename() }, 'Rename');
    const deleteBtn = h('button', { class: 'btn-sec', type: 'button', title: 'Delete this style (its file is kept in the Deleted folder).',
      onclick: () => act(deleteBtn, P, 'style-delete', { name: s.name }, r => { if (r && r.list) { drawStyles(r.list); note('Deleted ' + s.name + '.'); } }) }, 'Delete');
    row.append(name, h('span', { class: 'spacer' }), applyBtn, renameBtn, deleteBtn);

    function rename() {
      const input = h('input', { class: 'tinput', 'aria-label': 'New name for ' + s.name });
      input.value = s.name;
      const save = h('button', { class: 'btn-sec', type: 'button', onclick: () => done() }, 'Save');
      const cancel = h('button', { class: 'btn-sec', type: 'button', onclick: () => loadStyles() }, 'Cancel');
      async function done() {
        const to = input.value.trim();
        if (!to) { input.classList.add('bad'); note('Type the new name.'); return; }
        if (to === s.name) { loadStyles(); return; }
        await act(save, P, 'style-rename', { name: s.name, to }, r => { drawStyles(r); note('Renamed to ' + to + '.'); });
      }
      input.addEventListener('keydown', e => { if (e.key === 'Enter') done(); else if (e.key === 'Escape') loadStyles(); });
      row.textContent = '';
      row.append(input, save, cancel);
      input.focus(); input.select();
    }
    return row;
  }

  async function loadStyles() {
    try { drawStyles(await call(P, 'styles')); }
    catch (e) { if (stylesBox) { stylesBox.textContent = ''; stylesBox.append(h('p', { class: 'thelp' }, e.message)); } }
  }

  function stylesSection() {
    stylesBox = h('div', {});
    const saveBtn = h('button', { class: 'btn-sec', type: 'button', title: 'Select a sample you built (letters with their fill, outline and bevel), then save its look as a style.',
      onclick: () => act(saveBtn, P, 'style-save', {}, r => { if (r && r.list) drawStyles(r.list); if (r && r.saved) note('Saved ' + r.saved + '.'); }) }, 'Save from selection');
    const checkBtn = h('button', { class: 'btn-sec', type: 'button', title: 'Check the selected lettering and its outline for letters that ran together.',
      onclick: () => act(checkBtn, P, 'style-check', {}, r => { if (r && r.note) note(r.note); }) }, 'Check for merged letters');
    return sec('Lettering styles', {
      tip: 'A lettering style keeps the look of a sample you built: the fill in the letters (granite or a finish), the outlines around them and the bevel. Save from selection reads the selected sample; Apply puts the style on the selected lettering as one Ctrl+Z and then checks that no letters ran together. Styles are kept in Documents, DeepCarve, Lettering styles.',
      article: 'lettering' },
      h('div', { class: 'tbtns two' }, saveBtn, checkBtn),
      stylesBox);
  }

  async function load() {
    try {
      const s = await call(P, 'state');
      sizes = s.sizes;
      sizeInput.value = String(s.size);
      picked = sizes.includes(s.size) ? s.size : null;
      keyInput.value = s.key;
      drawSizes();
    } catch (e) { note(e.message, 'error'); }
  }

  DCT.panel(P, {
    mount(el) {
      el.append(roleSection(), sizeSection(), editSection(), stylesSection());
      DCT.onSelection(() => { if (DCT.current === P) measure(); });
      load();
    },
    shown() { measure(); loadStyles(); }
  });
})();
