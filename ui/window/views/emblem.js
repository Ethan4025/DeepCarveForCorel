/* DeepCarve window: the Emblem part and the Emblem tab (docs/Emblem-Editor-Plan.md 5.2 and 11.6).
 * Round 2 (2026-12-09): the Emblems block, under the open tab whenever emblems or a compounded piece are selected.
 * Round 4 (2026-12-09): its own part. Emblems or a compounded piece, alone or with panels, show the Emblem part (tabs
 *   Emblem, Size); only panels show the Panel part, which now has an Emblem tab too (WindowKinds.Tabs). Other parts
 *   (lines, a mix with lettering) still show the block under their tabs (window.js). Paint and Finish inside come in
 *   round 5.
 * view.emblem (host: WindowRead.EmblemWords / EmblemRules.Window): { members, sets, canCompound, canUncompound, paint, why }
 *   null when the selection is too big to read (more than 60 shapes) or holds no emblem.
 * Compound emblems: run emblems.compound (owner, revision 4, 2026-12-08: offered for 2 or more emblems or panels).
 * Uncompound emblems: set emblem.uncompound = "old" | "keep" (owner Q10-1, 2026-12-08): "Take back its old paint" (the
 *   default) or "Keep the compounded paint". The two choices show only when a selected piece has a paint of its own
 *   (e.paint; a piece has no paint until round 5). The choice is not remembered: it starts on the default for each new
 *   selection (review fix, 2026-12-09).
 * Before Uncompound throws anything away the host asks ONE question (round 4): an effect on the piece, edits inside it.
 *   No changes nothing, and the footer says "Nothing was changed".
 */
(function () {
  'use strict';
  const { h } = WIN;
  const ui = () => WIN.ui;
  let how = 'old';
  let howFor = null;   // the selection the choice was made for

  const n = (k, one, many) => k + ' ' + (k === 1 ? one : many);

  // plain words for what is selected and what the buttons will do (owner: plain English, 2026-12-09)
  function words(e) {
    if (e.sets > 0 && e.members > 0) return 'A compounded piece and ' + n(e.members, 'emblem', 'emblems') + ' are selected.';
    if (e.sets > 0) return (e.sets === 1 ? 'A compounded piece: its emblems' : n(e.sets, 'compounded piece', 'compounded pieces') + ': their emblems') +
      ' move, size and turn as one. Uncompound gives them back exactly as they were, each on its own layer and in its own place.';
    if (e.members >= 2) return n(e.members, 'emblem', 'emblems') + ' selected. Compound puts the ones that touch together as one piece: the ' +
      'higher one covers the lower, and the outside edges join into one outline. Your own emblems are kept hidden inside it, untouched.';
    return 'One emblem or panel selected. Select it together with the emblems that touch it to compound them.';
  }

  // emblemBlock(view.emblem, selKey, inTab) -> a section, or null when there is nothing to offer
  function emblemBlock(e, selKey, inTab) {
    if (!e || (!(e.members > 0) && !(e.sets > 0))) return null;
    // a new selection (or a piece without paint) starts on the default again
    if (selKey !== howFor || !e.paint) { how = 'old'; howFor = selKey; }
    const kids = [];
    if (inTab) kids.push(h('p', { class: 'hint' }, words(e)));
    if (e.canUncompound) {
      if (e.paint) {
        // always: a click on the shown choice still sets it (the button row is not rebuilt between clicks)
        kids.push(ui().row('Paint', ui().seg('emblem.uncompound', [
          { value: 'old', text: 'Take back its old paint' },
          { value: 'keep', text: 'Keep the compounded paint' }], how, 'Paint after Uncompound', { always: true, onpick: v => { how = v; } })));
      }
      kids.push(ui().btns(ui().btn(WIN.caption('emblems.uncompound'),
        () => WIN.edit('emblem.uncompound', e.paint ? how : 'old', WIN.caption('emblems.uncompound')),
        { primary: true, title: 'Takes the piece apart: your emblems come back exactly as they were' })));
    } else {
      kids.push(ui().btns(ui().btn(WIN.caption('emblems.compound'), () => WIN.run('emblems.compound'),
        { primary: true, disabled: !e.canCompound, title: e.canCompound ? 'Puts the selected emblems that touch together as one piece' : (e.why || null) })));
      // in the tab the words above already say it for a single emblem
      if (!e.canCompound && e.why && !(inTab && e.members < 2 && !(e.sets > 0))) kids.push(h('div', { class: 'row' }, h('span', { class: 'unit' }, e.why)));
    }
    return ui().sec(inTab ? 'Compound' : 'Emblems', null, ...kids);
  }

  // the Emblem tab (the Emblem part, and the Panel part's Emblem tab)
  function emblemTab() {
    const e = WIN.S.view.emblem;
    const block = emblemBlock(e, WIN.S.view.selKey, true);
    if (block) return h('div', {}, block);
    return h('div', {}, ui().sec('Compound', null, h('p', { class: 'hint' },
      // review 2026-12-09: the host sends selCount for every part (the Panel part's data has no count)
      e === null && (WIN.S.view.selCount || (WIN.S.view.data || {}).count || 0) > 60
        ? 'Too many shapes are selected to check the emblems. Select fewer shapes.'
        : 'Select two or more emblems or panels that touch to compound them. Mark a shape as an emblem from the Emblems drop-down of the DeepCarve Tools toolbar.')));
  }

  WIN.emblemBlock = emblemBlock;
  WIN.emblemTab = emblemTab;

  WIN.views = WIN.views || {};
  WIN.views.emblem = {
    tabs: [
      { id: 'emblem', label: 'Emblem', render: emblemTab },
      { id: 'size', label: 'Size', render: () => h('div', {}, WIN.sizeBlock(WIN.S.view.size)) }
    ]
  };
})();
