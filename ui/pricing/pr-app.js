/* DeepCarve Pricing docker: the page (ui/pricing.html; Pricing\PricingDocker.cs and PricingHost.cs; docs\Pricing-Docker-Plan.md E2).
 * Three tabs (Colours, Finishes, Services): each of our names against DeepCarve's. Rows not matched come first (red), then
 * the add-on's built-in rules (yellow), then the shop's own table (green). The drop-down offers DeepCarve's names only (for a
 * finish: only the groups DeepCarve has a rate for, for that item type), and "Not sent: add it on the quote in DeepCarve".
 * Anyone may change a row (owner, 2026-12-09). Suggestions are only offered: a row is set only when someone picks it.
 * Nothing here sets a price: DeepCarve's price is the price. The Services tab shows the shop's own sandblast rate and
 * minimum and the etching price read only (owner, 2026-12-09: they are set in Settings and only said in the quote note).
 */
(function () {
  'use strict';
  const host = window.chrome && window.chrome.webview;
  const $ = id => document.getElementById(id);
  const h = DCPage.h;

  const calls = DCCall.create({
    post: text => host.postMessage(text),
    offline: () => { if (host) return null; const e = new Error('DeepCarve Pricing works inside CorelDRAW only.'); e.stop = true; return e; },
    noAnswer: 'The add-on did not answer.',
    onLocked: message => DCPage.lockedNote(message, () => post({ type: 'signIn' }))
  });
  function call(action, args) { return calls.call('pr', action, args); }
  function post(o) { if (host) { try { host.postMessage(JSON.stringify(o)); } catch (e) { /* closing */ } } }
  if (host) host.addEventListener('message', e => { const m = DCCall.parse(e.data); if (m) calls.reply(m); });

  const ITEM_TYPES = ['Tablet', 'Base', 'Bevel', 'Flush', 'Slant', 'Bench Top'];
  const NOT_SENT = '__notsent', BUILT_IN = '__builtin';
  const state = { tab: 'colours', type: '', since: null, notSentWords: 'Not sent: add it on the quote in DeepCarve', options: {}, busy: false };

  // the builder's own granites (ui/shapebuilder/sb-data.js); the add-on adds the granite library's
  function builderGranites() {
    try {
      const gr = (window.SB && SB.dataDefs && SB.dataDefs().GR) || {};
      return Object.values(gr).map(g => ({ id: g.id, name: g.name }));
    } catch (e) { return []; }
  }

  function say(text, kind) {
    const n = $('prSaid');
    n.textContent = text || ''; n.hidden = !text; n.className = 'prsaid' + (kind ? ' ' + kind : '');
  }

  // review, 2026-12-09: a copy already running (the one at sign-in) is followed every 4 s, so the words and Sync now come
  // back by themselves when it ends, and the list is shown again from the new copy
  let watching = null;
  function showStatus(r) {
    $('prStatus').textContent = r && r.words || '';
    if (r && r.notSent) state.notSentWords = r.notSent;
    const running = !!(r && r.running);
    $('prSync').disabled = running;
    if (running && !watching) {
      watching = setTimeout(async function again() {
        try {
          const s = await call('status', {});
          if (s && s.running) { $('prStatus').textContent = s.words || ''; watching = setTimeout(again, 4000); return; }
          watching = null;
          showStatus(s);
          await load();
        } catch (e) { watching = null; $('prSync').disabled = false; }
      }, 4000);
    }
  }

  async function options(tab, itemType) {
    const k = tab + '|' + (itemType || '');
    if (!state.options[k]) state.options[k] = call('options', { tab, itemType: itemType || '' }).catch(e => ({ names: [], noCopy: e.message }));
    return state.options[k];
  }

  function chipWords(s) { return s === 'unmatched' ? 'Not matched' : s === 'builtin' ? 'Built in' : 'Shop table'; }

  function current(r) {
    if (r.state === 'confirmed') return r.notSent ? state.notSentWords : (r.dcName + (r.dcSupplierName ? ' (' + r.dcSupplierName + ')' : ''));
    if (r.state === 'builtin') return 'Built in: ' + r.dcName + (r.dcSupplierName ? ' (' + r.dcSupplierName + ')' : '');
    return 'Choose a DeepCarve name';
  }

  async function save(r, pick) {
    if (state.busy) return;
    state.busy = true;
    try {
      if (pick === BUILT_IN) await call('clearMatch', { tab: r.tab, itemType: r.itemType || '', key: r.key, since: state.since });
      else if (pick === NOT_SENT) await call('setMatch', { tab: r.tab, itemType: r.itemType || '', key: r.key, name: r.name, notSent: true, since: state.since });
      else await call('setMatch', { tab: r.tab, itemType: r.itemType || '', key: r.key, name: r.name, dcName: pick.name, dcSupplierId: pick.supplierId || null, since: state.since });
      say('Saved for the whole shop: ' + r.name + '.', 'good');
    } catch (e) { say(e.message, 'bad'); }
    finally { state.busy = false; await load(); }
  }

  function rowEl(r, opts) {
    const names = (opts && opts.names) || [];
    const sel = h('select', { 'aria-label': 'DeepCarve name for ' + r.name });
    sel.append(h('option', { value: '' }, current(r)));
    names.forEach((o, i) => sel.append(h('option', { value: String(i) }, o.label || o.name)));
    sel.append(h('option', { value: NOT_SENT }, state.notSentWords));
    if (r.state === 'confirmed') sel.append(h('option', { value: BUILT_IN }, 'Back to the built-in rule'));
    sel.addEventListener('change', () => {
      const v = sel.value;
      if (v === '') return;
      save(r, v === NOT_SENT || v === BUILT_IN ? v : names[Number(v)]);
    });
    const kids = [h('span', { class: 'prname' }, r.name), h('span', { class: 'chip ' + r.state }, chipWords(r.state)), sel, h('span')];
    const notes = [];
    if (r.flag) notes.push(r.flag + '.');
    if (r.noRate) notes.push(r.noRate + '.');
    if (r.why) notes.push(r.why + '.');
    if (r.factorNote) notes.push(r.factorNote + '.');
    if (r.info) notes.push(r.info + '.');   // owner, 2026-12-09: the shop's sandblast and etching prices, read only
    if (r.state === 'confirmed' && r.notSent) notes.push('Not put on the quote: add it on the quote in DeepCarve.');
    if (notes.length) kids.push(h('span', { class: 'prsub' + (r.state === 'unmatched' ? ' bad' : '') }, notes.join(' ')));
    if (r.state === 'unmatched' && names.length) {
      const sug = PRSuggest.suggest(r.name, names);
      if (sug.length) kids.push(h('span', { class: 'prsugg' }, 'Maybe:', sug.map(o => h('button', { type: 'button', title: 'Use ' + (o.label || o.name) + ' for ' + r.name, onclick: () => save(r, o) }, o.label || o.name))));
    }
    if (opts && opts.noCopy && r.state !== 'confirmed') kids.push(h('span', { class: 'prsub' }, opts.noCopy));
    return h('div', { class: 'prrow ' + r.state }, kids);
  }

  async function load() {
    const list = $('prList');
    try {
      const args = { tab: state.tab };
      if (state.tab === 'colours') args.granites = builderGranites();
      const res = await call('list', args);
      state.since = res.since || null;
      state.options = {};
      let rows = PRSuggest.sortRows(res.rows || []);
      if (state.tab === 'finishes' && state.type) rows = rows.filter(r => r.itemType === state.type || (state.type === '*' && !r.itemType));
      const opts = {};
      for (const r of rows) {
        const k = r.tab + '|' + (r.itemType || '');
        if (!(k in opts)) opts[k] = await options(r.tab, r.itemType);
      }
      const kids = [];
      if (!res.hasCopy && res.noCopy) kids.push(h('div', { class: 'prnote' }, res.noCopy));
      if (!rows.length) kids.push(h('div', { class: 'prnote' }, 'Nothing to show here.'));
      rows.forEach(r => kids.push(rowEl(r, opts[r.tab + '|' + (r.itemType || '')])));
      list.replaceChildren(...kids);
    } catch (e) {
      list.replaceChildren(h('div', { class: 'prnote' }, e.message));
    }
  }

  function pickTab(tab) {
    state.tab = tab;
    document.querySelectorAll('[role=tab]').forEach(b => b.setAttribute('aria-selected', b.dataset.tab === tab ? 'true' : 'false'));
    $('prType').closest('label').style.visibility = tab === 'finishes' ? 'visible' : 'hidden';
    say('');
    load();
  }

  async function sync() {
    $('prSync').disabled = true;
    $('prStatus').textContent = 'Copying the prices from DeepCarve now.';
    try {
      const r = await call('syncNow', {});
      showStatus(r);
      say(r.ok ? 'DeepCarve\'s price lists were copied to this PC.' : 'The copy was not made (' + r.problem + '). The copy this PC had is still used.', r.ok ? 'good' : 'bad');
    } catch (e) { say(e.message, 'bad'); }
    finally { if (!watching) $('prSync').disabled = false; await load(); }
  }

  function start() {
    const typeSel = $('prType');
    ITEM_TYPES.forEach(t => typeSel.append(h('option', { value: t }, t)));
    typeSel.append(h('option', { value: '*' }, 'Finish types (any item type)'));
    typeSel.addEventListener('change', () => { state.type = typeSel.value; load(); });
    document.querySelectorAll('[role=tab]').forEach(b => b.addEventListener('click', () => pickTab(b.dataset.tab)));
    $('prSync').addEventListener('click', sync);
    $('prHelp').addEventListener('click', () => post({ type: 'openHelp' }));
    post({ type: 'ready' });
    call('hello', {}).then(showStatus).catch(e => { $('prStatus').textContent = e.message; });
    pickTab('colours');
  }

  start();
})();
