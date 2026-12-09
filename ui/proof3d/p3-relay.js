/* DeepCarve 3D Proof: what the hidden Shape Builder engine may ask for (docs\Proof3D.md). Pure, so p3-selftest.js checks it
 * in node. The engine asks for these by itself when it starts; every call gets an answer so nothing waits for ever:
 *   hello                         answered here: signed out, not admin, not locked, no order, the shop's page settings
 *   store.list, granites, fills   passed to the add-on (Proof3DHost "sb"; it lets only these three through, read only)
 *   readSelection                 answered here: nothing selected
 *   facePages                     answered here: no face pages
 *   anything else                 refused here (insert, saving to the shared folder, prices, quotes, face pages ...)
 */
(function (root) {
  'use strict';
  const ONLY = 'The 3D Proof only shows the stone.';
  const ROUTES = { hello: 'hello', 'store.list': 'host', granites: 'host', fills: 'host', readSelection: 'selection', facePages: 'facePages' };

  function route(action) {
    return typeof action === 'string' && Object.prototype.hasOwnProperty.call(ROUTES, action) ? ROUTES[action] : 'refuse';
  }

  function local(kind, settings) {
    if (kind === 'hello') return { version: '', signedIn: false, admin: false, locked: false, order: null, settings: Object.assign({}, settings || {}) };
    if (kind === 'selection') return { stone: null, name: null, piece: null, types: null, legacy: null, parts: [] };
    if (kind === 'facePages') return { count: 0 };
    return null;
  }

  root.P3Relay = { route, local, ONLY };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.P3Relay;
})(typeof window !== 'undefined' ? window : globalThis);
