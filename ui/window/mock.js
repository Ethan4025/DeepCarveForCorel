/* DeepCarve window: a pretend CorelDRAW for the browser preview. It does nothing inside CorelDRAW.
 * Loads its sample data only when there is no chrome.webview (a plain browser) or the address has ?preview.
 * Run node tools/preview-server.js, then open http://localhost:4173/window/window.html?preview
 * Address options (all optional):
 *   kind=none|piece|text|panel|lines|nodes|mixed|many|emblem|set|nodoc   the sample selection (emblem: two emblems,
 *     set: a compounded piece; both the Emblem part, emblem plan round 4)      tab=<tab id>   the tab to open
 *   n=2 two pieces   limits=1 shop letter limits set (Epitaph over)   double=1 a double outline panel   grouped=1
 *   shape=rounded|curve|scallop   the panel's outline for the Rebuild block (round 6)   inset=1 a panel in a compounded piece
 *   sub=0 subscription closed   layer=1 locked layer   busy=1 busy line   bar=0 hide the sample bar
 *   help=N open the Nth ? of the tab   fly=1 open the contour corner choices   cut=Round%20raised   font=Optima
 *   align=left|center|right|full|force|mixed   the text alignment (mixed: the selected texts differ, none shown as current)
 *   emblem=2|set|set0|1|none   the Emblem tab, or the Emblems block under the tabs: two emblems (Compound), a compounded piece
 *     (Uncompound), one with no paint, one gold emblem (Refit, Match the stone), one on no stone (round 5 paint and finish)
 * Sample names and colors are made up for the picture (granite names: ui/shapebuilder/granites/index.json style).
 */
(function () {
  'use strict';
  if (!WIN.preview) return;
  const P = WIN.params;
  const listeners = [];
  let seq = 10;
  const toPage = (msg, delay) => setTimeout(() => listeners.forEach(fn => fn({ data: JSON.stringify(msg) })), delay || 0);

  // ---------------------------------------------------------------- sample lists

  const G = [
    ['black', 'Black', [['American Black', '#1f2022'], ['Flash Black', '#26272a'], ['Galaxy Black', '#18191b'], ['Impala Black (South African)', '#3a3c3f'], ['Jet Black', '#1b1c1f'], ['Zimbabwe Black', '#141517']]],
    ['gray', 'Gray', [['Barre Grey', '#8a8c8f'], ['Dark Barre Grey', '#5f6266'], ['Georgia Grey', '#9d9fa1'], ['Moonlight Grey', '#b4b5b7'], ['Silver Cloud Grey', '#bfc0c2'], ['Steel Gray', '#5a5d61']]],
    ['white', 'White', [['Bethel White', '#e9e7e2'], ['Cotton White', '#dedcd6']]],
    ['pink', 'Pink', [['Chapel Rose', '#b88e86'], ['Coral Pink', '#c8968a'], ['Kershaw Pink', '#c79b8c'], ['Salisbury Pink', '#b98f82']]],
    ['red', 'Red', [['African Red', '#6f2c26'], ['India Red', '#7b3328'], ['Missouri Red', '#8c4b3e'], ['Sunset Red', '#93483a']]],
    ['brown', 'Brown', [['Canadian Mahogany', '#5e3428'], ["Cat's Eye Brown", '#4f3a2e'], ['Coffee Brown', '#3f2e25'], ['Tan Brown', '#4a3428']]],
    ['gold', 'Gold & tan', [['Desert Gold', '#b89a6a'], ['Autumn Tan', '#a88a63']]],
    ['blue', 'Blue', [['Blue Pearl', '#3d4552'], ['Marina Blue', '#3a4a5c'], ['Vega Blue', '#3b4350']]],
    ['green', 'Green', [['Coral Green', '#3f4a40'], ['Emerald Pearl', '#2f3a35'], ['Ocean Green', '#3a4b42']]],
    ['multi', 'Multi & other', [['Paradiso', '#6a5560'], ['Red Multi-Color', '#7a4a42'], ['Woodland', '#6b5a48']]],
    ['shop1', 'Shop specials', [['Harbor Blend', '#56606b']]]
  ];
  const key = n => n.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');
  const granites = [];
  G.forEach(([id, , list]) => list.forEach(([n, hex]) => granites.push({ key: key(n), name: n, thumb: '', hex, color: id, size: 12 })));
  // the dots as the host sends them (FillsColors.FamilyDots; a shop group has its own)
  const DOTS = { black: '#1d1d1f', gray: '#8b8f94', white: '#f4f3ef', pink: '#d9a3a8', red: '#a3342e', brown: '#6b4a35',
    gold: '#c8a24f', blue: '#3e5c86', green: '#3f6b4b', multi: 'conic-gradient(#a3342e, #c8a24f, #3f6b4b, #3e5c86, #8b8f94, #a3342e)' };
  const colors = G.map(([id, label]) => id === 'shop1' ? { id, label, custom: true, dot: '#2f6f73' } : { id, label, dot: DOTS[id] });

  const FONTS = {
    'Times New Roman': ['Regular', 'Bold', 'Italic', 'Bold Italic'],
    'Optima': ['Regular', 'Medium', 'Demi Bold', 'Bold', 'Extra Black', 'Italic', 'Medium Italic', 'Demi Bold Italic', 'Bold Italic'],
    'Copperplate Gothic': ['Light', 'Bold'],
    'Goudy Old Style': ['Regular', 'Bold', 'Italic'],
    'Script MT': ['Bold'],
    'Roman Shop': ['Regular']
  };

  const lists = {
    granites, colors, favorites: ['jet-black', 'georgia-grey', 'india-red', 'barre-grey'],
    finishes: [
      { key: 'Polish', word: 'Polished', hex: '#a1aec2' }, { key: 'Frost', word: 'Steeled', hex: '#dde4eb' }, { key: 'Dusted', word: 'Dusted', hex: '#bcd8eb' },
      { key: 'Rough', word: 'Sawn', hex: '#8496b0' }, { key: 'Pitched', word: 'Rock Pitch', hex: '#c1c9d6' },
      { key: 'Starburst', word: 'Starburst', hex: '#62799c' }],
    pieceTypes: [['Tablet', 6], ['Screen', 8], ['Cap', 6], ['First base', 12], ['Second base', 10], ['Sub-base', 8], ['Plinth', 6], ['Pedestal', 10],
      ['Wings', 6], ['Post', 8], ['Vase', 8], ['Bench', 16], ['Ledger', 4], ['Slant', 10], ['Bevel', 10], ['Flat marker', 4]].map(([name, thickness]) => ({ name, thickness })),
    cuts: ['Skin cut', 'U sunk', 'V sunk', 'Dusted letter in polish', 'Polish letter in panel', 'Dusted outline letter', 'Polish outline letter', 'V-tooled',
      'Round raised', 'Square raised', 'Double outline', 'Dusted inlaid', 'Dusted edge', 'Polished inlaid', 'Polished edge', 'Dusted', 'Outline dusted', 'Double sinkage']
      .map(name => ({ name, raised: /raised$/.test(name) })),
    // as the host sends them (keys are the paint names; emblem plan round 5, 2026-12-09: Black and White added at the end)
    paints: [{ key: '', label: 'No paint' }, { key: 'Blue', label: 'Blue (Lithichrome)', kind: 'Lithichrome' }, { key: 'Red', label: 'Red (Lithichrome)', kind: 'Lithichrome' },
      { key: 'Silver', label: 'Silver (metallic paint)', kind: 'Metallic' }, { key: 'Gold', label: 'Gold (metallic paint)', kind: 'Metallic' }, { key: 'Bronze', label: 'Bronze (metallic paint)', kind: 'Metallic' },
      { key: 'Gold leaf', label: 'Gold leaf', kind: 'Leaf' }, { key: 'Silver leaf', label: 'Silver leaf', kind: 'Leaf' }, { key: 'Copper leaf', label: 'Copper leaf', kind: 'Leaf' },
      { key: 'Black', label: 'Black (paint)', kind: 'Plain' }, { key: 'White', label: 'White (paint)', kind: 'Plain' }],
    emblemPaints: ['Black', 'White', 'Gold', 'Silver', 'Bronze', 'Gold leaf'],
    fontSets: ['Classic Roman', 'Modern Sans', 'Script and Roman', 'Shop default'],
    presets: [{ name: 'Shop proof 11 x 8.5 in', w: 11, h: 8.5 }, { name: 'Letter 8.5 x 11 in', w: 8.5, h: 11 }, { name: 'Tabloid 11 x 17 in', w: 11, h: 17 }, { name: 'Fit page to artwork', fit: true }],
    panelStyles: ['Steeled panel only', 'Single line', 'Single line and steeled band', 'Double line', 'Sunk panel'],
    panelKinds: [{ key: 'family', name: 'Family' }, { key: 'names', name: 'Names' }, { key: 'epitaph', name: 'Epitaph' }],
    roles: [{ key: 'family', name: 'Family name' }, { key: 'names', name: 'Names and dates' }, { key: 'epitaph', name: 'Epitaph' }],
    // WindowStatus.Words
    statusWords: {
      'Fits': 'ok', 'Fine': 'ok', 'On': 'ok', 'Open': 'ok', 'Sent': 'ok', 'Closed': 'ok',
      'Crowded': 'warn', 'Roomy': 'warn', 'Not sent': 'warn', 'Unlocked': 'warn',
      'Too small': 'bad', 'Problems': 'bad', "Can't change": 'bad',
      'Off': 'off', 'Checking…': 'off', 'No order': 'off', 'Locked': 'off', 'Locked layer': 'off'
    }
  };
  // the host sends ToolCatalog's caption for every tool the window runs (WindowAllow.RunIds); the page has no copy
  const captions = {
    'plot.proof': 'Make proof', 'plot.area': 'Size and area', 'fills.to-grey': 'Set Grayscale', 'fills.restore': 'Bring back granite',
    'shapes.pieces-joints': 'Redraw joint lines', 'shapes.iso-view': 'Isometric proof view', 'panels.split-lines': 'Split into lines',
    'panels.space-across': 'Horizontal', 'panels.space-down': 'Vertical', 'panels.spread': 'Space between points',
    'lettering.check': 'Check lettering', 'panels.fit': 'Fit panel to names', 'lines.width': 'Set stroke width',
    'lines.open-select': 'Select open lines', 'lines.outline-to-shape': 'Stroke to Shape', 'lines.duplicates': 'Remove stacked duplicates',
    'lines.reduce': 'Remove extra nodes', 'arrange.mirror': 'Mirror copy', 'lines.contour': 'Contour',
    'emblems.compound': 'Compound emblems', 'emblems.uncompound': 'Uncompound emblems'
  };

  // ---------------------------------------------------------------- sample selections

  const two = P.get('n') === '2';
  const M = {
    none: { foot: 'Click a shape to see its settings', data: { page: { w: 11, h: 8.5, orient: 'landscape', preset: 'Shop proof 11 x 8.5 in' }, grey: false } },
    piece: { foot: two ? '2 pieces selected' : '1 piece selected', size: { w: 36, h: 24, x: 2, y: 0, rot: 0 },
      data: { count: two ? 2 : 1, granite: 'jet-black', finish: 'Polish', role: two ? 'mixed' : 'Tablet', thickness: 6, wth: [36, 6, 24], snap: true } },
    text: { foot: '1 text object · 6 letters', size: { w: 4.12, h: 0.95, x: 5.44, y: 8.3, rot: 0 },
      data: { count: 1, letters: 6, font: 'Times New Roman', styles: FONTS['Times New Roman'], style: 'Bold', letterSize: 3, widthPct: 100, slant: 0,
        fontSet: 'Classic Roman', cut: 'V sunk', raisedGranite: true, stoneGranite: 'Jet Black', paint: '', charSpacing: 0, kerning: null,
        lineSpacing: 110, baseline: 0, align: 'center', gaps: { across: 0.25, down: 0.5 }, role: 'family' } },
    panel: { foot: '1 panel · lettering inside: 2 lines', size: { w: 22, h: 6.5, x: 7, y: 9.25, rot: 0, fromMiddle: true },
      data: { panelKind: 'names', margin: { ends: 1, topBottom: 0.75, unit: 'in' }, // round 6 (2026-12-09): the selected panel's own line values; ?shape=rounded|curve|scallop, ?inset=1 (in a compounded piece)
        lines: P.get('inset') === '1' ? { blocked: 'Uncompound first: this panel is part of a compounded piece.' }
          : { type: P.get('double') === '1' ? 'Double line' : 'Single line', hard: 0.09, frost: 0.125, bar: 0.25, scallop: P.get('shape') === 'scallop',
            radius: 0.75, filled: true, shape: P.get('shape') || 'rect',
            corners: P.get('shape') === 'scallop' ? 'scallop' : P.get('shape') === 'rounded' || P.get('shape') === 'curve' ? 'drawn' : 'square' },
        finish: 'Frost', doubleOutline: P.get('double') === '1' } },
    lines: { foot: '3 curves · 148 nodes', size: { w: 8.25, h: 4.1, x: 3.5, y: 6, rot: 0 },
      data: { curves: 3, nodes: 148, stroke: { width: 0.01, color: '#000000' }, contour: { size: 0.015, holes: true, corner: 'square', keep: false },
        nodePick: { count: 0, type: null, shapeTool: false }, grouped: P.get('grouped') === '1', tolerance: 0.005 } },
    mixed: { foot: 'Mixed: 3 shapes, 2 text', size: { w: 12.5, h: 9.75, x: 1, y: 1, rot: null }, data: { parts: { shapes: 3, text: 2 } } },
    many: { foot: 'Many shapes: 1,240', size: { w: 30, h: 22, x: 0, y: 0, rot: null }, data: { parts: { shapes: 1240 } } },
    // emblem plan round 4 (2026-12-09): two marked emblems, and a compounded piece (both the Emblem part)
    emblem: { foot: '2 emblems', size: { w: 6.5, h: 7.25, x: 18, y: 14, rot: 0 }, data: { count: 2 } },
    set: { foot: '1 compounded piece', size: { w: 6.5, h: 7.25, x: 18, y: 14, rot: 0 }, data: { count: 1 } },
    nodoc: { foot: '', data: {} }
  };
  if (P.get('cut')) M.text.data.cut = P.get('cut');            // e.g. cut=Round raised
  if (P.get('align')) M.text.data.align = P.get('align') === 'mixed' ? null : P.get('align');   // align=force, or mixed (texts differ)
  if (P.get('font') && FONTS[P.get('font')]) { M.text.data.font = P.get('font'); M.text.data.styles = FONTS[P.get('font')]; M.text.data.style = FONTS[P.get('font')][0]; }
  M.nodes = JSON.parse(JSON.stringify(M.lines));
  M.nodes.data.nodePick = { count: 2, type: 'smooth', shapeTool: true };
  M.nodes.foot = '1 curve · 2 of 48 nodes picked';

  const PATCH = {
    text: { cutMin: { word: 'Fits', cls: 'ok', title: 'Smallest size for V sunk: 0.75 in' }, check: { word: 'Fine', cls: 'ok' }, fontMix: { word: '3 families', cls: 'warn' },
      counts: { family: { n: 6, limit: P.get('limits') === '1' ? 12 : null }, names: { n: 34, limit: P.get('limits') === '1' ? 60 : null }, epitaph: { n: 47, limit: P.get('limits') === '1' ? 40 : null } } },
    panel: { proportions: { word: 'Crowded', cls: 'warn', fill: 'the lettering fills 82% of the width' } },
    lines: { openCount: 2, open: { word: '2 open', cls: 'warn', count: 2 } }, nodes: { openCount: 0, open: { word: 'Closed', cls: 'ok', count: 0 } }
  };

  let cur = M[P.get('kind')] ? P.get('kind') : 'piece';
  let selNo = 1;
  const layer = P.get('layer') === '1';
  // the Emblems block under the tabs (EmblemRules.Window; emblem plan round 2, 2026-12-09); look = paint and finish
  // inside (EmblemColours.Read; round 5, 2026-12-09). emblem=1 is a single gold rose on the Die; emblem=2 two emblems
  // with different paints (Mixed); set a compounded piece with one paint; set0 one with no paint
  const FIN = ['Polish', 'Frost', 'Dusted', 'Rough', 'Pitched', 'Starburst'];
  const EMB = {
    '2': { members: 2, sets: 0, canCompound: true, canUncompound: false, why: null,
      look: { paint: null, granite: 'Jet Black', stone: 'Die', finish: 'Polish', finishes: FIN, refit: false, mismatch: false, isSet: false, noStone: false } },
    set: { members: 0, sets: 1, canCompound: false, canUncompound: true, paint: true, why: null,
      look: { paint: 'Gold', granite: 'Jet Black', stone: 'Die', finish: 'Frost', finishes: FIN, refit: false, mismatch: false, isSet: true, noStone: false } },
    set0: { members: 0, sets: 1, canCompound: false, canUncompound: true, paint: false, why: null,
      look: { paint: '', granite: 'Jet Black', stone: 'Die', finish: '', finishes: FIN, refit: false, mismatch: false, isSet: true, noStone: false } },
    '1': { members: 1, sets: 0, canCompound: false, canUncompound: false, why: 'Select two or more emblems or panels to compound them.',
      look: { paint: 'Gold', granite: 'Imperial Gray', stone: 'Die', finish: 'Polish', finishes: FIN, refit: true, mismatch: true, shows: 'Jet Black', isSet: false, noStone: false } },
    none: { members: 1, sets: 0, canCompound: false, canUncompound: false, why: 'Select two or more emblems or panels to compound them.',
      look: { paint: '', granite: null, stone: null, finish: '', finishes: [], refit: false, mismatch: false, isSet: false, noStone: true } }
  };
  // kind=emblem / kind=set bring their own block unless emblem= says otherwise
  const emblemFor = k => EMB[P.get('emblem')] || (k === 'emblem' ? EMB['2'] : k === 'set' ? EMB.set : null);

  function sendView() {
    const m = M[cur];
    const realKind = cur === 'nodes' ? 'lines' : cur === 'set' ? 'emblem' : cur;
    const emblem = emblemFor(cur);
    const s = ++seq;
    toPage({ type: 'view', seq: s, kind: realKind, selKey: cur + '#' + selNo, selCount: (m.data && m.data.count) || 0, foot: m.foot, locked: layer, size: m.size || null, data: JSON.parse(JSON.stringify(m.data)), emblem }, 30);
    if (PATCH[cur]) toPage({ type: 'patch', seq: s, data: PATCH[cur] }, 450);   // the slow checks come a little later
  }

  // ---------------------------------------------------------------- the fake host

  // as WindowUnits.TryParse: the one rule for typed sizes (ui\common\length.js), with a % or ° after it taken
  const num = raw => {
    const v = DCLength.parse(String(raw).trim().replace(/\s*(%|°)$/, ''));
    return v == null ? NaN : v;
  };

  function setField(f, v, args) {
    const d = M[cur].data, size = M[cur].size;
    const n = num(v);
    const needNum = /^(size\.|page\.[wh]$|piece\.(thickness|width|height)|text\.(letterSize|widthPct|slant|charSpacing|kerning|lineSpacing|baseline)|gaps\.|panel\.margin|stroke\.width|contour\.size|reduce\.)/.test(f) && f !== 'size.flip';
    if (needNum && !isFinite(n)) return { error: DCLength.MESSAGE };
    if (/^size\.[wh]$/.test(f) && n <= 0) return { error: 'Type a size between 0.01 and 500 in.' };
    if (f.startsWith('size.') && f !== 'size.flip') {
      const k = f.slice(5);
      if (args.keep && (k === 'w' || k === 'h') && size.w && size.h) { const r = n / size[k]; size.w *= r; size.h *= r; } else size[k] = n;
      if (d.wth) { d.wth[0] = size.w; d.wth[2] = size.h; }
    } else if (f === 'piece.width' || f === 'piece.height') { const i = f === 'piece.width' ? 0 : 2; d.wth[i] = n; size[i ? 'h' : 'w'] = n; }
    else if (f === 'piece.thickness') { d.thickness = n; d.wth[1] = n; }
    else if (f === 'piece.type') { d.role = v; if (args.thickness) { d.thickness = args.thickness; d.wth[1] = args.thickness; } }
    else if (f === 'piece.snap') d.snap = !!v;
    else if (f === 'page.preset') { const p = lists.presets.find(x => x.name === v); if (p) Object.assign(d.page, { w: p.w, h: p.h, preset: p.name, orient: p.w >= p.h ? 'landscape' : 'portrait' }); }
    else if (f === 'page.fit') Object.assign(d.page, { w: 9.5, h: 7.25, preset: 'Custom' });
    else if (f === 'page.w' || f === 'page.h') { d.page[f.slice(5)] = n; d.page.preset = (lists.presets.find(p => p.w === d.page.w && p.h === d.page.h) || { name: 'Custom' }).name; }
    else if (f === 'page.orient') { if (v !== d.page.orient) { const w = d.page.w; d.page.w = d.page.h; d.page.h = w; d.page.orient = v; d.page.preset = 'Custom'; } }
    else if (f === 'text.font') { d.font = v; d.styles = FONTS[v] || ['Regular']; d.style = args.style || (d.styles.includes(d.style) ? d.style : d.styles[0]); }
    else if (f.startsWith('text.')) d[f.slice(5)] = needNum ? n : v;
    else if (f.startsWith('gaps.')) d.gaps[f.slice(5)] = n;
    else if (f.startsWith('panel.margin.')) d.margin[f.slice(13)] = n;
    else if (f === 'panel.kind') { d.panelKind = v; d.margin.unit = v === 'family' ? 'xLetter' : 'in'; if (v === 'family') { d.margin.ends = 1.5; d.margin.topBottom = 0.5; } }
    else if (f === 'panel.rebuild') {
      // round 6 (2026-12-09): the Rebuild block sends all its values; the preview shows them as the panel's own
      const o = v || {};
      Object.assign(d.lines, { type: o.type, hard: o.hard, frost: o.frost, bar: o.bar, radius: o.radius, filled: o.filled !== false,
        scallop: o.corners === 'scallop', corners: o.corners });
      if (o.rectangle || (d.lines.shape === 'rounded' && o.corners !== 'drawn')) d.lines.shape = 'rect';
      if (d.lines.shape === 'rect' && o.corners === 'drawn') d.lines.corners = 'square';
      selNo++;   // a rebuilt panel is a new selection (its pieces are new), so the block reads its values again
      return { changed: 'Rebuild panel' };
    }
    else if (f === 'panel.sectionFinish') { /* one section only: the panel's own finish word stays */ }
    else if (f === 'stroke.width') d.stroke.width = n;
    else if (f === 'stroke.color') d.stroke.color = String(v).toLowerCase();
    else if (f.startsWith('contour.')) d.contour[f.slice(8)] = needNum ? n : v;
    else if (f === 'nodes.type') d.nodePick.type = v;
    else if (f === 'reduce.tolerance') d.tolerance = n;
    return { changed: null };
  }

  function reply(id, ok, result, error, extra) { toPage(Object.assign({ type: 'reply', id, ok }, ok ? { result } : { error }, extra || {}), 120); }

  function handle(m) {
    if (m.type === 'ready') { start(); return; }
    if (m.type === 'tab') return;
    if (m.type === 'signIn') { toPage({ type: 'subscription', locked: false, message: '' }); return; }
    if (m.type !== 'call') return;
    const a = m.args || {};
    if (subLocked && (m.action === 'set' || m.action === 'run' || ['apply', 'finish', 'paint', 'unpaint', 'grey', 'restore', 'space', 'spread', 'build'].includes(m.action))) {
      reply(m.id, false, null, 'Locked: sign in to DeepCarve to make changes.', { stop: true, locked: true }); return;
    }
    if (a.seq != null && a.seq < seq) { reply(m.id, false, null, 'Selection changed; not applied', { stale: true }); return; }
    const d = M[cur].data;
    switch (m.panel + '.' + m.action) {
      case 'win.set': {
        if (a.field === 'emblem.uncompound') { reply(m.id, true, { changed: 'Uncompound emblems', note: a.value === 'keep' ? 'Preview: each emblem keeps the piece paint' : '' }); return; }
        // round 5 (2026-12-09): paint and the finish inside change the shown look (EmblemColours on the host)
        if (/^emblem\.(paint|finish|refit|match)$/.test(a.field)) {
          const e = emblemFor(cur), L = e && e.look;
          if (L) {
            if (a.field === 'emblem.paint') L.paint = a.value;
            if (a.field === 'emblem.finish') L.finish = a.value;
            if (a.field === 'emblem.refit') L.refit = false;
            if (a.field === 'emblem.match') L.mismatch = false;
          }
          const said = { 'emblem.paint': 'Paint', 'emblem.finish': 'Finish inside', 'emblem.refit': 'Refit', 'emblem.match': 'Match the stone' };
          reply(m.id, true, { changed: said[a.field] }); sendView(); return;
        }
        const r = setField(a.field, a.value, a);
        if (r.error) { reply(m.id, false, null, r.error, { stop: true }); return; }
        reply(m.id, true, r); sendView(); return;
      }
      case 'win.run': {
        if (a.tool === 'lines.width') d.stroke.width = 0.01;
        if (a.tool === 'lines.contour' && !a.ctrl) { reply(m.id, false, null, 'The window runs Contour without its dialog (Ctrl).', { stop: true }); return; }
        reply(m.id, true, { message: 'Preview: ' + (captions[a.tool] || a.tool).replace(/…$/, '') + ' runs here inside CorelDRAW.' });
        if (a.tool === 'lines.width') sendView();
        return;
      }
      case 'win.remember': reply(m.id, true, {}); return;
      case 'win.fonts': reply(m.id, true, { list: Object.keys(FONTS) }); return;
      case 'win.styles': reply(m.id, true, { styles: FONTS[a.font] || ['Regular'] }); return;
      case 'win.order': setTimeout(() => reply(m.id, true, { order: { no: '26-118', status: { word: 'Design uploaded', cls: 'blue' }, family: 'HARRIS', monument: 'Upright, Jet Black, 36 x 6 x 24 in', proof: { word: 'Not sent', cls: 'warn' } } }), 400); return;
      case 'win.openOrders': case 'win.openBuilder': case 'win.help': reply(m.id, true, {}); return;
      case 'win.start': reply(m.id, true, { type: 'start', units: 'in', lists, captions, remember: {} }); return;
      case 'fills.apply': d.granite = a.key; reply(m.id, true, { changed: d.count || 1, of: d.count || 1 }); sendView(); return;
      case 'fills.finish': d.finish = a.finish; reply(m.id, true, {}); sendView(); return;
      case 'fills.paint': d.paint = a.key; reply(m.id, true, {}); sendView(); return;
      case 'fills.unpaint': d.paint = ''; reply(m.id, true, {}); sendView(); return;
      case 'fills.grey': d.grey = true; reply(m.id, true, {}); sendView(); return;
      case 'fills.restore': d.grey = false; reply(m.id, true, {}); sendView(); return;
      case 'panels.spread':
        toPage({ type: 'busy', on: true, why: 'Click two points on the drawing' });
        setTimeout(() => { toPage({ type: 'busy', on: false }); reply(m.id, true, {}); }, 1800);
        return;
      case 'panels.space': case 'panels.build': reply(m.id, true, {}); return;
      case 'panels.save': reply(m.id, true, { changed: 'Saved as shop standard', note: 'Build panel on the toolbar now uses these panel lines.' }); return;
      case 'panels.rebuild': reply(m.id, true, { changed: 'Rebuild panel' }); sendView(); return;
      default: reply(m.id, false, null, 'The preview does not know ' + m.panel + '.' + m.action + '.');
    }
  }

  let subLocked = P.get('sub') === '0';
  function start() {
    toPage({ type: 'start', units: 'in', lists, captions,
      remember: { tabs: P.get('tab') ? { [cur === 'nodes' ? 'lines' : cur === 'set' ? 'emblem' : cur]: P.get('tab') } : {}, keep: true, anchor: 7, openGroups: ['fav', 'black'], panelLock: true } });
    if (subLocked) toPage({ type: 'subscription', locked: true, message: 'Locked: sign in to DeepCarve to make changes.' }, 10);
    sendView();
    if (P.get('busy') === '1') toPage({ type: 'busy', on: true, why: 'Click two points on the drawing' }, 60);
    if (P.get('fly') === '1') setTimeout(() => { const b = document.querySelector('#cornerwrap .sqb'); if (b) b.click(); }, 700);
    if (P.get('help') != null) setTimeout(() => { const q = document.querySelectorAll('#body .qh')[+P.get('help')]; if (q) q.click(); }, 800);
  }

  // the sample bar (preview only)
  function bar() {
    if (P.get('bar') === '0') return;
    const { h } = WIN;
    const names = { none: 'Nothing selected', piece: 'Granite piece', text: 'Text / lettering', panel: 'Panel', lines: 'Lines and shapes', nodes: 'Lines, nodes picked', mixed: 'Mixed selection', many: 'Many shapes', emblem: 'Two emblems', set: 'Compounded piece', nodoc: 'No drawing' };
    const sel = h('select', { 'aria-label': 'Sample selection' });
    Object.entries(names).forEach(([k, t]) => sel.append(h('option', { value: k, selected: k === cur }, t)));
    sel.addEventListener('change', () => { cur = sel.value; selNo++; sendView(); });
    const lock = h('input', { type: 'checkbox', checked: subLocked });
    lock.addEventListener('change', () => { subLocked = lock.checked; toPage({ type: 'subscription', locked: subLocked, message: subLocked ? 'Locked: sign in to DeepCarve to make changes.' : '' }); });
    document.body.prepend(h('div', { class: 'pvbar' }, h('b', {}, 'Preview'), 'Sample:', sel, h('label', {}, lock, ' Subscription closed')));
  }

  WIN.attach({
    postMessage(text) { let m; try { m = JSON.parse(text); } catch (e) { return; } setTimeout(() => handle(m), 0); },
    addEventListener(type, fn) { if (type === 'message') listeners.push(fn); }
  });
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', bar); else bar();
})();
