/* DeepCarve 3D Proof: talking to the add-on (the "3D Proof" docker, Proof3D\Proof3DDocker.cs; docs\Proof3D.md).
 *   const r = await P3Host.call('readStone');   // rejects with an Error whose .message is for the user (.stop = a plain no)
 *   P3Host.on('load', fn);                        // {type:'event', panel:'p3', name, payload}
 *   P3Host.ready(); P3Host.help(); P3Host.signIn();
 * Outside CorelDRAW every call rejects with a plain message.
 */
(function () {
  'use strict';
  const host = window.chrome && window.chrome.webview;
  const listeners = {};

  const calls = DCCall.create({
    post: text => host.postMessage(text),
    offline: () => { if (host) return null; const e = new Error('The 3D Proof works inside CorelDRAW only.'); e.stop = true; return e; },
    noAnswer: 'The add-on did not answer.',
    onLocked: message => (listeners.locked || []).forEach(fn => { try { fn({ message }); } catch (x) { console.error(x); } })
  });

  function call(action, args) { return calls.call('p3', action, args); }
  function on(name, fn) { (listeners[name] = listeners[name] || []).push(fn); }

  function receive(text) {
    const m = DCCall.parse(text); if (!m) return;
    if (calls.reply(m)) return;
    if (m.type === 'event' && (!m.panel || m.panel === 'p3'))
      (listeners[m.name] || []).forEach(fn => { try { fn(m.payload || {}); } catch (e) { console.error(e); } });
  }

  function post(o) { if (host) { try { host.postMessage(JSON.stringify(o)); } catch (e) { /* the docker is closing */ } } }

  if (host) host.addEventListener('message', e => receive(e.data));

  window.P3Host = {
    inHost: !!host, call, on,
    ready() { post({ type: 'ready' }); },
    help() { post({ type: 'openHelp' }); },
    signIn() { post({ type: 'signIn' }); }
  };
})();
