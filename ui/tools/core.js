/* DeepCarve Tools docker: the shell shared by every panel (ui/tools/<name>.js).
 *
 * A panel script registers itself:
 *   DCT.panel('fills', { mount(el) { ...build the panel into el... }, shown(arg) { ...each time its tab opens... } });
 * and talks to its C# panel (Tools/<Group>/<Name>Panel.cs, IToolPanel.Handle):
 *   const result = await DCT.call('fills', 'list', { search: 'blue' });   // rejects with an Error whose .message is for the user
 * News from C# (ToolsDocker.Push(panel, name, payload)):
 *   DCT.on('fills', 'changed', payload => ...);
 * The selection changed in CorelDRAW:  DCT.onSelection(() => ...)
 * A short note at the bottom:          DCT.note('Granite applied to 4 shapes.')  /  DCT.note(text, 'error')
 * Building elements:                   DCT.h('div', { class: 'tsec', onclick: fn }, 'text', childEl, ...)
 * A section with a title and a (?):    DCT.sec('Spacing', { tip: 'Short explanation', article: 'panels' }, ...children)
 * A (?) help icon:                     DCT.tip('Short explanation shown on hover', 'article-id')  (click opens the Help tab)
 * Open the settings:                   DCT.openSettings('granite')   (in the DeepCarve Settings docker; no section = the tab showing)
 * Open a Help article:                 DCT.help('granite')
 * A button that runs a tool by id:     DCT.toolButton('panels.fit', 'Hover text')   (caption from ToolCatalog)
 *
 * Tab ids: fills (Granite), finishes (Finishes & colors: the finish picker and paint colors, same C# panel as fills), panels, lettering, plot, help ("shapes" opens the Shape Builder docker; the Shapes tab is retired). "help/<article>" opens one article.
 */
(function () {
  'use strict';
  const host = window.chrome && window.chrome.webview;
  const panels = {};
  const listeners = {};
  const selectionFns = [];
  let current = null, noteTimer = null;

  // names other code uses for a tab -> our tab id
  const ALIASES = { granite: 'fills', fill: 'fills', finish: 'finishes', colors: 'finishes', colours: 'finishes', paint: 'finishes', paints: 'finishes', letters: 'lettering', text: 'lettering', shape: 'shapes', panel: 'panels', kb: 'help' };

  // the call and reply messages (ui/common/call-bridge.js); a locked reply shows the note with Sign in
  const calls = DCCall.create({
    post: text => host.postMessage(text),
    offline: () => host ? null : new Error('DeepCarve Tools works inside CorelDRAW only.'),
    onLocked: message => locked(message)
  });
  const call = calls.call;

  function on(panel, name, fn) { (listeners[panel + '.' + name] = listeners[panel + '.' + name] || []).push(fn); }
  function onSelection(fn) { selectionFns.push(fn); }

  function receive(text) {
    const m = DCCall.parse(text); if (!m) return;
    if (calls.reply(m)) return;
    if (m.type === 'subscription') {
      locked(m.locked ? m.message : '');
    } else if (m.type === 'event') {
      (listeners[m.panel + '.' + m.name] || []).forEach(fn => { try { fn(m.payload); } catch (e) { console.error(e); } });
    } else if (m.type === 'show') {
      show(m.panel);
    } else if (m.type === 'selection') {
      selectionFns.forEach(fn => { try { fn(); } catch (e) { console.error(e); } });
    } else if (m.type === 'captions') {
      captions = m.captions || {};
      document.querySelectorAll('button[data-tool]').forEach(b => { b.textContent = caption(b.dataset.tool); });
    }
  }

  // Tool captions from ToolCatalog, so a tool button says what the toolbar says (ToolsDocker sends them after "ready";
  // a button made before they came gets its caption then).
  let captions = {};
  function caption(id) { return String(captions[id] || id); }

  // toolButton('panels.fit', 'What it does') runs a DeepCarve tool by id
  function toolButton(id, title) {
    const b = h('button', { class: 'btn-sec', type: 'button', title, 'data-tool': id, onclick: () => act(b, 'settings', 'run', { id }) }, caption(id));
    return b;
  }

  // The DeepCarve tools are locked (no active DeepCarve subscription): one note at the top with Sign in (the DeepCarve
  // docker's sign-in). Help keeps working. '' hides it.
  function locked(text) {
    DCPage.lockedNote(text, () => { if (host) host.postMessage(JSON.stringify({ type: 'signIn' })); }, 'btn-sec');
  }

  function panel(name, def) { panels[name] = Object.assign({ mounted: false }, def); }

  // show('plot'), show('granite'), show('help/proofs'), show('settings')
  function show(name) {
    let id = String(name || 'fills'), arg;
    const slash = id.indexOf('/');
    if (slash > 0) { arg = id.slice(slash + 1); id = id.slice(0, slash); }
    id = ALIASES[id.toLowerCase()] || id.toLowerCase();
    if (id === 'settings') { openSettings(arg || null); return; }
    // the Shapes tab is retired: the Shape Builder has its own docker
    if (id === 'shapes') { if (host) host.postMessage(JSON.stringify({ type: 'openShapeBuilder' })); return; }
    if (!document.getElementById('tp-' + id)) return;
    current = id;
    document.querySelectorAll('#tool-tabs button').forEach(b => b.setAttribute('aria-selected', String(b.dataset.panel === id)));
    const tabBtn = document.querySelector('#tool-tabs button[data-panel="' + id + '"]');
    if (tabBtn && tabBtn.scrollIntoView) tabBtn.scrollIntoView({ block: 'nearest', inline: 'nearest' });   // a narrow docker scrolls the tab row
    document.querySelectorAll('.tpanel').forEach(s => { s.hidden = s.dataset.panel !== id; });
    document.querySelector('.tools-main').scrollTop = 0;
    const p = panels[id], el = document.getElementById('tp-' + id);
    if (!p) { if (!el.childElementCount) el.append(h('div', { class: 'tempty' }, 'This panel is not built yet.')); return; }
    if (!p.mounted) { p.mounted = true; try { p.mount && p.mount(el); } catch (e) { console.error(e); el.append(h('div', { class: 'tempty' }, 'This panel could not start: ' + e.message)); } }
    try { p.shown && p.shown(arg); } catch (e) { console.error(e); }
  }

  function note(text, kind) {
    const n = document.getElementById('tnote');
    n.textContent = text; n.className = 'tnote' + (kind ? ' ' + kind : ''); n.hidden = false;
    clearTimeout(noteTimer);
    noteTimer = setTimeout(() => { n.hidden = true; }, kind === 'error' ? 9000 : 4500);
  }

  // h('button', { class: 'btn-sec', onclick: fn, disabled: true }, 'Apply')   (ui/common/page-kit.js)
  const h = DCPage.h;

  // a small (?) icon: the text shows on hover; a click opens the Help article (if one is named)
  function tip(text, article) {
    return h('button', {
      type: 'button', class: 'thelp-q', title: text + (article ? '\n\nClick for more in Help.' : ''), 'aria-label': 'Help: ' + text,
      onclick: e => { e.preventDefault(); e.stopPropagation(); if (article) help(article); else note(text); }
    }, '?');
  }

  // a section: sec('Title', { tip, article, right }, ...children)
  function sec(title, opts, ...kids) {
    const o = opts || {};
    const head = title == null ? null : h('div', { class: 'tsec-title' }, h('span', {}, title),
      o.tip ? tip(o.tip, o.article) : null, h('span', { class: 'spacer' }), o.right || null);
    return h('div', { class: 'tsec' + (o.class ? ' ' + o.class : '') }, head, ...kids);
  }

  // a labelled row whose label has a (?) icon: label(text, tipText, article)
  function label(text, tipText, article, forEl) {
    return h('label', { class: 'tlabel-q', for: forEl || null }, h('span', {}, text), tipText ? tip(tipText, article) : null);
  }

  // the Settings section of each tab (the DeepCarve Settings docker opens the matching section)
  const SETTINGS_FOR = { fills: 'granite', finishes: 'finishes', panels: 'panels', lettering: 'lettering', shapes: 'shapes', plot: 'plot' };

  // openSettings('granite') opens that section; openSettings() the section of the tab showing (Help: the top)
  function openSettings(section) {
    if (typeof section !== 'string' || !section) section = SETTINGS_FOR[current] || null;
    if (!host) { note('Settings open in the DeepCarve Settings docker, inside CorelDRAW.'); return; }
    host.postMessage(JSON.stringify(section ? { type: 'openSettings', section } : { type: 'openSettings' }));
    note('Settings are open in the DeepCarve Settings docker.');
  }

  function help(article) { show(article ? 'help/' + article : 'help'); }

  // run a C# action from a button: disables it while running, shows the error as a note
  async function act(button, panel, action, args, done) {
    if (button) button.disabled = true;
    try { const r = await call(panel, action, args); if (done) done(r); return r; }
    catch (e) { note(e.message, e.stop ? '' : 'error'); return undefined; }
    finally { if (button) button.disabled = false; }
  }

  function start() {
    document.querySelectorAll('#tool-tabs button').forEach(b => b.addEventListener('click', () => show(b.dataset.panel)));
    const cog = document.getElementById('tools-settings');
    if (cog) cog.addEventListener('click', () => openSettings());
    const q = document.getElementById('tools-help');
    if (q) q.addEventListener('click', () => help(current && current !== 'help' ? HELP_FOR[current] : null));
    if (host) host.addEventListener('message', e => receive(e.data));
    const first = (location.hash || '').replace(/^#/, '');
    show(first || 'fills');
    if (host) host.postMessage(JSON.stringify({ type: 'ready' }));
  }

  // the (?) in the header opens the article of the tab you are on
  const HELP_FOR = { fills: 'granite', finishes: 'paints-finishes', panels: 'panels', lettering: 'lettering', shapes: 'shapes', plot: 'plot-tools' };

  window.DCT = { call, on, onSelection, panel, show, note, h, tip, sec, label, act, start, openSettings, help, caption, toolButton, get current() { return current; } };
})();
