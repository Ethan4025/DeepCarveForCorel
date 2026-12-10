/* DeepCarve Shape Builder: talking to the add-on (the "DeepCarve Shape Builder" docker, C#).
 * The contract is docs\ShapeBuilder_Bridge.md. Same message style as the DeepCarve Tools docker (ui/tools/core.js):
 *   const r = await SBHost.call('insert', {...});   // rejects with an Error whose .message is for the user (.stop = a plain note)
 *   SBHost.on('signin', payload => ...);           // {type:'event', panel:'sb', name, payload}
 *   SBHost.onSelection(() => ...);                  // the CorelDRAW selection changed
 *   SBHost.openSettings('shapes'); SBHost.help('shape-builder');
 *   SBHost.signIn();                                // the DeepCarve sign-in (the "locked" note: no active subscription)
 *   SBHost.note('Saved.'); SBHost.note('Not saved.', 'error'); SBHost.note(text, '', {label, onclick});   // or a list of {label, onclick}
 *   SBHost.dockMode('large' | 'small');              // open large while building, small after Put in CorelDRAW
 * Outside CorelDRAW (the page opened in a browser) every call rejects with a plain message and the builder still works.
 */
(function () {
  'use strict';
  const host = window.chrome && window.chrome.webview;
  const listeners = {};
  const selectionFns = [];
  let noteTimer = null;

  // the call and reply messages (ui/common/call-bridge.js), all to the panel "sb"
  const calls = DCCall.create({
    post: text => host.postMessage(text),
    offline: () => { if (host) return null; const e = new Error('This works inside CorelDRAW only.'); e.stop = true; return e; },
    noAnswer: 'The add-on did not answer.',
    // no active DeepCarve subscription: the top bar shows it, with Sign in
    onLocked: message => (listeners.locked || []).forEach(fn => { try { fn({ message }); } catch (x) { console.error(x); } })
  });

  function call(action, args) { return calls.call('sb', action, args); }

  function on(name, fn) { (listeners[name] = listeners[name] || []).push(fn); }
  function onSelection(fn) { selectionFns.push(fn); }

  function receive(text) {
    const m = DCCall.parse(text); if (!m) return;
    if (calls.reply(m)) return;
    if (m.type === 'event') {
      if (m.panel && m.panel !== 'sb') return;
      (listeners[m.name] || []).forEach(fn => { try { fn(m.payload || {}); } catch (e) { console.error(e); } });
    } else if (m.type === 'selection') {
      selectionFns.forEach(fn => { try { fn(); } catch (e) { console.error(e); } });
    }
  }

  function post(o) { if (host) { try { host.postMessage(JSON.stringify(o)); } catch (e) { /* the docker is closing */ } } }

  function openSettings(section) {
    if (!host) { note('Settings open in the DeepCarve Settings docker, inside CorelDRAW.'); return; }
    post({ type: 'openSettings', section: section || 'shapes' });
    note('Settings are open in the DeepCarve Settings docker.');
  }

  // the Sign in of the "locked" note: the DeepCarve Orders docker's own sign-in
  function signIn() { post({ type: 'signIn' }); }

  function help(article) {
    if (!host) { note('Help opens in the DeepCarve Tools docker, inside CorelDRAW.'); return; }
    post({ type: 'openHelp', article: article || 'shape-builder' });
  }

  // a short note at the bottom of the page: status shown as a word and a color (green Saved, red error).
  // action (optional): {label, onclick} adds one button to the note, such as Keep it open after Put in CorelDRAW; a list
  // of them adds several (owner, 2026-12-10: Open folder and Save somewhere else after a 3D file is saved; shown longer)
  function note(text, kind, action) {
    const n = document.getElementById('sbnote'); if (!n || !text) return;
    n.textContent = text; n.className = 'sbnote' + (kind ? ' ' + kind : ''); n.hidden = false;
    const acts = (Array.isArray(action) ? action : [action]).filter(a => a && a.label && typeof a.onclick === 'function');
    acts.forEach(a => {
      const b = document.createElement('button'); b.type = 'button'; b.className = 'link'; b.textContent = a.label;
      b.addEventListener('click', () => { n.hidden = true; a.onclick(); });
      n.append(' ', b);
    });
    clearTimeout(noteTimer);
    noteTimer = setTimeout(() => { n.hidden = true; }, Array.isArray(action) && acts.length ? 15000 : kind === 'error' ? 9000 : acts.length ? 8000 : 4500);
  }

  // open large while a stone is built, small between stones (docs/ShapeBuilder_Bridge.md 3.13). The add-on can only
  // resize the docker when it is floating; a docked docker keeps its size and only the page changes.
  function dockMode(mode) { post({ type: 'dockMode', mode: mode === 'small' ? 'small' : 'large' }); }

  if (host) host.addEventListener('message', e => receive(e.data));

  window.SBHost = { inHost: !!host, call, on, onSelection, openSettings, help, note, signIn, dockMode,
    ready() { post({ type: 'ready' }); } };
})();
