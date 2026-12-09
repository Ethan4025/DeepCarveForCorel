// Builds docs/toolbar-preview.html: a page that shows the planned DeepCarve Quick row at real size
// (owner, 2026-12-09). It reads ui/icons/toolbar/toolbar-plan.json and the .svg drawings and puts them all
// into one page, so the page opens on its own with no other files. Plan only: the live workspace is not changed.
//
//   node tools/make-toolbar-preview.js
'use strict';
const fs = require('fs');
const path = require('path');

const root = path.join(__dirname, '..');
const iconDir = path.join(root, 'ui', 'icons', 'toolbar');
const plan = JSON.parse(fs.readFileSync(path.join(iconDir, 'toolbar-plan.json'), 'utf8'));

const esc = s => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');

// the drawing without its comment, sized by the page
function svgFor(id) {
  return fs.readFileSync(path.join(iconDir, id + '.svg'), 'utf8')
    .replace(/<!--[\s\S]*?-->\s*/g, '')
    .replace(/\swidth="24" height="24"/, '')
    .replace(/\n\s*/g, ' ')
    .trim();
}

const typeWords = {
  plain: 'Plain: one click runs one command.',
  toggle: 'Toggle: stays pressed while it is on.',
  split: 'Split: the face runs the default; the small corner triangle (or a right-click) opens a short menu.',
  flyout: 'Flyout: any click opens a strip of choices (there is no single default).'
};

let count = 0;
const counts = { plain: 0, toggle: 0, split: 0, flyout: 0 };
const groupsHtml = plan.groups.map(g => {
  const buttons = g.buttons.map(b => {
    count++; counts[b.type]++;
    const menu = (b.menu || []).map(m => `<li>${esc(m)}</li>`).join('');
    // "state": "document" toggles change the drawing itself, so in CorelDRAW their pressed look is read from the open
    // drawing (after Undo, opening a file or switching drawings), never remembered by the button (owner, 2026-12-09)
    const tip = `${b.label}: ${b.tip}` + (b.native ? ' (works before the add-on loads)' : '') +
      (b.state === 'document' ? ' (pressed or not follows the open drawing)' : '');
    return `<div class="btn ${b.type}" tabindex="0" data-id="${esc(b.id)}" data-tip="${esc(tip)}" data-type="${b.type}" aria-label="${esc(b.label)}">` +
      `${svgFor(b.id)}` +
      (b.type === 'split' || b.type === 'flyout' ? '<i class="tri"></i>' : '') +
      (menu ? `<ul class="menu">${menu}</ul>` : '') + '</div>';
  }).join('');
  return `<div class="group" style="--accent:${g.accent}"><div class="buttons">${buttons}</div>` +
    `<div class="glabel">${esc(g.name)}</div></div>`;
}).join('<div class="sep"></div>');

const width = count * 34 + (plan.groups.length - 1) * 9 + 10;

const listHtml = plan.groups.map(g => `<h3 style="color:${g.accent}">${esc(g.name)}</h3><table>` +
  g.buttons.map(b => `<tr><td class="big">${svgFor(b.id)}</td><td><b>${esc(b.label)}</b><br><span class="muted">${esc(b.tip)}</span></td>` +
    `<td>${esc(b.type)}${b.native ? ' (native)' : ''}</td><td class="muted">${esc((b.menu || []).join(', '))}</td></tr>`).join('') +
  '</table>').join('');

const html = `<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<title>DeepCarve Quick row - preview</title>
<!-- Made by tools/make-toolbar-preview.js from ui/icons/toolbar (owner, 2026-12-09). Do not edit by hand. -->
<style>
  body { font: 13px "Segoe UI", Arial, sans-serif; color: #1f2733; background: #f3f4f6; margin: 24px; }
  h1 { font-size: 20px; color: ${plan.navy}; margin: 0 0 4px; }
  h2 { font-size: 15px; color: ${plan.navy}; margin: 28px 0 8px; }
  h3 { font-size: 13px; margin: 16px 0 4px; }
  .muted { color: #667085; }
  .note { max-width: 900px; }
  .corel { background: #e9eaee; border: 1px solid #c9ccd3; padding: 3px 5px 0; display: inline-block; white-space: nowrap; }
  .oldrow { height: 30px; display: flex; align-items: center; gap: 8px; color: #667085; font-size: 12px; border-bottom: 1px solid #c9ccd3; padding: 0 4px; }
  .row { display: flex; align-items: flex-start; padding: 3px 5px 2px; }
  .group { display: flex; flex-direction: column; align-items: center; }
  .buttons { display: flex; gap: 2px; }
  .glabel { font-size: 10px; color: var(--accent); margin-top: 1px; letter-spacing: .02em; }
  .sep { width: 1px; background: #c3c6cd; height: 30px; margin: 1px 4px 0; }
  .btn { width: 32px; height: 32px; box-sizing: border-box; border: 1px solid transparent; border-radius: 3px; position: relative;
         display: flex; align-items: center; justify-content: center; cursor: default; outline: none; }
  .btn svg { width: 24px; height: 24px; }
  .btn:hover, .btn:focus { background: #fff; border-color: #b7c3d9; }
  .btn.toggle.on { background: rgba(23, 60, 121, .24); border-color: ${plan.navy}; }
  .tri { position: absolute; right: 1px; bottom: 1px; width: 0; height: 0; border-left: 5px solid transparent; }
  .split .tri { border-bottom: 5px solid #8a93a3; }
  .flyout .tri { border-bottom: 5px solid ${plan.navy}; }
  .menu { display: none; position: absolute; top: 33px; left: -1px; z-index: 5; list-style: none; margin: 0; padding: 4px 0;
          background: #fff; border: 1px solid #b7c3d9; box-shadow: 0 3px 10px rgba(0,0,0,.15); white-space: nowrap; min-width: 150px; }
  .menu li { padding: 4px 12px; }
  .menu li:hover { background: #e8eef9; }
  .btn.open .menu { display: block; }
  #tip { position: fixed; display: none; background: #fffbe6; border: 1px solid #c9b458; padding: 3px 7px; font-size: 12px; z-index: 10; max-width: 320px; pointer-events: none; }
  table { border-collapse: collapse; background: #fff; width: 100%; max-width: 1100px; }
  td { border-bottom: 1px solid #eceef2; padding: 6px 8px; vertical-align: middle; }
  td.big svg { width: 48px; height: 48px; display: block; }
  .sizes { display: flex; gap: 14px; flex-wrap: wrap; background: #fff; padding: 10px; max-width: 1100px; }
  .sizes div { text-align: center; font-size: 10px; color: #667085; }
  .legend li { margin: 3px 0; }
  .dark { background: #2b2e35; }
</style>
</head>
<body>
<h1>DeepCarve Quick: the planned row of square buttons</h1>
<p class="note muted">A plan for the owner to approve (2026-12-09). Nothing here is in CorelDRAW yet. The row is shown at real size:
${count} square buttons of 32 px, about ${width} px wide in all. Hover a button to see its tooltip. Click a toggle to press it.
Click the small corner triangle (or right-click) on a split button, or anywhere on a flyout, to see its menu.
The small coloured group names under the buttons are only for this page; in CorelDRAW the groups are told apart by the thin lines between them and the tooltips.</p>

<div class="corel">
  <div class="oldrow">Today's DeepCarve row stays here (logo, drop-downs, Help, Settings, My buttons)</div>
  <div class="row">${groupsHtml}</div>
</div>

<h2>Button types</h2>
<ul class="legend">
  <li>${esc(typeWords.plain)} (${counts.plain} buttons)</li>
  <li>${esc(typeWords.toggle)} (${counts.toggle} buttons)</li>
  <li>${esc(typeWords.split)} Grey corner triangle. (${counts.split} buttons)</li>
  <li>${esc(typeWords.flyout)} Navy corner triangle. (${counts.flyout} buttons)</li>
</ul>

<h2>The icons at 16, 24, 32 and 48 px</h2>
<p class="note muted">Top: the set for CorelDRAW's light theme (navy lines). Bottom: the set for the dark theme (pale blue lines, in png-dark and ico-dark). The group colours are the same in both.</p>
<div class="sizes" id="sizes"></div>
<div class="sizes dark" id="sizesDark" style="margin-top:6px"></div>

<h2>Every button</h2>
${listHtml}

<div id="tip"></div>
<script>
(function () {
  var tip = document.getElementById('tip');
  var buttons = document.querySelectorAll('.btn');
  function closeAll(except) {
    buttons.forEach(function (b) { if (b !== except) b.classList.remove('open'); });
  }
  buttons.forEach(function (b) {
    b.addEventListener('mouseenter', function () { tip.textContent = b.getAttribute('data-tip'); tip.style.display = 'block'; });
    b.addEventListener('mousemove', function (e) { tip.style.left = (e.clientX + 12) + 'px'; tip.style.top = (e.clientY + 18) + 'px'; });
    b.addEventListener('mouseleave', function () { tip.style.display = 'none'; });
    b.addEventListener('click', function (e) {
      var type = b.getAttribute('data-type');
      var r = b.getBoundingClientRect();
      var onCorner = e.clientX > r.right - 10 && e.clientY > r.bottom - 10;
      if (type === 'toggle') b.classList.toggle('on');
      else if (type === 'flyout' || (type === 'split' && onCorner)) { closeAll(b); b.classList.toggle('open'); e.stopPropagation(); }
      else closeAll(null);
    });
    b.addEventListener('contextmenu', function (e) {
      if (b.querySelector('.menu')) { e.preventDefault(); closeAll(b); b.classList.add('open'); e.stopPropagation(); }
    });
  });
  document.addEventListener('click', function () { closeAll(null); });

  // the same drawings at each size, on light and on dark
  [['sizes', false], ['sizesDark', true]].forEach(function (pair) {
    var box = document.getElementById(pair[0]);
    buttons.forEach(function (b) {
      var cell = document.createElement('div');
      [16, 24, 32, 48].forEach(function (s) {
        var svg = b.querySelector('svg').cloneNode(true);
        // the dark row shows the light-line set (png-dark, ico-dark): navy lines become pale blue
        if (pair[1]) svg.innerHTML = svg.innerHTML.split('${plan.navy}').join('${plan.navyDark}');
        svg.setAttribute('width', s); svg.setAttribute('height', s);
        svg.style.display = 'block'; svg.style.margin = '0 auto 4px';
        cell.appendChild(svg);
      });
      var label = document.createElement('span');
      label.textContent = b.getAttribute('aria-label');
      if (pair[1]) label.style.color = '#c9ccd3';
      cell.appendChild(label);
      box.appendChild(cell);
    });
  });
})();
</script>
</body>
</html>
`;

fs.writeFileSync(path.join(root, 'docs', 'toolbar-preview.html'), html);
console.log(`wrote docs/toolbar-preview.html: ${count} buttons, about ${width} px wide`, counts);
