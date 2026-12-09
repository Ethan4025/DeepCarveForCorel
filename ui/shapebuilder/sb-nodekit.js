/* DeepCarve Shape Builder: the builder loaded in node, for sb-selftest.js and tools\export3d-sample.js (never on the page).
 * sb-data, sb-place, sb-flatten, sb-3d and sb-app are the real files; anything a browser or the add-on would give is a
 * do-nothing stand-in.
 *   const kit = require('./sb-nodekit.js');
 *   kit.loadBuilder()               -> SBCore, three.js stubbed out (round 17, owner 2026-12-08)
 *   kit.loadBuilder({ real: true, pictures }) -> SBCore with the real three.js (vendor/three.min.js) and the 3D view on: refresh() builds
 *                                      the stone's meshes in SBCore.T3.group as on screen (owner, 2026-12-09: Export 3D)
 */
'use strict';
const fs = require('fs'), path = require('path'), vm = require('vm');
const here = __dirname, ui = path.dirname(here);

function stub() {
  return new Proxy(function () {}, {
    get: (t, k) => k === Symbol.toPrimitive ? (() => '') : k === 'then' ? undefined : k === Symbol.iterator ? function* () {} : stub(),
    apply: () => stub(), construct: () => stub()
  });
}

function loadBuilder(opts) {
  const o = opts || {};
  const win = {
    console: o.console || { log() {}, info() {}, warn() {}, error() {} }, MutationObserver: function () { return stub(); }, ResizeObserver: function () { return stub(); },
    addEventListener() {}, matchMedia: () => stub(), getComputedStyle: () => stub(), setTimeout: () => 0, clearTimeout() {},
    requestAnimationFrame: f => { try { f(); } catch (e) { /* the page's own parts are stand-ins */ } },
    SBRules: { create: () => stub() }, SBHost: stub(), SBX: stub(), document: stub(), THREE: stub(), localStorage: stub(), navigator: stub()
  };
  let T = null;
  if (o.real) {
    T = require(path.join(here, 'vendor', 'three.min.js'));
    // no WebGL in node: init3D says the 3D view is not available, and the view is put together below instead
    win.THREE = Object.assign({}, T, { WebGLRenderer: function () { throw new Error('no WebGL in node'); } });
    // a picture that never loads (the granite tiles keep the builder's own look), or with { pictures: true } one that is in at
    // once (512 px; toolsexport3d-sample.js reads the file itself), so the faces carry their uv as on the page
    win.Image = o.pictures
      ? class { constructor() { this.complete = true; this.width = this.naturalWidth = 512; this.height = this.naturalHeight = 512; } }
      : class { constructor() { this.complete = false; this.width = 0; this.height = 0; } };
    // the add-on's part: no library pictures (each face keeps the builder's own look), no face designs
    const none = new Set(['libInfo', 'libFill', 'art3D', 'shadeHex']);
    win.SBX = new Proxy({}, { get: (t, k) => none.has(k) ? undefined : stub() });
    win.devicePixelRatio = 1;
  }
  win.window = win; win.globalThis = win;
  const ctx = vm.createContext(win);
  const run = f => vm.runInContext(fs.readFileSync(f, 'utf8'), ctx, { filename: path.basename(f) });
  if (o.real) run(path.join(ui, 'proof3d', 'p3-mesh.js'));
  for (const f of ['sb-data.js', 'sb-place.js', 'sb-flatten.js', 'sb-3d.js']) run(path.join(here, f));
  const real = win.SB; win.SB = new Proxy(real, { get: (t, k) => (k in t ? t[k] : stub()) });
  let app = fs.readFileSync(path.join(here, 'sb-app.js'), 'utf8');
  if (o.real) {
    if (app.indexOf("VIEW='front', FACE=") < 0) throw new Error("sb-app.js no longer declares VIEW='front', FACE=");
    app = app.replace("VIEW='front', FACE=", "VIEW='3d', FACE=");
  }
  vm.runInContext(app, ctx, { filename: 'sb-app.js' });
  const C = win.SBCore;
  if (o.real && C && C.T3) {
    const T3 = C.T3;
    T3.r = stub(); T3.scene = new T.Scene(); T3.cam = new T.PerspectiveCamera(32, 1, 1, 6000); T3.sun = new T.DirectionalLight(0xffffff, 0.6);
    T3.group = new T.Group(); T3.scene.add(T3.group); T3.tgt = new T.Vector3(); T3.ray = new T.Raycaster(); T3.ok = true;
  }
  return { C, win, THREE: T };
}

module.exports = { loadBuilder, stub };
