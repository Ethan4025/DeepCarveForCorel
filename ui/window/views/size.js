/* DeepCarve window: the Size and position block. The same block on every selection that has an object
 * (granite piece, text, panel, lines and shapes, mixed): W, H with the keep-proportions lock, X, Y, the 9-point
 * anchor (not on panels: they grow from the middle), Rotate, Flip horizontal, Flip vertical.
 * set fields: size.w, size.h, size.x, size.y, size.rot (args keep, anchor), size.flip ("h" or "v").
 * Also the "mixed" and "many" kinds, which show only this block.
 */
(function () {
  'use strict';
  const { h, svg } = WIN;
  const ui = () => WIN.ui;

  const FLIP_H = '<svg width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.3" stroke-linejoin="round"><path d="M8 1.5v13" stroke-dasharray="2 1.5"/><path d="M6 4L1.5 12H6z"/><path d="M10 4l4.5 8H10z" fill="currentColor" fill-opacity=".25"/></svg>';
  const FLIP_V = '<svg width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.3" stroke-linejoin="round"><path d="M1.5 8h13" stroke-dasharray="2 1.5"/><path d="M4 6l8-4.5V6z"/><path d="M4 10l8 4.5V10z" fill="currentColor" fill-opacity=".25"/></svg>';
  const ANCHOR_NAMES = ['Top left', 'Top middle', 'Top right', 'Middle left', 'Middle', 'Middle right', 'Bottom left', 'Bottom middle', 'Bottom right'];

  function lockBtn() {
    const S = WIN.S;
    const b = h('button', { type: 'button', class: 'lock' + (S.keep ? '' : ' off'),
      title: S.keep ? 'Keep proportions: Locked (W and H change together). Click to unlock.' : 'Keep proportions: Unlocked (W and H change on their own). Click to lock.',
      'aria-label': 'Keep proportions ' + (S.keep ? 'locked' : 'unlocked'), 'aria-pressed': String(S.keep), html: S.keep ? ui().LOCK_ON : ui().LOCK_OFF });
    b.addEventListener('click', () => { S.keep = !S.keep; WIN.remember('keep', S.keep); WIN.render(); });
    return b;
  }

  function anchor() {
    const S = WIN.S;
    const box = h('span', { class: 'anchor', role: 'radiogroup', 'aria-label': 'Change from this point' });
    for (let i = 0; i < 9; i++) {
      const b = h('button', { type: 'button', class: i === S.anchor ? 'on' : '', title: 'From: ' + ANCHOR_NAMES[i], role: 'radio', 'aria-checked': String(i === S.anchor), 'aria-label': ANCHOR_NAMES[i] });
      b.addEventListener('click', () => { S.anchor = i; WIN.remember('anchor', i); WIN.render(); });
      box.append(b);
    }
    return box;
  }

  // sizeBlock(view.size, { panel: true }) -> a section
  function sizeBlock(size, o) {
    o = o || {};
    size = size || {};
    const fromMiddle = !!(o.panel || size.fromMiddle);
    const f = WIN.fields, u = WIN.units();
    const kids = [
      h('div', { class: 'row' }, h('label', { class: 'short' }, 'W'), f.num('size.w', size.w, { label: 'Width' }), h('span', { class: 'unit' }, u),
        h('label', { class: 'auto' }, 'H'), f.num('size.h', size.h, { label: 'Height' }), h('span', { class: 'unit' }, u), lockBtn()),
      h('div', { class: 'row' }, h('label', { class: 'short' }, 'X'), f.num('size.x', size.x, { label: 'X', title: fromMiddle ? 'X of the middle' : null }), h('span', { class: 'unit' }, u),
        h('label', { class: 'auto' }, 'Y'), f.num('size.y', size.y, { label: 'Y', title: fromMiddle ? 'Y of the middle' : null }), h('span', { class: 'unit' }, u))
    ];
    if (!fromMiddle) kids.push(ui().row('From', anchor()));
    const flip = (dir, pic, tip) => {
      const b = h('button', { type: 'button', class: 'sqb', title: tip, 'aria-label': tip });
      b.append(svg(pic));
      b.addEventListener('click', () => WIN.edit('size.flip', dir, tip));
      return b;
    };
    kids.push(ui().row('Rotate', f.num('size.rot', size.rot, { kind: 'deg', label: 'Rotate' }), h('span', { class: 'unit' }, '°'),
      flip('h', FLIP_H, 'Flip horizontal'), flip('v', FLIP_V, 'Flip vertical')));
    return ui().sec('Size and position', o.panel ? WIN.help.TEXT.panelSize : null, ...kids);
  }

  WIN.sizeBlock = sizeBlock;

  // mixed selections and very big ones: size and position only
  const sizeOnly = { tabs: [{ id: 'size', label: 'Size', render: () => h('div', {}, sizeBlock(WIN.S.view.size)) }] };
  WIN.views = WIN.views || {};
  WIN.views.mixed = sizeOnly;
  WIN.views.many = sizeOnly;
})();
