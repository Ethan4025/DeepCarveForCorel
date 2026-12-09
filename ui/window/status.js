/* DeepCarve window: status words. A status is always a word AND a color, never a color alone.
 * The host sends {word, cls}; a word the page shows by itself ("Locked", "On") takes its color from the host's table,
 * start.lists.statusWords {word: cls} (WindowStatus.Words, the only copy). A word not in it is gray.
 *   ok   = green          warn = orange-yellow          bad = red          off = gray
 * An order's own status (Order tab, WindowStatus.Order) also uses the order list's colors:
 *   blue = Design uploaded          navy = Confirmed          teal = Production, Ready to Ship, Ready to Deliver
 */
(function () {
  'use strict';
  const { h } = WIN;
  const CLASSES = ['ok', 'warn', 'bad', 'off', 'blue', 'navy', 'teal'];

  function clsOf(word) {
    const w = String(word || '').trim().toLowerCase();
    const fromHost = (WIN.lists && WIN.lists().statusWords) || {};
    for (const [k, c] of Object.entries(fromHost)) if (k.toLowerCase() === w && CLASSES.includes(c)) return c;
    return 'off';
  }

  // st('Fits') or st({word:'Crowded', cls:'warn'}) or st(null) = gray "Checking…"
  function st(s, title) {
    if (s == null) s = { word: 'Checking…', cls: 'off' };
    if (typeof s === 'string') s = { word: s };
    const cls = CLASSES.includes(s.cls) ? s.cls : clsOf(s.word);
    return h('span', { class: 'status ' + cls, title: title || s.title || null }, s.word);
  }

  WIN.status = { st, clsOf };
})();
