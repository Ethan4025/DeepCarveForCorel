/* DeepCarve window: the Emblem part and the Emblem tab (docs/Emblem-Editor-Plan.md 5.2 and 11.6).
 * Round 2 (2026-12-09): the Emblems block, under the open tab whenever emblems or a compounded piece are selected.
 * Round 4 (2026-12-09): its own part. Emblems or a compounded piece, alone or with panels, show the Emblem part (tabs
 *   Emblem, Size); only panels show the Panel part, which now has an Emblem tab too (WindowKinds.Tabs). Other parts
 *   (lines, a mix with lettering) still show the block under their tabs (window.js).
 * Round 5 (2026-12-09): Paint and Finish inside on the Emblem tab (owner, 2026-12-08: the whole emblem is painted, no
 *   break-apart; the granite inside is the stone's, only its finish is picked). Fields: emblem.paint (a paint name, ""
 *   = No paint), emblem.finish (Polish, Frost, Dusted, Rough, Pitched, Starburst; "" = No granite inside), emblem.refit,
 *   emblem.match. Each is one undo step on the host.
 * view.emblem (host: WindowRead.EmblemWords / EmblemRules.Window): { members, sets, canCompound, canUncompound, paint, why,
 *   look } null when the selection is too big to read (more than 60 shapes) or holds no emblem.
 *   look (WindowRead.EmblemLook / EmblemColours.Read; up to 12 shapes): { paint ("" none, null Mixed), granite, stone,
 *   finish ("" none, null Mixed), finishes [enum names], refit, mismatch, shows, isSet, noStone }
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

  // ---------------------------------------------------------------- paint and finish inside (round 5, 2026-12-09)
  // owner, 2026-12-08: the paint is the emblem's line colour and goes on the WHOLE emblem (section 10: no break-apart);
  // the granite inside is always the stone's (revision 4), only its finish is picked. The word is always "paint".
  let everyPaint = false;
  let lookFor = null;   // the selection "Show every paint" was pressed for
  const DEFAULT_SHOP = ['Black', 'White', 'Gold', 'Silver', 'Bronze', 'Gold leaf'];
  const FINISH_WORDS = { Polish: 'Polished', Frost: 'Steeled', Dusted: 'Dusted', Rough: 'Sawn', Pitched: 'Rock Pitch', Starburst: 'Starburst' };

  function finishWord(key) {
    const f = (WIN.lists().finishes || []).find(x => x.key === key);
    return (f && f.word) || FINISH_WORDS[key] || key;
  }

  function paintOptions(current) {
    const shop = (WIN.lists().emblemPaints && WIN.lists().emblemPaints.length) ? WIN.lists().emblemPaints : DEFAULT_SHOP;
    const opts = [{ value: '', text: 'No paint' }].concat(shop.map(n => ({ value: n, text: n })));
    const have = new Set(opts.map(o => o.value));
    const rest = (WIN.lists().paints || []).filter(p => p.key && !have.has(p.key));
    rest.forEach(p => { if (everyPaint || p.key === current) { opts.push({ value: p.key, text: p.label || p.key }); have.add(p.key); } });
    if (current && !have.has(current)) opts.push({ value: current, text: current });
    return opts;
  }

  // lookBlocks(view.emblem.look) -> [Paint section, Finish inside section], or [] when the host sent none
  function lookBlocks(L) {
    if (!L) return [];
    const out = [];
    const paintKids = [ui().row('Paint', ui().select('emblem.paint', paintOptions(L.paint), L.paint == null ? null : L.paint, 'Paint', { mixedText: 'Mixed' }))];
    if (!everyPaint) paintKids.push(ui().btns(ui().btn('Show every paint', () => { everyPaint = true; WIN.render(); }, { title: 'Adds every paint of the paint list under the shop\'s emblem paints' })));
    if (L.isSet && L.paint) paintKids.push(h('p', { class: 'hint' }, 'One paint for the piece: ' + L.paint + '.'));
    out.push(ui().sec('Paint', null, ...paintKids));

    const finKids = [];
    if (L.noStone) finKids.push(h('p', { class: 'hint' }, 'No stone under this emblem: put it on a granite piece first'));
    else if (L.granite) finKids.push(h('p', { class: 'hint' }, 'Granite: ' + L.granite + (L.stone ? ' (from the ' + L.stone + ')' : '')));
    else finKids.push(h('p', { class: 'hint' }, 'The selected emblems are on stones of different granites. Select one stone\'s emblems.'));
    const finishes = (L.finishes || []).map(f => ({ value: f, text: finishWord(f) }));
    const can = !!L.granite && !L.noStone;
    // review, 2026-12-09: granite inside can always be taken off, also from an emblem moved off its stone
    const hasSome = L.finish !== '';
    const fopts = [{ value: '', text: 'No granite inside' }].concat(finishes);
    if (L.finish && !finishes.some(f => f.value === L.finish)) fopts.push({ value: L.finish, text: finishWord(L.finish) });
    finKids.push(ui().row('Finish inside', ui().select('emblem.finish', fopts, L.finish == null ? null : L.finish, 'Finish inside', { disabled: !can && !hasSome, mixedText: 'Mixed' })));
    const fix = [];
    if (L.refit) fix.push(ui().btn('Refit', () => WIN.edit('emblem.refit', true, 'Refit'), { title: 'The emblem changed shape: makes its granite inside fit its outline again' }));
    if (L.mismatch) {
      finKids.push(h('p', { class: 'hint' }, 'This emblem shows ' + (L.shows || 'another granite') + '; the stone under it is ' + (L.granite || 'another granite') + '.'));
      fix.push(ui().btn('Match the stone', () => WIN.edit('emblem.match', true, 'Match the stone'), { title: 'Gives the granite inside the stone\'s granite, keeping its finish' }));
    }
    if (fix.length) finKids.push(ui().btns(...fix));
    out.push(ui().sec('Finish inside', null, ...finKids));
    return out;
  }

  // the Emblem tab (the Emblem part, and the Panel part's Emblem tab)
  function emblemTab() {
    const e = WIN.S.view.emblem;
    // round 5: a new selection shows the shop's paints again
    if (WIN.S.view.selKey !== lookFor) { everyPaint = false; lookFor = WIN.S.view.selKey; }
    const look = lookBlocks(e && e.look);
    const block = emblemBlock(e, WIN.S.view.selKey, true);
    if (block) return h('div', {}, ...look, block);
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
