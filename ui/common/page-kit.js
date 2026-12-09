/* DeepCarve pages: small DOM helpers shared by the Orders docker (ui/app.js), the Settings docker (ui/settings.js),
 * the Tools docker (ui/tools/core.js) and the DeepCarve window (ui/window/bridge.js).
 *
 *   DCPage.el('div', 'cls', 'text')                       an element with a class and text (either may be null)
 *   DCPage.closest(node, '.row')                          the nearest element from node up that matches, or null
 *   DCPage.h('button', { class, onclick, disabled }, 'text', childEl, ...)   an element with attributes and children
 *                                                         (attrs.__svg or tag 'svg': made in the SVG namespace)
 *   DCPage.svg('<svg ...>...</svg>')                      an inline SVG from markup
 *   DCPage.lockedNote(text, onSignIn, buttonClass)        the "locked" note at the top of the page (no active DeepCarve
 *                                                         subscription) with Sign in and a close button; '' hides it
 */
(function () {
  'use strict';

  function el(tag, cls, text) {
    var n = document.createElement(tag);
    if (cls) n.className = cls;
    if (text != null) n.textContent = text;
    return n;
  }

  // the nearest element, from n up, that matches the CSS selector (null when none)
  function closest(n, sel) { while (n && n.nodeType === 1) { if (n.matches(sel)) return n; n = n.parentNode; } return null; }

  function h(tag, attrs, ...kids) {
    const svg = tag === 'svg' || (attrs && attrs.__svg);
    const e = svg ? document.createElementNS('http://www.w3.org/2000/svg', tag) : document.createElement(tag);
    for (const [k, v] of Object.entries(attrs || {})) {
      if (k === '__svg' || v == null || v === false) continue;
      if (k.startsWith('on') && typeof v === 'function') e.addEventListener(k.slice(2), v);
      else if (k === 'class') e.setAttribute('class', v);
      else if (k === 'style' && typeof v === 'object') Object.assign(e.style, v);
      else if (k === 'html') e.innerHTML = v;
      else if (!svg && k in e && k !== 'list' && typeof v !== 'string') e[k] = v;   // input.list can only be set as an attribute
      else e.setAttribute(k, v === true ? '' : v);
    }
    for (const kid of kids.flat()) if (kid != null && kid !== false) e.append(kid instanceof Node ? kid : String(kid));
    return e;
  }

  function svg(markup) {
    const t = document.createElement('template');
    t.innerHTML = markup.trim();
    return t.content.firstChild;
  }

  // One note, id dcLocked, fixed at the top. Sign in hides it and runs onSignIn (each page's own sign-in).
  function lockedNote(text, onSignIn, buttonClass) {
    var n = document.getElementById('dcLocked');
    if (!text) { if (n) n.style.display = 'none'; return; }
    if (!n) {
      n = document.createElement('div'); n.id = 'dcLocked'; n.setAttribute('role', 'status');
      n.style.cssText = 'position:fixed;left:0;right:0;top:0;z-index:9999;align-items:center;gap:8px;padding:8px 12px;' +
        'background:#fff;border-bottom:1px solid #e5e7eb;box-shadow:0 1px 3px rgba(0,0,0,.08);font-size:12px;line-height:1.4;color:#111827';
      var t = document.createElement('span'); t.style.flex = '1'; n.appendChild(t);
      var b = document.createElement('button'); b.type = 'button'; b.className = buttonClass || 'btn-sec small'; b.textContent = 'Sign in';
      b.addEventListener('click', function () { n.style.display = 'none'; if (onSignIn) onSignIn(); });
      n.appendChild(b);
      var x = document.createElement('button'); x.type = 'button'; x.className = 'link'; x.textContent = '×';
      x.setAttribute('aria-label', 'Close'); x.title = 'Close';
      x.addEventListener('click', function () { n.style.display = 'none'; });
      n.appendChild(x);
      document.body.appendChild(n);
    }
    n.firstChild.textContent = text; n.style.display = 'flex';
  }

  window.DCPage = { el, closest, h, svg, lockedNote };
})();
