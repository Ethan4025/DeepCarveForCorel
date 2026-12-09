/* DeepCarve window, a panel: Panel, Size, Finish, Emblem tabs (Emblem: views/emblem.js, emblem plan round 4, 2026-12-09).
 * view.data: { panelKind:"family"|"names"|"epitaph"|null, margin:{ends, topBottom, unit:"in"|"xLetter"},
 *   lines: the SELECTED panel's own values (round 6, 2026-12-09) {type (style words), hard, frost, bar, scallop:bool, radius,
 *     filled:bool, shape:"rect"|"rounded"|"scallop"|"curve", corners:"square"|"scallop"|"drawn"} or {blocked:"Uncompound
 *     first..."} or null, finish:"Frost"|..., doubleOutline:bool }
 * Patch: proportions {word, cls, fill:"82% of the width"}.
 * Panel: kind (panel.kind), Proportions word + ? (with the fill), Fit panel to names (panels.fit, primary), and the
 *   Rebuild block (emblem plan 9.5 / 11.7, round 6, 2026-12-09; owner, revision 4: "rebuild the panel to take off rounds,
 *   or change from a double outline to a single or a sunk panel"): Lines, Line width, Steeled band or Bar, Corners
 *   (Square takes off the rounds, owner Q10-3), Scallop size, Make rectangle (a drawn curve only), Cut as, Rebuild panel
 *   (set panel.rebuild = all the values at once; one undo step on the SELECTED panel) and a small Save as shop standard
 *   (panels.save: the only window button that changes the shop's saved panel options). The values are only kept on this
 *   page until Rebuild panel; a new selection shows that panel's own values again.
 * Size: Margin Ends / Top and bottom (panel.margin.ends, panel.margin.topBottom: shop-wide, same as Settings) + ?,
 *   the size block from the middle (no 9-point grid) + ?. (The Panel lines fields that were here changed the shop's saved
 *   options instead of the panel: moved to the Rebuild block, round 6.)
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
      ui().btns(ui().btn(WIN.caption('panels.fit'), () => WIN.run('panels.fit'))),
      rebuildBlock(d.lines));
  }

  // ---------------------------------------------------------------- Rebuild panel (round 6, 2026-12-09)
  // The block starts on the selected panel's own values and keeps your changes on this page until Rebuild panel (no
  // change is sent before that). Nothing here changes the shop's saved options except Save as shop standard.
  let draft = null;
  let draftFor = null;   // the selection the values are for
  const NO_LINES = ['Steeled panel only', 'Sunk panel'];
  const CUT = [{ value: true, text: 'Filled (steeled and lines)' }, { value: false, text: 'Cutting outline only' }];

  function cornerChoices(shape) {
    // owner Q10-3, 2026-12-08: taking off the rounds means square corners. A drawn curve has no corner to square: it
    // keeps its outline ("As drawn") unless Make rectangle is ticked
    if (shape === 'curve') return [{ value: 'drawn', text: 'As drawn' }, { value: 'scallop', text: 'Scalloped' }];
    if (shape === 'rounded') return [{ value: 'drawn', text: 'Rounded' }, { value: 'square', text: 'Square' }, { value: 'scallop', text: 'Scalloped' }];
    return [{ value: 'square', text: 'Square' }, { value: 'scallop', text: 'Scalloped' }];
  }

  // a length box kept on this page (sent with Rebuild panel)
  function lengthRow(label, key, title) {
    const box = WIN.fields.num('rb.' + key, draft[key], { label, title: title || null,
      commit: (field, raw) => {
        const n = DCLength.parse(String(raw).trim().replace(/"\s*$/, ''));
        if (n == null || !(n > 0)) { WIN.foot('Can\'t change: ' + DCLength.MESSAGE, 'bad'); return false; }
        draft[key] = n;
        return true;
      } });
    return ui().row(label, box, h('span', { class: 'unit' }, 'in'));
  }

  function options() {
    const d = draft;
    return { type: d.type, hard: d.hard, frost: d.frost, bar: d.bar, corners: d.corners, radius: d.radius,
      rectangle: !!d.rectangle, filled: d.filled !== false };
  }

  // rebuildBlock(view.data.lines) -> a section, or null when no panel was read
  function rebuildBlock(L) {
    if (!L) return null;
    if (L.blocked) return ui().sec('Rebuild', null, h('p', { class: 'hint' }, L.blocked));
    const key = WIN.S.view.selKey;
    if (!draft || draftFor !== key) {
      draft = { type: L.type, hard: L.hard, frost: L.frost, bar: L.bar, corners: L.corners || (L.scallop ? 'scallop' : 'square'),
        radius: L.radius, rectangle: false, filled: L.filled !== false };
      draftFor = key;
    }
    const d = draft;
    const styles = WIN.lists().panelStyles || [];   // start.lists.panelStyles (WindowContract.PanelStyles), "Sunk panel" too
    const kids = [ui().row('Lines', ui().select('rb.type', styles, d.type || null, 'Panel lines',
      { onpick: v => { d.type = v; WIN.render(); } }))];
    if (d.type === 'Sunk panel') kids.push(h('p', { class: 'hint' }, 'No lines, and a very light shadow inside the panel.'));
    if (!NO_LINES.includes(d.type)) kids.push(lengthRow('Line width', 'hard', 'The solid V-cut line'));
    if (d.type === 'Single line and steeled band') kids.push(lengthRow('Steeled band', 'frost', 'The steeled band outside the line'));
    if (d.type === 'Double line') kids.push(lengthRow('Bar', 'bar', 'The steeled bar between the two lines'));
    const corners = cornerChoices(L.shape);
    if (!corners.some(c => c.value === d.corners)) d.corners = corners[0].value;
    kids.push(ui().row('Corners', ui().seg('rb.corners', corners, d.corners, 'Corners', { onpick: v => { d.corners = v; WIN.render(); } })));
    if (d.corners === 'scallop') kids.push(lengthRow('Scallop size', 'radius'));
    if (L.shape === 'curve') {
      kids.push(ui().row(null, ui().check('rb.rectangle', d.rectangle, 'Make rectangle',
        { title: 'The arched or rounded top becomes square.', onpick: v => { d.rectangle = v; } })));
    }
    kids.push(ui().row('Cut as', ui().seg('rb.filled', CUT, d.filled !== false, 'Cut as', { onpick: v => { d.filled = v; } })));
    kids.push(ui().btns(
      ui().btn('Rebuild panel', async () => { await WIN.fields.flush(); return WIN.edit('panel.rebuild', options(), 'Rebuild panel'); },
        { primary: true, title: 'Builds this panel again with these values. One Ctrl+Z takes it back. The lettering is not moved.' }),
      ui().btn('Save as shop standard', async () => { await WIN.fields.flush(); return WIN.panel('panels', 'save', { options: options() }, 'Saved as shop standard'); },
        { cls: 'link', title: 'Build panel on the toolbar will use these panel lines from now on' })));
    return ui().sec('Rebuild', null, ...kids);
  }

  function sizeTab(d) {
    const m = d.margin || {};
    const xl = m.unit === 'xLetter';
    const mo = { unit: xl ? '× letter' : WIN.units(), kind: xl ? 'x' : 'in' };
    return h('div', {},
      ui().sec('Margin', d.panelKind === 'family' ? WIN.help.TEXT.marginFamily : WIN.help.TEXT.margin,
        ui().numRow('Ends', 'panel.margin.ends', m.ends, mo),
        ui().numRow('Top and bottom', 'panel.margin.topBottom', m.topBottom, mo)),
      WIN.sizeBlock(WIN.S.view.size, { panel: true }));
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
