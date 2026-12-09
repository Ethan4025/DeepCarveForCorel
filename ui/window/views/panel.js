/* DeepCarve window, a panel: Panel, Size, Finish, Emblem tabs (Emblem: views/emblem.js, emblem plan round 4, 2026-12-09).
 * view.data: { panelKind:"family"|"names"|"epitaph"|null, margin:{ends, topBottom, unit:"in"|"xLetter"},
 *   lines:{type, hard, scallop:bool, radius}, finish:"Frost"|..., doubleOutline:bool }
 * Patch: proportions {word, cls, fill:"82% of the width"}.
 * Panel: kind (panel.kind), Proportions word + ? (with the fill), Fit panel to names (panels.fit, primary).
 * Size: Margin Ends / Top and bottom (panel.margin.ends, panel.margin.topBottom: shop-wide, same as Settings) + ?,
 *   the size block from the middle (no 9-point grid) + ?, Panel lines: Style (panel.lines.type), Line Width
 *   (panel.lines.hard), Corners Square / Scalloped (panel.lines.scallop), Scallop (panel.lines.radius, only when
 *   Scalloped), Edit Panel (panels.build, primary; the toolbar calls it Build panel; owner's names 2026-12-07).
 * Finish: finish tiles and the lock. Locked (whole panel): fills.finish {finish}. Unlocked (one section of a double
 *   outline panel): set panel.sectionFinish = finish key. The lock is remembered on this PC (window.panel-lock).
 */
(function () {
  'use strict';
  const { h } = WIN;
  const ui = () => WIN.ui;
  // start.lists.panelKinds [{key, name}]
  function kinds() {
    const k = WIN.lists().panelKinds;
    return Array.isArray(k) ? k.map(x => ({ value: x.key, text: x.name })) : [];
  }

  function panelTab(d) {
    const p = d.proportions;
    return h('div', {},
      ui().sec('Panel kind', null, ui().row('Kind', ui().seg('panel.kind', kinds(), d.panelKind, 'Panel kind'))),
      ui().sec('Proportions', WIN.help.TEXT.proportions(p && p.fill), ui().row('Check', WIN.status.st(p || null))),
      ui().btns(ui().btn(WIN.caption('panels.fit'), () => WIN.run('panels.fit'), { primary: true })));
  }

  function sizeTab(d) {
    const m = d.margin || {}, L = d.lines || {};
    const xl = m.unit === 'xLetter';
    const mo = { unit: xl ? '× letter' : WIN.units(), kind: xl ? 'x' : 'in' };
    const styles = WIN.lists().panelStyles || [];   // start.lists.panelStyles (WindowContract.PanelStyles)
    const lineKids = [
      ui().row('Style', ui().select('panel.lines.type', styles, L.type || null, 'Panel line style')),
      ui().numRow('Line Width', 'panel.lines.hard', L.hard, {}),
      ui().row('Corners', ui().seg('panel.lines.scallop', [{ value: false, text: 'Square' }, { value: true, text: 'Scalloped' }], !!L.scallop, 'Corners'))
    ];
    if (L.scallop) lineKids.push(ui().numRow('Scallop', 'panel.lines.radius', L.radius, {}));
    return h('div', {},
      ui().sec('Margin', d.panelKind === 'family' ? WIN.help.TEXT.marginFamily : WIN.help.TEXT.margin,
        ui().numRow('Ends', 'panel.margin.ends', m.ends, mo),
        ui().numRow('Top and bottom', 'panel.margin.topBottom', m.topBottom, mo)),
      WIN.sizeBlock(WIN.S.view.size, { panel: true }),
      ui().sec('Panel lines', null, ...lineKids),
      ui().btns(ui().btn('Edit Panel', () => WIN.panel('panels', 'build', {}, 'Edit Panel'), { primary: true })));
  }

  function finishTab(d) {
    const S = WIN.S;
    const can = !!d.doubleOutline;
    const locked = S.panelLock || !can;
    const lock = h('button', { type: 'button', class: 'lockbtn ' + (locked ? 'locked' : 'unlocked'), disabled: !can,
      title: !can ? 'Only a double outline panel can change one section at a time' : 'Click to ' + (locked ? 'unlock' : 'lock'),
      'aria-pressed': String(locked), html: (locked ? ui().LOCK_ON : ui().LOCK_OFF) + (locked ? 'Locked' : 'Unlocked') });
    lock.addEventListener('click', () => { S.panelLock = !S.panelLock; WIN.remember('panel-lock', S.panelLock); WIN.render(); });
    const pick = f => locked
      ? WIN.panel('fills', 'finish', { finish: f.key }, f.word + ' on the whole panel')
      : WIN.edit('panel.sectionFinish', f.key, f.word + ' on the picked section');
    return h('div', {},
      ui().sec('Panel finish', null,
        ui().finishGrid(d.finish, pick),
        h('div', { class: 'row', style: { marginTop: '8px' } }, lock,
          WIN.help.q(!can ? WIN.help.TEXT.lockNone : locked ? WIN.help.TEXT.lockOn : WIN.help.TEXT.lockOff, 'Finish lock'))));
  }

  WIN.views = WIN.views || {};
  WIN.views.panel = {
    tabs: [
      { id: 'panel', label: 'Panel', render: panelTab },
      { id: 'size', label: 'Size', render: sizeTab },
      { id: 'finish', label: 'Finish', render: finishTab },
      // emblem plan 5.2 (round 4, 2026-12-09): a panel counts as an emblem (owner Q2), so it can be compounded from here
      { id: 'emblem', label: 'Emblem', render: () => WIN.emblemTab() }
    ]
  };
})();
