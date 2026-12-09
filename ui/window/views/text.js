/* DeepCarve window, text and lettering: Font, Cut, Spacing, Role, Size tabs.
 * view.data: { count, letters, font|null, styles:[...], style|null, letterSize, widthPct, slant, fontSet|null, cut|null,
 *   raisedGranite:bool, stoneGranite:"<name>"|null, paint:"<key>"|"" , charSpacing, kerning|null (null = not 2 letters
 *   picked), lineSpacing, baseline, align:"left"|"center"|"right"|"full"|"force"|"none"|null, gaps:{across,down}, role:"family"|"names"|"epitaph"|null }
 * Slow parts come as a patch: cutMin {word,cls,title}, check {word,cls}, fontMix {word,cls},
 *   counts {family:{n,limit|null}, names:{...}, epitaph:{...}} (only while the Role tab is open).
 * Several text objects: a box whose values differ is blank with "Mixed"; typing applies to all of them.
 */
(function () {
  'use strict';
  const { h } = WIN;
  const ui = () => WIN.ui;
  // start.lists.roles [{key, name}] (WindowCounts.Roles and Labels)
  function rolesList() {
    const r = WIN.lists().roles;
    return Array.isArray(r) ? r.map(x => [x.key, x.name]) : [];
  }

  function askFonts() {
    const S = WIN.S;
    if (S.fonts || S.fontsAsked) return;
    S.fontsAsked = true;
    WIN.call('win', 'fonts', {}).then(r => { if (r && Array.isArray(r.list)) { S.fonts = r.list; WIN.render(); } }).catch(() => { S.fontsAsked = false; });
  }

  async function pickFont(font, d) {
    // the new font's own styles; keep the style if the font has it, else Regular (or its first style)
    let styles = null;
    try { const r = await WIN.call('win', 'styles', { font }); styles = r && Array.isArray(r.styles) ? r.styles : null; } catch (e) { /* the host picks */ }
    let style = d.style;
    if (styles && styles.length && !styles.includes(style)) style = styles.includes('Regular') ? 'Regular' : styles[0];
    if (styles) { WIN.S.view.data = Object.assign({}, WIN.S.view.data, { styles, style }); }
    return WIN.edit('text.font', font, 'Font', { args: { style: styles ? style : null } });
  }

  function fontTab(d) {
    const S = WIN.S;
    const list = S.fonts ? S.fonts.slice() : [];
    if (d.font && !list.includes(d.font)) list.unshift(d.font);
    const fontSel = ui().select('text.font', list, d.font, 'Font', { onpick: v => pickFont(v, d) });
    fontSel.addEventListener('mousedown', askFonts);
    fontSel.addEventListener('focus', askFonts);
    fontSel.addEventListener('keydown', askFonts);
    const styles = Array.isArray(d.styles) ? d.styles : [];
    const styleSel = ui().select('text.style', styles, d.style, 'Style', { disabled: styles.length <= 1, title: styles.length <= 1 ? 'This font has one style' : null });
    const sets = WIN.lists().fontSets || [];
    return h('div', {},
      ui().sec('Font', null, ui().row('Font', fontSel), ui().row('Style', styleSel)),
      ui().sec('Size (real size on the stone)', null,
        ui().numRow('Letter Size', 'text.letterSize', d.letterSize, { label: 'Letter Size', title: 'The capital height on the stone' }),
        h('div', { class: 'row' }, h('label', {}, 'Width'), WIN.fields.num('text.widthPct', d.widthPct, { kind: 'pct', label: 'Width' }), h('span', { class: 'unit' }, '%'),
          h('label', { class: 'auto' }, 'Slant'), WIN.fields.num('text.slant', d.slant, { kind: 'deg', label: 'Slant' }), h('span', { class: 'unit' }, '°'))),
      ui().sec('Font set', null, ui().select('text.fontSet', sets, d.fontSet || null, 'Font set', { mixed: false, placeholder: 'Pick a font set' })),
      ui().sec('Smallest size', null, ui().row('Check', WIN.status.st(d.cutMin || null))),
      ui().btns(ui().btn(WIN.caption('panels.split-lines'), () => WIN.run('panels.split-lines'), { primary: true })));
  }

  function cutTab(d) {
    const cuts = WIN.lists().cuts || [];
    const cut = cuts.find(c => c.name === d.cut);
    const paints = WIN.lists().paints || [{ key: '', label: 'No paint' }];
    const raised = !!(cut && cut.raised);
    const kids = [ui().row('Cut', ui().select('text.cut', cuts.map(c => c.name), d.cut, 'Engraving type'))];
    if (raised) {
      kids.push(ui().check('text.raisedGranite', d.raisedGranite !== false, 'Letters show the stone\'s granite',
        { title: 'Raised letters stand up from the stone, so they show its granite' + (d.stoneGranite ? ' (' + d.stoneGranite + ')' : '') + '.' }));
      if (d.raisedGranite !== false) kids.push(h('div', { class: 'why' }, d.stoneGranite ? 'Now: ' + d.stoneGranite + ', the granite of the stone under the letters.' : 'No granite stone under these letters yet.'));
    }
    const pickPaint = v => v ? WIN.panel('fills', 'paint', { key: v }, (paints.find(p => p.key === v) || {}).label || 'Paint')
      : WIN.panel('fills', 'unpaint', {}, 'No paint');
    return h('div', {},
      ui().sec('Engraving type', WIN.help.TEXT.cut, ...kids),
      ui().sec('Paint', null, ui().row('Paint', ui().select('paint', paints.map(p => ({ value: p.key, text: p.label })), d.paint == null ? null : d.paint, 'Paint', { onpick: pickPaint }))));
  }

  // CorelDRAW's own alignment words (cdrAlignment). d.align null = the selected texts differ (or a paragraph mixes
  // them): no button is shown as current. A refused change puts the buttons back as they were.
  const ALIGNS = [
    { value: 'left', title: 'Left' },
    { value: 'center', title: 'Center' },
    { value: 'right', title: 'Right' },
    { value: 'full', title: 'Full justify (every line but the last fills the width)' },
    { value: 'force', title: 'Force justify (every line fills the width, the last one too)' }
  ];
  function alignSeg(d) {
    const cur = ALIGNS.some(a => a.value === d.align) ? d.align : null;
    return ui().seg('text.align', ALIGNS.map(a => ({ value: a.value, text: ui().icon('align-' + a.value), title: a.title })), cur, 'Align',
      { cls: 'icons', onpick: v => WIN.edit('text.align', v, 'Align').then(ok => { if (!ok) WIN.render(); }) });
  }

  function spacingTab(d) {
    const f = WIN.fields, u = WIN.units(), gaps = d.gaps || {};
    const kern = d.kerning === null || d.kerning === undefined;
    const spaceBtn = (id, dir) => ui().btn(WIN.caption(id), () => WIN.panel('panels', 'space', { dir, gap: (document.querySelector('[data-field="gaps.' + dir + '"]') || {}).value }, WIN.caption(id)), { cls: 'wide' });
    return h('div', {},
      ui().sec('Letters', null,
        ui().numRow('Letter space', 'text.charSpacing', d.charSpacing, { kind: 'pct' }),
        ui().row('Kerning', f.num('text.kerning', kern ? null : d.kerning, { kind: 'pct', label: 'Kerning', disabled: kern, noMixed: kern, placeholder: kern ? '' : null,
          title: kern ? 'Pick 2 letters with the Text tool to set the space between them' : 'The space between the 2 letters picked' }), h('span', { class: 'unit' }, '%'),
          kern ? h('span', { class: 'note' }, 'Pick 2 letters') : null)),
      ui().sec('Lines', null,
        ui().numRow('Line spacing', 'text.lineSpacing', d.lineSpacing, { kind: 'pct' }),
        ui().numRow('Baseline shift', 'text.baseline', d.baseline, { kind: 'pct' })),
      ui().sec('Alignment', null, ui().row('Align', alignSeg(d))),
      ui().sec('Panel spacing', WIN.help.TEXT.panelSpacing,
        h('div', { class: 'row' }, spaceBtn('panels.space-across', 'across'), f.num('gaps.across', gaps.across, { label: 'Horizontal gap' }), h('span', { class: 'unit' }, u)),
        h('div', { class: 'row' }, spaceBtn('panels.space-down', 'down'), f.num('gaps.down', gaps.down, { label: 'Vertical gap' }), h('span', { class: 'unit' }, u)),
        h('div', { class: 'btns' },
          ui().btn(WIN.caption('panels.spread'), () => WIN.panel('panels', 'spread', {})),
          WIN.help.q(WIN.help.TEXT.spread, 'Space between points'))));
  }

  function roleTab(d) {
    const st = WIN.status.st;
    const roles = rolesList();
    const radios = roles.map(([v, label]) => {
      const r = h('input', { type: 'radio', name: 'role', value: v, checked: d.role === v, 'data-field': 'text.role' });
      r.addEventListener('change', () => { if (r.checked) WIN.edit('text.role', v, 'Lettering role: ' + label); });
      return h('label', { class: 'chk' }, r, h('span', {}, label));
    });
    const counts = d.counts;
    let countRows;
    if (!counts) countRows = [ui().row('Count', st(null))];
    else countRows = roles.map(([v, label]) => {
      const c = counts[v] || { n: 0, limit: null };
      const over = c.limit != null && c.limit > 0 && c.n > c.limit;
      return h('div', { class: 'cnt-row' + (over ? ' over' : ''), title: c.limit ? 'Shop\'s number: ' + c.limit : 'No limit set in Settings' },
        h('label', {}, label + ':'), h('b', {}, String(c.n)), over ? st({ word: 'Over by ' + (c.n - c.limit), cls: 'warn' }) : null);
    });
    return h('div', {},
      ui().sec('Lettering role', WIN.help.TEXT.role, ...radios),
      ui().sec('Check', null, ui().row('Lettering', st(d.check || null)), ui().row('Fonts used', st(d.fontMix || null))),
      ui().sec('Letter count', WIN.help.TEXT.count, ...countRows),
      ui().btns(ui().btn(WIN.caption('lettering.check'), () => WIN.run('lettering.check'), { primary: true })));
  }

  WIN.views = WIN.views || {};
  WIN.views.text = {
    tabs: [
      { id: 'font', label: 'Font', render: fontTab },
      { id: 'cut', label: 'Cut', render: cutTab },
      { id: 'space', label: 'Spacing', render: spacingTab },
      { id: 'role', label: 'Role', render: roleTab },
      { id: 'size', label: 'Size', render: () => h('div', {}, WIN.sizeBlock(WIN.S.view.size)) }
    ]
  };
})();
