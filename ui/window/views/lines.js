/* DeepCarve window, lines and shapes: Stroke, Contour, Nodes, Size tabs.
 * view.data: { curves, nodes:<number>|"many", stroke:{width|null, color:"#rrggbb"|null},
 *   contour:{size, holes:bool, corner:"square"|"round"|"bevel"|null, keep:bool}, nodePick:{count, type|null, shapeTool:bool},
 *   grouped:bool, tolerance }
 * Patch: openCount (open lines in the selection).
 * Stroke: width (stroke.width), color swatch + hex (stroke.color), open-lines word + Select open lines
 *   (lines.open-select), Stroke to Shape (lines.outline-to-shape), Remove stacked duplicates (lines.duplicates),
 *   Set stroke width (lines.width, primary).
 * Contour: the Contour box (contour.size; a minus value shrinks), the corner button (contour.corner; starts on the last
 *   one used, Square the first time), Include holes + ? (contour.holes), the little P, Keep the original (contour.keep),
 *   Apply contour (lines.contour with Ctrl: no dialog, uses these values; primary). These are remembered, not Undo steps.
 * Nodes: node type pictures (nodes.type: cusp / smooth / symmetric), Join / Break / Straight / Curved (nodes.edit),
 *   Nodes count, Tolerance (reduce.tolerance), Remove extra nodes (lines.reduce, primary).
 *   Grayed with words when no nodes are picked with the Shape tool, or when the selection is a group.
 * Size: the size block and Mirror copy (arrange.mirror).
 */
(function () {
  'use strict';
  const { h, svg } = WIN;
  const ui = () => WIN.ui;
  const NAVY = '#173C79';
  let fly = false;

  // ---------------------------------------------------------------- Stroke

  function strokeTab(d) {
    const s = d.stroke || {};
    const color = /^#[0-9a-f]{6}$/i.test(s.color || '') ? s.color.toLowerCase() : null;
    const pick = h('input', { type: 'color', class: 'cpick', value: color || '#000000', title: 'Stroke color: click to pick any color', 'aria-label': 'Stroke color' });
    pick.addEventListener('change', () => WIN.edit('stroke.color', pick.value.toUpperCase(), 'Stroke color'));
    pick.addEventListener('input', () => { const x = document.querySelector('[data-field="stroke.color"]'); if (x) x.value = pick.value.toUpperCase(); });
    const hex = WIN.fields.num('stroke.color', color ? color.toUpperCase() : null, { kind: 'text', wide: true, label: 'Stroke color', maxlength: 7,
      title: 'Stroke color as a hex number (#RRGGBB)',
      commit: (field, raw, label, sel) => {
        let v = raw.trim(); if (!v.startsWith('#')) v = '#' + v;
        if (!/^#[0-9a-f]{6}$/i.test(v)) { WIN.foot('Can\'t change: type a color as #RRGGBB', 'bad'); return false; }
        return WIN.edit(field, v.toUpperCase(), label, { sel });
      } });
    const oc = d.openCount;
    // the host's word for it (WindowStatus.OpenLines, sent with openCount); none yet: gray "Checking…"
    const openWord = oc != null && d.open && d.open.word ? { word: d.open.word, cls: d.open.cls } : null;
    return h('div', {},
      ui().sec('Stroke', null,
        ui().numRow('Stroke', 'stroke.width', s.width, { label: 'Stroke width' }),
        ui().row('Color', pick, hex)),
      ui().sec('Clean up', null,
        h('div', { class: 'row' }, WIN.status.st(openWord), ui().btn(WIN.caption('lines.open-select'), () => WIN.run('lines.open-select'), { disabled: oc === 0 })),
        ui().btns(
          ui().btn(WIN.caption('lines.outline-to-shape'), () => WIN.run('lines.outline-to-shape')),
          ui().btn(WIN.caption('lines.duplicates'), () => WIN.run('lines.duplicates')))),
      ui().btns(ui().btn(WIN.caption('lines.width'), () => WIN.run('lines.width'), { primary: true })));
  }

  // ---------------------------------------------------------------- Contour

  const CORNERS = [['square', 'Square', 'Square: sharp corner'], ['round', 'Round', 'Round: rounded corner'], ['bevel', 'Bevel', 'Bevel: corner cut off']];
  const CORNER_PATH = { square: 'M3 20V3h17', round: 'M3 20V13a10 10 0 0 1 10-10H20', bevel: 'M3 20V12.5L12.5 3H20' };
  const LINEJOIN = { square: 'miter', round: 'round', bevel: 'bevel' };
  const cornerSvg = c => svg('<svg width="20" height="20" viewBox="0 0 22 22" fill="none" aria-hidden="true">' +
    '<path d="M10 20V10H20" stroke="#9aa4b3" stroke-width="2"/>' +
    '<path d="' + CORNER_PATH[c] + '" stroke="' + NAVY + '" stroke-width="1.8" stroke-linejoin="miter" stroke-miterlimit="10"/></svg>');
  const P_OUTER = 'M12 6h17a12 12 0 0 1 0 24h-7v16H12z', P_HOLE = 'M21 12h7a6 6 0 0 1 0 12h-7z';
  function contourPreview(holes, corner) {
    const ring = holes ? P_OUTER + P_HOLE : P_OUTER, j = LINEJOIN[corner];
    return svg('<svg width="64" height="64" viewBox="0 0 56 56" aria-label="Contour preview">' +
      '<rect width="56" height="56" fill="#fff"/>' +
      '<path d="' + ring + '" fill="none" stroke="' + NAVY + '" stroke-width="7" stroke-linejoin="' + j + '" stroke-miterlimit="10"/>' +
      '<path d="' + ring + '" fill="none" stroke="#fff" stroke-width="4.6" stroke-linejoin="' + j + '" stroke-miterlimit="10"/>' +
      '<path d="' + P_OUTER + P_HOLE + '" fill="#a1aec2" fill-rule="evenodd" stroke="#1d2430" stroke-width="1"/></svg>');
  }

  function closeFly() {
    if (!fly) return;
    fly = false;
    const w = document.getElementById('cornerwrap'); if (!w) return;
    const f = w.querySelector('.fly'); if (f) f.remove();
    const b = w.querySelector('.sqb'); if (b) b.classList.remove('open');
  }
  WIN.closeFly = closeFly;
  document.addEventListener('mousedown', e => { if (fly && !e.target.closest('#cornerwrap')) closeFly(); });

  function cornerBtn(corner, disabled) {
    const cur = CORNERS.find(c => c[0] === corner) || CORNERS[0];
    const wrap = h('span', { class: 'cornerwrap', id: 'cornerwrap', 'data-field': 'contour.corner' });
    const b = h('button', { type: 'button', class: 'sqb' + (fly ? ' open' : ''), title: 'Corners: ' + cur[1] + '. Click for the others.', 'aria-label': 'Corners: ' + cur[1], 'aria-expanded': String(fly), disabled });
    b.append(cornerSvg(cur[0]));
    b.addEventListener('click', () => { fly = !fly; WIN.render(); });
    wrap.append(b);
    if (fly) {
      const f = h('span', { class: 'fly' });
      CORNERS.filter(c => c[0] !== cur[0]).forEach(([id, label, tip]) => {
        const o = h('button', { type: 'button', class: 'sqb', title: tip, 'aria-label': tip });
        o.append(cornerSvg(id));
        o.addEventListener('click', () => {
          fly = false;
          WIN.S.view.data = Object.assign({}, WIN.S.view.data, { contour: Object.assign({}, WIN.S.view.data.contour, { corner: id }) });
          WIN.render();
          WIN.edit('contour.corner', id, 'Corners: ' + label);
        });
        f.append(h('span', { class: 'fopt' }, o, label));
      });
      wrap.append(f);
    }
    return wrap;
  }

  const CONTOUR_TIP = 'Contour: a plain number grows the shape outward. Put a minus sign in front (-0.015) to shrink it inward. It starts on the last size used (the first time, the shop\'s Contour size from Settings).';

  function contourTab(d) {
    const c = d.contour || {};
    const corner = String(c.corner || 'square').toLowerCase();
    const holes = c.holes !== false;
    const grouped = !!d.grouped;
    const setLocal = patch => { WIN.S.view.data = Object.assign({}, WIN.S.view.data, { contour: Object.assign({}, WIN.S.view.data.contour, patch) }); };
    const holesTip = holes ? WIN.help.TEXT.holesOn : WIN.help.TEXT.holesOff;
    const kids = [];
    if (grouped) kids.push(h('div', { class: 'row' }, WIN.status.st('Ungroup first'), h('span', { class: 'note' }, 'Contour works on shapes, not groups.')));
    const box = h('div', { class: grouped ? 'grayed' : '' },
      h('div', { class: 'row', title: CONTOUR_TIP }, h('label', {}, WIN.caption('lines.contour')),
        WIN.fields.num('contour.size', c.size, { label: 'Contour size', title: CONTOUR_TIP, disabled: grouped }), h('span', { class: 'unit' }, WIN.units()),
        cornerBtn(corner, grouped)),
      h('div', { class: 'row' },
        ui().check('contour.holes', holes, 'Include holes', { disabled: grouped, title: holesTip.replace(/<[^>]+>/g, ''),
          onpick: v => { setLocal({ holes: v }); WIN.render(); WIN.edit('contour.holes', v, 'Include holes ' + (v ? 'on' : 'off')); } }),
        WIN.help.q(holesTip, 'Include holes')),
      h('div', { class: 'cprev', title: holesTip.replace(/<[^>]+>/g, '') }, contourPreview(holes, corner)),
      ui().check('contour.keep', !!c.keep, 'Keep the original', { disabled: grouped, title: 'On: the contour is a new shape and the original stays. Off: the shape itself changes.',
        onpick: v => { setLocal({ keep: v }); WIN.edit('contour.keep', v, 'Keep the original ' + (v ? 'on' : 'off')); } }));
    kids.push(box);
    return h('div', {},
      ui().sec(WIN.caption('lines.contour'), null, ...kids),
      ui().btns(ui().btn('Apply contour', () => WIN.run('lines.contour', WIN.caption('lines.contour')), { primary: true, disabled: grouped })));
  }

  // ---------------------------------------------------------------- Nodes

  const NODE_TYPES = [
    ['cusp', 'Cusp', 'Cusp: a sharp corner. The two handles point any way and have their own lengths.'],
    ['smooth', 'Smooth', 'Smooth: the handles sit in one straight line but can be different lengths.'],
    ['symmetric', 'Symmetric', 'Symmetric: the handles sit in one straight line and are the same length.']
  ];
  const NODE_EDITS = [
    ['join', 'Join', 'Join: two open ends become one node'],
    ['break', 'Break', 'Break: one node splits into two open ends'],
    ['straight', 'Straight', 'Make straight: the curve between two nodes becomes a straight line'],
    ['curved', 'Curved', 'Make curved: a straight line between two nodes becomes a curve']
  ];
  const nd = (x, y, fill) => '<rect x="' + (x - 2) + '" y="' + (y - 2) + '" width="4" height="4" fill="' + (fill ? NAVY : '#fff') + '" stroke="' + NAVY + '" stroke-width="1.2"/>';
  const hd = (x1, y1, x2, y2) => '<path d="M' + x1 + ' ' + y1 + 'L' + x2 + ' ' + y2 + '" stroke="' + NAVY + '" stroke-width="1.2"/><circle cx="' + x2 + '" cy="' + y2 + '" r="1.9" fill="' + NAVY + '"/>';
  const ln = (d, dash) => '<path d="' + d + '" fill="none" stroke="' + (dash ? '#9aa4b3' : '#5b6575') + '" stroke-width="1.4"' + (dash ? ' stroke-dasharray="2.5 2"' : '') + ' stroke-linecap="round"/>';
  const NODE_SVG = {
    cusp: ln('M3 4C4 12 12 12 18 21C24 19 29 15 33 7') + hd(18, 21, 12, 12) + hd(18, 21, 29, 18.2) + nd(18, 21, true),
    smooth: ln('M3 23C3 12 11 9 18 9C25 9 33 12 33 23') + hd(18, 9, 13, 9) + hd(18, 9, 33, 9) + nd(18, 9, true),
    symmetric: ln('M3 23C3 12 11 9 18 9C25 9 33 12 33 23') + hd(18, 9, 8, 9) + hd(18, 9, 28, 9) + nd(18, 9, true),
    join: ln('M3 23Q4 13 10 13') + ln('M33 23Q32 13 26 13') + nd(10, 13) + nd(26, 13) +
      '<path d="M14 10.5l2.5 2.5-2.5 2.5M22 10.5l-2.5 2.5 2.5 2.5" fill="none" stroke="' + NAVY + '" stroke-width="1.4"/>',
    break: ln('M3 22Q6 8 16 7') + ln('M33 22Q30 8 20 7') + nd(16, 7) + nd(20, 7) +
      '<path d="M13 15l-3 2.5 3 2.5M23 15l3 2.5-3 2.5" fill="none" stroke="' + NAVY + '" stroke-width="1.3"/>',
    straight: ln('M5 20Q18 -4 31 20', true) + '<path d="M5 20H31" stroke="' + NAVY + '" stroke-width="1.8"/>' + nd(5, 20) + nd(31, 20),
    curved: ln('M5 20H31', true) + '<path d="M5 20Q18 -4 31 20" fill="none" stroke="' + NAVY + '" stroke-width="1.8"/>' + nd(5, 20) + nd(31, 20)
  };
  const nodeSvg = n => svg('<svg viewBox="0 0 36 26" aria-hidden="true">' + NODE_SVG[n] + '</svg>');

  function pbtn(id, label, tip, on, disabled, onclick) {
    const b = h('button', { type: 'button', class: 'pbtn' + (on ? ' on' : ''), title: tip, 'aria-label': tip, 'aria-pressed': String(!!on), disabled });
    b.append(nodeSvg(id), h('span', {}, label));
    b.addEventListener('click', onclick);
    return b;
  }

  function nodesTab(d) {
    const np = d.nodePick || { count: 0 };
    const grouped = !!d.grouped;
    const none = !np.count;
    const off = grouped || none;
    const why = grouped ? WIN.status.st('Ungroup first') : none ? h('div', { class: 'why' }, 'Pick nodes with the Shape tool') : null;
    const nodesWord = d.nodes === 'many' ? 'many' : (d.nodes == null ? '' : String(d.nodes));
    return h('div', {},
      ui().sec('Node type (selected nodes)', null, why,
        h('div', { class: 'pgrid' }, ...NODE_TYPES.map(([id, label, tip]) =>
          pbtn(id, label, tip, !off && np.type === id, off, () => WIN.edit('nodes.type', id, 'Node type: ' + label))))),
      ui().sec('Edit nodes', null,
        h('div', { class: 'pgrid' }, ...NODE_EDITS.map(([id, label, tip]) =>
          pbtn(id, label, tip, false, off, () => WIN.edit('nodes.edit', id, label))))),
      ui().sec('Whole shape', null,
        ui().row('Nodes', h('b', {}, nodesWord)),
        ui().numRow('Tolerance', 'reduce.tolerance', d.tolerance, {}),
        ui().btns(ui().btn(WIN.caption('lines.reduce'), () => WIN.run('lines.reduce'), { primary: true, disabled: grouped }))));
  }

  WIN.views = WIN.views || {};
  WIN.views.lines = {
    tabs: [
      { id: 'stroke', label: 'Stroke', render: strokeTab },
      { id: 'contour', label: 'Contour', render: contourTab },
      { id: 'nodes', label: 'Nodes', render: nodesTab },
      { id: 'size', label: 'Size', render: () => h('div', {}, WIN.sizeBlock(WIN.S.view.size),
        ui().btns(ui().btn(WIN.caption('arrange.mirror'), () => WIN.run('arrange.mirror')))) }
    ],
    // nodes just picked with the Shape tool: open the Nodes tab
    pickTab(data, prev) {
      const np = data.nodePick || {};
      const was = prev && prev.nodePick ? prev.nodePick.count : 0;
      return np.shapeTool && np.count > 0 && !was ? 'nodes' : null;
    }
  };
})();
