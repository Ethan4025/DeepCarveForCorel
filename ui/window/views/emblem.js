/* DeepCarve window: the Emblems block (docs/Emblem-Editor-Plan.md 5.2 and 11.6; round 2, 2026-12-09).
 * Shown under the open tab whenever emblems or a compounded piece are selected, whatever the view (lines, panel,
 * mixed ...). Round 5 moves it into the Emblem tab of its own view.
 * view.emblem (host: WindowRead.EmblemWords / EmblemRules.Window): { members, sets, canCompound, canUncompound, paint, why }
 * Compound emblems: run emblems.compound (owner, revision 4: offered for 2 or more emblems or panels).
 * Uncompound emblems: set emblem.uncompound = "old" | "keep" (owner Q10-1, 2026-12-08): "Take back its old paint" (the
 *   default) or "Keep the compounded paint". The two choices show only when a selected piece has a paint of its own
 *   (e.paint; a piece has no paint until round 5). The choice is not remembered: it starts on the default for each new
 *   selection (review fix, 2026-12-09).
 */
(function () {
  'use strict';
  const { h } = WIN;
  const ui = () => WIN.ui;
  let how = 'old';
  let howFor = null;   // the selection the choice was made for

  // emblemBlock(view.emblem, selKey) -> a section, or null when there is nothing to offer
  function emblemBlock(e, selKey) {
    if (!e || (!(e.members > 0) && !(e.sets > 0))) return null;
    // a new selection (or a piece without paint) starts on the default again
    if (selKey !== howFor || !e.paint) { how = 'old'; howFor = selKey; }
    const kids = [];
    if (e.canUncompound) {
      if (e.paint) {
        // always: a click on the shown choice still sets it (the button row is not rebuilt between clicks)
        kids.push(ui().row('Paint', ui().seg('emblem.uncompound', [
          { value: 'old', text: 'Take back its old paint' },
          { value: 'keep', text: 'Keep the compounded paint' }], how, 'Paint after Uncompound', { always: true, onpick: v => { how = v; } })));
      }
      kids.push(ui().btns(ui().btn(WIN.caption('emblems.uncompound'),
        () => WIN.edit('emblem.uncompound', e.paint ? how : 'old', WIN.caption('emblems.uncompound')), { primary: true })));
    } else {
      kids.push(ui().btns(ui().btn(WIN.caption('emblems.compound'), () => WIN.run('emblems.compound'),
        { primary: true, disabled: !e.canCompound, title: e.canCompound ? 'Puts the selected emblems that touch together as one piece' : (e.why || null) })));
      if (!e.canCompound && e.why) kids.push(h('div', { class: 'row' }, h('span', { class: 'unit' }, e.why)));
    }
    return ui().sec('Emblems', null, ...kids);
  }

  WIN.emblemBlock = emblemBlock;
})();
