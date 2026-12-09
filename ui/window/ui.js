/* DeepCarve window: small builders shared by the views (views/*.js). */
(function () {
  'use strict';
  const { h, svg } = WIN;

  // a section with an uppercase title and an optional ? (helpHtml)
  function sec(title, helpHtml, ...kids) {
    const head = title == null ? null : h('div', { class: 'h' }, h('span', {}, title), helpHtml ? WIN.help.q(helpHtml, title) : null);
    return h('div', { class: 'sec' }, head, ...kids);
  }

  // a labelled row: row('Font', el, ...)
  function row(label, ...kids) {
    return h('div', { class: 'row' }, label == null ? null : h('label', {}, label), ...kids);
  }

  // a number box with its unit: numRow('Letter Size', 'text.letterSize', 3, { kind:'in' })
  function numRow(label, field, value, o) {
    o = o || {};
    return row(label, WIN.fields.num(field, value, Object.assign({ label }, o)), unit(o));
  }
  function unit(o) {
    const u = o.unit != null ? o.unit : ({ in: WIN.units(), pct: '%', deg: '°', int: '' })[o.kind || 'in'];
    return u ? h('span', { class: 'unit' }, u) : null;
  }

  // a drop-down that applies when picked
  function select(field, options, current, label, o) {
    o = o || {};
    const opts = options.map(x => typeof x === 'object' ? x : { value: x, text: x });
    const s = h('select', { 'data-field': field, 'aria-label': label || field, disabled: !!o.disabled, title: o.title || null, class: o.class || null });
    if (current == null && o.mixed !== false) s.append(h('option', { value: '', disabled: true, selected: true }, o.mixedText || 'Mixed'));
    else if (o.placeholder && !opts.some(x => x.value === current)) s.append(h('option', { value: '', disabled: true, selected: true }, o.placeholder));
    opts.forEach(x => s.append(h('option', { value: x.value, selected: x.value === current, disabled: !!x.disabled }, x.text)));
    s.addEventListener('change', () => (o.onpick ? o.onpick(s.value) : WIN.edit(field, s.value, label || field)));
    return s;
  }

  // a segmented choice that applies when clicked
  function seg(field, options, current, label, o) {
    o = o || {};
    const box = h('span', { class: 'seg' + (o.cls ? ' ' + o.cls : ''), role: 'group', 'aria-label': label || field, 'data-field': field });
    options.forEach(x => {
      const v = typeof x === 'object' ? x.value : x, t = typeof x === 'object' ? x.text : x;
      // an icon button (text is an element) is named by its tooltip
      const tip = (typeof x === 'object' && x.title) || null;
      const b = h('button', { type: 'button', class: v === current ? 'on' : '', 'aria-pressed': String(v === current), disabled: !!o.disabled, title: tip,
        'aria-label': typeof t === 'string' ? null : tip });
      b.append(t);
      b.addEventListener('click', () => {
        if (v === current && !o.always) return;
        box.querySelectorAll('button').forEach(y => { y.classList.toggle('on', y === b); y.setAttribute('aria-pressed', String(y === b)); });
        if (o.onpick) o.onpick(v); else WIN.edit(field, v, label || field);
      });
      box.append(b);
    });
    return box;
  }

  // a button; primary = the one navy button of the tab
  function btn(text, onclick, o) {
    o = o || {};
    const b = h('button', { type: 'button', class: 'btn' + (o.primary ? ' primary' : '') + (o.pressed ? ' pressed' : '') + (o.cls ? ' ' + o.cls : ''),
      title: o.title || null, disabled: !!o.disabled, 'aria-pressed': o.pressed != null ? String(!!o.pressed) : null });
    b.append(text);
    b.addEventListener('click', async () => {
      if (b.disabled) return;
      b.disabled = true;
      try { await onclick(b); } finally { b.disabled = !!o.disabled; }
    });
    return b;
  }
  const btns = (...kids) => h('div', { class: 'btns' }, ...kids);

  // a checkbox that applies when clicked
  function check(field, on, text, o) {
    o = o || {};
    const box = h('input', { type: 'checkbox', checked: !!on, 'data-field': field, disabled: !!o.disabled });
    box.addEventListener('change', () => (o.onpick ? o.onpick(box.checked) : WIN.edit(field, box.checked, text)));
    return h('label', { class: 'chk' + (o.disabled ? ' dis' : ''), title: o.title || null }, box, h('span', {}, text));
  }

  // finish tiles: Polished, Steeled, Dusted, Sawn, Rock Pitch, Starburst (lists.finishes from the host)
  function finishGrid(current, onpick) {
    const grid = h('div', { class: 'fin', role: 'group', 'aria-label': 'Finish' });
    (WIN.lists().finishes || []).forEach(f => {
      const b = h('button', { type: 'button', class: f.key === current ? 'on' : '', title: 'Puts ' + f.word + ' on now', 'aria-pressed': String(f.key === current) },
        h('i', { style: { background: f.hex } }), h('span', {}, f.word));
      b.addEventListener('click', () => {
        grid.querySelectorAll('button').forEach(x => { x.classList.toggle('on', x === b); x.setAttribute('aria-pressed', String(x === b)); });
        onpick(f);
      });
      grid.append(b);
    });
    return grid;
  }

  const LOCK_ON = '<svg width="12" height="12" viewBox="0 0 12 12" fill="none" stroke="currentColor" stroke-width="1.4"><rect x="2" y="5.5" width="8" height="5.5" rx="1"/><path d="M4 5.5V4a2 2 0 0 1 4 0v1.5"/></svg>';
  const LOCK_OFF = '<svg width="12" height="12" viewBox="0 0 12 12" fill="none" stroke="currentColor" stroke-width="1.4"><rect x="2" y="5.5" width="8" height="5.5" rx="1"/><path d="M4 5.5V4a2 2 0 0 1 3.9-.6"/></svg>';

  const ICONS = {
    page: '<rect x="3.5" y="2" width="9" height="12" rx="1"/><path d="M6 5h4M6 8h4"/>',
    order: '<path d="M3 3h10v10H3z"/><path d="M5.5 6.5h5M5.5 9.5h3"/>',
    granite: '<path d="M2.5 13.5l2-9h7l2 9z"/><path d="M6 8l1.5 2M9.5 7l1 1.5"/>',
    size: '<path d="M2.5 13.5h11M2.5 13.5v-11"/><path d="M5 11l6-6M8 5h3v3"/>',
    piece: '<path d="M4 3h8v7H4zM2.5 10h11v3.5h-11z"/>',
    font: '<path d="M3 13l4-10h2l4 10M5 9.5h6"/>',
    space: '<path d="M2 4h12M2 8h12M2 12h8"/>',
    role: '<path d="M3 4h10M5 8h6M4 12h8"/>',
    cut: '<path d="M2 5h12L8 13z"/>',
    panel: '<rect x="2" y="3" width="12" height="10" rx="1"/><rect x="4.5" y="5.5" width="7" height="5"/>',
    // an emblem (emblem plan 5.2, 2026-12-09): a small cross standing on a round rose
    emblem: '<circle cx="8" cy="10" r="4"/><path d="M8 1.5v8M5.5 4h5"/>',
    finish: '<circle cx="8" cy="8" r="5.5"/><path d="M8 2.5v11"/>',
    stroke: '<path d="M3 12c2-7 8-9 10-8"/><path d="M3 12c2-4 6-6 10-5" opacity=".5"/>',
    contour: '<rect x="4.5" y="4.5" width="7" height="7" rx="1"/><rect x="2" y="2" width="12" height="12" rx="2.5"/>',
    nodes: '<path d="M3 12C5 4 11 4 13 12"/><rect x="2" y="11" width="2.5" height="2.5"/><rect x="11.5" y="11" width="2.5" height="2.5"/><rect x="6.8" y="4" width="2.5" height="2.5"/>',
    // text alignment (the Spacing tab), lines drawn the way CorelDRAW's own alignment buttons show them
    'align-left': '<path d="M2 3.5h12M2 6.5h8M2 9.5h12M2 12.5h7"/>',
    'align-center': '<path d="M2 3.5h12M4 6.5h8M2 9.5h12M4.5 12.5h7"/>',
    'align-right': '<path d="M2 3.5h12M6 6.5h8M2 9.5h12M7 12.5h7"/>',
    'align-full': '<path d="M2 3.5h12M2 6.5h12M2 9.5h12M2 12.5h7"/>',
    'align-force': '<path d="M2 3.5h12M2 6.5h12M2 9.5h12M2 12.5h12"/>'
  };
  const icon = k => svg('<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.3" stroke-linejoin="round" aria-hidden="true">' + (ICONS[k] || ICONS.size) + '</svg>');

  WIN.ui = { sec, row, numRow, unit, select, seg, btn, btns, check, finishGrid, icon, LOCK_ON, LOCK_OFF };
})();
