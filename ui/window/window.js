/* DeepCarve window: the shell. Shows what fits the selection in CorelDRAW, as tabs, and sends each change to C#.
 *
 * Host to page messages handled here:
 *   {type:"start", units, lists:{granites,colors,favorites,finishes,pieceTypes,cuts,paints,fontSets,presets,panelStyles},
 *    captions:{toolId: caption}, remember:{tabs:{kind:tab}, keep, anchor, openGroups:[...], panelLock}}
 *   {type:"view", seq, kind, selKey, selCount, foot, locked, lockedWhy, size:{w,h,x,y,rot,fromMiddle,anchor}, data:{...}, emblem}
 *     emblem (optional): the Emblem tab, or the Emblems block under the tabs of parts without one (views/emblem.js;
 *     emblem plan rounds 2 and 4, 2026-12-09)
 *     selKey: the host's key for the selected shapes; an edit typed for another key is not sent. The page keeps its
 *     own open tab per kind (remembered through win.remember tab.<kind>).
 *   {type:"patch", seq, data:{...}}            merged into the view's data (slow checks: cutMin, check, fontMix, counts...)
 *   {type:"busy", on, why}                     a DeepCarve tool is running (or waiting for clicks on the drawing)
 *   {type:"subscription", locked, message}     no active DeepCarve subscription: show values, refuse changes
 *   {type:"listsChanged"}                      folders or catalogs changed: ask for "start" again (win.start)
 * Kinds: nodoc, none, piece, text, panel, lines, mixed, many, emblem. The tabs of each kind are in views/*.js.
 */
(function () {
  'use strict';
  const { h, call, send } = WIN;

  const S = {
    start: { units: 'in', lists: {}, captions: {}, remember: {} },
    view: { seq: -1, kind: 'nodoc', data: {}, size: null, foot: '' },
    lastViewJson: '',
    tab: {},             // kind -> tab id open
    keep: true,          // keep proportions
    anchor: 7,           // 0..8, 4 = the middle; 7 = bottom middle
    openGroups: null,    // granite color groups open (Set)
    panelLock: true,     // panel finish lock: true = whole panel
    locked: false, lockMsg: '',
    busy: false, busyWhy: '',
    fonts: null          // installed fonts once asked
  };
  WIN.S = S;

  const VIEWS = WIN.views = WIN.views || {};   // kind -> { tabs:[{id,label,icon,render(ctx)}], pickTab(data) }

  // ---------------------------------------------------------------- helpers the views use

  WIN.units = () => S.start.units || 'in';
  WIN.lists = () => S.start.lists || {};
  // a tool's caption from start.captions (ToolCatalog, so the window says what the toolbar says)
  WIN.caption = id => String((S.start.captions && S.start.captions[id]) || id).replace(/\s*(…|\.\.\.)\s*$/, '');
  // the host's key for "what is selected" (same shapes = same key); null when the host sends none (then only its seq check runs)
  WIN.selKey = () => S.view.selKey != null ? String(S.view.selKey) : null;
  WIN.data = () => S.view.data || {};

  // remembered choices that can be changed with a locked-layer shape picked (owner, Q6): they never change the drawing.
  // The host has the same list (WindowAllow.AnyTime, by its own names).
  const ANYTIME = ['contour.size', 'contour.holes', 'contour.corner', 'contour.keep', 'gaps.across', 'gaps.down',
    'panel.margin.ends', 'panel.margin.topBottom', 'piece.snap'];
  WIN.anyTime = field => ANYTIME.indexOf(field) >= 0;
  // of those, the ones remembered on this PC only also change while DeepCarve is Locked; the panel margins and Snap
  // together are the whole shop's and need the subscription (host: WindowAllow.ThisPcOnly)
  const THISPC = ['contour.size', 'contour.holes', 'contour.corner', 'contour.keep', 'gaps.across', 'gaps.down'];
  WIN.thisPcOnly = field => THISPC.indexOf(field) >= 0;

  // a change to the drawing: one Undo step named "DeepCarve: <field>" on the host
  // extra.sel = the selection the value was typed for (number boxes); an edit for an earlier selection is dropped here
  WIN.edit = async function (field, value, label, extra) {
    extra = extra || {};
    const anyTime = WIN.anyTime(field);
    if (S.locked && !WIN.thisPcOnly(field)) { foot('Can\'t change: Locked. Sign in to DeepCarve first.', 'off'); return false; }
    if (S.view.locked && !anyTime) { foot('Can\'t change: Locked layer', 'off'); return false; }
    if (extra.sel != null && WIN.selKey() != null && extra.sel !== WIN.selKey()) { foot('Selection changed; not applied', 'bad'); return false; }
    // seq = the view the value was typed for (number boxes), so the host can refuse it when the selection moved since
    const args = { field, value, seq: typeof extra.seq === 'number' ? extra.seq : S.view.seq };
    if (/^size\./.test(field)) { args.keep = S.keep; args.anchor = S.view.size && S.view.size.fromMiddle ? 4 : S.anchor; }
    if (extra.args) Object.assign(args, extra.args);
    try {
      const r = await call('win', 'set', args);
      if (r && r.cancelled) { foot('Nothing was changed', 'off'); return false; }   // the user said no to a question (emblems, round 4)
      done((r && r.changed) || label || field, r);
      return true;
    } catch (e) { failed(e); return false; }
  };

  // run a DeepCarve tool by id (through ToolCatalog on the host); unsent number boxes go first
  WIN.run = async function (tool, label, o) {
    o = o || {};
    await WIN.fields.flush();
    if (S.locked) { foot('Can\'t change: Locked. Sign in to DeepCarve first.', 'off'); return false; }
    try {
      const r = await call('win', 'run', { tool, shift: !!o.shift, seq: S.view.seq });
      if (r && r.cancelled) { foot('Nothing was changed', 'off'); return false; }   // the user said no to a question (emblems, round 4)
      foot((r && r.message) || ('Done: ' + (label || WIN.caption(tool))), 'ok');
      return true;
    } catch (e) { failed(e); return false; }
  };

  // an action of a Tools docker panel (fills, panels, lettering), on the host's allow-list
  WIN.panel = async function (panel, action, args, label) {
    await WIN.fields.flush();
    if (S.locked) { foot('Can\'t change: Locked. Sign in to DeepCarve first.', 'off'); return false; }
    try {
      const r = await call(panel, action, Object.assign({ seq: S.view.seq }, args || {}));
      if (label || (r && (r.note || r.partial))) done(label || (r && r.changed) || 'Done', r);
      return r == null ? true : r;
    } catch (e) { failed(e); return false; }
  };

  // remembered on this PC only (window.keep, window.anchor, window.tab.<kind>, window.open-groups, window.panel-lock)
  WIN.remember = (key, value) => { call('win', 'remember', { key, value }).catch(() => {}); };

  // "Changed: Letter Size (2 of 3 changed)", and the host's note when it sends one (then the line is orange-yellow)
  function done(what, r) {
    r = r || {};
    let text = 'Changed: ' + what;
    if (typeof r.partial === 'string' && r.partial) text += ' (' + r.partial + ')';
    const note = typeof r.note === 'string' ? r.note.trim() : '';
    if (note) text += '. ' + note;
    foot(text, note || r.partial ? 'warn' : 'ok');
  }

  function failed(e) {
    if (e.stale) foot('Selection changed; not applied', 'bad');
    else if (e.locked) foot('Can\'t change: Locked', 'off');
    else foot('Can\'t change: ' + String(e.message || 'it did not work').replace(/^Can't change:\s*/i, ''), 'bad');
  }

  // ---------------------------------------------------------------- footer

  let footTimer = null;
  function foot(text, cls) {
    const r = document.getElementById('footR');
    clearTimeout(footTimer);
    r.textContent = text; r.className = 'r ' + (cls || ''); r.title = text;
    footTimer = setTimeout(footIdle, cls === 'bad' || cls === 'warn' ? 6000 : 2000);
  }
  function footIdle() {
    const r = document.getElementById('footR');
    r.className = 'r'; r.textContent = 'Units: ' + WIN.units(); r.title = '';
  }
  WIN.foot = foot;

  // ---------------------------------------------------------------- render

  function currentTabs() {
    const v = VIEWS[S.view.kind];
    return v ? v.tabs.filter(t => !t.when || t.when(WIN.data())) : [];
  }

  function render() {
    const kind = S.view.kind;
    const tabs = currentTabs();
    const snap = WIN.fields.snapshot();
    WIN.help.close();
    const tabBar = document.getElementById('tabs');
    const body = document.getElementById('body');
    tabBar.textContent = '';
    WIN.rendering = true;           // removing a box with the keyboard fires its blur: that must not send its half-typed value
    try { body.textContent = ''; } finally { WIN.rendering = false; }
    if (!tabs.length) {
      tabBar.hidden = true;
      body.append(h('div', { class: 'empty' }, kind === 'nodoc' ? 'Open or start a drawing.' : 'Nothing to show.'));
    } else {
      tabBar.hidden = false;
      let tab = tabs.find(t => t.id === S.tab[kind]) || tabs[0];
      S.tab[kind] = tab.id;
      tabs.forEach(t => {
        const b = h('button', { type: 'button', role: 'tab', class: t.id === tab.id ? 'on' : '', 'aria-selected': String(t.id === tab.id), title: t.label },
          WIN.ui.icon(t.icon || t.id), h('span', {}, t.label));
        b.addEventListener('click', () => pickTab(t.id));
        tabBar.append(b);
      });
      try { body.append(tab.render(WIN.data())); }
      catch (e) { console.error(e); body.append(h('div', { class: 'empty' }, 'This tab could not be shown: ' + e.message)); }
      // Compound / Uncompound emblems under every tab while emblems are selected (owner, revision 4, 2026-12-08), unless
      // the part has an Emblem tab of its own (the Emblem and Panel parts; emblem plan round 4, 2026-12-09)
      try { const eb = !tabs.some(t => t.id === 'emblem') && WIN.emblemBlock && WIN.emblemBlock(S.view.emblem, S.view.selKey); if (eb) body.append(eb); }
      catch (e) { console.error(e); }
    }
    body.classList.toggle('busy', S.busy);
    body.classList.toggle('locked', !!S.view.locked);
    // the any-time choices stay usable on a locked layer (window.css .pc-free). The whole row is marked only when every
    // control in it is an any-time choice (a ? help button is fine); a row that also holds a button that changes the
    // drawing (Space across / Space down beside the gaps) marks only the box and its unit, so that button stays grayed.
    const freeCtl = c => c.classList.contains('qh') || (c.closest('[data-field]') && WIN.anyTime(c.closest('[data-field]').getAttribute('data-field')));
    body.querySelectorAll('[data-field]').forEach(el => {
      if (!WIN.anyTime(el.getAttribute('data-field'))) return;
      const row = el.closest('.row, label.chk');
      if (row && Array.from(row.querySelectorAll('button, input, select, textarea')).every(freeCtl)) { row.classList.add('pc-free'); return; }
      el.classList.add('pc-free');
      const u = el.nextElementSibling;
      if (u && u.classList.contains('unit')) u.classList.add('pc-free');
    });
    document.getElementById('footL').textContent = S.view.foot || '';
    document.getElementById('footL').title = S.view.foot || '';
    notes();
    WIN.fields.restore(snap);
  }
  WIN.render = render;

  function pickTab(id) {
    const kind = S.view.kind;
    if (S.tab[kind] === id) return;
    WIN.fields.flush();
    S.tab[kind] = id;
    WIN.remember('tab.' + kind, id);
    send({ type: 'tab', kind, tab: id });
    document.getElementById('body').scrollTop = 0;
    render();
  }
  WIN.pickTab = pickTab;

  // the notes above the tabs: Locked (no subscription, with Sign in), busy (a tool is running)
  function notes() {
    const lock = document.getElementById('noteLocked'), busy = document.getElementById('noteBusy');
    lock.hidden = !S.locked;
    if (S.locked) {
      const g = lock.querySelector('.grow');
      g.textContent = '';
      g.append(WIN.status.st('Locked'), ' ', String(S.lockMsg || 'Sign in to DeepCarve to make changes.').replace(/^Locked:?\s*/i, '').replace(/^./, c => c.toUpperCase()));
    }
    busy.hidden = !(S.busy && S.busyWhy);
    if (S.busy) busy.textContent = S.busyWhy;
    if (S.view.locked && !S.locked) {
      lock.hidden = false;
      lock.querySelector('.grow').textContent = '';
      lock.querySelector('.grow').append(WIN.status.st(S.view.lockedWhy || 'Locked layer'), ' Unlock it in CorelDRAW to change the drawing here.');
      lock.querySelector('button').hidden = true;
    } else lock.querySelector('button').hidden = false;
  }

  // ---------------------------------------------------------------- messages from the host

  WIN.on('start', m => {
    S.start = { units: m.units || 'in', lists: m.lists || {}, captions: m.captions || {}, remember: m.remember || {} };
    const r = S.start.remember;
    if (r.tabs) Object.assign(S.tab, r.tabs);
    if (typeof r.keep === 'boolean') S.keep = r.keep;
    if (Number.isInteger(r.anchor) && r.anchor >= 0 && r.anchor <= 8) S.anchor = r.anchor;
    if (Array.isArray(r.openGroups)) S.openGroups = new Set(r.openGroups);
    if (typeof r.panelLock === 'boolean') S.panelLock = r.panelLock;
    footIdle();
    render();
  });

  WIN.on('view', m => {
    if (typeof m.seq === 'number' && m.seq < S.view.seq) return;         // an older view: dropped
    const json = JSON.stringify(Object.assign({}, m, { seq: 0 }));
    const prevKind = S.view.kind, prevData = S.view.data || {};
    S.view = { seq: m.seq, kind: m.kind || 'none', selKey: m.selKey, selCount: m.selCount || 0, foot: m.foot || '', locked: !!m.locked, lockedWhy: m.lockedWhy || '', size: m.size || null, data: m.data || {}, emblem: m.emblem || null };
    if (json === S.lastViewJson) return;                                // nothing new
    S.lastViewJson = json;
    const v = VIEWS[S.view.kind];
    let tabChanged = prevKind !== S.view.kind;
    if (v && v.pickTab) {                                               // e.g. nodes picked with the Shape tool: the Nodes tab
      const want = v.pickTab(S.view.data, prevKind === S.view.kind ? prevData : null);
      if (want && want !== S.tab[S.view.kind]) { S.tab[S.view.kind] = want; tabChanged = true; }
    }
    render();
    if (tabChanged) send({ type: 'tab', kind: S.view.kind, tab: S.tab[S.view.kind] || null });
  });

  WIN.on('patch', m => {
    if (typeof m.seq === 'number' && m.seq < S.view.seq) return;
    if (typeof m.seq === 'number' && m.seq > S.view.seq) return;         // for a view not here yet
    S.view.data = Object.assign({}, S.view.data, m.data || {});
    S.lastViewJson = '';
    render();
  });

  WIN.on('busy', m => { S.busy = !!m.on; S.busyWhy = m.on ? (m.why || '') : ''; render(); });
  WIN.on('subscription', m => { S.locked = !!m.locked; S.lockMsg = m.message || ''; render(); });
  // the host answers win.start with the same object as the start message
  WIN.on('listsChanged', () => { call('win', 'start', {}).then(r => { if (r && r.lists) { S.start.lists = r.lists; if (r.captions) S.start.captions = r.captions; render(); } }).catch(() => {}); });
  // ---------------------------------------------------------------- start

  function start() {
    WIN.help.start();
    document.getElementById('signIn').addEventListener('click', () => send({ type: 'signIn' }));
    // keys typed in a box stay in the box (CorelDRAW must not see Delete, digits or arrows as shortcuts)
    document.addEventListener('keydown', e => {
      if (e.key === 'Escape') {
        const fly = document.querySelector('.fly');
        if (fly && WIN.closeFly) WIN.closeFly();
      }
    });
    // the host is told when the window gets and loses the keyboard: while you type names in CorelDRAW with the Text tool
    // it waits to refresh, but not while you work in the window itself
    window.addEventListener('focus', () => send({ type: 'focus', on: true }));
    window.addEventListener('blur', () => send({ type: 'focus', on: false }));
    footIdle();
    render();
    send({ type: 'ready' });
    let kb = false;
    try { kb = document.hasFocus(); } catch (e) { /* ignore */ }
    if (kb) send({ type: 'focus', on: true });
  }

  WIN.start = start;
})();
