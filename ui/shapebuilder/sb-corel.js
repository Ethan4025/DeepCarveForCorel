/* DeepCarve Shape Builder: the CorelDRAW side of the page.
 * The builder (sb-app.js, the owner's web app) calls window.SBX for everything that goes through the add-on:
 *   SBX.start(core)            once, with window.SBCore (the builder's own state and helpers)
 *   SBX.rateFor / SBX.detail   every price line: its state and DeepCarve's own price, from Request Quote only (2026-12-07,
 *                              round 6: no price is asked while the user works)
 *   SBX.priceWord(state)       the word and color of a price line or total in each state
 *   SBX.siteTotal()            the quote's own total from DeepCarve for this design (the total once every piece is priced)
 *   SBX.quoteButton()          the navy Request Quote button at the end of the steps (and SBX.quoteBlock in the price lines)
 *   SBX.afterRefresh          after each rebuild: shows "Changed" when the stone being edited no longer matches the drawing
 *   SBX.confirmReplace         before another stone is opened while changes are not in the drawing yet (asks first)
 *   SBX.paintDock              the small dock view (put away), after each rebuild
 *   SBX.sizesRow(it)           DeepCarve's slab sizes beside the size boxes (Bridge 3.6)
 *   SBX.linkFacesButton        Link Drawing Now (the face pages themselves come with Place in CorelDRAW / Update; Bridge 3.9, 3.9a, 3.9b)
 *   SBX.libraryKey(id)         the DeepCarve granite library key of a builder granite (Bridge 3.3)
 *   SBX.libInfo / SBX.libFill  the granite library picture CorelDRAW fills a face of a finish with (Bridge 3.12)
 *   SBX.shadeHex(k)            the flat shade CorelDRAW gives a finish with no picture ("hex" of each finish; blue grays since 2026-12-06)
 * The add-on reaches the page through SBHost events (edit, order, settings, ...). Contract: docs\ShapeBuilder_Bridge.md.
 */
(function () {
  'use strict';
  let C = null;                          // window.SBCore
  const $ = s => document.querySelector(s);

  /* item types whose DeepCarve item type is certain (docs\ShapeBuilder_ItemType_Mapping.md). Everything else is unmapped. */
  const DC_ITEM = { tablet: 'Tablet', base: 'Base', slant: 'Slant', bevel: 'Bevel', flush: 'Flush', benchTop: 'Bench Top' };

  const ST = {
    signedIn: false, admin: false, order: null, settings: {},
    locked: false, lockMsg: '',           // no active DeepCarve subscription: the top bar says so, with Sign in
    stone: null, stoneName: '', selection: null,
    priceMsg: '', priceBook: 'DeepCarve quote',
    unitSet: '',
    sizes: {}, sizesAsking: {},
    lib: {}, libLoaded: false,
    baseSig: null, settlePending: false, settleUntil: 0, touched: false, notNow: null, barState: '', updating: false,
    facesMsg: '', facePages: 0,
    away: false,                          // the small dock view is showing (put away)
    // owner, 2026-12-09: the Shape Builder project kept in the drawing (SbProject): the last "project" news of the drawing in
    // front, the drawing the stone being edited belongs to, and the stone last open in each drawing ("" after New stone)
    project: null, docKey: null, docOpen: {}, legacyRead: {}, projHidden: false
  };

  function el(tag, attrs, ...kids) { return C ? C.h(tag, attrs, ...kids) : document.createElement(tag); }
  // the stone's own piece: an assembly's root (its first die), else the one piece (round 14, owner, 2026-12-08)
  const rootP = () => (C && (C.ROOT || C.P)) || null;
  // the root's build { e, parts, q } (LAST.all[0]); LAST is the piece being worked on, which may be another piece
  const rootLast = () => (C && C.LAST && C.LAST.all && C.LAST.all[0]) || (C && C.LAST) || null;
  // the price lines of the whole stone (every piece of an assembly)
  const stoneQ = () => (C && C.LAST && (C.LAST.qAll || C.LAST.q)) || null;
  /* owner, 2026-12-08 ("only one piece of granite shows up in the menu; we should be able to just open the project instead of
     individual pieces"): an assembly is one project, named for all of its pieces (SBCore.projectName) */
  const isProject = () => !!(C && C.LAST && C.LAST.all && C.LAST.all.length > 1);
  const projectName = () => (C && C.projectName ? C.projectName() : '') || 'the project';
  // the name shown for the stone being edited: the project's for an assembly, else the stone's own
  const shownName = dflt => (isProject() ? projectName() : (ST.stoneName || dflt));
  // a stone selected in the drawing: an assembly there is named for its pieces too
  function selName(s) {
    const p = s && s.piece;
    if (p && Array.isArray(p.stack) && p.stack.length && C) {
      const own = String(p.projectName || p.name || '').trim(); if (own) return own;
      const n = {}, out = [];
      [{ role: 'die', piece: p }].concat(p.stack).forEach(x => {
        const it = C.itemOf(x.piece && x.piece.itemType), w = x.role === 'subbase' ? 'Sub-base' : ((it && it.name) || (x.role === 'base' ? 'Base' : 'Die'));
        n[w] = (n[w] || 0) + 1; out.push(w + (n[w] > 1 ? ' ' + n[w] : ''));
      });
      return out.join(' + ');
    }
    return (s && s.name) || '';
  }
  function itemInfo(it) {
    it = it || C.itemOf(rootP().itemType);
    const dc = DC_ITEM[it.id];
    return { id: it.id, name: it.name, family: it.family, axis: it.axis, deepcarve: dc ? { name: dc, certain: true } : null };
  }
  const graniteInfo = id => ({ id, name: C.GRANITE[id] || id, key: libraryKey(id) });
  /* owner, 2026-12-10 (review): why the stone on screen cannot go to CorelDRAW, a quote or a 3D file now ('' when it can): the
     point editor or the Model Builder is open (the stone shown is its draft), or a model piece has no model or no parts */
  const editorRefusal = () => (C && C.modelRefusal ? C.modelRefusal() : (C && C.ED && C.ED.open ? 'Finish the point editor first: Save or Cancel.' : ''));
  /* a model's part goes on the quote as the DeepCarve item type it is priced as: its own when that is certain, else the one its
     price is read from (a bench leg or pedestal as a Tablet, as the builder prices it); the owner's rule (map only where
     certain) is kept: no name is guessed */
  function partItemInfo(it) {
    if (it && !DC_ITEM[it.id] && it.priceFrom && DC_ITEM[it.priceFrom]) {
      const src = C.itemOf(it.priceFrom), o = itemInfo(src);
      return Object.assign(o, { pricedAs: o.name, partItem: { id: it.id, name: it.name } });
    }
    return itemInfo(it);
  }

  /* ---------------------------------------------------------------- prices: from Request Quote only (2026-12-07, round 6)
     Nothing is asked of DeepCarve while the user works (the owner turned the background price check off). Each line is in
     one state, shown as a word and a color (priceWord):
       ask     Request Quote        the button has not been pressed for this design yet
       wait    Checking             Request Quote is running
       site    $1,277.69            DeepCarve's own price, from the quote's answer (granite lines)
       site    $120.50              a finishing line on the quote: DeepCarve's price of its finishing line (round 6, batch q2)
       with    Priced together      a finishing line DeepCarve prices on the same line as another one (the price is shown once)
       add     Add in DeepCarve     a finishing line DeepCarve has no group, finish or side for: not sent (the reason in its tip;
                                    red, so it is not taken for the amber Request Quote of a line not asked yet)
       quote   On the quote         (a line priced with no amount: said like onquote)
       onquote On the quote         a granite line DeepCarve's answer gave no price of its own: the quote in DeepCarve has it
       signin  Sign in for price    signed out of DeepCarve
       order   On order             the drawing in front is an order's: no quote is needed (said before Sign in: signing in
                                    would not help)
       locked  Locked               no active DeepCarve subscription
       off     Not in CorelDRAW     the page outside CorelDRAW (the same word as the top bar)
     DeepCarve's answer is kept for exactly the design it was asked for (designSig): any change brings back Request Quote. */
  let sigMemo = null;
  // the design's signature, worked out once per rebuild: the builder calls SBX.priceStart before its price lines
  function priceStart() { sigMemo = QT.priced ? designSig() : null; finShown = {}; }
  // the DeepCarve finishing lines already shown in this rebuild (entry -> the label of the line that shows its price)
  let finShown = {};
  const sigNow = () => (sigMemo != null ? sigMemo : designSig());
  function pricedNow() {
    const p = QT.priced;
    return p && p.key === quoteKey() && p.sig === sigNow() ? p : null;
  }

  function lineState(kind) {
    if (!window.SBHost.inHost) return 'off';
    if (ST.locked) return 'locked';
    if (ST.order) return 'order';
    if (!ST.signedIn) return 'signin';
    if (QT.busy) return 'wait';
    if (pricedNow()) return kind === 'granite' ? 'site' : 'quote';
    return 'ask';
  }

  // { state, amount, note }: the amount only when DeepCarve's answer gave this piece a price
  function rateFor(kind, label, x, qty, e) {
    const state = lineState(kind);
    if (state === 'quote') return x && Array.isArray(x.stdKeys) ? standardFor(label, x.stdKeys) : finishFor(label, x);
    if (state !== 'site') return { state, amount: null, note: '' };
    const p = pricedNow(), ids = Object.keys(p.parts);
    const part = x && x.part != null && p.parts[x.part] != null ? x.part : (ids.length === 1 ? ids[0] : null);
    const v = part == null ? null : Number(p.parts[part]);
    // DeepCarve gave this piece no price (a save without the check): the piece IS on the quote, the line says to look there
    if (v == null || !isFinite(v)) return { state: 'onquote', amount: null, note: '' };
    return { state: 'site', amount: v, note: '' };
  }

  // a finishing line once quoted: DeepCarve's price of its line (shown once per DeepCarve line), or Add in DeepCarve
  const NO_GROUP = 'DeepCarve has no finishing group for this: add it on the quote in DeepCarve.';
  // a line Request Quote never sends (a top pattern, a custom top or end profile): not a finishing DeepCarve has a group for
  const NOT_SENT = 'Not put on the quote from here: add it on the quote in DeepCarve.';
  function finishFor(label, x) {
    const p = pricedNow(), k = x && (x.ask || x.key), f = p && p.fin && k ? p.fin[k] : null;
    if (!f) return { state: 'add', amount: null, note: k ? NO_GROUP : NOT_SENT };
    if (f.why) return { state: 'add', amount: null, note: f.why };
    if (f.total == null || !isFinite(f.total)) return { state: 'onquote', amount: null, note: '' };
    if (finShown[f.entry] != null) return { state: 'with', amount: null, note: 'DeepCarve prices this with ' + finShown[f.entry] + ' on one finishing line (' + f.group + ', ' + f.finish + ').' };
    finShown[f.entry] = label || 'another line';
    return { state: 'site', amount: Number(f.total), note: '' };
  }

  /* review, owner 2026-12-08: one piece's faces not billed as extra (sb-app priceAll's Standard face finishes line): the sum of
     DeepCarve's own lines for them, each DeepCarve line counted once; a face DeepCarve has nothing for says why in the tip */
  function standardFor(label, keys) {
    const p = pricedNow(), fin = (p && p.fin) || {}, seen = {}, why = [];
    let sum = 0, priced = false, unpriced = false;
    keys.forEach(k => {
      const f = fin[k];
      if (!f) return;
      if (f.why) { why.push(f.why); return; }
      if (seen[f.entry] || finShown[f.entry] != null) return;
      seen[f.entry] = true;
      if (f.total == null || !isFinite(f.total)) { unpriced = true; return; }
      sum += Number(f.total); priced = true;
    });
    Object.keys(seen).forEach(i => { finShown[i] = label || 'another line'; });
    const more = why.length ? 'Some faces are not on the quote: ' + why[0] : '';
    if (priced) return { state: 'site', amount: sum, note: more };
    if (unpriced) return { state: 'onquote', amount: null, note: more };
    if (why.length) return { state: 'add', amount: null, note: why[0] };
    return { state: 'with', amount: null, note: 'DeepCarve put no finishing line of its own on the quote for these faces.' };
  }

  const money = v => '$' + Number(v).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  // the builder's own description, without its old local rate; a priced line says whose price it is
  function detail(text, unit, qty, o) {
    let d = String(text || '');
    d = d.replace(/\s*at (no rate|\$)[^]*$/, '').replace(/\s*×\s*(no rate|\$[\d,.]+)$/, '').replace(/\s*×\s*\(\$[^)]*\)$/, '');
    return o && o.state === 'site' ? d + ' · DeepCarve\'s price' : d;
  }

  // the word, the color class and the tip of a line (or the total) in each state
  function priceWord(state, amount, note) {
    const ord = ST.order ? ST.order.number : '';
    switch (state) {
      case 'site': return { text: money(amount || 0), cls: '', tip: 'DeepCarve\'s own price, from the quote.' };
      case 'add': return { text: 'Add in DeepCarve', cls: 'add', tip: note || NO_GROUP };
      case 'with': return { text: 'Priced together', cls: 'muted', tip: note || 'DeepCarve prices this with another line on one finishing line.' };
      case 'wait': return { text: 'Checking', cls: 'wait', tip: 'DeepCarve is making the quote.' };
      case 'quote':
      case 'onquote': return { text: 'On the quote', cls: 'muted', tip: 'DeepCarve\'s price of this piece is on ' + (QT.quote ? 'quote ' + QT.quote : 'the quote') + ' in DeepCarve.' };
      case 'signin': return { text: 'Sign in for price', cls: 'muted', tip: 'Sign in to DeepCarve (Settings > DeepCarve account), then press Request Quote.' };
      case 'order': return { text: 'On order', cls: 'muted', tip: 'This stone is on order ' + ord + ': it makes no quote. Request Change asks DeepCarve to change the order.' };
      case 'locked': return { text: 'Locked', cls: 'muted', tip: ST.lockMsg || 'Sign in to DeepCarve with an active subscription to use the DeepCarve tools.' };
      case 'off': return { text: 'Not in CorelDRAW', cls: 'muted', tip: 'Quotes and prices work inside CorelDRAW only.' };
      default: return { text: 'Request Quote', cls: 'rfq', tip: 'Press Request Quote (the last step) for DeepCarve\'s prices.' };
    }
  }

  function status(word, kind, tipText) {
    return el('span', { class: 'sbstatus ' + (kind || ''), title: tipText || null }, el('i', { class: 'sbdot' }), word);
  }

  /* The Quote panel (price banner, Send to DeepCarve) is not part of the docker any more (the owner's request, 2026-12-05).
     The prices themselves still come from DeepCarve: the top bar total and the price of each face and line. */

  /* ---------------------------------------------------------------- "Changed": the stone being edited vs the drawing
     The design is the builder's stone (C.ROOT, what insert sends as piece: the one piece, or an assembly's first die with its stack) plus the shapes drawn only for this piece (job:
     types). Its signature is taken when a stone is opened for editing (at the first rebuild after it is loaded, see
     settleBase) and after each Place / Update. Anything that changes the piece shows "Changed"; the view
     (2D/3D, turning, zoom, the face looked at, the panels) is not part of the piece, so it never does. The display unit
     and the Edit Points backup are left out.
     The bar under the strip is there the whole time a stone is being edited ("Up to date", "Changed" or "Not updated"),
     always one line high, so the work area never moves when the design changes. */
  function designSig() {
    if (!C || !rootP()) return '';
    // the whole stone: the root with every added piece in its stack (round 14); the display unit and Edit Points backup left out
    const p = C.clone(rootP()); delete p.unit; delete p.pt;
    (p.stack || []).forEach(s => { if (s && s.piece) { delete s.piece.unit; delete s.piece.pt; } });
    let jobs = [];
    try { jobs = C.usedTypes().filter(t => String(t.id || '').startsWith('job:')); } catch (e) { jobs = []; }
    return JSON.stringify([p, jobs]);
  }
  const isChanged = () => !!(ST.stone && ST.baseSig != null && designSig() !== ST.baseSig);

  function markClean(sig) { ST.baseSig = sig == null ? designSig() : sig; ST.notNow = null; ST.settlePending = false; ST.settleUntil = 0; paintChanged(); }
  /* After opening a stone: the signature is taken at the first rebuild (the builder tidies the piece before it calls
     afterRefresh). For a short time after that, a rebuild the user did not cause (no click, key or typing since the
     stone was opened) moves it too, in case the builder settles the piece over a second rebuild. A change the user
     makes is never taken in. */
  function settleBase() { ST.baseSig = null; ST.notNow = null; ST.settlePending = true; ST.touched = false; ST.settleUntil = Date.now() + 800; paintChanged(); }
  function touched() { ST.touched = true; }

  function afterRefresh() {
    if (!C || !C.P) return;
    if (!ST.stone) { ST.baseSig = null; paintChanged(); paintQuoteBtn(); return; }
    const sig = designSig();
    if (ST.baseSig == null || ST.settlePending || (!ST.touched && Date.now() < ST.settleUntil)) { ST.baseSig = sig; ST.settlePending = false; }
    if (sig === ST.baseSig) ST.notNow = null;
    paintChanged();
    paintQuoteBtn();          // Request Quote is navy only while the stone in the drawing matches the design
  }
  let typeTimer = null;
  function changedSoon() { clearTimeout(typeTimer); typeTimer = setTimeout(afterRefresh, 300); }

  function paintChanged() {
    const editing = !!ST.stone && window.SBHost.inHost;
    const sig = editing && ST.baseSig != null ? designSig() : null;
    const state = !editing ? '' : sig == null || sig === ST.baseSig ? 'clean' : ST.notNow === sig ? 'later' : 'changed';
    document.body.classList.toggle('sb-editing', !!state);
    document.body.classList.toggle('sb-changed', state === 'changed');
    const bar = $('#sbChanged');
    if (!bar) return;
    const name = ST.stoneName || 'the stone';
    if (state === ST.barState && (state !== 'changed' || bar.querySelector('.sbupd'))) {
      const b = bar.querySelector('.sbupd'); if (b) b.disabled = ST.updating; return;
    }
    ST.barState = state; bar.hidden = !state; bar.innerHTML = ''; bar.className = 'sbchanged ' + state;
    if (state === 'clean') bar.append(status('Up to date', 'green'),
      el('span', { class: 'sbchtext', title: 'The stone in the drawing matches this design.' }, 'The stone in the drawing matches this design.'));
    else if (state === 'later') bar.append(status('Not updated', 'gray'),
      el('span', { class: 'sbchtext', title: 'The drawing still has the old design. Use Update when you are ready.' }, 'The drawing still has the old design. Use Update when you are ready.'));
    else if (state === 'changed') bar.append(status('Changed', 'amber'),
      el('span', { class: 'sbchtext', title: 'This stone has changed. Update it in the drawing? The drawing still has the old design of ' + name + '.' }, 'This stone has changed. Update it in the drawing?'),
      // owner, 2026-12-09: Update always brings the face pages along (one button; the old checkbox for the face pages is gone)
      el('button', { type: 'button', class: 'sbupd', disabled: ST.updating, title: 'Replace ' + name + ' in the drawing with this design and bring its face pages up to date (one undo step).', onclick: () => insert(false) }, 'Update'),
      el('button', { type: 'button', class: 'link', title: 'Hide this question until the next change', onclick: () => { ST.notNow = designSig(); paintChanged(); } }, 'Not now'));
  }

  /* Before the design in the page is replaced: opening another stone throws away changes that are not in the drawing
     yet. Resolves true to go on. (Saved Pieces are gone, 2026-12-06, so a stone is the only thing opened in its place.) */
  function confirmReplace() {
    if (!C || !ST.stone) return Promise.resolve(true);
    const name = ST.stoneName || 'this stone';
    if (!isChanged()) return Promise.resolve(true);
    return C.askYes(`Your changes to ${name} are not in the drawing yet. Open the other stone anyway? Your changes will be lost.`, 'Open');
  }

  /* ---------------------------------------------------------------- DeepCarve slab sizes (Price Matrix) */
  function sizesRow(it) {
    if (!C || !window.SBHost.inHost) return null;
    const key = it.id;
    const got = ST.sizes[key];
    // asked signed out too: the shop's shared sizes and the ones used recently come without a sign-in
    if (!got && !ST.sizesAsking[key]) askSizes(it);
    if (!got || (!got.sizes.length && !got.thickness.length)) {
      if (!ST.signedIn) return C.row('Sizes', el('span', { class: 'sub', style: 'margin:0', title: 'Slab sizes come from DeepCarve\'s Price Matrix.' }, 'Sign in to DeepCarve (Settings > DeepCarve account) for slab sizes.'));
      if (got && got.message) return C.row('Sizes', el('span', { class: 'sub', style: 'margin:0' }, got.message));
      return null;
    }
    const P = C.P, kids = [];
    if (got.sizes.length) {
      const sel = el('select', { 'aria-label': 'Slab size from DeepCarve', title: 'Slab sizes from DeepCarve\'s Price Matrix, shop sizes first. Any size can still be typed.',
        onchange: ev => { const s = got.sizes[+ev.target.value]; if (!s) return; ['length', 'width', 'height'].forEach(k => { if (s[k] > 0) P.dims[k] = s[k]; }); C.refresh(true); } },
        el('option', { value: '' }, 'Choose a size'),
        groupOpts(got.sizes, s => s.label || `${C.fmtD(s.length)} × ${C.fmtD(s.width)} × ${C.fmtD(s.height)}`));
      kids.push(sel);
    }
    const axis = ['length', 'width', 'height'].includes(it.axis) ? it.axis : null;
    if (got.thickness.length && axis) {
      const lbl = it.labels[['length', 'width', 'height'].indexOf(axis)];
      const sel = el('select', { 'aria-label': lbl + ' from DeepCarve', title: lbl + ' from DeepCarve\'s Price Matrix, shop sizes first.',
        onchange: ev => { const t = got.thickness[+ev.target.value]; if (!t) return; P.dims[axis] = t.value; C.refresh(true); } },
        el('option', { value: '' }, lbl),
        groupOpts(got.thickness, t => t.label || C.fmtD(t.value)));
      kids.push(sel);
    }
    return C.row('Sizes', el('div', { class: 'sbsizes' }, kids));
  }

  /* Grouped by the host's 'group' (Shop sizes / Recently used / DeepCarve Price Matrix, Bridge 3.6); older answers
     without it fall back to the shop flag. */
  function groupOpts(list, label) {
    const order = [], groups = {};
    list.forEach((x, i) => {
      const g = x.group || (x.shop ? 'Shop sizes' : 'DeepCarve Price Matrix');
      if (!groups[g]) { groups[g] = []; order.push(g); }
      groups[g].push(el('option', { value: String(i) }, label(x)));
    });
    if (order.length < 2) return order.length ? groups[order[0]] : [];
    return order.map(g => el('optgroup', { label: g }, groups[g]));
  }

  async function askSizes(it) {
    const key = it.id; ST.sizesAsking[key] = true;
    try {
      const r = await window.SBHost.call('sizes', { itemType: itemInfo(it), granite: graniteInfo(C.P.granite) });
      ST.sizes[key] = { sizes: (r && r.sizes) || [], thickness: (r && r.thickness) || [], message: (r && r.message) || '' };
    } catch (err) {
      ST.sizes[key] = { sizes: [], thickness: [], message: err.message };
    } finally { ST.sizesAsking[key] = false; C.quietRefresh(); }
  }

  /* ---------------------------------------------------------------- engraving faces on new CorelDRAW pages
     Bridge 3.9: each face comes in as a granite piece, its part's granite (else the stone's) in its own finish, and is linked
     both ways with the stone on its main page (Bridge 3.9a: link = which view of the stone the face is, from C.faceLink). */
  function facePayload(list) {
    const e = (rootLast() && rootLast().e) || {};
    // a face of an added piece of an assembly carries its own piece's granite (graniteId, facesSVGAll)
    const gOf = f => f.graniteId || (e.partGranite && e.partGranite[f.partId]) || e.granite;
    return list.map(f => {
      let link = null;
      try { link = C.faceLink ? C.faceLink(f) : null; } catch (err) { link = null; }
      return { key: f.key, id: f.id, label: f.label, name: f.name, part: f.part || '', finish: f.finish,
        look: f.look || '', granite: gOf(f) ? graniteInfo(gOf(f)) : null,
        width: f.w, height: f.h, engravable: !!f.ok, reason: f.why || '', fileName: f.fileName, svg: f.file, link,
        // owner, 2026-12-08: the page name keeps the face readable; only an added piece ("Base") says its piece
        piece: f.piece || '', pieceName: f.pieceName || '',
        // owner, 2026-12-08 (contract C1): false when the face is switched off under Engravable: no new page, link or box view
        // for it; a page it already has is left as it is. A checked face that cannot be engraved (Rock Pitch) stays true.
        engrave: !f.engraveOff };
    });
  }

  /* owner, 2026-12-09 ("combine the functions of the Import engravable faces and update in corelDRAW, and instead have the
     import button first then after change it to a update button"): ONE button, at the top of the docker beside the price.
     Owner, 2026-12-10 ("just keep the Place in CorelDRAW and update button at the top of the docker next to the quote"):
     before the stone is in the drawing it reads Place in CorelDRAW; one click draws the stone on the main page AND makes the
     face pages of the checked faces. After that it reads Update and updates the stone and every face page together (one
     undo step, SbFaces.Apply). The Engraving step's own "Import Engravable Faces" button and its arrow menu are gone.
     The label (pure; sb-selftest.js): */
  function corelLabel(stone) { return stone ? 'Update' : 'Place in CorelDRAW'; }
  /* what one face asks of the add-on (pure; sb-selftest.js): engrave: it is checked (unchecked: its page is removed when
     nothing is drawn on it, else kept and unlinked); make: a page is made for it when it has none. Owner, 2026-12-10: with
     the arrow menu gone a checked face of any kind gets its page (also one that cannot be engraved, like Rock Pitch); an
     unchecked face gets none. */
  function faceSyncFlags(f) {
    const on = !!f && !f.engraveOff;
    return { engrave: on, make: on };
  }
  /* the faces for "insert" (Bridge 3.4, syncFaces): every face of the stone (an assembly: every piece's), each with its flags */
  function syncFacesArgs() {
    try {
      const ex = C.facesSVG(C.LAST.e, C.LAST.parts);
      if (!ex || !ex.facets || !ex.facets.length) return {};
      const faces = facePayload(ex.facets).map((p, i) => Object.assign(p, faceSyncFlags(ex.facets[i])));
      return { syncFaces: true, allFaces: true, stem: ex.stem, faces };
    } catch (err) { console.warn('Shape Builder: the faces were not read for CorelDRAW', err); return {}; }
  }

  /* A button that does its work only on a real press: a mouse click (detail > 0), or Enter or Space pressed AND released on
     it while the page has the focus. A click the browser makes up from a key (detail 0) is ignored, so keys typed while
     CorelDRAW has taken the focus away never set it off. */
  function onPress(btn, fire) {
    let armed = null;
    btn.addEventListener('keydown', ev => {
      if (ev.key !== 'Enter' && ev.key !== ' ') return;
      ev.preventDefault();
      armed = !ev.repeat && ev.isTrusted && document.hasFocus() && document.activeElement === btn && !btn.disabled ? ev.key : null;
    });
    btn.addEventListener('keyup', ev => {
      if (ev.key !== 'Enter' && ev.key !== ' ') return;
      ev.preventDefault();
      const ok = ev.key === armed && document.hasFocus() && document.activeElement === btn && !btn.disabled;
      armed = null;
      if (ok) fire(ev);
    });
    btn.addEventListener('blur', () => { armed = null; });
    btn.addEventListener('click', ev => { if (ev.isTrusted && ev.detail > 0 && !btn.disabled) fire(ev); });
  }


  /* how many face pages the stone being edited has (Bridge 3.9b "facePages"): the Changed bar offers to update them */
  async function askFacePages() {
    const stone = ST.stone;
    if (!stone || !window.SBHost.inHost) { ST.facePages = 0; return; }
    try {
      const r = await window.SBHost.call('facePages', { stone });
      if (ST.stone !== stone) return;
      ST.facePages = (r && r.count) || 0;
      // the face keys that have pages, when the add-on gives them (owner, 2026-12-08: a face switched off under Engravable is
      // sent in an update only when it already has a page); else null, and every face is sent (the add-on leaves those alone)
      ST.facePageKeys = r && Array.isArray(r.keys) ? r.keys.map(String) : null;
    } catch (err) { ST.facePages = 0; ST.facePageKeys = null; }
    ST.barState = ''; paintChanged();
  }

  function linkFacesButton() {
    return el('button', { type: 'button', class: 'link', disabled: !window.SBHost.inHost,
      title: 'Copies what was drawn on a face page to the stone, or on the stone to its face page, now. This also happens by itself when you switch pages.',
      onclick: async () => {
        try {
          const r = await window.SBHost.call('linkFaces', { stone: ST.stone });
          window.SBHost.note(r && r.message ? r.message : 'The face pages and the stone match.');
          artLater();   // owner, 2026-12-08: the linked design shows on the 3D view (design 2026-12-09: a moment later)
        } catch (err) { window.SBHost.note(err.message, err.stop ? '' : 'error'); }
      } }, 'Link Drawing Now');
  }

  /* ---------------------------------------------------------------- granite library */
  const simple = s => String(s || '').toLowerCase().replace(/[^a-z0-9]+/g, '');
  function libraryKey(id) { return ST.lib[id] || null; }

  async function loadGranites() {
    try {
      const r = await window.SBHost.call('granites', {});
      ST.lib = {};
      // matched by the shipped name too, so a color renamed in Admin still finds its library picture
      const byName = {}; Object.values(C.GR).forEach(g => { byName[simple(g.name)] = g.id; });
      Object.keys(C.GR_STD || {}).forEach(id => { byName[simple(C.GR_STD[id].name)] = id; });
      ((r && r.granites) || []).forEach(g => {
        if (!g || !g.key) return;
        let id = g.builderId && C.GR[g.builderId] ? g.builderId : byName[simple(g.name)];
        if (id) { if (!ST.lib[id] || g.source === 'dc') ST.lib[id] = g.key; return; }
        // a granite of the shop's library that is not among the builder's colors: offer it under Shop granite
        id = 'lib-' + simple(g.key);
        if (C.GR[id]) { ST.lib[id] = g.key; if (g.thumb) C.PHOTO[id] = g.thumb; return; }
        C.GR[id] = { id, name: g.name, group: 'Shop granite', family: 'Shop', origin: g.source === 'textures' ? 'Granite textures' : 'DeepCarve granite library',
          note: '', base: [128, 128, 128], flecks: [[96, 96, 96]], grain: 2, style: 'speck', code: '', kit: false, sitePhoto: false };
        C.GRANITE[id] = g.name;
        if (g.thumb) C.PHOTO[id] = g.thumb;
        ST.lib[id] = g.key;
      });
      ST.libLoaded = true;
      FILL.got = {}; FILL.img = {}; FILL.order = [];   // the library may have changed: ask for the pictures again
      C.quietRefresh();
    } catch (err) { console.error('shape builder: the granite library could not be read', err); /* the builder's own colors still work */ }
  }

  /* ---------------------------------------------------------------- the granite pictures the drawing is filled with
     Bridge 3.12 "fills": for a builder granite, the library picture CorelDRAW fills each finish with when the piece is put on
     the page (same granite, same finish file, Rock Pitch Horizontal or Vertical, Starburst.fil for Starburst, same tile size). The 2D views and the 3D model
     show those pictures (sb-app.js: draw2D's fillOf; sb-3d.js: libFace). A face CorelDRAW gives no picture (a plain-gray finish, a granite
     not in the library or with no picture for that finish) shows the finish's plain shop gray, as on the drawing. Until the
     answer and the picture are in, and always outside CorelDRAW, the builder's own look is shown. */
  /* got[word|finish ids (a shop finish id=its look)] = { r: reply | null, t: when, gen, asking }. A missing answer is asked again after 30 seconds; every
     answer is asked again (the old one still shown meanwhile) when the docker gets the focus back, so a picture replaced in
     the library shows up. img[url] = Image | 'asking' | 'bad'; only the last IMG_KEEP loaded pictures are kept. */
  const FILL = { got: {}, img: {}, order: [], gen: 0, timer: null };
  // the add-on's picture host (Proof3DArt.ArtOrigin): another origin, so its pictures are read with crossOrigin (CORS),
  // or the 3D view could not use them (a canvas or WebGL refuses a picture from another origin without it)
  const ART_ORIGIN = 'https://dcart.local';
  const FILL_RETRY = 30000, IMG_KEEP = 24;
  /* only the add-on's own picture address, under /fills/: https://dcart.local (ART_ORIGIN), the host the add-on serves its
     pictures from (owner, 2026-12-09: on the page's own folder-mapped host WebView2 never asked the add-on, so every picture
     was a 404), or the page's own origin (an older add-on) */
  const fillUrlOk = u => { try { const x = new URL(u, location.href); return (x.origin === ART_ORIGIN || x.origin === location.origin) && x.pathname.indexOf('/fills/') === 0; } catch (e) { return false; } };
  const fillWord = id => libraryKey(id) || C.GRANITE[id] || id;   // the granite word "insert" sends (SbDraw.GraniteWord)
  const fillSoon = () => { clearTimeout(FILL.timer); FILL.timer = setTimeout(() => C && C.quietRefresh(), 60); };
  window.addEventListener('focus', () => { FILL.gen++; if (C && window.SBHost.inHost && Object.keys(FILL.got).length) fillSoon(); });
  function fillAsk(k, id, ids, looks) {
    const ent = FILL.got[k] || (FILL.got[k] = { r: null, t: 0, gen: FILL.gen, asking: false }), gen = FILL.gen;
    ent.asking = true;
    window.SBHost.call('fills', { granite: graniteInfo(id), finishes: ids, looks: looks || {} })   // looks: a shop finish is filled as the finish it looks like
      .then(r => {
        const ok = r && r.finishes && typeof r.finishes === 'object' ? r : null, was = JSON.stringify(ent.r);
        if (ok || !ent.r) ent.r = ok;               // a failed second ask keeps the answer already in
        keepShades(ok);
        Object.assign(ent, { t: Date.now(), gen, asking: false });
        if (JSON.stringify(ent.r) !== was) fillSoon();
      })
      .catch(() => { Object.assign(ent, { t: Date.now(), gen, asking: false }); });
  }
  function fillsOf(id) {
    if (!C || !window.SBHost.inHost || !ST.libLoaded || !id) return null;
    const ids = C.finishIds(), lk = C.shopLooks ? C.shopLooks(ids) : {},
      k = fillWord(id) + '|' + ids.map(f => lk[f] ? f + '=' + lk[f] : f).join(','), ent = FILL.got[k];
    if (!ent) { fillAsk(k, id, ids, lk); return null; }
    if (!ent.asking && (ent.gen !== FILL.gen || (!ent.r && Date.now() - ent.t > FILL_RETRY))) fillAsk(k, id, ids, lk);
    return ent.r;
  }
  // the shop gray CorelDRAW fills a face with when it has no picture (Bridge 3.12 k), or null from an older add-on
  // since 2026-12-06 the finish's shade may be a muted blue gray (setting Finish shades): f.hex is the color CorelDRAW uses
  const SHADE = {};
  const keepShades = r => { try { Object.values((r && r.finishes) || {}).forEach(f => { if (f && typeof f.k === 'number' && typeof f.hex === 'string' && /^#[0-9a-f]{6}$/i.test(f.hex)) SHADE[f.k] = f.hex; }); } catch (e) { } };
  const shadeHex = k => SHADE[k] || null;
  const grayOf = (r, f) => (f && typeof f.k === 'number') ? { gray: true, k: f.k, hex: shadeHex(f.k) } : null;
  /* what CorelDRAW fills a face of this finish with: null (not known yet, or outside CorelDRAW: the builder's own look),
     { gray, k } (no picture: the finish's plain gray) or { stretch, finish } (a library picture) */
  function libInfo(id, fin) {
    const r = fillsOf(id); if (!r) return null;
    const f = r.finishes[fin];
    if (r.library === false) return grayOf(r, f);
    if (!f) return null;
    // owner, 2026-12-10: a granite with the base strips (Horizontal / Vertical.fil) but no Rough.fil still has pictures for
    // its bases (libFill sends a face with no picture to the shade)
    if (f.plain || (!f.wide && !f.tall && !f.baseWide && !f.baseTall)) return grayOf(r, f);
    return { stretch: !!f.stretch, finish: f.finish };
  }
  // a picture once it has loaded (so the 3D view never shows an empty texture); a picture that does not load is never used.
  // bright (owner, 2026-12-10): the Steeled picture could not be made, so the Frost.fil picture (Sawn's) stands in for it:
  // shown a little brighter and flatter, so Steeled still reads a little brighter than Sawn. Kept as { img, url } of the
  // brightened copy (a canvas; its data address for the 2D view's <image>).
  const BRIGHT = 'brightness(1.03) contrast(1.35)';   // owner, 2026-12-11: Steeled was too white with no texture: more contrast, hardly lighter
  function brightCopy(img, url) {
    try {
      const c = document.createElement('canvas'); c.width = img.naturalWidth; c.height = img.naturalHeight;
      const g = c.getContext('2d'); g.filter = BRIGHT; g.drawImage(img, 0, 0);
      return { img: c, url: c.toDataURL('image/jpeg', 0.9) };
    } catch (e) { return { img, url }; }   // no canvas filter: the picture as it is, never an error
  }
  function fillImg(url, bright) {
    const k = bright ? url + '#bright' : url, got = FILL.img[k];
    if (got && typeof got === 'object') return got;
    if (got === undefined) {
      FILL.img[k] = 'asking';
      const img = new Image();
      img.crossOrigin = 'anonymous';   // set before src (Proof3DArt.ArtHeaders allows this page)
      img.onload = () => {
        FILL.img[k] = bright ? brightCopy(img, url) : { img, url }; FILL.order = FILL.order.filter(u => u !== k).concat(k);
        while (FILL.order.length > IMG_KEEP) delete FILL.img[FILL.order.shift()];
        fillSoon();
      };
      img.onerror = () => { FILL.img[k] = 'bad'; };
      img.src = url;
    }
    return null;
  }
  /* owner, 2026-12-10: the pieces that count as BASES for the granite pictures are a Base, a Sub-base and a columbarium's base
     part; on them Rock Pitch is the long base strip (Horizontal.fil / Vertical.fil, Bridge 3.12 baseWide / baseTall). Every
     other piece (tablet, slant, flat marker, cap, columbarium walls and doors, bench parts) is a top piece: Rock Pitch is the
     granite's rock face photo (Rough.fil, cover: one picture over the face in its own proportion). An older add-on sends no
     baseWide / baseTall: wide / tall then serve both. */
  const picOf = (f, w, h, base) => base && f && ('baseWide' in f || 'baseTall' in f) ? (w > h ? f.baseWide : f.baseTall) : (w > h ? f.wide : f.tall);
  /* the picture for a face w × h inches (wider than tall: the wide picture, as FillsGranite.PictureFor) of a base (base: true)
     or a top piece: { url, img, tileIn, tileH, stretch, cover, finish, key, name }, { gray, k } when CorelDRAW has no picture
     for this face (e.g. a tall face of a base whose granite has only Horizontal.fil), or null (not known or not loaded yet:
     the builder's own look). cover: one picture over the face in its own proportion (a top piece's Rock Pitch); stretch
     without cover: one picture stretched to the face's box */
  function libFill(id, fin, w, h, base) {
    const info = libInfo(id, fin); if (!info) return null;
    if (info.gray) return info;
    const r = fillsOf(id), f = r.finishes[fin], p = picOf(f, w, h, !!base);
    if (!p || !p.url) return grayOf(r, f);
    if (typeof p.url !== 'string' || !fillUrlOk(p.url)) return null;
    const got = fillImg(p.url, !!p.bright); if (!got) return null;
    return { url: got.url, img: got.img, tileIn: p.tileIn > 0 ? p.tileIn : 12, tileH: p.tileH > 0 ? p.tileH : (p.tileIn > 0 ? p.tileIn : 12), stretch: !!f.stretch, cover: !!(f.stretch && p.cover), finish: f.finish, key: p.key, name: p.name };
  }

  /* ---------------------------------------------------------------- open large / put away (mockup B)
     While a stone is built the page shows the steps, the viewer and the panel (large). After Put in CorelDRAW, or with
     Put away, it shows the small dock view: the stone, its status and a few buttons. The add-on is told each time
     (SBHost.dockMode); it can only make the docker itself bigger or smaller when the docker is floating, because
     CorelDRAW has no way for an add-on to float, dock or size a docker (docs\ShapeBuilder_Bridge.md 3.13). */
  function setAway(on) {
    on = !!on;
    { const no = on ? editorRefusal() : ''; if (no && (C.ED.open || (C.MED && C.MED.open))) { window.SBHost.note(no); return; } }
    const was = ST.away; ST.away = on;
    document.body.classList.toggle('sb-away', on);
    const d = $('#dock'); if (d) d.hidden = !on;
    if (on) { const pp = $('#pricePop'); if (pp && !pp.hidden && C) C.togglePrice(false); paintDock(); }
    if (was !== on) window.SBHost.dockMode(on ? 'small' : 'large');
    view3dTell();   // owner, 2026-12-10: put away, the 3D view does not show: the add-on's check for changes rests
    if (!on && was && C) { C.refresh(true); C.settleStage(); }
  }

  function paintDock() {
    const d = $('#dock');
    if (!d || !ST.away || !C || !C.LAST) return;
    d.innerHTML = '';
    const e = rootLast().e, q = stoneQ(), it = C.itemOf(e.itemType), g = C.GR[C.graniteId(e.granite)];
    const name = isProject() ? projectName() : ST.stone ? (ST.stoneName || 'the stone') : ((rootP().name || '').trim() || it.name);
    const head = el('div', { class: 'dk-head' });
    // signed in or not is already in the top bar; the order goes here
    if (ST.order) {
      head.append(el('span', { class: 'sb-chip' }, 'Order ' + ST.order.number));
      // the order was changed in DeepCarve since this PC opened it (the Orders docker says what changed)
      if (ST.order.changed) head.append(status('Changed in DeepCarve', 'amber', 'Order ' + ST.order.number + ' was changed in DeepCarve since this PC last opened it. Open it in the Orders docker to see what changed.'));
      d.append(head);
    }

    // another Shape Builder stone is selected in the drawing
    const s = ST.selection, other = !!(s && s.stone && (s.piece || s.legacy) && s.stone !== ST.stone && s.stone !== ST.legacyOpen);
    if (other) d.append(el('div', { class: 'dk-card' },
      el('div', { class: 'dk-lab' }, 'Selected in CorelDRAW'),
      el('b', {}, selName(s) || 'A Shape Builder stone'),
      el('button', { type: 'button', class: 'primary', onclick: () => open(s) }, 'Edit selected: ' + (selName(s) || 'stone'))));

    const changed = isChanged() && ST.notNow !== designSig();
    if (ST.stone && changed) {
      d.append(el('div', { class: 'dk-card amber' },
        status('Changed', 'amber'),
        el('div', { class: 'sub' }, name + ' has changed here. The drawing still has the old design.'),
        el('button', { type: 'button', class: other ? '' : 'primary', disabled: ST.updating, title: 'Replace the stone in the drawing and bring its face pages up to date (one undo step).', onclick: () => insert(false) }, 'Update'),
        el('div', { class: 'dk-acts' },
          el('button', { type: 'button', onclick: () => setAway(false) }, 'Open large'),
          el('button', { type: 'button', class: 'link', onclick: () => { ST.notNow = designSig(); paintChanged(); paintDock(); } }, 'Not now'))));
      return;
    }
    const sw = el('i', { class: 'dk-sw', 'aria-hidden': 'true' });
    try { sw.style.backgroundImage = `url(${C.tileOf(C.graniteId(e.granite))})`; } catch (err) { /* a drawn swatch */ }
    // owner, 2026-12-08: an assembly is one project: a line per piece (its name, size and granite) and the total of them all
    const pieceLines = isProject() ? C.LAST.all.map(a => {
      const pi = C.itemOf(a.e.itemType), pg = C.GR[C.graniteId(a.e.granite)];
      return el('div', { class: 'sub dk-piece' }, `${C.pieceName(a.uid)}: ${pi.name} ${C.fmtD(a.e.dims.length)} × ${C.fmtD(a.e.dims.width)} × ${C.fmtD(a.e.dims.height)}` + (pg ? ' · ' + pg.name : ''));
    }) : null;
    d.append(el('div', { class: 'dk-card' },
      el('div', { class: 'dk-stone' }, sw, el('div', {},
        el('b', {}, name),
        pieceLines || el('div', { class: 'sub' }, `${it.name} ${C.fmtD(e.dims.length)} × ${C.fmtD(e.dims.width)} × ${C.fmtD(e.dims.height)}` + (g ? ' · ' + g.name : '')),
        (w => el('div', { class: 'dk-price' + (w.cls ? ' ' + w.cls : ''), title: w.tip }, w.text))(priceWord(q.state, q.total)))),
      ST.stone ? status('Up to date', 'green', 'The stone in the drawing matches this design.') : null,
      // Request Quote from the small view too (an outline button: the card's navy one is Open large)
      ST.stone && q.state === 'ask' ? el('button', { type: 'button', title: QUOTE_HELP, onclick: requestQuote }, 'Request Quote') : null,
      el('button', { type: 'button', class: other ? '' : 'primary', onclick: () => setAway(false) }, ST.stone ? 'Open large to edit' : 'Open large'),
      el('button', { type: 'button', title: 'Stop editing: Place in CorelDRAW then draws a new stone from this design.', onclick: () => { newStone(); setAway(false); } }, 'New stone')));
  }

  /* ---------------------------------------------------------------- CorelDRAW: insert, edit the selected stone */
  async function insert() {
    if (!C || !C.LAST || ST.updating) return;
    { const no = editorRefusal(); if (no) { window.SBHost.note(no); return; } }
    // the stone open here belongs to another drawing than the one in front: never built into this one without asking
    let asNew = false;
    if (otherDrawing(ST)) {
      if (!(await C.askYes('This stone is in another drawing. Put it in this drawing as a new stone?', 'Put as new stone'))) return;
      asNew = true;
    }
    const btn = $('#sbInsert'); if (btn) btn.disabled = true;
    ST.updating = true; paintChanged();
    const sentSig = designSig();
    try {
      // the whole stone: the root's piece (with an assembly's stack in it), the root's item type, every piece's parts
      const x = C.exportDesign(), e = rootLast().e, it = C.itemOf(e.itemType);
      // owner, 2026-12-08: an assembly goes in under its project name ("Tablet + Base + Sub-base")
      const name = isProject() ? projectName() : ((rootP().name || '').trim() || `${it.name} ${e.dims.length} x ${e.dims.width} x ${e.dims.height}`);
      const q = stoneQ(), withFaces = syncFacesArgs();
      const r = await window.SBHost.call('insert', {
        stone: asNew ? null : ST.stone, name, piece: C.clone(rootP()), types: C.usedTypes(), itemType: itemInfo(it),
        parts: x.parts, endView: ST.settings.endView === false ? null : x.endView, finishGrid: C.finishGrid(), ...withFaces,
        // DeepCarve's total only when this design was quoted; otherwise none (never a number DeepCarve did not give)
        quote: { total: q.state === 'site' ? q.total : null, requestForQuote: q.lines.filter(l => l.state !== 'site').length, priceBook: ST.priceBook, signedIn: ST.signedIn }
      });
      if (r && r.stone) { ST.stone = r.stone; ST.stoneName = name; ST.stoneOrder = ST.order ? ST.order.number : null; }
      // the drawing now keeps this stone in its project (SbProject): its list and id are read again (nothing is opened)
      refreshProject();
      // the add-on's notes say what else was done (face pages updated, and what could not be done);
      // since 2026-12-08 shown always: also a page added for the stone, face pages imported before it now linked
      const said = r && Array.isArray(r.notes) && r.notes.length ? ' ' + r.notes.join(' ') : '';
      // the work is done: back to the small view, with a way to keep building (mockup B)
      setAway(true);
      window.SBHost.note((r && r.replaced ? 'Updated in CorelDRAW.' : 'Placed in CorelDRAW.') + said, '', { label: 'Keep it open', onclick: () => setAway(false) });
      askFacePages(); fetchArt(false, true);   // owner, 2026-12-09: the user's own click, never put off
      ST.updating = false;
      markClean(sentSig);                // the drawing now holds what was sent; a change made while it was sent shows again
      afterRefresh();
      paintTop();
    } catch (err) {
      window.SBHost.note(err.message, err.stop ? '' : 'error');
    } finally {
      ST.updating = false; paintChanged(); if (btn) btn.disabled = false;
      // the top button now reads Update (or Place in CorelDRAW again after a failure)
      if (C.quietRefresh) C.quietRefresh();
    }
  }

  /* Whether the stone open here is from another drawing than the one in front (ST.docKey: the open stone's drawing;
     ST.project.docKey: the drawing in front). Pure (sb-selftest.js). */
  function otherDrawing(st) {
    return !!(st && st.stone && st.docKey && st.project && st.project.docKey && st.project.docKey !== st.docKey);
  }

  let selTimer = null;
  function selectionChanged() {
    clearTimeout(selTimer);
    selTimer = setTimeout(async () => {
      try { ST.selection = await window.SBHost.call('readSelection', {}); }
      catch (err) { ST.selection = null; }
      paintTop();
      // owner, 2026-12-09: a stone selected on the artboard (or a shape of its face page) opens here by itself while
      // nothing here is unsaved; otherwise "Edit selected" shows as before
      if (autoOpenSel(projState(), ST.selection)) open(ST.selection, { auto: true, say: 'Editing ' + (selName(ST.selection) || 'the stone') + ' (selected in CorelDRAW). Update replaces it.' });
    }, 250);
  }

  // the old Shapes tab's stone settings -> a Shape Builder piece (a tablet; its base and vases are pieces of their own now)
  function fromLegacy(s) {
    const P = C.newPiece('tablet'), num = (v, d) => (isFinite(+v) && +v > 0 ? +v : d);
    const TOP = { serp: 'top:serp', halfserp: 'top:halfserp', roof: 'top:gable', oval: 'top:oval', flat: 'top:flat' };
    P.dims.length = num(s.length, P.dims.length); P.dims.height = num(s.height, P.dims.height);
    if (num(s.width, 0)) P.dims.width = num(s.width, P.dims.width);
    const top = String(s.top || 'serp').toLowerCase();
    P.top = TOP[top] || 'top:serp';                     // ShapesStone draws an unknown top as a serp top
    const dl = num(s.dropL, 0), dr = num(s.dropR, 0), tl = num(s.taperL, 0), tr = num(s.taperR, 0);
    if (top === 'flat') {
      // flat top (ShapesStone): dropL/dropR are the top corner radii, taperL/taperR the bottom corner radii; the sides stay straight
      const round = (c, r) => { if (r > 0 && P.corners[c]) Object.assign(P.corners[c], { type: 'corner:round', r, w: r, d: r }); };
      round('tl', dl); round('tr', dr); round('bl', tl); round('br', tr);
      P.leftType = 'side:straight'; P.rightType = 'side:straight';
      P.sym = Math.abs(dl - dr) < 1e-6 && Math.abs(tl - tr) < 1e-6;
      return P;
    }
    const rise = Math.max(dl, dr); if (rise > 0) P.rise = rise;
    P.leftType = tl > 0 ? 'side:taperIn' : 'side:straight'; P.leftAmt = tl || 1;
    P.rightType = tr > 0 ? 'side:taperIn' : 'side:straight'; P.rightAmt = tr || 1;
    P.sym = P.leftType === P.rightType && Math.abs(P.leftAmt - P.rightAmt) < 1e-6;
    return P;
  }

  // opts (owner, 2026-12-09): auto (opened by itself from the drawing: the small view stays small), say (the note)
  async function open(r, opts) {
    if (!C || !r) return;
    opts = opts || {};
    // owner, 2026-12-10 (review): while the Model Builder is open its draft is on screen: a stone is not opened over it
    if ((r.piece || r.legacy) && C.MED && C.MED.open) { if (!opts.auto) window.SBHost.note('Finish the Model Builder first: Use on This Piece, Save as New Type or Cancel.'); return; }
    // changes to the stone being edited that are not in the drawing yet: ask before they are thrown away
    if ((r.piece || r.legacy) && !(await confirmReplace())) return;
    if ((r.piece || r.legacy) && !opts.auto) setAway(false);
    if (r.piece && typeof r.piece === 'object') {
      C.loadAsset({ itemType: r.piece.itemType || 'tablet', piece: r.piece, types: Array.isArray(r.types) ? r.types : [] });
      artClear();
      ST.stone = r.stone || null; ST.stoneName = r.name || ''; ST.legacyOpen = null;
      ST.stoneOrder = ST.stone && ST.order ? ST.order.number : null;   // the order whose drawing this stone was opened from (order3dOf)
      // the drawing in front is the one this stone is in (the selection and the project news are both of it)
      ST.docKey = ST.project ? ST.project.docKey : null;
      if (ST.docKey && ST.stone) ST.docOpen[ST.docKey] = ST.stone;
      // crash review 2026-12-09: a stone opened by itself (from what is selected in CorelDRAW) is not the user's own
      // request, so its designs wait for the Pick tool and the quiet time after an edit like any automatic refresh
      settleBase(); askFacePages(); fetchArt(true, !opts.auto);
      window.SBHost.note(opts.say || ('Editing ' + (selName(r) || 'the stone') + '. Update replaces it.'));
      paintProject();
    } else if (r.legacy && typeof r.legacy === 'object') {
      C.loadAsset({ itemType: 'tablet', piece: fromLegacy(r.legacy), types: [] });
      // not "editing": the old stone (die, base and vases in one group) stays as it is; Put in CorelDRAW draws a new die
      ST.stone = null; ST.stoneName = ''; ST.stoneOrder = null; ST.legacyOpen = r.stone || null;
      ST.baseSig = null; artClear(); paintChanged();
      const roofOff = String(r.legacy.top || '').toLowerCase() === 'roof' && Math.abs(+r.legacy.topOffset || 0) > 1e-6;
      window.SBHost.note('This stone was made with the old Shapes tab. Its die is open here; Place in CorelDRAW draws a new die and leaves the old stone, base and vases as they are.'
        + (roofOff ? ' The roof peak is centered here: the old off-center peak is not carried over.' : ''));
    } else { window.SBHost.note('Select a stone made with the Shape Builder first.'); return; }
    paintTop();
  }

  /* ---------------------------------------------------------------- the project kept in the drawing (owner, 2026-12-09)
     "the shape builder does not read the file from the artboard on opening, can we save a shape builder config into the cdr
     file so when we reopen the project we can still edit the shape?" The add-on keeps every Shape Builder stone of a drawing
     in the drawing itself (SbProject) and tells this page which stones the drawing in front holds ("project" news) when the
     builder opens, a drawing is opened, or another drawing comes to the front. Each drawing is its own project: the stone
     last open in it opens again when it comes back to the front. Nothing unsaved here is ever replaced without asking. */

  // what projectPlan and autoOpenSel need of the page now
  function projState() {
    const dirtyNew = !ST.stone && !!(C && C.dirty && C.dirty());
    return { stone: ST.stone, docKey: ST.docKey, clean: !isChanged() && !dirtyNew, dirtyNew, updating: ST.updating, remembered: ST.docOpen };
  }

  /* What to do with a drawing's "project" news. Pure (sb-selftest.js). st: { stone, docKey, clean, remembered: { docKey:
     stone | "" } }; pg: { docKey, source, legacy, stones: [{ stone, name, notDrawn, piece }] } (newest first). act:
       none    the stone open here is this drawing's (or the drawing has none and nothing here is another drawing's)
       load    open "stone" (the one last open in this drawing, else the newest): nothing here is unsaved
       ask     something here is unsaved: never replaced, the page asks
       notice  a drawing made before the stones were kept in it: "Read stones from this drawing" first
       stop    a clean stone of another drawing is open and this drawing has none: it is no longer being edited
     list: the drawing has several stones (or one no longer drawn): the list shows. */
  function projectPlan(st, pg) {
    st = st || {}; pg = pg || {};
    const stones = Array.isArray(pg.stones) ? pg.stones.filter(s => s && s.stone) : [];
    const drawn = stones.filter(s => !s.notDrawn && s.piece && typeof s.piece === 'object');
    const mine = !!(st.stone && stones.some(s => s.stone === st.stone && !s.notDrawn));
    const sameDoc = mine || (!!st.docKey && !!pg.docKey && st.docKey === pg.docKey);
    const list = stones.length > 1 || stones.some(s => s.notDrawn);
    if (sameDoc && st.stone) return { act: 'none', list, sameDoc: true };
    if (!drawn.length) return { act: st.stone && st.clean ? 'stop' : 'none', list, sameDoc };
    const rem = st.remembered && pg.docKey && Object.prototype.hasOwnProperty.call(st.remembered, pg.docKey) ? st.remembered[pg.docKey] : null;
    const pick = (rem && drawn.find(s => s.stone === rem)) || drawn[0];
    if (pg.legacy) return { act: 'notice', stone: pick.stone, list: false, sameDoc };
    if (!st.clean) return { act: 'ask', stone: pick.stone, list, sameDoc };
    if (rem === '' && !st.stone) return { act: 'none', list, sameDoc };       // New stone was pressed in this drawing
    return { act: 'load', stone: pick.stone, list, sameDoc };
  }

  /* A stone selected in CorelDRAW opens here by itself: a Shape Builder stone (not one of the old Shapes tab) other than
     the one open, while nothing here is unsaved and no update is running. Pure (sb-selftest.js). */
  function autoOpenSel(st, s) {
    return !!(st && s && s.stone && s.piece && typeof s.piece === 'object' && s.stone !== st.stone && st.clean && !st.updating);
  }

  const projStone = id => ((ST.project && ST.project.stones) || []).find(s => s.stone === id) || null;
  const countText = pg => { const n = ((pg && pg.stones) || []).length; return n + (n === 1 ? ' stone' : ' stones'); };

  // the "project" news of the drawing in front; force: the user pressed Read stones from this drawing
  async function applyProject(pg, force) {
    if (!C || !pg) return;
    ST.project = pg;
    if (force && pg.docKey) ST.legacyRead[pg.docKey] = true;
    const read = force || (pg.docKey && ST.legacyRead[pg.docKey]);
    const plan = projectPlan(projState(), read ? Object.assign({}, pg, { legacy: false }) : pg);
    if (plan.sameDoc && ST.stone && pg.docKey) { ST.docKey = pg.docKey; ST.docOpen[pg.docKey] = ST.stone; }
    const s = plan.stone ? projStone(plan.stone) : null;
    if (plan.act === 'load' && s) {
      await open(s, { auto: !force, say: 'Loaded ' + (s.name || 'the stone') + ' from this drawing.' + (pg.note ? ' ' + pg.note : '') });
    } else if (plan.act === 'ask' && s) {
      const what = ST.stone ? 'You switched drawings. Keep editing ' + shownName('this stone') + ' or open this drawing\'s stones?'
        : 'This drawing has ' + countText(pg) + '. Keep building the stone here or open this drawing\'s stones?';
      window.SBHost.note(what, '', { label: 'Open this drawing\'s stones', onclick: () => openFromList(s.stone) });
    } else {
      if (plan.act === 'stop') stopEditing();
      if (pg.note) window.SBHost.note(pg.note, '');
    }
    ST.projHidden = false;
    paintProject();
  }

  // a stone picked from the list (asks first when something here is unsaved)
  async function openFromList(id) {
    const s = projStone(id); if (!s || !s.piece) return;
    if (!ST.stone && C.dirty && C.dirty() && !(await C.askYes('The stone you are building here is not in the drawing yet. Open ' + (s.name || 'the other stone') + ' anyway? This design will be lost.', 'Open', true))) return;
    open(s, { say: 'Loaded ' + (s.name || 'the stone') + ' from this drawing.' });
  }

  // a stone no longer drawn: opened as a new design (Place in CorelDRAW draws it again)
  function redraw(id) {
    const s = projStone(id); if (!s || !s.piece) return;
    open(Object.assign({}, s, { stone: null }), { say: (s.name || 'The stone') + ' is open as a new design. Place in CorelDRAW draws it again.' });
  }

  async function forget(id) {
    const s = projStone(id);
    if (!(await C.askYes('Take ' + ((s && s.name) || 'this stone') + ' off this drawing\'s list? It is no longer drawn. Its design stays in the saved details of the file for a while, but it will no longer be listed here.', 'Remove'))) return;
    try { await window.SBHost.call('project.forget', { stone: id }); window.SBHost.note((s && s.name ? s.name : 'The stone') + ' was taken off the list.'); }
    catch (err) { window.SBHost.note(err.message, err.stop ? '' : 'error'); }
    refreshProject();
  }

  // the drawing's list read again (after Put/Update, Remove): only the list and the drawing's id change here
  async function refreshProject() {
    if (!window.SBHost.inHost) return;
    try {
      const pg = await window.SBHost.call('project.read', {});
      if (!pg) return;
      ST.project = pg;
      if (ST.stone && (pg.stones || []).some(s => s.stone === ST.stone) && pg.docKey) { ST.docKey = pg.docKey; ST.docOpen[pg.docKey] = ST.stone; }
      paintProject();
    } catch (err) { /* the list stays as it was */ }
  }

  // the strip under the steps: the old-drawing notice, or the drawing's stones when it has several (or one not drawn)
  function paintProject() {
    let box = $('#sbProject');
    if (!box) {
      const after = $('#sbChanged'); if (!after || !after.parentNode) return;
      box = document.createElement('div'); box.id = 'sbProject'; box.className = 'sbproject'; box.setAttribute('role', 'status');
      after.parentNode.insertBefore(box, after.nextSibling);
    }
    box.innerHTML = '';
    const pg = ST.project, stones = (pg && pg.stones) || [];
    const read = pg && pg.docKey && ST.legacyRead[pg.docKey];
    const legacy = !!(pg && pg.legacy && !read && stones.length);
    const plan = pg ? projectPlan(projState(), read ? Object.assign({}, pg, { legacy: false }) : pg) : null;
    box.hidden = ST.projHidden || !pg || !(legacy || (plan && plan.list));
    if (box.hidden) return;
    if (legacy) {
      box.append(el('span', { class: 'sbchtext' }, 'This drawing was made before the Shape Builder kept its stones in the file.'),
        el('button', { type: 'button', class: 'primary', title: 'Open the Shape Builder stones drawn in this drawing. Nothing is changed in the drawing until you Update.', onclick: () => applyProject(ST.project, true) }, 'Read stones from this drawing'));
    } else {
      box.append(el('span', { class: 'sbchtext' }, 'This drawing has ' + countText(pg) + '. Pick one to edit.'));
      stones.forEach(s => {
        if (s.notDrawn) {
          box.append(el('span', { class: 'sbpgone', title: (s.name || 'This stone') + ' is no longer drawn. Redraw it or remove it from the list.' }, (s.name || 'Stone') + ' (not drawn)'),
            s.piece ? el('button', { type: 'button', class: 'link', onclick: () => redraw(s.stone) }, 'Redraw') : null,
            el('button', { type: 'button', class: 'link', onclick: () => forget(s.stone) }, 'Remove'));
        } else {
          const on = s.stone === ST.stone;
          box.append(el('button', { type: 'button', class: on ? 'sbpick on' : 'sbpick', disabled: on || !s.piece, title: on ? 'Open here now.' : 'Edit ' + (s.name || 'this stone') + ' here.', onclick: () => openFromList(s.stone) }, s.name || 'Stone'));
        }
      });
    }
    box.append(el('button', { type: 'button', class: 'link', title: 'Hide this until the drawing comes to the front again', onclick: () => { ST.projHidden = true; paintProject(); } }, 'Hide'));
  }

  // New stone: stop editing, and this drawing does not open its last stone again by itself
  function newStone() {
    const k = ST.docKey || (ST.project && ST.project.docKey);
    if (k) ST.docOpen[k] = '';
    stopEditing();
  }

  function stopEditing() { ST.stone = null; ST.stoneName = ''; ST.stoneOrder = null; ST.baseSig = null; ST.facePages = 0; artClear(); paintChanged(); paintTop(); paintDock(); }

  /* ---------------------------------------------------------------- the face designs on the 3D view (owner, 2026-12-08)
     "I did link it and the text is still not showing up on the 3D model": the 3D view here now shows what is drawn on the
     stone's face pages, by itself, as the 3D Proof does. The add-on makes a picture of each face page's design (faceArt,
     Proof3DArt in the builder's own cache) and the 3D Proof's own mapping puts each on its face (proof3d/p3-map.js). Asked
     only while the 3D view shows and a stone from the drawing is being edited: when it is opened, after Put/Update, after
     the face pages are made or linked, and some time after the drawing was edited (the add-on's "drawing" news). Nothing is
     asked in the 3D Proof's hidden copy of this page (window.__p3) or outside CorelDRAW. A design whose face no longer has
     the stone's size (the stone was changed here and not put in CorelDRAW yet) is left off until it is. */
  const ART = { stone: null, mark: '', arts: [], stale: true, fresh: false, asking: false, again: false, user: false, gen: 0, timer: null, group: null, imgs: new Map(), busyTries: 0,
    hostNotes: [], drawNotes: [], logged: '',
    // owner, 2026-12-09 ("the engraving does not show ... NO yellow note"): what the note under the 3D view is made of
    // (artNoteLines): the last answer (answered, faces found, faces asked, faces skipped), busy, an error; was3d: the
    // last refresh showed the 3D view (a switch from 2D asks again, as the user's own request)
    answered: false, asked: [], skipped: [], busy: false, error: '', was3d: false,
    // owner, 2026-12-10: whether the add-on was last told the 3D view shows (view3d; null: not told yet)
    view3d: null,
    // owner, 2026-12-09: the last answer's timing ({ sinceEdit, readMs, sentAt, answeredAt }), logged when its designs are placed
    timing: null };
  const artOn = () => !!(C && window.SBHost.inHost && !window.__p3 && ST.stone);

  /* fn called once, ms after the last call (pure; sb-selftest.js). timers: { set, clear } (setTimeout, clearTimeout) */
  function debounce(fn, ms, timers) {
    const T = timers || { set: (f, n) => setTimeout(f, n), clear: id => clearTimeout(id) };
    let id = null;
    return function () { if (id != null) T.clear(id); id = T.set(() => { id = null; fn(); }, ms); };
  }
  // design 2026-12-09 (owner: "It crashed when I tried to put text on the tablet"): an edit or a link copy asks for the
  // designs once, not on every one. Owner, 2026-12-09 ("it takes a little while for it to update"): the add-on already waits
  // for quiet (DrawingWatch, Proof3DSteps.RunGate), so here only news that comes together is merged (150 ms, 1.5 s before)
  const ART_MERGE_MS = 150;
  const artLater = debounce(() => { ART.busyTries = 0; fetchArt(false); }, ART_MERGE_MS);

  /* owner, 2026-12-08 ("as for the text on the 3D view I want to see the engraving"): a design left off the 3D view used to
     be said only in the console. Now the reasons show in a line under the 3D view (#art3dNote), and one summary goes to the
     add-on's log ('log', contract C3) when it changes. */
  const n1 = v => (Math.round((+v || 0) * 10) / 10).toString();
  function dropText(d) {
    const lab = d.label || d.key, x = d.detail || {};
    if (d.reason === 'size' && x.page && x.face)
      return `${lab} design not shown: the ${lab} page is ${n1(x.page[0])} × ${n1(x.page[1])} but the face is ${n1(x.face[0])} × ${n1(x.face[1])}. Click Update to bring the face pages up to date.`;
    if (d.reason === 'gone') return `${lab} design not shown: that page is not a face of this stone any more. Click Update to bring in every piece.`;
    if (d.reason === 'rock') return `${lab} design not shown: that face is Rock Pitch, which is never engraved.`;
    if (d.reason === 'edge') return `${lab} design not shown: it is on a rounded edge, which the 3D view does not show yet.`;
    if (d.reason === 'align') return `${lab} design not shown: it could not be lined up with the face exactly.`;
    if (d.reason === 'picture') return `${lab} design not shown: its picture could not be read${x.error ? ' (' + x.error + ')' : ''}.`;
    // design 2026-12-09: the add-on reads the designs as vectors; what it could not read is shown flat (or not at all from behind)
    // owner test 2026-12-09 (a plain Family name was said to have "a picture, a PowerClip or an effect"): the reason in
    // words is P3Vec.flatNote's (proof3d/p3-vec.js), the same note the 3D Proof shows; each text reason has its own words
    if (d.reason === 'vector') {
      const V = (typeof globalThis !== 'undefined' && globalThis.P3Vec) || null;
      if (V && V.flatNote) return V.flatNote(lab, { skipped: x.skipped || {}, partial: !!x.partial });
      return lab + ' design shown flat: the live 3D view could not read all of it.';
    }
    return d.text || (lab + ' design not shown.');
  }
  /* owner, 2026-12-09 ("I do not have a note"): the lines under the 3D view, never empty when no design could be shown.
     Pure (sb-selftest.js). st: { error, busy, answered, faces (designs the add-on gave), hostNotes, skipped [{ key, label,
     reason }], drawNotes (why designs were left off the model, kept until a draw places one) } */
  function artNoteLines(st) {
    st = st || {};
    const host = (st.hostNotes || []).map(String).filter(Boolean), draw = (st.drawNotes || []).map(String).filter(Boolean);
    let lines;
    if (st.error) lines = ['The face designs could not be read from the drawing (' + st.error + ').'];
    // review, owner 2026-12-09: busy says what to do (the add-on's reason: text being typed, the Text tool in hand)
    else if (st.busy === 'typing') lines = ['Finish typing in CorelDRAW (press Esc) to see the face designs.'];
    else if (st.busy === 'tool') lines = ['Pick the Pick tool in CorelDRAW (or click Update) to see the face designs.'];
    else if (st.busy) lines = ['Waiting for CorelDRAW to be free to read the face designs…'];
    else if (st.answered && !(st.faces > 0)) {
      const skips = (st.skipped || []).map(k => 'The ' + (k.label || k.key) + ' page ' + (k.reason === 'design has no size' ? 'has a design with no size.' : 'has no design on it.'));
      lines = host.length ? host : skips.length ? skips : ['No design was found on this stone\'s face pages.'];
    } else lines = host;
    return lines.concat(draw.filter(l => lines.indexOf(l) < 0));
  }
  const artState = () => ({ error: ART.error, busy: ART.busy, answered: ART.answered, faces: ART.arts.length, hostNotes: ART.hostNotes, skipped: ART.skipped, drawNotes: ART.drawNotes });
  function artNote() {
    const box = $('#art3dNote');
    // a refresh outside the 3D view: the next time the 3D view shows is the user's own switch (art3D)
    if (C && C.VIEW !== '3d') ART.was3d = false;
    if (!box) return;
    const lines = artOn() ? artNoteLines(artState()) : [];
    box.textContent = lines.join(' ');
    box.title = lines.join('\n');
    // owner, 2026-12-10: the 3D view is watched for changes only while it shows (the add-on's check, SbLinks.Poll)
    view3dTell();
    box.classList.toggle('gone', !lines.length || !C || C.VIEW !== '3d');
  }
  // one line in the add-on's log ('log', contract C3), not twice in a row
  function artLogLine(text) {
    if (text === ART.logged) return;
    ART.logged = text;
    if (window.SBHost.inHost) window.SBHost.call('log', { text: text.slice(0, 400) }).catch(() => { /* an older add-on: no log action */ });
  }
  /* the summary line of a draw (pure; sb-selftest.js): the face keys asked and found by the add-on, the keys placed on the
     model, the designs left off and the notes */
  function artLogText(asked, found, placedKeys, dropped, notes) {
    const list = a => (a && a.length ? a.join(',') : 'none');
    return '3d: asked ' + list(asked) + '; found ' + list(found) + '; placed ' + list(placedKeys)
      + (dropped && dropped.length ? '; left off ' + dropped.map(d => (d.label || d.key) + ': ' + d.reason + (d.detail && d.detail.error ? ' (' + d.detail.error + ')' : '')).join(', ') : '')
      + (notes && notes.length ? '; notes: ' + notes.join(' ') : '');
  }
  function artLog(placedKeys, dropped, quiet) {
    artLogLine(artLogText(ART.asked, ART.arts.map(a => a.key), placedKeys, dropped, artNoteLines(artState()).concat(quiet || [])));
  }
  /* owner, 2026-12-10: whether a design left off or shown flat says nothing under the 3D view (pure; sb-selftest.js): one
     the live view could not read whole (reason 'vector') that is still shown, flat. P3Vec.flatQuiet: a design not shown at
     all, or whose lettering is missing until its face page is in front, still says to click its page tab; owner 2026-12-15
     ("When I scale text up it is not showing on the monument face"): so does lettering the live view could not read. */
  function flatQuiet(d) {
    if (!d || d.reason !== 'vector') return false;
    const V = (typeof globalThis !== 'undefined' && globalThis.P3Vec) || null, x = d.detail || {};
    return V && V.flatQuiet ? V.flatQuiet({ skipped: x.skipped || {}, partial: !!x.partial })
      : !(x.skipped && Object.keys(x.skipped).some(k => +x.skipped[k] > 0 && (k === 'back' || /^text/.test(k))));
  }
  /* owner, 2026-12-10 ("it is taking about 6 seconds right now to update the 3D design"): the add-on looks for changes
     CorelDRAW raises no event for (a text's font, fill or size) about every 0.7 s, only while this 3D view shows a stone.
     Told when that changes ('view3d'); an older add-on has no such action (its answer says it "does not know" it: view3dGone,
     pure) and is not asked again. */
  function view3dWanted(on, view, hidden, away) { return !!on && view === '3d' && !hidden && !away; }
  function view3dGone(e) { return /does not know/i.test(String((e && e.message) || '')); }
  function view3dTell() {
    const want = view3dWanted(artOn(), C && C.VIEW, typeof document !== 'undefined' && document.visibilityState === 'hidden', !!ST.away);
    if (ART.view3d === want || ART.view3d === 'off') return;
    ART.view3d = want;
    // review 2026-12-10: only an add-on with no such action is not asked again; any other failure is told again next time
    if (window.SBHost.inHost) window.SBHost.call('view3d', { on: want }).catch(e => { ART.view3d = view3dGone(e) ? 'off' : null; });
  }

  // the designs taken off the 3D view (their pictures, textures and shapes freed)
  function artFree(g) {
    if (!g) return;
    while (g.children.length) {
      const m = g.children.pop();
      if (m.geometry) m.geometry.dispose();
      // review 2026-12-09: the carving maps too (normal, occlusion, leaf), not only the picture: every redraw made new ones
      if (m.material) { if (window.P3Map && window.P3Map.freeArt) window.P3Map.freeArt(m.material); else if (m.material.map) m.material.map.dispose(); m.material.dispose(); }
    }
  }

  function artClear() {
    ART.gen++; clearTimeout(ART.timer);
    ART.stone = null; ART.mark = ''; ART.arts = []; ART.stale = true; ART.fresh = false; ART.imgs.clear();
    ART.hostNotes = []; ART.drawNotes = []; ART.answered = false; ART.asked = []; ART.skipped = []; ART.busy = false; ART.error = ''; artNote();
    const T3 = C && C.T3;
    if (ART.group) { artFree(ART.group); if (T3 && T3.scene) T3.scene.remove(ART.group); ART.group = null; if (T3 && T3.ok && C.VIEW === '3d') C.render3D(); }
  }

  // one design picture, read once while its address is the same (the add-on gives a new address when the design changed)
  function artImage(url) {
    if (!ART.imgs.has(url)) {
      ART.imgs.set(url, new Promise((res, rej) => {
        const img = new Image();
        // owner, 2026-12-09: the add-on's pictures come from https://dcart.local, another origin: read with CORS (set
        // before src), or the canvas they are drawn on could not be a texture
        img.crossOrigin = 'anonymous';
        img.onload = () => res(img);
        img.onerror = () => { ART.imgs.delete(url); rej(new Error('not loaded: ' + ((window.P3Map && window.P3Map.hostOf) ? window.P3Map.hostOf(url) : '?'))); };
        img.src = url;
      }));
    }
    return ART.imgs.get(url);
  }

  /* asks the add-on for the pictures. fresh: every picture is made again (the stone was just opened). Not in the 3D view:
     only noted, they are asked when it is opened. */
  /* user: the user asked just now (switched to the 3D view, clicked Update): the add-on does not put it off for the owner
     at work in the drawing (owner, 2026-12-09) */
  async function fetchArt(fresh, user) {
    if (!artOn()) { if (C && !ST.stone && ART.stone) artClear(); return; }
    if (ART.stone && ART.stone !== ST.stone) artClear();
    ART.stale = true;
    if (fresh) ART.fresh = true;
    if (user) ART.user = true;
    if (C.VIEW !== '3d') return;
    if (ART.asking) { ART.again = true; return; }
    ART.asking = true;
    const stone = ST.stone, isFresh = ART.fresh, isUser = !!ART.user;
    ART.fresh = false; ART.user = false;
    try {
      const sentAt = Date.now();
      const r = await window.SBHost.call('faceArt', { stone, fresh: isFresh, mark: isFresh ? '' : ART.mark, user: isUser });
      if (ST.stone !== stone) return;
      ART.error = '';
      // the owner is at work in the drawing (a mouse button down, text being typed): asked again shortly
      // (review, owner 2026-12-08: asked again less and less often, 2.5 s doubling up to 30 s; the add-on answers busy before it
      // reads any face page, and the drawing event asks again as soon as the owner is done)
      if (r && r.busy) {
        // owner, 2026-12-09: said under the 3D view and in the log (once), not only waited for
        // review, owner 2026-12-09: the reason is kept for the note, and a fresh or user request stays one on the retry
        ART.busy = (typeof r.wait === 'string' && r.wait) || true; artNote(); artLogLine('3d: busy' + (typeof r.wait === 'string' ? ' (' + r.wait + ')' : ''));
        if (isFresh) ART.fresh = true;
        if (isUser) ART.user = true;
        setTimeout(() => { if (ST.stone === stone && ART.stale) fetchArt(false); }, artRetryMs(r, ART.busyTries++)); return;
      }
      ART.busyTries = 0; ART.busy = false;
      ART.stone = stone; ART.stale = false;
      if (r && r.same) { ART.mark = r.mark || ART.mark; artNote(); artLogLine('3d: unchanged mark'); return; }
      ART.mark = (r && r.mark) || '';
      ART.arts = r && Array.isArray(r.faces) ? r.faces : [];
      ART.asked = r && Array.isArray(r.asked) ? r.asked.map(String) : ART.arts.map(a => a.key);
      ART.skipped = r && Array.isArray(r.skipped) ? r.skipped.filter(k => k && typeof k === 'object') : [];
      ART.answered = true;
      // review, owner 2026-12-09: a new answer (not "unchanged"): the reasons of the last draw were for the old designs
      ART.drawNotes = [];
      ART.imgs.clear();
      ((r && r.notes) || []).forEach(n => console.info('Shape Builder 3D: ' + n));
      ART.hostNotes = ((r && r.notes) || []).map(String);
      // owner, 2026-12-09: the time from the last edit to the designs placed is logged when they are (artDraw)
      ART.timing = r && typeof r.sinceEdit === 'number' ? { sinceEdit: r.sinceEdit, readMs: +r.readMs || 0, sentAt, answeredAt: Date.now() } : null;
      artNote();
      artSoon(0);
    } catch (err) {
      // not asked again until the drawing changes (no loop on a refusal)
      ART.stale = false; ART.stone = stone; ART.busy = false;
      console.warn('Shape Builder 3D: the face designs were not read', err && err.message);
      // review, owner 2026-12-08: said under the 3D view (and so by Export 3D), not only in the console
      ART.error = (err && err.message) || 'unknown error'; artNote();
      artLogLine('3d: not read: ' + ART.error);
    } finally {
      ART.asking = false;
      if (ART.again) { ART.again = false; fetchArt(false); }
    }
  }

  // called by the builder after each 3D rebuild (sb-app.js refresh): the designs are put on again a moment later
  function art3D() {
    if (!artOn()) { if (ART.group) artClear(); return; }
    // owner, 2026-12-09: switching from 2D to 3D always asks (the add-on answers "unchanged" cheaply), as the user's own
    // request: never put off for the owner at work, so a look that was put off is never left unasked
    const switched = !ART.was3d; ART.was3d = true;
    if (switched || ART.stale || ART.stone !== ST.stone) fetchArt(false, switched);
    artSoon();
  }
  /* how long a busy answer waits before asking again (pure; sb-selftest.js): an edit or a link copy just made says how long
     is left (retryMs, owner 2026-12-09: "it takes a little while for it to update"); typing, a mouse button down or a tool in
     hand: 2.5 s doubling up to 30 s, as before */
  function artRetryMs(r, tries) {
    if (r && typeof r.retryMs === 'number' && r.retryMs >= 0) return Math.max(150, Math.min(3000, r.retryMs + 50));
    return Math.min(30000, 2500 * Math.pow(2, tries || 0));
  }
  /* the log line once the designs are placed (pure; sb-selftest.js): total from the change that was seen (owner, 2026-12-10:
     the edit CorelDRAW gave an event for, the change the add-on's check found, or the link copy of Link Drawing Now / Update;
     never an edit minutes old), the wait before the read, the read, and the answer to placed. sinceEdit -1: no change was
     seen (the user asked: the 3D view opened), so it is counted from the request. */
  function artTimingText(t, placedAt) {
    if (!t) return '';
    const draw = Math.max(0, placedAt - t.answeredAt), asked = Math.max(0, placedAt - t.sentAt);
    if (!(t.sinceEdit >= 0)) return '3d: placed ' + Math.round(asked) + ' ms after it was asked for (read ' + Math.round(t.readMs) + ', draw ' + Math.round(draw) + ')';
    return '3d: placed ' + Math.round(t.sinceEdit + asked) + ' ms after the change was seen (wait ' + Math.round(t.sinceEdit) + ', read ' + Math.round(t.readMs) + ', draw ' + Math.round(draw) + ')';
  }
  function artSoon(ms) { clearTimeout(ART.timer); ART.timer = setTimeout(() => { artDraw().catch(err => {
    console.warn('Shape Builder 3D: the face designs were not shown', err);
    // owner, 2026-12-08: said under the 3D view and in the log, not only in the console
    ART.drawNotes = ['The face designs could not be put on the 3D view (' + ((err && err.message) || 'unknown error') + ').']; artNote(); artLog([], [{ key: '*', reason: 'error: ' + ((err && err.message) || '') }]);
  }); }, typeof ms === 'number' ? ms : 250); }

  async function artDraw() {
    const T3 = C && C.T3, P3 = window.P3Map, T = window.THREE;
    if (!T3 || !T3.ok || !T3.scene || C.VIEW !== '3d' || !artOn() || !P3 || !T) return;
    const gen = ++ART.gen;
    const old = ART.group;
    if (!ART.arts.length || ART.stone !== ST.stone) {
      if (old) { artFree(old); T3.scene.remove(old); ART.group = null; C.render3D(); }
      // owner, 2026-12-09 ("I do not have a note"): the reasons stay (a picture that did not load is still said) and the
      // note says why nothing is shown; always logged
      artNote();
      if (ART.stone === ST.stone && (ART.answered || ART.error)) artLog([], []);
      return;
    }
    // the faces laid flat as the 3D Proof reads them (an assembly: every piece's, in the stone's part ids), and each face's
    // box on this view. The piece being worked on has keys without its uid (sb-3d.js pre ''), so it is named here.
    const L = C.LAST, act = C.ACTIVE || 'main';
    const faces = ((C.facesSVG(L.e, L.parts).facets) || []).map(f => P3.facetData(f)).filter(Boolean);
    const keyOf = k => P3.faceKey(k.indexOf('|') >= 0 || act === 'main' ? k : act + '|' + k);
    const built = Object.assign({ group: T3.group, faces }, P3.keyInfo(T, T3.group, keyOf));
    const into = new T.Group();
    const r = await P3.dress(built, ART.arts, { T, canvas: () => document.createElement('canvas'), load: artImage, into });
    if (gen !== ART.gen || !C.T3 || C.T3.scene !== T3.scene) { artFree(into); return; }   // rebuilt or cleared meanwhile
    if (old) { artFree(old); T3.scene.remove(old); }
    ART.group = into; T3.scene.add(into);
    ((r && r.notes) || []).forEach(n => console.info('Shape Builder 3D: ' + n));
    // owner, 2026-12-08: why a design is left off, shown under the 3D view and logged once
    // (2026-12-09: the reasons of the last draw stay until a draw places a design or has reasons of its own)
    const dropped = (r && Array.isArray(r.dropped)) ? r.dropped : [], placedKeys = (r && r.placedKeys) || [];
    // owner, 2026-12-10 ("remove the button and yellow text for make picture the old way"): a design the live view could
    // not read whole is just shown flat; why is said in the log only (artLog: "left off ...: vector", and the quiet words)
    ((r && r.quiet) || []).forEach(n => console.info('Shape Builder 3D: ' + n));
    if (placedKeys.length || dropped.length) ART.drawNotes = [...new Set(dropped.filter(d => !flatQuiet(d)).map(dropText))];
    artNote(); artLog(placedKeys, dropped, (r && r.quiet) || []);
    C.render3D();
    if (ART.timing && placedKeys.length) { const line = artTimingText(ART.timing, Date.now()); ART.timing = null; artLogLine(line); console.info('Shape Builder ' + line); }
  }

  /* ---------------------------------------------------------------- Export 3D (owner, 2026-12-08)
     "be able to export the 3D artwork so we can use it for AR with all of the engraving and artwork": the whole project as it
     stands in the 3D view (every piece, its granite and finishes, and the face designs as pictures on their faces) is written
     as a GLB (Android, the web) and a USDZ (iPhone and iPad AR Quick Look) by the 3D Proof's own writers (P3Export.arFiles),
     sent in pieces ('chunk') and saved by the add-on ('export3d', contract C4): in the order's folder, else where the user picks.
     Owner, 2026-12-10 ("make a place for the 3D shape/object to be saved for each order"): in an order's drawing Export 3D and
     Save STEP save in the order's 3D folder (the add-on's Order3D.cs: "<order> <stone> <date>[ v2]", never over an older
     file) and the note says where, with Open folder and Save somewhere else (opts.elsewhere, or Shift+click: Windows' Save
     window). With no order Windows' Save window asks, as before. Local only: nothing is uploaded. */
  const EXP = { busy: false };
  /* Whose 3D file this is (pure; review 2026-12-10: a stone must never be saved in another order's 3D folder). Read at the
     click, before the file is built: order = the order of the drawing in front as this page shows it; linked = the stone in
     the builder is one of that drawing's stones (opened from it or put in it while that order was in front). A stone from
     the library, a new one not yet in the drawing, or one from another drawing is not linked: the add-on then asks with
     Windows' Save window. The add-on compares order with the drawing in front when it saves (Order3D.Plan). */
  function order3dOf(st) {
    const order = st && st.order && st.order.number ? String(st.order.number) : null;
    return { order, linked: !!(order && st.stone && st.stoneOrder === order) };
  }
  /* the buttons of the note after a 3D save (pure): Open folder when the add-on gave the file's path, Save somewhere else
     when it went to the order's 3D folder. open(path) and again() are what the buttons do. */
  function savedActions(r, open, again) {
    const acts = [];
    if (r && r.path && open) acts.push({ label: 'Open folder', onclick: () => open(r.path) });
    if (r && r.inOrder && again) acts.push({ label: 'Save somewhere else\u2026', onclick: again });
    return acts;
  }
  function savedNote(r, text, kind, again) {
    const open = p => { window.SBHost.call('open3d', { path: p }).catch(err => window.SBHost.note((err && err.message) || 'The folder could not be opened.', 'error')); };
    const acts = savedActions(r, open, again);
    window.SBHost.note(text, kind, acts.length ? acts : undefined);
  }
  async function sendBytes(bytes) {
    const id = (Math.random().toString(36).slice(2, 12) + Date.now().toString(36)).replace(/[^a-z0-9]/g, '').slice(0, 32);
    const step = 768 * 1024, of = Math.max(1, Math.ceil(bytes.length / step));
    for (let n = 0; n < of; n++)
      await window.SBHost.call('chunk', { id, n, of, data: window.P3Export.base64(bytes.subarray(n * step, (n + 1) * step)) });
    return id;
  }
  /* review, owner 2026-12-08: what an exported file is missing of the face designs (empty when nothing is) */
  function artMissing() {
    if (!artOn()) return '';
    if (ART.stale || ART.stone !== ST.stone) return 'Some face designs may be missing from it: CorelDRAW was busy and the designs could not be read just now. Try Export 3D again in a moment.';
    const lines = (ART.error ? ['The face designs could not be read from the drawing (' + ART.error + ').'] : []).concat(ART.hostNotes, ART.drawNotes);
    return lines.length ? 'Some face designs were left out: ' + lines.join(' ') : '';
  }
  async function export3D(opts) {
    if (EXP.busy || !C || !C.LAST) return;
    const elsewhere = !!(opts && opts.elsewhere), whose = order3dOf(ST);
    const T = window.THREE, T3 = C.T3, btn = $('#exp3d');
    if (!window.SBHost.inHost) { window.SBHost.note('Export 3D works inside CorelDRAW.'); return; }
    if (!T || !T3 || !T3.ok || C.VIEW !== '3d') { window.SBHost.note('Open the 3D view first, then click Export 3D.'); return; }
    if (!window.P3Export || !window.P3Glb || !window.P3Usdz || !C.exportScene3D) { window.SBHost.note('The 3D export is not loaded. Close and open the Shape Builder, then try again.', 'error'); return; }
    { const no = editorRefusal(); if (no) { window.SBHost.note(no); return; } }
    EXP.busy = true; if (btn) btn.disabled = true;
    window.SBHost.note('Making the 3D file…');
    try {
      // the whole project built in the 3D view, and the designs put on as they are now
      C.render3D();
      if (artOn()) {
        if (ART.stale || ART.stone !== ST.stone) await fetchArt(false);
        await artDraw();
      }
      if (!T3.meshes || !T3.meshes.length) throw Object.assign(new Error('There is no stone in the 3D view to export yet.'), { stop: true });
      // review, owner 2026-12-08: the stone and its designs are lent to the export only while they are read (collect is
      // quick and all at once), then put straight back, so the 3D view never shows an empty scene while the file is written
      // and a design redraw meanwhile cannot put an emptied group back
      const sc = C.exportScene3D(ART.group);
      let files;
      try { files = await window.P3Export.arFiles(sc.root, T, () => sc.restore()); } finally { sc.restore(); }
      // review, owner 2026-12-08: an AR file without its engraving is said so, not just "saved"
      const missing = artMissing();
      const glb = await sendBytes(files.glb), usdz = await sendBytes(files.usdz);
      const all = (C.LAST.all && C.LAST.all.length) || 1;
      const r = await window.SBHost.call('export3d', { glb, usdz, name: C.projectName ? C.projectName() : 'Stone', pieces: all, elsewhere, order: whose.order, linked: whose.linked });
      savedNote(r, ((r && r.message) || '3D files saved.') + (missing ? ' ' + missing : '') + (files.note ? ' ' + files.note : ''), missing ? 'error' : '', () => export3D({ elsewhere: true }));
    } catch (err) {
      console.error('Shape Builder: Export 3D', err);
      window.SBHost.note(err && err.stop ? err.message : 'The 3D file could not be made: ' + ((err && err.message) || 'unknown error') + '.', err && err.stop ? '' : 'error');
    } finally { EXP.busy = false; if (btn && btn.isConnected) btn.disabled = false; }
  }

  /* ---------------------------------------------------------------- Save STEP (branch opencascade, owner 2026-12-09)
     The stones of the 3D view as exact OpenCascade solids (T3.occItems: each part's spec, built again in the worker) in one
     STEP file, in inches with Z up, saved by the add-on ('saveStep': the order's 3D folder, else Windows' Save window).
     Owner, 2026-12-10: "Shape only (no lettering)" (the checkbox beside the button, remembered on this PC by the add-on):
     every part goes through OccSpec.shapeOnly, which takes out what is carved into the solid. Today no part's spec has
     such cuts, so the solids are the same; the file name says "shape only". */
  const stepOnly = () => { const cb = $('#stepOnly'); return !!(cb && cb.checked); };
  async function exportStep(opts) {
    if (EXP.busy || !C || !C.LAST) return;
    const elsewhere = !!(opts && opts.elsewhere), only = stepOnly(), S = window.OccSpec, whose = order3dOf(ST);
    const T3 = C.T3, O = window.OccClient, btn = $('#expStep');
    if (!window.SBHost.inHost) { window.SBHost.note('Save STEP works inside CorelDRAW.'); return; }
    if (!O || !O.enabled()) { window.SBHost.note('Exact 3D is off' + (O && O.note ? ' (' + O.note + ')' : '') + ', so there is no STEP file to save. It is turned on in Settings > Proofs.'); return; }
    if (!T3 || !T3.occItems || !T3.occItems.length) { window.SBHost.note('Open the 3D view first, then click Save STEP.'); return; }
    EXP.busy = true; if (btn) btn.disabled = true;
    window.SBHost.note('Making the STEP file…');
    try {
      const st = await O.step(S && S.stepItems ? S.stepItems(T3.occItems, only) : T3.occItems.map(it => ({ sig: it.sig, spec: it.spec, off: it.off, name: it.name })));
      // (review 2026-12-09) a part that is not exact is left out of the file and named; rock pitch is only a finish, so a
      // rock pitch stone is in the file as its exact solid
      const notExact = (T3.occNotes || []).filter(n => !/rock pitch/.test(n));
      const left = (st.skipped.length ? ' Left out (not exact): ' + st.skipped.join(', ') + '.' : '') + (notExact.length ? ' Some parts are not exact: ' + notExact.join(' ') : '');
      const id = await sendBytes(st.bytes);
      const r = await window.SBHost.call('saveStep', { step: id, name: C.projectName ? C.projectName() : 'Stone', shapeOnly: only, elsewhere, order: whose.order, linked: whose.linked });
      savedNote(r, ((r && r.message) || 'STEP file saved.') + left, left ? 'error' : '', () => exportStep({ elsewhere: true }));
    } catch (err) {
      console.error('Shape Builder: Save STEP', err);
      window.SBHost.note(err && err.stop ? err.message : 'The STEP file could not be made: ' + ((err && err.message) || 'unknown error') + '.', err && err.stop ? '' : 'error');
    } finally { EXP.busy = false; if (btn && btn.isConnected) btn.disabled = false; }
  }

  /* ---------------------------------------------------------------- Request Quote (2026-12-07, round 6)
     The one navy button at the end of the steps (quoteButton; outline copies in the price lines and the small view). It sends
     the stone's pieces (item type, granite, size) to DeepCarve's quote module (SbQuote.cs) and makes a draft quote, or
     revises the one this PC made for the stone; then the price lines show DeepCarve's own prices from the answer. Only on a
     press: nothing is asked while the user works. A stone in an order's drawing makes no quote (owner answer 4). Nothing is
     e-mailed: the add-on does only what the site's "Save quote" does, never "Save and send". */
  const QT = { key: '', asked: '', quote: null, version: 0, total: null, note: '', err: '', errSig: null, busy: false, priced: null, btn: null };
  // the last failure, only while the design is still the one it was for: a change brings back plain Request Quote
  const errNow = () => (QT.err && QT.errSig === designSig() ? QT.err : '');
  // DeepCarve's prices are already shown for exactly this design: Request Quote is not the next step (outline, not navy)
  function quotedNow() { const p = QT.priced; return !!(p && p.key === quoteKey() && p.sig === designSig()); }
  function quoteName() {
    const e = rootLast().e, it = C.itemOf(e.itemType);
    return (rootP().name || '').trim() || ST.stoneName || `${it.name} ${e.dims.length} x ${e.dims.width} x ${e.dims.height}`;
  }
  // the stone's id only: a name or sizes change, and a new key would make a second quote (SbQuote.KeyOf)
  const quoteKey = () => ST.stone || '';

  // another stone opened: what was said about the last one is dropped (and this PC's quote for it is looked up)
  function syncQuoteKey() {
    const key = quoteKey();
    if (QT.key !== key) { QT.key = key; QT.quote = null; QT.version = 0; QT.total = null; QT.note = ''; QT.err = ''; QT.priced = null; }
    if (window.SBHost.inHost && !ST.order && ST.stone && QT.asked !== key) askQuoteState(key);
  }

  async function askQuoteState(key) {
    QT.asked = key;
    if (!ST.stone) return;            // not in CorelDRAW yet: nothing remembered, and Request Quote waits for it
    try {
      const r = await window.SBHost.call('quote.state', { stone: ST.stone, name: quoteName() });
      if (QT.key !== key) return;
      QT.quote = (r && r.quote) || null; QT.version = (r && r.version) || 0;
    } catch (err) { /* nothing remembered: Request Quote makes a new one */ }
    paintQuote();
  }

  // why the button makes no quote right now, or '' (said in a note when it is pressed, and in its tip)
  function quoteRefusal() {
    if (!window.SBHost.inHost) return 'Quotes are requested from CorelDRAW only.';
    if (ST.locked) return ST.lockMsg || 'Sign in to DeepCarve with an active subscription to use the DeepCarve tools.';
    { const no = editorRefusal(); if (no) return no; }
    // an order's stone makes no quote: the button is Request Change (round 7, batch cr), with its own refusals
    if (ST.order) return changeRefusal();
    if (!ST.signedIn) return SB_SIGNED_OUT;
    if (!ST.stone) return SB_NO_STONE;
    if (isChanged()) return SB_CHANGED;
    return '';
  }

  // the price lines, the total, the small view and the buttons, after the quote's state changed
  function paintQuote() {
    if (!C) return;
    C.refresh();
    if (C.renderPrice) C.renderPrice();
    paintQuoteBtn();
  }

  async function requestQuote(ev) {
    if (ev && ev.stopPropagation) ev.stopPropagation();   // the price lines are drawn again at once: not a "click outside"
    if (QT.busy || !C || !C.LAST) return;
    if (ST.order) { requestChange(); return; }           // an order's stone: Request Change (round 7, batch cr)
    syncQuoteKey();
    const no = quoteRefusal();
    if (no) { window.SBHost.note(no); return; }
    const { e } = rootLast();
    // every part of every piece (an assembly: root first, then the stack in order; contract A5)
    const ex = stoneParts(), parts = ex.parts;
    // the stone this request is for: an answer that comes after another stone was opened is not shown on that stone
    const key = quoteKey(), sig = designSig();
    // the stone and its name as they were at the press: the customer window may stay open while the stone changes
    const stone = ST.stone, name = quoteName();
    QT.busy = true; QT.err = ''; QT.note = '';
    paintQuote();                       // the lines read Checking
    try {
      // a new quote is for a funeral home or retailer and a contact there (owner answer 4; round 7, batch cp). Asked only when
      // this PC has no quote for the stone yet (the add-on knows); a revision keeps the quote's own customer
      let customer = null;
      const st = await window.SBHost.call('quote.state', { stone, name });
      if (!(st && st.quote)) {
        customer = await pickCustomer();
        if (!customer) { window.SBHost.note('No quote was made: no funeral home or retailer was chosen.'); return; }
      }
      // another stone opened, an order came to the front or the design changed while the window was open (round 7 cp review):
      // the sizes read at the press belong to the stone as it was then, so nothing is sent
      if (ST.stone !== stone || quoteKey() !== key || designSig() !== sig || quoteRefusal()) {
        window.SBHost.note('The stone changed while the window was open. Nothing was sent. Press Request Quote again.');
        return;
      }
      // each piece's finishing (every face, standard ones marked: owner, 2026-12-08; edges, additions) with its top and end shapes
      // owner, 2026-12-10: a model's part (p.own) carries its own item type, so DeepCarve prices it like the piece it is
      const asks = ex.asks;
      const body = {
        customer,
        itemType: itemInfo(), granite: graniteInfo(e.granite), stone, name,
        size: { length: e.dims.length, width: e.dims.width, height: e.dims.height },
        parts: parts.map(p => Object.assign({ id: p.id, name: p.name, granite: graniteInfo(p.granite), size: p.dims,
          finishing: (asks[p.id] && asks[p.id].finishing) || [], services: (asks[p.id] && asks[p.id].services) || [], shape: (asks[p.id] && asks[p.id].shape) || null },
          ex.many || p.own ? { itemType: p.own ? partItemInfo(p.item) : itemInfo(p.item), piece: p.piece } : {}))
      };
      let r = await window.SBHost.call('quote.send', body);
      // a revision of a quote with finishing, services or adjustments added in DeepCarve: ask each time (owner answer 5)
      let copiedNote = '';
      if (r && r.ask) {
        // a copied stone was given its own id before the question (one undo step): say so whatever the answer
        copiedNote = r.copied ? String(r.note || '').trim() : '';
        const choice = await askSiteRows(r);
        if (!choice) {
          window.SBHost.note((copiedNote ? copiedNote + ' ' : '') + 'Quote ' + r.quote + ' was not changed.');
          return;
        }
        r = await window.SBHost.call('quote.send', Object.assign({}, body, { siteExtras: choice, extrasSig: r.extrasSig }));
        if (r && r.ask) throw new Error((copiedNote ? copiedNote + ' ' : '') + 'Quote ' + r.quote + ' was changed in DeepCarve while you chose. Press Request Quote again. Nothing was changed.');
      }
      if (QT.key === key) {
        QT.quote = r.quote; QT.version = r.version || 1; QT.total = r.total; QT.note = (copiedNote ? copiedNote + ' ' : '') + (r.note || '');
        // DeepCarve's own price of each piece, kept for exactly this design (a change brings back Request Quote)
        const byPart = {};
        (Array.isArray(r.parts) ? r.parts : []).forEach((x, i) => { if (x && x.total != null && isFinite(x.total)) byPart[x.id != null ? x.id : (parts[i] && parts[i].id) || 'main'] = Number(x.total); });
        // each finishing line: DeepCarve's line it is on (entry, price), or why it was not sent (Add in DeepCarve)
        const fin = {};
        (Array.isArray(r.finishing) ? r.finishing : []).forEach((x, i) => (x && Array.isArray(x.keys) ? x.keys : []).forEach(k => {
          fin[k] = { entry: i, total: x.total != null && isFinite(x.total) ? Number(x.total) : null, group: x.group || '', finish: x.finish || '' }; }));
        (Array.isArray(r.notSent) ? r.notSent : []).forEach(x => { if (x && x.key) fin[x.key] = { why: x.why || NO_GROUP }; });
        QT.priced = { key, sig, parts: byPart, fin, total: r.total };
      }
      window.SBHost.note((r.made ? 'Quote ' + r.quote + ' made in DeepCarve.' : 'Quote ' + r.quote + ' revised in DeepCarve.') + (r.total != null ? ' DeepCarve\'s price: ' + money(r.total) + '.' : ''));
    } catch (err) {
      const said = err.message || 'DeepCarve did not answer.';
      // locked: the top bar says Locked (with Sign in); no second status here
      if (err.locked) { ST.locked = true; if (err.message) ST.lockMsg = err.message; paintTop(); }
      else if (QT.key === key) {
        QT.err = said; QT.errSig = sig;
        // the quote this PC remembered is gone from DeepCarve: the next press makes a new one
        if (/no longer in DeepCarve/.test(QT.err)) QT.quote = null;
      } else window.SBHost.note(said, 'error');
    } finally {
      QT.busy = false;
      paintQuote();
    }
  }

  /* ---------------------------------------------------------------- Request Change (round 7, batch cr; owner answer 5)
     A stone in an ORDER's drawing makes no quote: the same button reads Request Change. It asks DeepCarve to change the
     order (SbOrderChange.cs, OrderChange.cs): the add-on reads the order, lists what differs (size, granite, Starburst) and
     the shared window (ui/common/change-request.js) shows it with a prefilled reason. Sending is switched off unless an Admin
     turns it on in Settings on this PC; until then the window copies the reason and the changes and opens the order's Change
     Request page in DeepCarve (round 9, owner answer 7). An order that left production (Ready to Ship, Ready to Deliver,
     Delivered) is refused with plain words before any window, and its button is an outline button. Only on a press; never
     from a CorelDRAW event. The button is navy only when the stone differs from its
     order items in the order list the add-on last read (change.compare, no call), or when that cannot be told. */
  const CH = { key: '', differs: null, words: '', done: {}, busy: false };
  const SB_CHG_SIGNED_OUT = 'Sign in to DeepCarve first (Settings > DeepCarve account) to ask for an order change.';
  function changeRefusal() {
    if (!ST.signedIn) return SB_CHG_SIGNED_OUT;
    if (!ST.stone) return 'Put the stone in CorelDRAW first: the change request is made from the stone in the drawing.';
    if (isChanged()) return 'Update the stone in CorelDRAW first, so the change request matches the drawing.';
    return '';
  }
  // the stone as quote.send sends it (the add-on builds the pieces from it)
  /* every part of the stone as Request Quote and Request Change send them: C.exportAll (each part with its granite id, its
     item type and its piece), or, from an older builder, the parts of the one piece */
  function stoneParts() {
    if (C.exportAll) return C.exportAll();
    const { e, parts } = C.LAST, it = C.itemOf(e.itemType);
    return { many: false, asks: C.quoteAsks ? C.quoteAsks() : {},
      parts: parts.map(p => ({ id: p.id, name: p.name, granite: (e.partGranite && e.partGranite[p.id]) || e.granite, dims: p.dims, item: it, piece: 'main', pieceRole: 'die' })) };
  }
  function stoneArgs() {
    const { e } = rootLast(), ex = stoneParts(), asks = ex.asks;
    return {
      itemType: itemInfo(), granite: graniteInfo(e.granite), stone: ST.stone, name: quoteName(),
      size: { length: e.dims.length, width: e.dims.width, height: e.dims.height },
      parts: ex.parts.map(p => Object.assign({ id: p.id, name: p.name, granite: graniteInfo(p.granite), size: p.dims,
        services: (asks[p.id] && asks[p.id].services) || [] }, ex.many || p.own ? { itemType: p.own ? partItemInfo(p.item) : itemInfo(p.item), piece: p.piece } : {}))
    };
  }
  const changeKey = () => (ST.order ? ST.order.number : '') + '|' + (ST.stone || '') + '|' + designSig();
  // whether the stone differs from its order items (no call: the kept order list); repaints the button when known
  function compareSoon() {
    if (!ST.order || !ST.stone || !C || !C.LAST || changeRefusal() || !window.SBHost.inHost) return;
    const key = changeKey();
    if (CH.key === key) return;
    CH.key = key; CH.differs = null; CH.words = '';
    window.SBHost.call('change.compare', stoneArgs()).then(r => {
      if (CH.key !== key) return;
      CH.differs = r && typeof r.differs === 'boolean' ? r.differs : null; CH.words = (r && r.words) || '';
      paintQuoteBtn();
    }, () => { /* not known: the button stays navy and the window tells */ });
  }
  async function requestChange() {
    if (CH.busy) { window.SBHost.note('A change request is being made already.'); return; }
    const no = quoteRefusal();   // in CorelDRAW and the subscription open first, then changeRefusal() (round 7, batch cr review)
    if (no) { window.SBHost.note(no); return; }
    const key = changeKey();
    CH.busy = true; paintQuoteBtn();
    try {
      const outcome = await window.DCChange.run({
        call: (action, payload) => window.SBHost.call(action, payload),
        actions: { draft: 'change.draft', send: 'change.send', cancel: 'change.cancel', open: 'change.open' },
        first: stoneArgs(),
        note: (text, kind) => window.SBHost.note(text, kind === 'error' ? 'error' : '')
      });
      if (outcome) CH.done[key] = outcome;
    } catch (err) {
      window.SBHost.note(err.message || 'The change request could not be made.', 'error');
    } finally {
      CH.busy = false; paintQuote();
    }
  }

  /* Revising a quote that has finishing, services or adjustments added in DeepCarve (owner answer 5: ask each time): a small
     dialog lists them; Keep (navy) sends them back on the revision, Replace leaves them off, Cancel changes nothing. The
     buttons say Keep and Replace, so they read right for one row or many. Resolves 'keep', 'replace' or '' (cancel). */
  function askSiteRows(r) {
    return new Promise(res => {
      let d = document.getElementById('sbSiteRows');
      if (!d) { d = document.createElement('dialog'); d.id = 'sbSiteRows'; d.className = 'sbask'; document.body.append(d); }
      d.innerHTML = '';
      let answer = '';
      const rows = Array.isArray(r.extras) ? r.extras : [];
      // rows this PC sent that were deleted in DeepCarve (round 6 review): Keep leaves them off, Replace puts them back
      const gone = Array.isArray(r.removed) ? r.removed : [];
      const btn = (text, cls, val) => el('button', { type: 'button', class: cls || null, onclick: () => { answer = val; d.close(); } }, text);
      const list = items => el('ul', { class: 'sbrows' }, ...items.map(t => el('li', null, String(t))));
      d.append(
        rows.length ? el('p', null, 'Quote ' + r.quote + ' has ' + (rows.length === 1 ? 'this' : 'these') + ' added in DeepCarve:') : '',
        rows.length ? list(rows) : '',
        gone.length ? el('p', null, (rows.length ? 'And ' : 'Quote ' + r.quote + ' has ') + (gone.length === 1 ? 'this' : 'these') + ' removed in DeepCarve:') : '',
        gone.length ? list(gone) : '',
        el('p', null, gone.length
          ? 'Keep the changes made in DeepCarve on the revised quote, or replace them with this stone\'s finishing?'
          : 'Keep ' + (rows.length === 1 ? 'it' : 'them') + ' on the revised quote, or replace ' + (rows.length === 1 ? 'it' : 'them') + ' with this stone\'s finishing?'),
        el('div', { class: 'acts' }, btn('Cancel', null, ''), btn('Replace', null, 'replace'), btn('Keep', 'primary', 'keep')));
      d.addEventListener('close', () => res(answer), { once: true });
      d.showModal();
    });
  }

  /* Who a new quote is for (owner answer 4; round 7, batch cp; docs\QuoteIntegration-2026-12-07.md section 16): the funeral
     home or retailer (DeepCarve's active organizations, searchable) and a contact there, from the same lists as DeepCarve's
     New Quote screen. The add-on sends names only (never an e-mail, only whether there is one) and opens the window with
     the ids last picked for this stone, else the last pick on this PC. Use (navy) is on only when the pick can make a quote.
     Resolves { org, contact } (ids) or null (Cancel). A list that cannot be read throws, with the add-on's plain words.
     Round 8, batch nc (owner answer 3): a funeral home or retailer with no contact in DeepCarve is usable; its Contact menu
     shows only "No contact (use the funeral home)" and the quote gets its own name and e-mail (contact null). One with
     contacts still needs a contact. Use stays off only when there is no e-mail at all, or when the contact list stopped at
     its limit (a missing contact may just be unread). */
  async function pickCustomer() {
    const r = await window.SBHost.call('quote.customers', { stone: ST.stone });
    const orgs = Array.isArray(r && r.orgs) ? r.orgs : [], people = Array.isArray(r && r.contacts) ? r.contacts : [];
    if (!orgs.length) throw new Error('DeepCarve lists no active funeral home or retailer. Add one on the DeepCarve site, then press Request Quote again. Nothing was sent.');
    const picked = (r && r.picked) || {};
    return new Promise(res => {
      let d = document.getElementById('sbCustomer');
      if (!d) { d = document.createElement('dialog'); d.id = 'sbCustomer'; d.className = 'sbask sbcust'; document.body.append(d); }
      d.innerHTML = '';
      let answer = null;
      let org = orgs.some(o => o.id === picked.org) ? picked.org : null;
      let person = org && people.some(c => c.id === picked.contact && c.org === org) ? picked.contact : null;
      const orgOf = id => orgs.find(o => o.id === id) || null;
      const atOrg = id => people.filter(c => c.org === id);
      const search = el('input', { type: 'search', 'aria-label': 'Search funeral homes and retailers', placeholder: 'Search by name or town', autocomplete: 'off' });
      const list = el('ul', { class: 'sbcustlist', role: 'listbox', 'aria-label': 'Funeral home or retailer' });
      const who = el('select', { 'aria-label': 'Contact' });
      const why = el('p', { class: 'sbcustwhy', role: 'status' });
      const use = el('button', { type: 'button', class: 'primary', onclick: () => { if (!use.disabled) { answer = { org, contact: person }; d.close(); } } }, 'Use');
      const cancel = el('button', { type: 'button', onclick: () => d.close() }, 'Cancel');
      // the reason Use is off, as plain words (none when it is on)
      function paintUse() {
        const o = orgOf(org), c = people.find(x => x.id === person && x.org === org);
        let no = '';
        if (!o) no = 'Choose the funeral home or retailer.';
        else if (!atOrg(org).length) {
          // no contact: the quote is for the funeral home itself (round 8, nc)
          if (r && r.capped) no = 'DeepCarve has more contacts than the add-on reads, so it cannot tell whether ' + o.name + ' has one. Make this quote on the DeepCarve site.';
          else if (!o.email) no = 'DeepCarve has no contact and no e-mail for ' + o.name + ', and a quote needs an e-mail. Add one on the DeepCarve site.';
        }
        else if (!c) no = 'Choose the contact at ' + o.name + '.';
        else if (!c.email && !o.email) no = 'DeepCarve has no e-mail for ' + c.name + ' or for ' + o.name + ', and a quote needs one. Add one on the DeepCarve site.';
        why.textContent = no;
        why.hidden = !no;
        use.disabled = !!no;
      }
      function paintPeople() {
        who.innerHTML = '';
        const here = atOrg(org);
        if (here.length === 1) person = here[0].id;
        if (!here.some(c => c.id === person)) person = null;
        // a funeral home with no contact shows one plain choice; one with contacts never offers it (round 8, nc)
        who.disabled = !org;
        if (here.length !== 1) who.append(el('option', { value: '' }, here.length ? 'Choose the contact' : !org ? 'Choose the funeral home first' : (r && r.capped) ? 'No contact read' : 'No contact (use the funeral home)'));
        here.forEach(c => who.append(el('option', { value: c.id }, c.name + (c.role ? ', ' + c.role : '') + (c.email ? '' : ' (no e-mail)'))));
        who.value = person || '';
        paintUse();
      }
      function choose(id) {
        if (org === id) return;
        org = id; person = null;
        Array.from(list.children).forEach(li => { const on = li.dataset.id === org; li.classList.toggle('on', on); li.setAttribute('aria-selected', on ? 'true' : 'false'); });
        paintPeople();
      }
      function paintList() {
        const words = search.value.trim().toLowerCase().split(/\s+/).filter(Boolean);
        list.innerHTML = '';
        const shown = orgs.filter(o => { const t = (o.name + ' ' + (o.place || '')).toLowerCase(); return words.every(w => t.includes(w)); });
        shown.forEach(o => {
          const li = el('li', { role: 'option', tabindex: '0', class: o.id === org ? 'on' : null, 'aria-selected': o.id === org ? 'true' : 'false' },
            el('span', { class: 'n' }, o.name), o.place ? el('span', { class: 'p' }, o.place) : '');
          li.dataset.id = o.id;
          li.addEventListener('click', () => choose(o.id));
          li.addEventListener('keydown', ev => { if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); choose(o.id); } });
          list.append(li);
        });
        if (!shown.length) list.append(el('li', { class: 'none' }, 'No funeral home or retailer matches.'));
      }
      search.addEventListener('input', paintList);
      who.addEventListener('change', () => { person = who.value || null; paintUse(); });
      d.append(
        el('h2', null, 'Who is this quote for?'),
        el('label', { class: 'sbcustlab' }, 'Funeral home or retailer'), search, list,
        el('label', { class: 'sbcustlab' }, 'Contact'), who,
        why,
        r && r.capped ? el('p', { class: 'sbcustcap' }, 'DeepCarve has more contacts than the add-on reads (2,000). If one is missing, make the quote on the DeepCarve site.') : '',
        el('div', { class: 'acts' }, cancel, use));
      paintList();
      paintPeople();
      // the names leave the page when the window closes (round 7 review: the closed dialog kept them until the next press)
      d.addEventListener('close', () => { d.innerHTML = ''; res(answer); }, { once: true });
      d.showModal();
      const on = list.querySelector('li.on');
      if (on) on.scrollIntoView({ block: 'nearest' });
      search.focus();
    });
  }

  /* The navy Request Quote button at the end of the steps (sb-app.js puts it in the last step's footer). It is navy only when
     it can make the quote; then Put in CorelDRAW turns to an outline (body.sb-quote-ready), so the view keeps one navy button. */
  function quoteButton() {
    const b = el('button', { type: 'button', class: 'quotebtn' }, ST.order ? 'Request Change' : 'Request Quote');
    onPress(b, requestQuote);
    QT.btn = b;
    const help = el('span', { class: 'qm', tabindex: '0', role: 'img', 'aria-label': 'About Request Quote', title: QUOTE_HELP }, '?');
    paintQuoteBtn();
    return el('span', { class: 'quotewrap' }, help, b);
  }
  function paintQuoteBtn() {
    const b = QT.btn, here = !!(b && document.body.contains(b));
    if (!here) { document.body.classList.remove('sb-quote-ready'); return; }
    syncQuoteKey();
    if (ST.order) {
      // an order's stone: Request Change, navy only when the stone differs from the order (or that is not known)
      compareSoon();
      const no = quoteRefusal(), key = changeKey(), done = CH.done[key];
      const ready = !no && !CH.busy && !done && CH.differs !== false;
      b.textContent = 'Request Change';
      b.disabled = CH.busy;
      b.classList.toggle('ready', ready);
      b.title = CH.busy ? 'DeepCarve is reading the order.' : no
        || (done === 'sent' ? 'A change request was sent for this design of the stone.'
          : done === 'copied' ? 'The change request for this design was copied for DeepCarve\'s Change Request page.'
          : CH.differs === false ? (CH.words || 'This stone matches order ' + ST.order.number + '.')
          : 'Ask DeepCarve to change order ' + ST.order.number + ' to this stone. Nothing on the order changes until DeepCarve accepts it.');
      document.body.classList.toggle('sb-quote-ready', ready);
      return;
    }
    b.textContent = 'Request Quote';
    const no = quoteRefusal(), done = !no && quotedNow(), ready = !no && !QT.busy && !done;
    b.disabled = QT.busy;
    b.classList.toggle('ready', ready);
    // the check sees the Shape Builder design only: Starburst added to or taken off a face page in CorelDRAW needs another press
    // (round 7 review; round 8: one flat Starburst per piece that has any)
    b.title = QT.busy ? 'DeepCarve is making the quote.' : no || (done ? 'DeepCarve\'s prices are shown for this stone as it is in the Shape Builder: quote ' + QT.quote + ' is up to date. Starburst added to or taken off a face page in CorelDRAW is not seen here: press Request Quote again to send it.'
      : QT.quote ? 'Revise draft quote ' + QT.quote + ' in DeepCarve to this stone and show DeepCarve\'s prices. Nothing is e-mailed.'
      : 'Make a draft quote in DeepCarve with this stone and show DeepCarve\'s prices. Nothing is e-mailed.');
    document.body.classList.toggle('sb-quote-ready', ready);
  }

  /* the quote's status in the price lines: one word and color, the reason or DeepCarve's price, and an outline button */
  function quoteBlock() {
    if (!C || !C.LAST) return null;
    syncQuoteKey();
    const no = quoteRefusal(), err = errNow();
    const words = !window.SBHost.inHost ? status('Not in CorelDRAW', 'gray', 'Quotes are requested from CorelDRAW only.')
      : ST.locked ? status('Locked', 'gray', no)
      : QT.busy ? status('Checking', 'blue', 'DeepCarve is making the quote.')
      : ST.order ? status('On order ' + ST.order.number, 'gray', no)
      : err ? status('Not sent', 'red', err)
      : !ST.signedIn ? status('Signed out', 'gray', SB_SIGNED_OUT)
      : QT.quote ? status('Quote ' + QT.quote, 'green', 'This stone is on draft quote ' + QT.quote + ' in DeepCarve. Request Quote revises it.')
      : !ST.stone ? status('Not put in CorelDRAW', 'gray', SB_NO_STONE)
      : status('No quote yet', 'gray');
    const btn = el('button', { type: 'button', class: 'sbquote-btn', disabled: ST.order ? CH.busy : QT.busy, title: no || QUOTE_HELP }, ST.order ? 'Request Change' : 'Request Quote');
    onPress(btn, requestQuote);
    const help = el('span', { class: 'qm', tabindex: '0', role: 'img', 'aria-label': 'About Request Quote', title: QUOTE_HELP }, '?');
    const red = !!err && !ST.locked && !ST.order;
    // an order's stone: whether it differs from the order (the kept order list), or the reason Request Change waits
    const chgMsg = ST.order && !ST.locked && !no ? (CH.done[changeKey()] === 'sent' ? 'Change request sent for this design.'
      : CH.done[changeKey()] === 'copied' ? 'Change request copied for DeepCarve.' : CH.words) : '';
    const msg = ST.locked ? '' : red ? err : no ? no : chgMsg ? chgMsg
      : QT.total != null && pricedNow() ? 'DeepCarve\'s price: ' + money(QT.total) + '. ' + QT.note : '';
    return el('div', { class: 'sbquote' },
      el('div', { class: 'sbquote-row' }, words, help),
      msg ? el('div', { class: red ? 'sbquote-msg red' : 'sbquote-msg' }, msg) : null,
      btn);
  }
  const SB_SIGNED_OUT = 'Sign in to DeepCarve first (Settings > DeepCarve account) to request a quote.';
  const SB_NO_STONE = 'Put the stone in CorelDRAW first: the quote is kept with that stone.';
  const SB_CHANGED = 'Update the stone in CorelDRAW first, so the quote matches the drawing.';
  const QUOTE_HELP = 'Request Quote makes a draft quote in DeepCarve: one line for each piece of this stone (item type, granite, size), ' +
    'priced by DeepCarve, and shows DeepCarve\'s prices here. Pressed again after a change, it revises that draft. Nothing is e-mailed: ' +
    'the quote is sent to the funeral home or retailer from DeepCarve, where you also choose them. Billed finishing goes on the quote as ' +
    'DeepCarve\'s own finishing groups; a line DeepCarve has no group for says Add in DeepCarve: it is not on the quote, so add it there. ' +
    'A stone in an order\'s drawing makes no quote: the button is Request Change, which asks DeepCarve to change the order (until sending is switched on in ' +
    'Settings, it copies the change request and opens the order\'s Change Request page in DeepCarve). A sent, confirmed or archived quote is not changed from here.';

  /* ---------------------------------------------------------------- the top bar */
  function setSignedIn(on) {
    const was = ST.signedIn; ST.signedIn = !!on;
    // a new sign-in (or sign-out): DeepCarve's sizes are read again, and prices wait for the next Request Quote
    if (was !== ST.signedIn) { ST.sizes = {}; QT.priced = null; QT.err = ''; }
    paintTop();
    if (C) C.quietRefresh();
  }

  function paintTop() {
    const conn = $('#sbConn');
    if (conn) {
      conn.innerHTML = '';
      // the DeepCarve tools are locked (no active DeepCarve subscription): said first, with Sign in
      if (window.SBHost.inHost && ST.locked) conn.append(
        el('span', { class: 'sbpricefail' }, status('Locked', 'gray', ST.lockMsg || 'Sign in to DeepCarve with an active subscription to use the DeepCarve tools.'),
          el('button', { type: 'button', class: 'link', title: ST.lockMsg || 'Sign in to DeepCarve with an active subscription to use the DeepCarve tools.', onclick: () => window.SBHost.signIn() }, 'Sign in')));
      // Locked is the only status then (no Signed in / Signed out beside it)
      if (!(window.SBHost.inHost && ST.locked)) conn.append(!window.SBHost.inHost ? status('Not in CorelDRAW', 'gray', 'Saving, prices and CorelDRAW work inside CorelDRAW only.')
        : ST.signedIn ? status('Signed in', 'green', ST.priceMsg || 'Sizes come from DeepCarve. Prices come from Request Quote.') : status('Signed out', 'gray', 'Prices are unavailable: sign in to DeepCarve (Settings > DeepCarve account).'));
      // (no "Prices failed" here any more: prices are asked only by Request Quote, which says what went wrong itself)
    }
    const ord = $('#sbOrder');
    if (ord) { ord.hidden = !ST.order; ord.textContent = ST.order ? 'Order ' + ST.order.number : ''; ord.title = ST.order ? [ST.order.family || '', ST.order.changed ? 'Changed in DeepCarve' : ''].filter(Boolean).join(' · ') : ''; }
    const ins = $('#sbInsert');
    if (ins) { ins.textContent = corelLabel(ST.stone); ins.title = ST.stone ? 'Replace ' + (ST.stoneName || 'the stone') + ' in the drawing and bring its face pages up to date (one undo step).' : 'Draw this stone on the page in front as granite pieces, and put each checked face on its own page linked with it (one undo step).'; ins.disabled = !window.SBHost.inHost; }
    const ed = $('#sbEditing');
    if (ed) {
      ed.hidden = !ST.stone; ed.innerHTML = '';
      if (ST.stone) ed.append(el('span', {}, 'Editing ' + shownName('a stone')),
        el('button', { type: 'button', class: 'link', title: 'Stop editing: Place in CorelDRAW then draws a new stone.', onclick: newStone }, 'New stone'));
    }
    const sel = $('#sbEditSel'), s = ST.selection;
    if (sel) {
      const can = !!(s && s.stone && (s.piece || s.legacy) && s.stone !== ST.stone && s.stone !== ST.legacyOpen);
      sel.hidden = !can;
      sel.textContent = can ? 'Edit selected: ' + (s.name || 'stone') : '';
    }
    const adm = $('#adminWrap'); if (adm) adm.hidden = !ST.admin;
    paintDock();
    paintQuoteBtn();
  }

  function applySettings(s) {
    ST.settings = Object.assign({}, ST.settings, s || {});
    // "Shape Builder sizes in" (shapebuilder.unit) is the source of truth: applied whenever the setting changes
    const u = ST.settings.unit;
    // branch opencascade: "Exact 3D (OpenCascade)" (proof3d.exact-on); OpenCascade is loaded while the page is idle
    let occ = false;
    const O = window.OccClient;
    if (O && typeof ST.settings.exact3d === 'boolean') {
      const was = O.enabled(); O.setEnabled(ST.settings.exact3d); if (ST.settings.exact3d) O.warm();
      occ = was !== O.enabled();
    }
    // owner, 2026-12-10: Save STEP's "Shape only" as chosen last on this PC, set once (later the checkbox is the user's)
    // Move3D step 3 (owner, 2026-12-14): the stretch arrow's Auto scale and Center (Settings > Shape Builder) on the 3D view bar
    [['stretchAuto', '#stretchAuto'], ['stretchCenter', '#stretchCenter']].forEach(([k, id]) => { const cb = $(id); if (cb && typeof ST.settings[k] === 'boolean') cb.checked = ST.settings[k]; });
    if (typeof ST.settings.stepShapeOnly === 'boolean' && !ST.stepOnlySet) { ST.stepOnlySet = true; const cb = $('#stepOnly'); if (cb) cb.checked = ST.settings.stepShapeOnly; }
    if (C && C.P && (u === 'ft' || u === 'in') && u !== ST.unitSet) { ST.unitSet = u; C.P.unit = u; if (C.eachPiece) C.eachPiece(p => { p.unit = u; }); return true; }
    return occ;
  }

  /* ---------------------------------------------------------------- start */
  async function start(core) {
    C = core;

    $('#sbInsert') && $('#sbInsert').addEventListener('click', () => insert(false));
    $('#sbEditSel') && $('#sbEditSel').addEventListener('click', () => open(ST.selection));
    $('#sbPutAway') && $('#sbPutAway').addEventListener('click', () => setAway(true));
    $('#sbHelp') && $('#sbHelp').addEventListener('click', () => window.SBHost.help('shape-builder'));
    $('#sbCog') && $('#sbCog').addEventListener('click', () => window.SBHost.openSettings('shapebuilder'));
    // a box typed in (the name, a size) changes the piece before the builder rebuilds: look again shortly after
    document.addEventListener('input', changedSoon, true);
    document.addEventListener('change', changedSoon, true);
    // a click, a key or typing after a stone is opened: from then on every change counts (settleBase)
    ['pointerdown', 'keydown', 'input', 'change', 'wheel'].forEach(t => document.addEventListener(t, touched, true));
    paintTop();
    setAway(false);                      // the page opens large
    window.SBHost.dockMode('large');     // and the add-on is told, so a floating docker grows to fit (dockMode)
    if (!window.SBHost.inHost) { C.storeLoadAll(); return; }

    window.SBHost.on('locked', p => { ST.locked = true; ST.lockMsg = p.message || ''; paintTop(); C.quietRefresh(); });
    window.SBHost.on('signin', p => { ST.admin = !!p.admin; window.SBHost.admin = ST.admin; if (typeof p.locked === 'boolean') ST.locked = p.locked; if (!ST.admin) { C.ADMIN = false; const sw = $('#adminSw'); if (sw) sw.checked = false; } setSignedIn(p.signedIn); });
    window.SBHost.on('order', p => {
      const was = ST.order ? ST.order.number : null, now = p.order ? p.order.number : null;
      ST.order = p.order || null;
      // another order's drawing in front: the stone open here belongs to the old one, so it is no longer being edited
      // (Send to Quote would otherwise make a quote for the new order with the old order's stone)
      if (was && now && was !== now && ST.stone) { stopEditing(); window.SBHost.note('Order ' + now + ' is in front. The stone from order ' + was + ' is no longer being edited.'); }
      paintTop(); C.quietRefresh();
    });
    // Move3D step 3: a check box on the 3D view bar saves its setting (host action 'setting', only these two keys)
    [['#stretchAuto', 'shapebuilder.stretch-auto-scale'], ['#stretchCenter', 'shapebuilder.stretch-center']].forEach(([id, key]) => {
      const cb = $(id); if (!cb) return;
      cb.addEventListener('change', () => { window.SBHost.call('setting', { key, on: !!cb.checked }).then(r => { if (r && r.settings) applySettings(r.settings); }).catch(err => window.SBHost.note((err && err.message) || 'The setting was not saved.', err && err.stop ? '' : 'error')); });
    });
    window.SBHost.on('settings', p => { const old = ST.settings.folder; if (applySettings(p.settings)) C.quietRefresh(); if (p.settings && p.settings.folder !== old) C.storeLoadAll(); });
    // the Gemstone photos were imported into the DeepCarve granite library (ShapeBuilderDocker, after SbGranites.AutoImport)
    window.SBHost.on('granites', () => loadGranites());
    window.SBHost.on('edit', p => open(p));
    // owner, 2026-12-09: the stones kept in the drawing in front (SbProject)
    window.SBHost.on('project', p => { applyProject(p, false); });
    // another PC saved into the shared folder: only the collection named is listed again (all of them for an older add-on)
    window.SBHost.on('store', p => { if (p && p.coll) C.storeReload(p.coll); else C.storeLoadAll(); });
    // owner, 2026-12-08: the drawing was edited (ShapeBuilderDocker, DrawingWatch): the face designs on the 3D view follow it
    window.SBHost.on('drawing', () => artLater());
    window.SBHost.onSelection(selectionChanged);
    window.SBHost.ready();

    try {
      const r = await window.SBHost.call('hello', {});
      ST.admin = !!(r && r.admin); ST.order = (r && r.order) || null;
      window.SBHost.admin = ST.admin;   // sb-app.js: only an admin PC writes the engraving rules copy (the add-on refuses others, Q11)
      ST.locked = !!(r && r.locked);
      applySettings(r && r.settings);
      // an older default-granite setting may name a library id with another key start: graniteId maps it to the Granite textures id
      const sg = ST.settings.granite ? (C.GR[ST.settings.granite] ? ST.settings.granite : C.graniteId(ST.settings.granite)) : null;
      if (sg && C.GR[sg] && (sg === ST.settings.granite || /^lib-gt/.test(sg)) && !C.dirty()) C.P.granite = sg;
      setSignedIn(r && r.signedIn);
    } catch (err) {
      window.SBHost.note('The add-on did not answer: ' + err.message, 'error');
    }
    C.storeLoadAll();
    loadGranites();
    selectionChanged();
  }

  // the quote's own total from DeepCarve (its list price: every line, finishing, service and adjustment on it, rows kept from
  // the site included), for exactly this design; null when there is none. The builder shows it as the total once every
  // granite line is priced, so the docker's total is the quote's total (batch q2 fix).
  function siteTotal() {
    const p = pricedNow(), t = p ? Number(p.total) : NaN;
    return p && p.total != null && isFinite(t) ? t : null;
  }
  window.SBX = { corelLabel, faceSyncFlags, start, art3D, artNote, export3D, exportStep, savedActions, order3dOf, rateFor, detail, priceStart, priceWord, siteTotal, quoteButton, afterRefresh, sizesRow, paintDock, setAway, quoteBlock,
    linkFacesButton, libraryKey, confirmReplace, libInfo, libFill, shadeHex, itemInfo };
})();
