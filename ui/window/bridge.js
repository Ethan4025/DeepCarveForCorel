/* DeepCarve window: talking to C# (Docker/WindowBridge.cs), and small DOM helpers.
 *
 * Page to host (chrome.webview.postMessage, JSON text):
 *   {type:"ready"}                                   once, when the page has started
 *   {type:"tab", kind, tab}                          the tab now open (slow checks run only for it)
 *   {type:"call", id, panel, action, args}           panel "win" | "fills" | "panels"; answered by a "reply"
 *   {type:"signIn"}                                  the Sign in button of the "Locked" note
 * Host to page: start, view, patch, reply, busy, subscription, listsChanged, fonts (see window.js).
 *
 * WIN.call(panel, action, args) returns a Promise: resolves with reply.result, rejects with an Error whose .message is
 * for the user (.stop = a plain "no" not an error, .stale = the selection changed, .locked = no subscription).
 * In a plain browser (no chrome.webview) or with ?preview in the address, mock.js plays the host.
 */
(function () {
  'use strict';
  const params = new URLSearchParams(location.search);
  const realHost = window.chrome && window.chrome.webview;
  const preview = !realHost || params.has('preview');
  let host = null;            // { postMessage(text), addEventListener('message', fn) }
  const handlers = {};        // message type -> [fn]

  function attach(hst) {
    host = hst;
    host.addEventListener('message', e => receive(e.data));
  }

  function send(msg) {
    if (!host) return;
    try { host.postMessage(JSON.stringify(msg)); } catch (e) { console.error(e); }
  }

  // the call and reply messages (ui/common/call-bridge.js); a locked reply also fires "subscription"
  const calls = DCCall.create({
    post: text => { try { host.postMessage(text); } catch (e) { console.error(e); } },
    offline: () => host ? null : new Error('The DeepCarve window works inside CorelDRAW only.'),
    onLocked: message => fire({ type: 'subscription', locked: true, message })
  });
  const call = calls.call;

  function on(type, fn) { (handlers[type] = handlers[type] || []).push(fn); }

  function receive(data) {
    const m = DCCall.parse(data); if (!m) return;
    if (calls.reply(m)) return;
    fire(m);
  }

  function fire(m) {
    (handlers[m.type] || []).forEach(fn => { try { fn(m); } catch (e) { console.error(e); } });
  }

  // h('button', { class: 'btn', onclick: fn, disabled: true }, 'text', childEl, ...) and svg(markup), an inline SVG
  // from markup (icons and pictures defined as strings): ui/common/page-kit.js
  const h = DCPage.h, svg = DCPage.svg;

  window.WIN = Object.assign(window.WIN || {}, {
    preview, params, send, call, on, fire, h, svg,
    attach,
    get hasHost() { return !!host; }
  });

  if (realHost && !params.has('preview')) attach(realHost);
  // otherwise mock.js calls WIN.attach(fakeHost) when it loads
})();
