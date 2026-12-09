/* Plot tab: objects tagged to leave off the plot page (tag, put back, click to select), the plot page with
 * its options, and the exports folder. Talks to Tools/Plot/PlotPanel.cs. Lengths go to C# in inches. */
(function () {
  'use strict';
  const { h, call, note, act, sec, tip } = DCT;

  let root, listEl, countEl, tagBtn, untagBtn, folderEl;
  const opt = {};          // check boxes: border, marks, optimise (the C# key keeps its old spelling), convert
  let minInput;

  function options() {
    const o = { border: opt.border.checked, marks: opt.marks.checked, optimise: opt.optimise.checked, convert: opt.convert.checked };
    // the one rule for typed sizes (ui\common\length.js): inches, whole numbers and decimals only
    const v = DCLength.parse(minInput.value);
    if (v == null || v < 0) { minInput.classList.add('bad'); throw new Error('Outline width: ' + DCLength.MESSAGE); }
    minInput.classList.remove('bad');
    o.convertMin = v;
    return o;
  }

  function check(key, label, help) {
    const box = h('input', { type: 'checkbox' });
    box.addEventListener('change', saveOptions);
    opt[key] = box;
    return h('label', { class: 'tcheck' }, box, h('span', {}, label), tip(help));
  }

  async function saveOptions() {
    try { await call('plot', 'options', options()); } catch (e) { note(e.message, 'error'); }
  }

  function render(s) {
    if (!s) return;
    folderEl.textContent = s.folder || '';
    for (const k of ['border', 'marks', 'optimise', 'convert']) opt[k].checked = !!s.options[k[0].toUpperCase() + k.slice(1)];
    if (document.activeElement !== minInput) minInput.value = String(s.options.convertMin);

    listEl.textContent = '';
    if (s.message) {
      countEl.textContent = s.message;
    } else {
      countEl.textContent = s.tagged.length
        ? s.tagged.length + (s.tagged.length === 1 ? ' object on this page is' : ' objects on this page are') + ' left off. Click one to select it.'
        : 'Nothing on this page is left off.';
    }
    tagBtn.disabled = untagBtn.disabled = !s.selected;
    for (const t of s.tagged) {
      const back = h('button', { class: 'tlink', title: 'Put this object back on the plot page', onclick: e => {
        e.stopPropagation();
        act(back, 'plot', 'untag', { id: t.id }, r => { render(r); note('Put back on the plot page.'); });
      } }, 'Put back');
      listEl.append(h('div', { class: 'titem', role: 'button', tabindex: '0', title: t.older ? 'Tagged by the older add-on' : '',
        onclick: () => act(null, 'plot', 'select', { id: t.id }, render) },
        h('span', { class: 'plot-name' }, t.name),
        h('span', { class: 'plot-state' }, t.older ? 'Left off (older tag)' : 'Left off'),
        back));
    }
    listEl.hidden = !s.tagged.length;
  }

  async function refresh() {
    try { render(await call('plot', 'state')); } catch (e) { countEl.textContent = e.message; }
  }

  function mount(el) {
    root = el;

    // leave off
    countEl = h('p', { class: 'thelp' }, '');
    tagBtn = h('button', { class: 'btn-sec', type: 'button', title: 'Leave the selected objects off the plot page.', onclick: () => act(null, 'plot', 'tag', {}, r => { render(r); note('Left off the plot page.'); }) }, 'Leave off');
    untagBtn = h('button', { class: 'btn-sec', type: 'button', title: 'Put the selected objects back on the plot page.', onclick: () => act(null, 'plot', 'untag', {}, r => { render(r); note('Put back on the plot page.'); }) }, 'Put back');
    listEl = h('div', { class: 'tlist plot-list', hidden: true });
    root.append(sec('Leave off the plot page', {
      tip: 'Select photos, notes and other objects that should not be plotted, then click Leave off. The list shows what is left off on this page: click a row to select it.',
      article: 'plot-tools' },
      h('div', { class: 'tbtns two' }, tagBtn, untagBtn),
      countEl, listEl));

    // plot page
    minInput = h('input', { class: 'tinput', 'aria-label': 'Outline width' });
    minInput.addEventListener('change', saveOptions);
    minInput.addEventListener('keydown', e => { if (e.key === 'Enter') minInput.blur(); });
    const create = h('button', { class: 'btn-navy', type: 'button', onclick: () => {
      let o;
      try { o = options(); } catch (e) { note(e.message, 'error'); return; }
      act(create, 'plot', 'create', o, r => { if (r && r.note) note(r.note); refresh(); });
    } }, 'Make plot page');
    root.append(sec('Plot page', {
      tip: 'Copies the selection to a new last page as thin black outlines, ready for the cutter. Your design page is not changed. These choices are remembered and also used by the toolbar.',
      article: 'plot-tools' },
      check('border', 'Add corner brackets', 'Corner brackets around the plot (the same marks as Plot > Corner brackets).'),
      check('marks', 'Add alignment marks', 'Red ticks on each side of the plot.'),
      check('optimise', 'Optimize for cutting', 'Welds overlapping pieces of the same color into one cut line. Text stays text.'),
      check('convert', 'Convert thick outlines to shapes', 'Outlines thicker than the width below become shapes, so the cutter follows both edges.'),
      h('div', { class: 'trow tsub' }, h('label', {}, 'Thicker than'), minInput, h('span', { class: 'tunit' }, 'in')),
      h('div', { class: 'tbtns' }, create)));

    // exports
    folderEl = h('p', { class: 'plot-folder' }, '');
    const open = h('button', { class: 'btn-sec', type: 'button', title: 'Open the exports folder in Windows.', onclick: () => act(open, 'plot', 'open', {}) }, 'Open folder');
    root.append(sec('Exports', { tip: 'PDF, Illustrator, plotter files and pictures from the Plot tools are saved in this folder.', article: 'plot-tools' },
      folderEl,
      h('div', { class: 'tbtns' }, open)));

    let selT;
    DCT.onSelection(() => { clearTimeout(selT); selT = setTimeout(() => { if (DCT.current === 'plot') refresh(); }, 250); });
  }

  DCT.panel('plot', { mount, shown: refresh });
})();
