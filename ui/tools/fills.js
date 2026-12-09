/* Granite tab of the DeepCarve Tools docker (C#: Tools/Fills/FillsPanel.cs).
 * The granite to apply (navy Apply button), favorites (star to add or remove, drag to reorder), the granite library
 * (click a tile = put it on the selection, star = favorite, search by name, search words or size), the grayscale buttons,
 * The library is in open/close sections by color (2026-12-05; C#: Tools/Fills/FillsColors.cs works out each granite's
 * color). Which sections are open is remembered on this PC; right-click a granite (or its ⋯) for "Color group" to move
 * it to another color for the whole shop. While searching, every color with a match shows open.
 * The shop's own color groups (2026-12-05): "New color group" at the bottom of that list makes one (name + dot color)
 * and moves the granite into it; they show after the built-in colors in the order they were made, even when empty
 * ("No granites yet"). Their header ⋯ (or "Rename or remove groups") renames one, changes its dot or removes it
 * (its granites go back to their worked-out color). Saved shop-wide with the color choices (Granite Fills\granite-colors.json).
 * Granite per piece, and the library buttons. The finish picker and the Paint colors are in the Finishes & colors tab
 * (ui/tools/finishes.js, split off 2026-12-05). The granite options and library folders are on the one Settings
 * page (DeepCarve Orders docker), which calls the same C# actions ("switch", "state").
 */
(function () {
  'use strict';
  const { h, call, note, act, sec, tip } = DCT;
  const P = 'fills';

  let root, state = null, query = '', dragKey = null, menu = null, menuReturn = null, menuByKeys = 0;
  let favGrid, libBox, libCount, sizeInput, currentBox, applyBtn;
  let openColors = null;              // the color sections open on this PC (a Set, from state.openColors)
  const searchClosed = new Set();     // sections closed by hand while searching (forgotten when the search is cleared)

  // the small dot before each color's name
  const DOTS = { black: '#1d1d1f', gray: '#8b8f94', white: '#f4f3ef', pink: '#d9a3a8', red: '#a3342e', brown: '#6b4a35',
    gold: '#c8a24f', blue: '#3e5c86', green: '#3f6b4b', multi: 'conic-gradient(#a3342e, #c8a24f, #3f6b4b, #3e5c86, #8b8f94, #a3342e)' };
  const BY = { shop: 'chosen by the shop', list: 'from the Gemstone list', name: 'from its name', picture: 'from its picture' };
  const FALLBACK_COLORS = [{ id: 'multi', label: 'Multi & other' }];
  // dot colors offered for a new color group (any other color: the color box after them)
  const SWATCHES = [['#1d1d1f', 'Black'], ['#8b8f94', 'Gray'], ['#d9a3a8', 'Pink'], ['#a3342e', 'Red'], ['#6b4a35', 'Brown'],
    ['#c8a24f', 'Gold'], ['#3e5c86', 'Blue'], ['#3f6b4b', 'Green'], ['#2f6f73', 'Teal'], ['#5b4a7a', 'Purple']];
  let dlg = null, dlgReturn = null;   // the small New / Change color group window (one at a time)

  function mount(el) {
    root = el;
    sizeInput = h('input', { type: 'range', min: '24', max: '130', step: '2', class: 'fills-size', 'aria-label': 'Thumbnail size', title: 'Thumbnail size',
      oninput: () => setSize(sizeInput.value), onchange: () => call(P, 'thumb', { px: Number(sizeInput.value) }).catch(() => {}) });
    favGrid = h('div', { class: 'tgrid fills-grid' });
    libBox = h('div', { class: 'fills-acc-list' });
    libCount = h('span', { class: 'thelp', style: { margin: 0, textTransform: 'none', letterSpacing: '0', fontWeight: '400' } });
    const search = h('input', { class: 'tinput wide fills-search', type: 'search', placeholder: 'Search: name, words or size (12)', 'aria-label': 'Search granites',
      oninput: () => { query = search.value; if (!query.trim()) searchClosed.clear(); drawLibrary(); } });
    currentBox = h('div', { class: 'fills-current' });
    applyBtn = h('button', { class: 'btn-navy', type: 'button', onclick: () => applyLast() }, 'Apply granite');

    // The finish words below (Polished, Steeled, Dusted, Sawn, Rock Pitch, Starburst) are FillsFinish.Words in C#
    // (Tools\Fills\FillsLibrary.cs). The page is built before the host's list arrives, so they are typed here:
    // when a finish is renamed or added there, change them here too.
    root.append(
      sec('Granite to apply', { tip: 'Click any granite below to put it on the selected shapes. When nothing selected is granite stone yet (an imported face, color artwork), the selected shapes become granite pieces in their own finish, Polished when they have none. Apply puts the highlighted granite on the selection again. With nothing selected you are asked before the whole page is done.', article: 'granite' },
        currentBox, h('div', { class: 'tbtns' }, applyBtn),
        h('p', { class: 'thelp', style: { margin: '6px 0 0' } }, 'Finishes (Polished, Steeled, Dusted, Sawn, Rock Pitch, Starburst; they give any selected shape the granite to apply) and paint colors are in the ',
          h('button', { class: 'tlink', type: 'button', onclick: () => DCT.show('finishes') }, 'Finishes & colors'), ' tab.')),
      sec('Favorites', { tip: 'Click the star on a granite to keep it here. Click the star again to remove it. Drag favorites to change their order.', article: 'granite', right: sizeInput }, favGrid),
      sec('Library', { tip: 'Granites are grouped by color: click a color to open or close it. Search finds the name, the search words and the size ("12" finds every 12-inch granite) in every color. Right-click a granite to move it to another color, or to make a color group of your own (New color group).', article: 'granite', right: libCount }, search, libBox),
      sec('This drawing', { tip: 'Granite goes on the finish shades (Steeled, Dusted, Rock Pitch, Polished, Sawn, Starburst: muted blue grays, or the old grays if the shop picked them). Black lettering (K100) and white (K0) stay as they are.', article: 'granite' },
        h('div', { class: 'tbtns two' },
          h('button', { class: 'btn-sec', type: 'button', title: 'Gray out the granite on every page (smaller files). Painted lettering turns black too. Each shape remembers its granite and paint.', onclick: e => run(e.currentTarget, 'grey') }, 'Set Grayscale'),
          h('button', { class: 'btn-sec', type: 'button', title: 'Put the remembered granite back on every page.', onclick: e => run(e.currentTarget, 'restore') }, 'Bring back granite'),
          h('button', { class: 'btn-sec', type: 'button', title: 'Show the granite, finish and paint of the one selected shape.', onclick: e => run(e.currentTarget, 'which') }, 'Which granite?'),
          h('button', { class: 'btn-sec', type: 'button', title: 'Take the granite marks off the selected shapes. Their color stays.', onclick: e => run(e.currentTarget, 'forget') }, 'Forget granite')),
        h('div', { class: 'tbtns' },
          h('button', { class: 'btn-sec', type: 'button', title: 'One granite per piece (statue, tablet, base ...), applied in one step.', onclick: e => act(e.currentTarget, P, 'tool', { id: 'fills.per-piece' }) }, 'Granite per piece'))),
      sec('Granite library', { tip: 'The granite textures are only read. New granites are saved in DeepCarve\'s own folder. Folders and granite options are in Settings.', article: 'granite' },
        h('div', { class: 'tbtns two' },
          h('button', { class: 'btn-sec', type: 'button', title: 'First click: a granite sheet with a box per finish to fill. Second click (with that sheet open): saves the granite.', onclick: e => act(e.currentTarget, P, 'new-granite', {}) }, 'Add a granite'),
          h('button', { class: 'btn-sec', type: 'button', title: 'Read the granite folders again.', onclick: e => { const b = e.currentTarget; b.disabled = true; load(true).then(() => note('Granite library read again.')).finally(() => { b.disabled = false; }); } }, 'Reload library')),
        h('div', { class: 'tbtns' }, h('button', { class: 'tlink', type: 'button', style: { flex: 'none' }, onclick: () => DCT.openSettings('granite') }, 'Granite settings'))));

    document.addEventListener('click', closeMenu);
    document.addEventListener('scroll', e => { if (menu && !menu.contains(e.target)) closeMenu(e); }, true);   // scrolling a long menu itself keeps it open
    document.addEventListener('keydown', e => { if (e.key === 'Escape') { if (dlg) closeDialog(); else closeMenu(); } });
    DCT.on(P, 'library', () => load(true));
    load(false);
  }

  async function load(fresh) {
    try { state = await call(P, fresh ? 'reload' : 'state'); }
    catch (e) { libBox.textContent = ''; libBox.append(h('div', { class: 'tempty' }, e.message)); drawCurrent(); return; }
    if (Array.isArray(state.openColors)) openColors = new Set(state.openColors);
    else if (!openColors) {   // never chosen on this PC: open the color of the granite used last
      const last = state.last ? byKey(state.last) : null;
      openColors = new Set(last ? [colorOf(last)] : []);
    }
    sizeInput.value = String(state.thumb);
    setSize(state.thumb);
    drawCurrent(); drawFavorites(); drawLibrary();
  }

  function setSize(px) { root.style.setProperty('--tile', px + 'px'); }

  function byKey(key) { return state && state.granites.find(g => g.key === key); }

  // ------------------------------------------------------------------ the granite to apply

  function drawCurrent() {
    currentBox.textContent = '';
    const g = state && state.last ? byKey(state.last) : null;
    if (!g) {
      currentBox.append(h('span', {}, 'No granite picked yet. Click one below.'));
      applyBtn.disabled = true; applyBtn.textContent = 'Apply granite';
      return;
    }
    currentBox.append(h('span', { class: 'tswatch', style: { backgroundImage: 'url("' + g.thumb + '")' } }),
      h('span', {}, h('b', {}, g.name), ' · ' + g.size + ' in'));
    applyBtn.disabled = false;
    applyBtn.textContent = 'Apply ' + g.name;
  }

  function applyLast() {
    const g = state && state.last ? byKey(state.last) : null;
    if (g) apply(applyBtn, g);
  }

  // ------------------------------------------------------------------ tiles

  function tile(g, fav) {
    const isFav = state.favorites.includes(g.key);
    const tipText = g.name + ' · ' + g.size + ' in' + (g.tags ? '\n' + g.tags : '') + (g.own ? '\nIn DeepCarve\'s library' : '') +
      (g.missing.length ? '\nNo ' + g.missing.join(', ') + ' finish' : '') +
      '\nColor: ' + colorLabel(colorOf(g)) + (BY[g.colorBy] ? ' (' + BY[g.colorBy] + ')' : '') +
      '\nClick to put it on the selection. Right-click for more.';
    const more = h('button', { type: 'button', class: 'fills-more', 'aria-haspopup': 'menu', title: 'More: color group, favorites',
      'aria-label': 'More for ' + g.name,
      onclick: e => { e.stopPropagation(); const r = more.getBoundingClientRect(); openMenu(r.left, r.bottom + 2, g, more, true); } }, '⋯');
    const img = h('img', { src: g.thumb, alt: '', loading: 'lazy', draggable: 'false' });
    img.addEventListener('error', () => { img.style.visibility = 'hidden'; });
    const star = h('button', { type: 'button', class: 'fills-star', 'aria-pressed': String(isFav),
      title: isFav ? 'Remove from favorites' : 'Add to favorites', 'aria-label': (isFav ? 'Remove ' : 'Add ') + g.name + (isFav ? ' from favorites' : ' to favorites'),
      onclick: e => { e.stopPropagation(); setFavorite(g, !isFav); } }, isFav ? '★' : '☆');
    const t = h('div', { class: 'ttile', role: 'button', tabindex: '0', title: tipText, 'aria-selected': String(g.key === state.last), 'data-key': g.key,
      onclick: e => apply(e.currentTarget, g),
      onkeydown: e => {
        if (e.target !== t) return;   // keys on the star and the ⋯ are theirs
        if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); apply(t, g); }
        else if (e.key === 'ContextMenu' || (e.shiftKey && e.key === 'F10')) {
          // the keyboard's menu key or Shift+F10: open under the tile with the focus in the menu
          e.preventDefault(); menuByKeys = Date.now();
          const r = t.getBoundingClientRect();
          openMenu(r.left + 4, r.top + 24, g, t, true);
        }
      },
      oncontextmenu: e => {
        e.preventDefault(); e.stopPropagation();
        if (Date.now() - menuByKeys < 600) return;   // already opened by the keys above
        openMenu(e.clientX, e.clientY, g, t, false);
      } },
      img, h('span', { class: 'ttile-name' }, g.name), star, more);
    if (fav) {
      t.draggable = true;
      t.addEventListener('dragstart', e => { dragKey = g.key; e.dataTransfer.effectAllowed = 'move'; });
      t.addEventListener('dragend', () => { dragKey = null; favGrid.querySelectorAll('.fills-over').forEach(x => x.classList.remove('fills-over')); });
      t.addEventListener('dragover', e => { if (dragKey && dragKey !== g.key) { e.preventDefault(); t.classList.add('fills-over'); } });
      t.addEventListener('dragleave', () => t.classList.remove('fills-over'));
      t.addEventListener('drop', e => { e.preventDefault(); t.classList.remove('fills-over'); moveFavorite(dragKey, g.key); });
    }
    return t;
  }

  function drawFavorites() {
    favGrid.textContent = '';
    const favs = state.favorites.map(byKey).filter(Boolean);
    if (!favs.length) { favGrid.append(h('p', { class: 'thelp', style: { gridColumn: '1 / -1', margin: 0 } }, 'No favorites yet. Click ☆ on a granite to add it.')); return; }
    favs.forEach(g => favGrid.append(tile(g, true)));
  }

  function matches(g, words) {
    const name = g.name.toLowerCase(), tags = (g.tags || '').toLowerCase();
    return words.every(w => {
      if (name.includes(w) || tags.includes(w)) return true;
      const n = w.replace(/(in|inch|inches|")$/, '');
      return /^\d+(\.\d+)?$/.test(n) && Math.abs(Number(n) - g.size) < 0.01;
    });
  }

  // ------------------------------------------------------------------ the library, one open/close section per color

  function colorList() { return state && Array.isArray(state.colors) && state.colors.length ? state.colors : FALLBACK_COLORS; }

  function colorOf(g) {
    const list = colorList();
    if (list.some(c => c.id === g.color)) return g.color;
    const builtIn = list.filter(c => !c.custom);   // unknown: Multi & other (never one of the shop's own groups)
    return (builtIn.find(c => c.id === 'multi') || builtIn[builtIn.length - 1] || list[list.length - 1]).id;
  }

  function colorLabel(id) { const c = colorList().find(x => x.id === id); return c ? c.label : id; }

  function customGroups() { return colorList().filter(c => c.custom); }

  // the dot before a color's name: built-in colors have their own; the shop's groups the color it picked
  function dotStyle(c) { return { background: (c.custom ? c.dot : DOTS[c.id]) || 'var(--gray-300)' }; }
  function dotClass(c) { return 'fills-acc-dot' + (c.id === 'white' || (c.custom && isLight(c.dot)) ? ' light' : ''); }
  function isLight(hex) {
    const m = /^#([0-9a-f]{2})([0-9a-f]{2})([0-9a-f]{2})$/i.exec(hex || '');
    return !!m && (0.299 * parseInt(m[1], 16) + 0.587 * parseInt(m[2], 16) + 0.114 * parseInt(m[3], 16)) > 215;
  }
  function dotEl(c) { return h('span', { class: dotClass(c), 'aria-hidden': 'true', style: dotStyle(c) }); }

  function drawLibrary() {
    if (!state) return;
    libBox.textContent = '';
    const words = query.toLowerCase().split(/\s+/).filter(Boolean);
    const searching = words.length > 0;
    const list = state.granites.filter(g => matches(g, words));
    libCount.textContent = list.length === state.granites.length ? list.length + ' granites' : list.length + ' of ' + state.granites.length;
    if (!state.granites.length) {
      libBox.append(h('div', { class: 'tempty' }, 'No granite library was found. ',
        h('button', { class: 'tlink', type: 'button', onclick: () => DCT.openSettings('granite') }, 'Check the folders in Settings')));
      return;
    }
    if (!list.length) { libBox.append(h('div', { class: 'tempty' }, 'No granite matches "' + query.trim() + '".')); return; }
    colorList().forEach(c => {
      const items = list.filter(g => colorOf(g) === c.id);
      // a built-in color with no granite (or no match) is left out; the shop's own groups show even when empty (not while searching)
      if (items.length || (c.custom && !searching)) libBox.append(section(c, items, searching));
    });
  }

  function section(c, items, searching) {
    const open = searching ? !searchClosed.has(c.id) : openColors.has(c.id);
    const bodyId = 'fills-color-' + c.id;
    const body = h('div', { class: 'tgrid fills-grid fills-acc-body', id: bodyId, role: 'region', 'aria-label': c.label + ' granites', hidden: !open });
    const head = h('button', { type: 'button', class: 'fills-acc-head', 'aria-expanded': String(open), 'aria-controls': bodyId,
      title: (open ? 'Close ' : 'Open ') + c.label,
      onclick: () => toggle(c, head, body, items, searching) },
      h('span', { class: 'fills-acc-chev', 'aria-hidden': 'true' }),
      dotEl(c),
      h('span', { class: 'fills-acc-name' }, c.label),
      h('span', { class: 'fills-acc-count', 'aria-label': items.length + (items.length === 1 ? ' granite' : ' granites') }, String(items.length)));
    if (open) fill(body, items);
    let top = head;
    if (c.custom) {
      // the shop's own group: a ⋯ beside its header to rename it, change its dot or remove it
      const more = h('button', { type: 'button', class: 'fills-acc-more', 'aria-haspopup': 'menu', title: 'Rename, change dot or remove ' + c.label,
        'aria-label': 'More for the color group ' + c.label,
        onclick: e => { e.stopPropagation(); const r = more.getBoundingClientRect(); groupMenu(r.right - 160, r.bottom + 2, c, more); } }, '⋯');
      top = h('div', { class: 'fills-acc-headrow' }, head, more);
    }
    return h('div', { class: 'fills-acc' + (c.custom ? ' custom' : ''), 'data-color': c.id }, top, body);
  }

  function fill(body, items) {
    if (body.childElementCount) return;
    if (!items.length) { body.append(h('p', { class: 'thelp fills-acc-empty' }, 'No granites yet. Right-click a granite, then Color group, to move it here.')); return; }
    items.forEach(g => body.append(tile(g, false)));
  }

  function toggle(c, head, body, items, searching) {
    const open = head.getAttribute('aria-expanded') !== 'true';
    head.setAttribute('aria-expanded', String(open));
    head.title = (open ? 'Close ' : 'Open ') + c.label;
    body.hidden = !open;
    if (open) fill(body, items);
    if (searching) { if (open) searchClosed.delete(c.id); else searchClosed.add(c.id); return; }   // not remembered
    if (open) openColors.add(c.id); else openColors.delete(c.id);
    const ids = colorList().map(x => x.id).filter(id => openColors.has(id));
    state.openColors = ids;
    call(P, 'open-colors', { ids }).catch(() => {});
  }

  function markLast() {
    root.querySelectorAll('.fills-grid .ttile').forEach(t => t.setAttribute('aria-selected', String(t.dataset.key === state.last)));
    drawCurrent();
  }

  function apply(button, g) {
    closeMenu();
    act(button, P, 'apply', { key: g.key }, r => {
      if (!r) return;
      state.last = r.last; markLast();
      if (r.note) note(r.note);
    });
  }

  // ------------------------------------------------------------------ favorites

  // the menu of a tile (right-click, the menu key, or its ⋯): x, y where it opens; back = what gets the focus when it closes
  function openMenu(x, y, g, back, focusFirst) {
    closeMenu();
    const isFav = state.favorites.includes(g.key);
    menuReturn = back || null;
    menu = h('div', { class: 'fills-menu', role: 'menu', 'aria-label': g.name, onkeydown: menuKeys, onclick: e => e.stopPropagation() },
      h('button', { type: 'button', role: 'menuitem', onclick: () => apply(null, g) }, 'Put on the selection'),
      h('button', { type: 'button', role: 'menuitem', onclick: () => setFavorite(g, !isFav) }, isFav ? 'Remove from favorites' : 'Add to favorites'),
      h('button', { type: 'button', role: 'menuitem', 'aria-haspopup': 'menu', onclick: () => colorMenu(g) }, 'Color group'));
    placeMenu(x, y, focusFirst);
  }

  // the same menu, now listing the colors (the one the granite is in is checked)
  function colorMenu(g) {
    if (!menu) return;
    const x = parseFloat(menu.style.left), y = parseFloat(menu.style.top);
    const now = colorOf(g);
    menu.textContent = '';
    menu.setAttribute('aria-label', 'Color group for ' + g.name);
    menu.append(h('div', { class: 'fills-menu-title' }, 'Color group for ' + g.name));
    colorList().forEach(c => menu.append(
      h('button', { type: 'button', role: 'menuitemradio', 'aria-checked': String(c.id === now), onclick: () => setColor(g, c.id) },
        dotEl(c), h('span', { class: 'fills-menu-label' }, c.label))));
    if (g.colorBy === 'shop')
      menu.append(h('div', { class: 'fills-menu-sep', role: 'separator' }),
        h('button', { type: 'button', role: 'menuitem', title: 'Forget the shop\'s choice: DeepCarve works out the color again', onclick: () => setColor(g, null) },
          'Back to ' + colorLabel(g.colorAuto) + ' (worked out)'));
    const back = menuReturn;
    menu.append(h('div', { class: 'fills-menu-sep', role: 'separator' }),
      h('button', { type: 'button', role: 'menuitem', 'aria-haspopup': 'dialog', title: 'Make a color group of your own and move ' + g.name + ' into it',
        onclick: () => { closeMenu(); groupDialog(null, g, back); } }, 'New color group'));
    if (customGroups().length)
      menu.append(h('button', { type: 'button', role: 'menuitem', 'aria-haspopup': 'menu', title: 'Rename, change the dot of, or remove one of the shop\'s color groups',
        onclick: () => pickGroupMenu() }, 'Rename or remove groups'));
    placeMenu(x, y, true);
  }

  // the same menu, now listing the shop's own groups: pick one to change it
  function pickGroupMenu() {
    if (!menu) return;
    const x = parseFloat(menu.style.left), y = parseFloat(menu.style.top), back = menuReturn;
    menu.textContent = '';
    menu.setAttribute('aria-label', 'Rename or remove a color group');
    menu.append(h('div', { class: 'fills-menu-title' }, 'Rename or remove a color group'));
    customGroups().forEach(c => menu.append(
      h('button', { type: 'button', role: 'menuitem', 'aria-haspopup': 'dialog', onclick: () => { closeMenu(); groupDialog(c, null, back); } },
        dotEl(c), h('span', { class: 'fills-menu-label' }, c.label))));
    menu.append(h('p', { class: 'fills-menu-note' }, 'The built-in colors can\'t be renamed or removed.'));
    placeMenu(x, y, true);
  }

  // the ⋯ beside one of the shop's group headers
  function groupMenu(x, y, c, back) {
    closeMenu();
    menuReturn = back || null;
    menu = h('div', { class: 'fills-menu', role: 'menu', 'aria-label': 'Color group ' + c.label, onkeydown: menuKeys, onclick: e => e.stopPropagation() },
      h('div', { class: 'fills-menu-title' }, c.label),
      h('button', { type: 'button', role: 'menuitem', 'aria-haspopup': 'dialog', onclick: () => { closeMenu(); groupDialog(c, null, back); } }, 'Rename or change dot'),
      h('button', { type: 'button', role: 'menuitem', 'aria-haspopup': 'dialog', onclick: () => { closeMenu(); groupDialog(c, null, back, true); } }, 'Remove group'));
    placeMenu(x, y, true);
  }

  // ------------------------------------------------------------------ the shop's own color groups

  // The small window to make a color group (c null; g = the granite that moves into it) or change one (c), or, with
  // removing, to confirm removing c. back = what gets the focus when it closes.
  function groupDialog(c, g, back, removing) {
    closeDialog();
    dlgReturn = back || document.activeElement || null;
    const max = (state && state.maxGroupName) || 30;
    const isNew = !c;
    const titleId = 'fills-dlg-title', errId = 'fills-dlg-err';
    let dot = isNew ? defaultDot(g) : c.dot;

    const box = h('div', { class: 'fills-dlg', role: 'dialog', 'aria-modal': 'true', 'aria-labelledby': titleId, onkeydown: dialogKeys });
    const overlay = h('div', { class: 'fills-dlg-back', onclick: e => { if (e.target === overlay) closeDialog(); } }, box);
    dlg = overlay;

    if (removing) {
      const n = state.granites.filter(x => x.color === c.id).length;
      const yes = h('button', { class: 'btn-navy', type: 'button', onclick: () => removeGroup(c, yes) }, 'Remove group');
      box.append(h('h2', { class: 'fills-dlg-title', id: titleId }, 'Remove ' + c.label + '?'),
        h('p', { class: 'fills-dlg-text' }, n === 0 ? 'No granites are in it.'
          : (n === 1 ? 'Its granite goes' : 'Its ' + n + ' granites go') + ' back to the color DeepCarve worked out for ' + (n === 1 ? 'it.' : 'them.') + ' This is for the whole shop.'),
        h('div', { class: 'tbtns fills-dlg-btns' }, yes, h('button', { class: 'btn-sec', type: 'button', onclick: () => closeDialog() }, 'Cancel')));
      document.body.append(overlay);
      yes.focus();
      return;
    }

    const name = h('input', { class: 'tinput wide', type: 'text', id: 'fills-dlg-name', maxlength: String(isNew ? max : Math.max(max, c.label.length)), autocomplete: 'off', spellcheck: 'false',
      value: isNew ? '' : c.label, placeholder: 'Blue Pearl, Imported, Bahama …', 'aria-describedby': errId, 'aria-required': 'true',
      oninput: () => showError('') });
    const err = h('p', { class: 'fills-dlg-err', id: errId, role: 'alert', hidden: true });
    const swatches = SWATCHES.map(([hex, word]) => h('button', { type: 'button', class: 'fills-dlg-sw', 'data-hex': hex, title: word, 'aria-label': 'Dot color ' + word,
      'aria-pressed': String(hex === dot), style: { background: hex }, onclick: () => setDot(hex) }));
    const picker = h('input', { type: 'color', class: 'fills-dlg-pick', value: dot, title: 'Any other color', 'aria-label': 'Any other dot color',
      oninput: () => setDot(picker.value.toLowerCase()) });
    const preview = h('span', { class: 'fills-acc-dot', 'aria-hidden': 'true' });
    const save = h('button', { class: 'btn-navy', type: 'submit' }, isNew ? (g ? 'Make group and move' : 'Make group') : 'Save');
    const form = h('form', { novalidate: true, onsubmit: e => { e.preventDefault(); submit(); } },
      h('h2', { class: 'fills-dlg-title', id: titleId }, isNew ? 'New color group' : 'Change ' + c.label),
      isNew && g ? h('p', { class: 'fills-dlg-text' }, g.name + ' moves into it. Everyone in the shop sees the group.') : null,
      h('label', { class: 'fills-dlg-label', for: 'fills-dlg-name' }, 'Name'),
      name, err,
      h('div', { class: 'fills-dlg-label', id: 'fills-dlg-dotlabel' }, 'Dot color ', preview),
      h('div', { class: 'fills-dlg-sws', role: 'group', 'aria-labelledby': 'fills-dlg-dotlabel' }, swatches, picker),
      h('div', { class: 'tbtns fills-dlg-btns' }, save, h('button', { class: 'btn-sec', type: 'button', onclick: () => closeDialog() }, 'Cancel')),
      isNew ? null : h('button', { class: 'tlink fills-dlg-remove', type: 'button', onclick: () => groupDialog(c, null, dlgReturn, true) }, 'Remove this group'));
    box.append(form);
    setDot(dot);
    document.body.append(overlay);
    name.focus(); name.select();

    function setDot(hex) {
      dot = hex;
      swatches.forEach(b => b.setAttribute('aria-pressed', String(b.dataset.hex === hex)));
      if (picker.value.toLowerCase() !== hex) picker.value = hex;
      Object.assign(preview.style, { background: hex });
      preview.className = 'fills-acc-dot' + (isLight(hex) ? ' light' : '');
    }
    function showError(text) {
      err.textContent = text; err.hidden = !text;
      name.classList.toggle('bad', !!text);
      if (text) name.setAttribute('aria-invalid', 'true'); else name.removeAttribute('aria-invalid');
    }
    async function submit() {
      const typed = name.value.replace(/\s+/g, ' ').trim();
      if (!typed) { showError('Type a name for the color group.'); name.focus(); return; }
      // a saved name longer than the limit (another version, or the file edited by hand) may stay as it is: only the dot changes then
      const sameName = !isNew && typed === c.label;
      if (typed.length > max && !sameName) { showError('Keep the name to ' + max + ' letters or fewer.'); name.focus(); return; }
      const low = typed.toLowerCase();
      if (colorList().some(x => x.id !== (c && c.id) && (x.label.toLowerCase() === low || (!x.custom && x.id === low)))) {
        showError('There is already a color group called ' + typed + '. Pick another name.'); name.focus(); return;
      }
      save.disabled = true;
      try {
        const r = isNew ? await call(P, 'group-new', { name: typed, dot, key: g ? g.key : null })
          : await call(P, 'group-edit', { id: c.id, name: sameName ? null : typed, dot });
        const id = r && r.group ? r.group.id : null;
        closeDialog(true);
        await load(false);
        if (isNew && id && !openColors.has(id)) {   // show the new group open, with the granite in it
          openColors.add(id);
          const ids = colorList().map(x => x.id).filter(x => openColors.has(x));
          state.openColors = ids;
          drawLibrary();
          call(P, 'open-colors', { ids }).catch(() => {});
        }
        focusGroup(id, isNew ? g : null);
        if (r && r.note) note(r.note);
      }
      catch (e) { save.disabled = false; showError(e.message); name.focus(); }
    }
  }

  // a new group's dot starts as the granite's current color dot when it is one of the swatches, else gray
  function defaultDot(g) {
    const now = g ? colorList().find(x => x.id === colorOf(g)) : null;
    const hex = now ? (now.custom ? now.dot : DOTS[now.id]) : null;
    return SWATCHES.some(s => s[0] === hex) ? hex : '#8b8f94';
  }

  async function removeGroup(c, button) {
    button.disabled = true;
    try {
      const r = await call(P, 'group-remove', { id: c.id });
      closeDialog(true);
      openColors.delete(c.id);
      await load(false);
      const head = libBox.querySelector('.fills-acc-head');
      if (head) head.focus();
      if (r && r.note) note(r.note);
    }
    catch (e) { button.disabled = false; note(e.message, 'error'); }
  }

  // after the lists are drawn again: the granite's tile in its new group, else that group's header
  function focusGroup(id, g) {
    if (!id) return;
    const acc = libBox.querySelector('.fills-acc[data-color="' + CSS.escape(id) + '"]');
    if (!acc) return;
    const t = g && acc.querySelector('.ttile[data-key="' + CSS.escape(g.key) + '"]');
    (t || acc.querySelector('.fills-acc-head')).focus();
  }

  // Tab stays inside the window
  function dialogKeys(e) {
    if (e.key !== 'Tab' || !dlg) return;
    const items = [...dlg.querySelectorAll('button, input')].filter(x => !x.disabled && !x.hidden && x.offsetParent !== null);
    if (!items.length) return;
    const first = items[0], last = items[items.length - 1];
    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
  }

  // done: the caller puts the focus where it belongs (after drawing again)
  function closeDialog(done) {
    if (!dlg) return;
    const back = dlgReturn;
    dlg.remove(); dlg = null; dlgReturn = null;
    if (!done && back && back.isConnected) back.focus();
  }

  function placeMenu(x, y, focusFirst) {
    if (!menu.isConnected) document.body.append(menu);
    const r = menu.getBoundingClientRect();
    menu.style.left = Math.max(4, Math.min(x, window.innerWidth - r.width - 4)) + 'px';
    menu.style.top = Math.max(4, Math.min(y, window.innerHeight - r.height - 4)) + 'px';
    if (focusFirst) {
      const items = [...menu.querySelectorAll('button')];
      (items.find(b => b.getAttribute('aria-checked') === 'true') || items[0]).focus();
    }
  }

  // up / down / Home / End move between the menu's items; Tab closes it
  function menuKeys(e) {
    const items = [...menu.querySelectorAll('button')];
    const at = items.indexOf(document.activeElement);
    let to = -1;
    if (e.key === 'ArrowDown') to = (at + 1) % items.length;
    else if (e.key === 'ArrowUp') to = (at - 1 + items.length) % items.length;
    else if (e.key === 'Home') to = 0;
    else if (e.key === 'End') to = items.length - 1;
    else if (e.key === 'Tab') { closeMenu(); return; }
    if (to >= 0) { e.preventDefault(); items[to].focus(); }
  }

  function closeMenu(e) {
    if (!menu) return;
    const back = menuReturn, hadFocus = menu.contains(document.activeElement);
    menu.remove(); menu = null; menuReturn = null;
    if (hadFocus && back && back.isConnected && !(e && e.type !== 'keydown')) back.focus();   // keys only, not a click or a scroll
  }

  // Which tile control has the keyboard focus, so it can get it back after the lists are drawn again
  function focusSpot() {
    const a = document.activeElement, t = a && a.closest ? a.closest('.ttile') : null;
    if (!t || !root.contains(t)) return null;
    return { key: t.dataset.key, inFav: favGrid.contains(t), part: a.classList.contains('fills-star') ? '.fills-star' : a.classList.contains('fills-more') ? '.fills-more' : '' };
  }

  // the same tile (same list first), else the granite's color header, else the first favorite
  function refocus(spot) {
    if (!spot || (document.activeElement && document.activeElement !== document.body)) return;
    const sel = '.ttile[data-key="' + CSS.escape(spot.key) + '"]';
    const t = (spot.inFav ? favGrid : libBox).querySelector(sel) || (spot.inFav ? libBox : favGrid).querySelector(sel);
    if (t) { ((spot.part && t.querySelector(spot.part)) || t).focus(); return; }
    const g = byKey(spot.key);
    const head = g && libBox.querySelector('.fills-acc[data-color="' + CSS.escape(colorOf(g)) + '"] .fills-acc-head');
    const next = head || favGrid.querySelector('.ttile') || libBox.querySelector('.fills-acc-head');
    if (next) next.focus();
  }

  async function setColor(g, color) {
    closeMenu();
    const spot = focusSpot();
    try {
      const r = await call(P, 'color', { key: g.key, color });
      const x = byKey(r.key) || g;
      x.color = r.color; x.colorBy = r.colorBy; x.colorAuto = r.colorAuto;
      drawFavorites(); drawLibrary(); refocus(spot);
      if (r.note) note(r.note);
    }
    catch (e) { note(e.message, 'error'); }
  }

  async function setFavorite(g, on) {
    closeMenu();
    const spot = focusSpot();
    try {
      state.favorites = await call(P, 'favorite', { key: g.key, on });
      drawFavorites(); drawLibrary(); refocus(spot);
      note(on ? g.name + ' added to favorites.' : g.name + ' removed from favorites.');
    }
    catch (e) { note(e.message, 'error'); }
  }

  async function moveFavorite(from, before) {
    if (!from || from === before) return;
    const keys = state.favorites.filter(k => k !== from);
    keys.splice(Math.max(0, keys.indexOf(before)), 0, from);
    state.favorites = keys; drawFavorites();
    try { state.favorites = await call(P, 'order', { keys }); drawFavorites(); }
    catch (e) { note(e.message, 'error'); }
  }

  function run(button, action) {
    act(button, P, action, {}, r => { if (r && r.note) note(r.note); });
  }

  DCT.panel(P, { mount, shown() { if (!state && root) load(false); } });
})();
