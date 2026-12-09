/* Finishes & colors tab of the DeepCarve Tools docker (split from the Granite tab 2026-12-05; C#: Tools/Fills/FillsPanel.cs,
 * the same "fills" panel the Granite tab calls).
 * The finish picker (Polished, Steeled, Dusted, Sawn, Rock Pitch, Starburst, the Shape Builder's words: the shade chooses the texture;
 * works on every selected shape, granite or not, with the granite picked in the Granite tab), the Paint colors (the owner's Lithichrome colors, metallic
 * paints, gold, silver and copper leaf; they replaced the stain colors), and the other finish and paint tools
 * (Finish swatch, Save paint palette). The granite itself is picked in the Granite tab.
 */
(function () {
  'use strict';
  const { h, call, note, act, sec } = DCT;
  const P = 'fills';

  let root, state = null, finishBox, finishFrom, paintBox;

  function mount(el) {
    root = el;
    finishBox = h('div', { class: 'fills-finishes', role: 'group', 'aria-label': 'Granite finish' });
    finishFrom = h('p', { class: 'thelp', style: { margin: '6px 0 0' } });
    paintBox = h('div', { class: 'fills-paints' });

    root.append(
      sec('Granite finish', { tip: 'Click a finish to give every selected shape that finish, granite or not: color artwork, black and white shapes, pictures, painted lettering and text too. Granite shapes keep their granite; the others get the granite picked in the Granite tab. With no granite picked yet they get the flat shade of the finish (the color dot under each finish) and the granite goes on when you apply one. Asks before changing black cut lettering. Text stays text, so raised or polished letters keep their font.', article: 'paints-finishes' },
        finishBox, finishFrom),
      sec('Paint colors', { tip: 'Click a color to paint the selected lettering or carving: the Lithichrome colors, the metallic paints, or gold, silver or copper leaf. Text stays text. Granite pieces keep their granite. The proof lists the paint next to the cut type.', article: 'paints-finishes' }, paintBox),
      sec('More', { tip: 'Finish swatch gives a face a finish picture (blued frost, steel-shot frost, stippled, bush-hammered, rock pitch edge, buffed). Which granite? shows the granite, finish and paint of the one selected shape.', article: 'paints-finishes' },
        h('div', { class: 'tbtns two' },
          h('button', { class: 'btn-sec', type: 'button', title: 'Give the selected face a finish picture: blued frost, steel-shot frost, stippled, bush-hammered (axed), rock pitch edge or buffed polish.', onclick: e => tool(e.currentTarget, 'fills.finish-swatch') }, 'Finish swatch'),
          h('button', { class: 'btn-sec', type: 'button', title: 'Show the granite, finish and paint of the one selected shape.', onclick: e => act(e.currentTarget, P, 'which', {}, r => { if (r && r.note) note(r.note); }) }, 'Which granite?'),
          h('button', { class: 'btn-sec', type: 'button', title: 'Save the paint colors as a CorelDRAW palette (Documents\\DeepCarve\\Palettes\\DeepCarve paints.xml).', onclick: e => tool(e.currentTarget, 'lettering.paint-palette') }, 'Save paint palette'),
          h('button', { class: 'btn-sec', type: 'button', title: 'Pick the granite in the Granite tab.', onclick: () => DCT.show('fills') }, 'Granite tab'))));

    DCT.on(P, 'library', () => load());
    load();
  }

  async function load() {
    try { state = await call(P, 'colors'); }
    catch (e) {
      finishBox.textContent = ''; paintBox.textContent = '';
      finishBox.append(h('p', { class: 'thelp', style: { margin: 0 } }, e.message));
      return;
    }
    drawFinishes(); drawPaints();
  }

  // ------------------------------------------------------------------ the finish picker

  // the finish's flat shade: the color C# sends (blue grays since 2026-12-06, or gray: setting Finish shades); a gray from k if none
  function shadeCss(f) { if (f.hex) return f.hex; const v = Math.round(255 * (1 - f.k / 100)); return 'rgb(' + v + ',' + v + ',' + v + ')'; }

  function drawFinishes() {
    finishBox.textContent = '';
    const list = (state && state.finishes) || [];
    if (!list.length) { finishBox.append(h('p', { class: 'thelp', style: { margin: 0 } }, 'The finishes could not be read.')); }
    list.forEach(f => {
      // the last granite's picture for the finish over the finish's shade (the shade shows when there is no picture)
      const look = { backgroundColor: shadeCss(f) };
      if (f.img) look.backgroundImage = 'url("' + f.img + '")';
      finishBox.append(h('button', {
        type: 'button', class: 'fills-fin', title: f.help + '\nClick to give every selected shape this finish (granite or not).',
        'aria-label': f.help, onclick: e => setFinish(e.currentTarget, f) },
        h('span', { class: 'fills-fin-look', style: look }),
        h('span', { class: 'fills-fin-name' }, f.name),
        h('span', { class: 'fills-fin-k', title: 'The flat shade this finish gets on a drawing with no granite picture.' },
          h('span', { style: { display: 'inline-block', width: '8px', height: '8px', borderRadius: '50%', background: shadeCss(f), border: '1px solid rgba(0,0,0,.3)', marginRight: '4px', verticalAlign: 'middle' } }),
          'shade')));
    });
    finishFrom.textContent = state && state.granite
      ? 'Pictures of ' + state.granite + ', the granite picked last in the Granite tab. Selected shapes that are not granite yet get it.'
      : 'Pick a granite in the Granite tab to see its finishes here. Until then a finish gives the selected shapes its shade.';
  }

  function setFinish(button, f) {
    act(button, P, 'finish', { finish: f.id }, r => { if (r && r.note) note(r.note); });
  }

  // ------------------------------------------------------------------ paint colors (replaced the stain colors, 2026-12-05)

  // Plain: Black and White (owner Q9-1, 2026-12-08: in the main Paint tool too; emblem plan round 5, 2026-12-09)
  const PAINT_GROUPS = [['Lithichrome', 'Lithichrome'], ['Metallic', 'Metallic paint'], ['Leaf', 'Leaf'], ['Plain', 'Black and white']];

  function drawPaints() {
    paintBox.textContent = '';
    const list = (state && state.paints) || [];
    if (!list.length) { paintBox.append(h('p', { class: 'thelp', style: { margin: 0 } }, 'The paint colors could not be read.')); return; }
    PAINT_GROUPS.forEach(([kind, label]) => {
      const items = list.filter(p => p.kind === kind);
      if (!items.length) return;
      const row = h('div', { class: 'fills-swatches', role: 'group', 'aria-label': label });
      items.forEach(p => row.append(h('button', {
        type: 'button', class: 'fills-sw', 'aria-pressed': String(p.name === state.paintLast),
        title: p.label + (kind === 'Leaf' ? '' : ' · ' + p.hex.toUpperCase()) + '\nClick to paint the selected lettering or carving.',
        'aria-label': 'Paint ' + p.label, onclick: e => paint(e.currentTarget, p) },
        h('span', { class: 'tswatch', style: { background: p.css } }))));
      paintBox.append(h('div', { class: 'fills-paint' }, h('div', { class: 'fills-paint-head' }, h('b', {}, label)), row));
    });
    paintBox.append(h('div', { class: 'tbtns' },
      h('button', { class: 'btn-sec', type: 'button', title: 'The selected lettering or carving goes back to its finish shade or black.', onclick: e => act(e.currentTarget, P, 'unpaint', {}, r => { if (r && r.note) note(r.note); }) }, 'Take the paint off')));
  }

  function paint(button, p) {
    act(button, P, 'paint', { name: p.name }, r => {
      if (!r) return;
      if (r.paintLast) { state.paintLast = r.paintLast; drawPaints(); }
      if (r.note) note(r.note);
    });
  }

  function tool(button, id) { act(button, P, 'tool', { id }); }

  // each time the tab opens: the granite picked last may have changed in the Granite tab
  DCT.panel('finishes', { mount, shown() { if (root && state) load(); } });
})();
