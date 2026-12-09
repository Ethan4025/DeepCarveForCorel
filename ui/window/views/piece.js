/* DeepCarve window, a granite piece: Granite, Size, Piece tabs.
 * view.data: { count, granite:"key"|"mixed"|null, finish:"Polish"|..., role:"Tablet"|"mixed", thickness, wth:[w,t,h], snap:bool }
 * Granite: search on top, Favorites, then one open/close group per color (the Granite tab's groups and order:
 *   start.lists.colors). Click a granite = fills.apply {key} on every selected piece (one Undo). The mark moves at
 *   once; if the host says no, it goes back. Finish (face) tiles = fills.finish {finish}.
 * Size: Width / Thickness / Height (W, H through the size block; Thickness = piece.thickness), the size block,
 *   Edit Shape (primary; opens the Shape Builder with the stone; owner's names 2026-12-07).
 * Piece: piece type (piece.type, the type's thickness comes with it), Thickness, Snap together On/Off (piece.snap),
 *   Redraw joint lines (shapes.pieces-joints), Isometric proof view (shapes.iso-view, primary).
 */
(function () {
  'use strict';
  const { h } = WIN;
  const ui = () => WIN.ui;
  let query = '';


  function openGroups() {
    const S = WIN.S;
    if (!S.openGroups) {
      const L = WIN.lists(), d = WIN.data();
      const g = (L.granites || []).find(x => x.key === d.granite);
      S.openGroups = new Set(['fav'].concat(g ? [colorOf(g)] : []));
    }
    return S.openGroups;
  }

  // start.lists.colors [{id, label, dot, custom}] (FillsColors.Families with FamilyDots, then the shop's own groups)
  function colors() { const c = WIN.lists().colors; return Array.isArray(c) ? c : []; }
  function colorOf(g) {
    const list = colors();
    if (list.some(c => c.id === g.color)) return g.color;
    const builtIn = list.filter(c => !c.custom);
    return (builtIn.find(c => c.id === 'multi') || list[list.length - 1] || {}).id;
  }
  function dotOf(c) { return c.dot || '#c3cad5'; }

  function swatch(g) {
    if (g.thumb) {
      const img = h('img', { class: 'sw', src: g.thumb, alt: '', loading: 'lazy', draggable: 'false' });
      img.addEventListener('error', () => { img.replaceWith(h('span', { class: 'sw', style: { background: g.hex || '#9aa4b3' } })); });
      return img;
    }
    return h('span', { class: 'sw', style: { background: g.hex || '#9aa4b3' } });
  }

  function graniteList(d) {
    const L = WIN.lists();
    const granites = L.granites || [];
    const favs = (L.favorites || []).map(k => granites.find(g => g.key === k)).filter(Boolean);
    const open = openGroups();
    const list = h('div', { class: 'glist', role: 'listbox', 'aria-label': 'Granites', 'data-keep-scroll': 'glist' });
    const words = query.toLowerCase().split(/\s+/).filter(Boolean);
    const hit = g => words.every(w => (g.name + ' ' + (g.tags || '')).toLowerCase().includes(w));
    const searching = words.length > 0;

    const head = (id, label, dot, count, isOpen) => {
      const el = h('div', { class: 'gh', role: 'button', tabindex: '0', 'aria-expanded': String(isOpen), title: (isOpen ? 'Close ' : 'Open ') + label },
        h('span', { class: 'car', 'aria-hidden': 'true' }, isOpen ? '▾' : '▸'),
        dot ? h('span', { class: 'dot', style: { background: dot } }) : h('span', { class: 'star' }, '★'),
        h('span', {}, label), h('span', { class: 'cnt' }, String(count)));
      const toggle = () => {
        if (searching) return;
        if (open.has(id)) open.delete(id); else open.add(id);
        WIN.remember('open-groups', Array.from(open));
        WIN.render();
      };
      el.addEventListener('click', toggle);
      el.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); toggle(); } });
      return el;
    };
    const item = (g, fav) => {
      const on = g.key === d.granite;
      const el = h('div', { class: 'gi' + (on ? ' on' : ''), role: 'option', tabindex: '0', 'aria-selected': String(on), title: g.name + (g.size ? ' · ' + g.size + ' in' : '') },
        swatch(g), h('span', { class: 'nm' }, g.name), fav ? h('span', { class: 'star', title: 'Favorite' }, '★') : null);
      const pick = () => pickGranite(g);
      el.addEventListener('click', pick);
      el.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); pick(); } });
      return el;
    };

    const f = favs.filter(hit);
    if (f.length) {
      const isOpen = searching || open.has('fav');
      list.append(head('fav', 'Favorites', null, f.length, isOpen));
      if (isOpen) f.forEach(g => list.append(item(g, true)));
    }
    colors().forEach(c => {
      const items = granites.filter(g => colorOf(g) === c.id && hit(g));
      if (!items.length) return;
      const isOpen = searching || open.has(c.id);
      list.append(head(c.id, c.label, dotOf(c), items.length, isOpen));
      if (isOpen) items.forEach(g => list.append(item(g, false)));
    });
    if (!granites.length) list.append(h('div', { class: 'empty' }, 'No granite library was found. Check the folders in Settings.'));
    else if (!list.childElementCount) list.append(h('div', { class: 'empty' }, 'No granite matches "' + query.trim() + '".'));

    const search = h('input', { type: 'text', id: 'gq', placeholder: 'Find a granite…', value: query, 'aria-label': 'Find a granite', spellcheck: 'false', autocomplete: 'off' });
    search.addEventListener('input', () => { query = search.value; WIN.render(); });
    search.addEventListener('keydown', e => { if (e.key === 'Escape' && query) { e.preventDefault(); query = ''; WIN.render(); } });

    const cur = granites.find(g => g.key === d.granite);
    const now = d.granite === 'mixed' ? h('div', { class: 'gnow' }, 'Now: ', h('b', {}, 'mixed'), ' (the pieces have different granites)')
      : cur ? h('div', { class: 'gnow' }, 'Now: ', h('b', {}, cur.name)) : h('div', { class: 'gnow' }, 'Now: no granite yet');
    return [h('div', { class: 'gsearch' }, search), now, list];
  }

  async function pickGranite(g) {
    const S = WIN.S, before = S.view.data.granite;
    if (before === g.key) return;
    S.view.data = Object.assign({}, S.view.data, { granite: g.key });   // marked at once
    WIN.render();
    const r = await WIN.panel('fills', 'apply', { key: g.key }, g.name);
    if (r === false && S.view.data.granite === g.key) { S.view.data = Object.assign({}, S.view.data, { granite: before }); WIN.render(); }
    // the host's words (e.g. how many pieces were changed) are already on the footer (WIN.panel shows r.note)
  }

  function graniteTab(d) {
    const n = d.count || 1;
    return h('div', {},
      ui().sec('Granite color', n > 1 ? WIN.help.TEXT.graniteN(n) : WIN.help.TEXT.granite1, ...graniteList(d)),
      ui().sec('Finish (face)', null, ui().finishGrid(d.finish, f => WIN.panel('fills', 'finish', { finish: f.key }, f.word))));
  }

  function sizeTab(d) {
    const wth = d.wth || [];
    const f = WIN.fields, u = WIN.units();
    return h('div', {},
      ui().sec('Piece size', null,
        ui().row('Width', f.num('piece.width', wth[0], { label: 'Width' }), h('span', { class: 'unit' }, u)),
        ui().row('Thickness', f.num('piece.thickness', wth[1], { label: 'Thickness' }), h('span', { class: 'unit' }, u)),
        ui().row('Height', f.num('piece.height', wth[2], { label: 'Height' }), h('span', { class: 'unit' }, u))),
      // the block below Piece size uses other box names, so a box never shows twice under the same name
      WIN.sizeBlock(WIN.S.view.size),
      ui().btns(ui().btn('Edit Shape', () => WIN.call('win', 'openBuilder', {}).catch(e => WIN.foot(e.message, 'bad')), { primary: true })));
  }

  function pieceTab(d) {
    const types = WIN.lists().pieceTypes || [];
    const st = WIN.status.st;
    const pickType = v => {
      const t = types.find(x => x.name === v);
      return WIN.edit('piece.type', v, 'Piece type', { args: { thickness: t ? t.thickness : null } });
    };
    return h('div', {},
      ui().sec('Piece type', null,
        ui().row('Type', ui().select('piece.type', types.map(t => t.name), d.role === 'mixed' ? null : d.role, 'Piece type', { onpick: pickType, placeholder: 'Not a piece type' })),
        ui().numRow('Thickness', 'piece.thickness', d.thickness, {})),
      ui().sec('Pieces', null,
        ui().row('Snap together', ui().seg('piece.snap', [{ value: true, text: 'On' }, { value: false, text: 'Off' }], !!d.snap, 'Snap together'), st(d.snap ? 'On' : 'Off')),
        ui().btns(ui().btn(WIN.caption('shapes.pieces-joints'), () => WIN.run('shapes.pieces-joints')))),
      ui().sec('Proof', null,
        ui().btns(ui().btn(WIN.caption('shapes.iso-view'), () => WIN.run('shapes.iso-view'), { primary: true }))));
  }

  WIN.views = WIN.views || {};
  WIN.views.piece = {
    tabs: [
      { id: 'granite', label: 'Granite', render: graniteTab },
      { id: 'size', label: 'Size', render: sizeTab },
      { id: 'piece', label: 'Piece', render: pieceTab }
    ]
  };
})();
