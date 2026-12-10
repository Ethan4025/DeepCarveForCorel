/* DeepCarve 3D Proof: the hook in the hidden Shape Builder frame (docs\Proof3D.md).
 * The 3D Proof docker adds this script to its own browser only (AddScriptToExecuteOnDocumentCreated), so it runs before
 * any other script of every document there. It does something only in the Shape Builder page loaded inside proof3d.html
 * (or in the written copy of it, when the page had to write the frame itself: it then loads this file first); anywhere
 * else it returns at once. The Shape Builder files are not changed. It gives the frame:
 *   - window.chrome.webview: a stand-in for the add-on. Every message goes to the 3D Proof page (top.P3Engine.fromFrame),
 *     which answers it or passes the few allowed calls on (p3-relay.js); replies come back through __p3.deliver.
 *   - window.SB with make3D and make3DCuts kept as accessors: the factories sb-3d.js sets are wrapped, so the page can
 *     reach the 3D group (T3), the view switch (LIVE.VIEW) and the time of the last build (__p3.builtAt).
 */
(function () {
  'use strict';
  var mine = false;
  try {
    var top = window.top;
    var ourTop = window !== top && top.location.origin === 'https://deepcarve.local' && top.location.pathname === '/proof3d.html';
    var real = location.origin === 'https://deepcarve.local' && location.pathname === '/shapebuilder.html';
    // the written copy: only when loaded as a file by that copy, never as the injected script. document.open() gives the
    // frame the 3D Proof page's own address, so the copy is known by the mark p3-engine.js puts on the frame's window
    // before it writes (the window is kept by document.open) and by being the engine frame of proof3d.html
    var cs = document.currentScript, fe = null;
    try { fe = window.frameElement; } catch (e) { fe = null; }
    var written = window.__p3Written === true && location.origin === 'https://deepcarve.local' && location.pathname === '/proof3d.html'
      && !!(fe && fe.classList && fe.classList.contains('p3engine'))
      && !!(cs && cs.src && /\/proof3d\/p3-hook\.js$/.test(cs.src));
    mine = ourTop && (real || written);
  } catch (e) { mine = false; }
  if (!mine || (window.__p3 && window.__p3.hooked)) return;

  var P3 = window.__p3 = { hooked: true, shim: false, builtAt: 0, builds: 0, listeners: [], LIVE: null, T3: null, refresh: null, hookError: null };

  var webview = {
    postMessage: function (text) {
      try { window.top.P3Engine.fromFrame(typeof text === 'string' ? text : JSON.stringify(text)); } catch (e) { /* the page is closing */ }
    },
    addEventListener: function (type, fn) { if (type === 'message' && typeof fn === 'function') P3.listeners.push(fn); },
    removeEventListener: function (type, fn) { P3.listeners = P3.listeners.filter(function (f) { return f !== fn; }); }
  };
  P3.deliver = function (text) {
    P3.listeners.slice().forEach(function (fn) { try { fn({ data: text }); } catch (e) { console.error(e); } });
  };
  try { Object.defineProperty(window, 'chrome', { value: { webview: webview }, configurable: true, writable: true, enumerable: true }); }
  catch (e) { try { window.chrome = { webview: webview }; } catch (x) { /* checked below */ } }
  try { P3.shim = !!(window.chrome && window.chrome.webview === webview); } catch (e) { P3.shim = false; }

  var kept = {};
  var SB = {};
  function wrap(name, after) {
    Object.defineProperty(SB, name, {
      configurable: true, enumerable: true,
      get: function () { return kept[name]; },
      set: function (fn) {
        if (typeof fn !== 'function') { kept[name] = fn; return; }
        kept[name] = function (args) {
          var ret = fn.apply(this, arguments);
          try { after(args, ret); } catch (e) { P3.hookError = String((e && e.message) || e); }
          return ret;
        };
      }
    });
  }
  function stamp() { P3.builtAt = performance.now(); P3.builds++; }
  wrap('make3D', function (args, ret) {
    P3.LIVE = args && args.LIVE; P3.refresh = args && args.refresh; P3.T3 = ret && ret.T3;
    if (ret && typeof ret.rebuild3D === 'function') {
      var rebuild = ret.rebuild3D;
      ret.rebuild3D = function () { var r = rebuild.apply(this, arguments); stamp(); return r; };
    }
  });
  wrap('make3DCuts', function (args, ret) {
    if (ret && typeof ret.marks3D === 'function') {
      var marks = ret.marks3D;
      ret.marks3D = function () { var r = marks.apply(this, arguments); stamp(); return r; };
    }
  });
  window.SB = SB;

  // granite library pictures still loading (/fills/ addresses set on an image in this frame), so the page waits for them
  // before it copies a stone (p3-engine.js settle). Only counted; the address and the image are left as they are.
  P3.pics = 0;
  P3.pending = 0;   // branch opencascade: exact solids still being built for the stone (sb-3d.js occHold), so not settled yet
  try {
    var srcDesc = Object.getOwnPropertyDescriptor(HTMLImageElement.prototype, 'src');
    if (srcDesc && srcDesc.set && srcDesc.get) {
      Object.defineProperty(HTMLImageElement.prototype, 'src', {
        configurable: true, enumerable: srcDesc.enumerable, get: srcDesc.get,
        set: function (v) {
          try {
            if (!this.__p3wait && /\/fills\//.test(String(v))) {
              var img = this, done = function () {
                if (!img.__p3wait) return;
                img.__p3wait = false; P3.pics = Math.max(0, P3.pics - 1);
                img.removeEventListener('load', done); img.removeEventListener('error', done);
              };
              img.__p3wait = true; P3.pics++;
              img.addEventListener('load', done); img.addEventListener('error', done);
            }
          } catch (e) { /* only counted */ }
          return srcDesc.set.call(this, v);
        }
      });
    }
  } catch (e) { P3.hookError = 'pictures not counted: ' + String((e && e.message) || e); }
})();
