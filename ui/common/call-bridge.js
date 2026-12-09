/* DeepCarve pages: the "call" and "reply" messages to the C# host, shared by the Tools docker (ui/tools/core.js),
 * the Shape Builder docker (ui/shapebuilder/sb-host.js) and the DeepCarve window (ui/window/bridge.js).
 *
 *   const calls = DCCall.create({
 *     post(text) { host.postMessage(text); },              // sends one message (may throw: see noAnswer)
 *     offline() { return host ? null : new Error('...'); },  // an Error when there is no host to ask
 *     noAnswer: 'The add-on did not answer.',              // optional: the message when post throws (else its own error)
 *     onLocked(message) { ... }                            // optional: a reply said locked (no active DeepCarve subscription)
 *   });
 *   calls.call(panel, action, args)   -> Promise: resolves with reply.result, rejects with an Error whose .message is for
 *                                        the user (.stop = a plain "no", .stale = the selection changed, .locked)
 *   calls.reply(m)                    -> true when m was a reply (settled here), false for any other message
 *   DCCall.parse(data)                -> the host message as an object (JSON text or an object), or null
 *
 * Page to host: {type:"call", id, panel, action, args}. Host to page: {type:"reply", id, ok, result | error, stop, stale, locked}.
 */
(function () {
  'use strict';

  function parse(data) {
    let m = data;
    if (typeof m === 'string') { try { m = JSON.parse(m); } catch (e) { return null; } }
    return m && typeof m === 'object' ? m : null;
  }

  function create(opts) {
    const waiting = new Map();
    let seq = 0;

    function call(panel, action, args) {
      return new Promise((resolve, reject) => {
        const off = opts.offline ? opts.offline() : null;
        if (off) { reject(off); return; }
        const id = 'c' + (++seq);
        waiting.set(id, { resolve, reject });
        try { opts.post(JSON.stringify({ type: 'call', id, panel, action, args: args || {} })); }
        catch (err) { waiting.delete(id); reject(opts.noAnswer ? new Error(opts.noAnswer) : err); }
      });
    }

    function reply(m) {
      if (!m || m.type !== 'reply') return false;
      const w = waiting.get(m.id); if (!w) return true;
      waiting.delete(m.id);
      if (m.ok) { w.resolve(m.result); return true; }
      const e = new Error(m.error || 'This did not work.');
      e.stop = !!m.stop; e.stale = !!m.stale; e.locked = !!m.locked;
      if (m.locked && opts.onLocked) { try { opts.onLocked(m.error || ''); } catch (x) { console.error(x); } }
      w.reject(e);
      return true;
    }

    return { call, reply };
  }

  window.DCCall = { create, parse };
})();
