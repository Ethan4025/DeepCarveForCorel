/* DeepCarve window: the ? help texts (all in one place) and the popover.
 * A ? sits only beside: Granite color, Engraving type, Panel spacing, Space between points, Lettering role,
 * Letter count, Proportions, Margin, Size and position (panel), the finish lock, and Include holes.
 * Contour and the node pictures use tooltips instead. Esc or a click outside closes the popover.
 */
(function () {
  'use strict';
  const { h } = WIN;

  const TEXT = {
    granite1: 'Click a granite to put it on the selected piece at once. There is no Apply button.',
    graniteN: n => '<b>' + n + ' pieces selected:</b> click a granite to put it on all of them at once, in one Undo.',
    cut: 'Picking a type puts it on the selected lettering at once. <b>Round raised</b> and <b>Square raised</b> letters stand up from the stone, so they show the granite of the stone instead of a cut color.',
    panelSpacing: 'The box beside each button is its gap. <b>Horizontal</b> spaces the lines side by side; <b>Vertical</b> spaces them one above the other, measured from the baseline of one line to the tops of the letters below. The gaps are kept on this PC.',
    spread: 'Click two points on the drawing. The selected lines are spaced evenly between them. While you place each point, the mouse snaps to a line or node in the drawing if one is close.',
    role: 'Clicking a role marks the selected text with it at once. It does not change the font. There is no Apply button.',
    count: 'The letters on this page, counted by role. A count turns orange-yellow only when it is over the shop\'s number for that role, set in Settings under Lettering. No number set means no limit.',
    proportions: fill => 'Checked by itself each time you click the panel.' + (fill ? ' Now: ' + fill + '.' : ''),
    margin: 'Same numbers as in Settings. Changing them here changes them for every panel of this kind, for the whole shop.',
    marginFamily: 'Same numbers as in Settings. Changing them here changes them for every family name panel, for the whole shop. Family name margins are a number of letter heights (× letter).',
    panelSize: 'The panel grows and shrinks from its middle. X and Y are the middle of the panel. The Line Width stays the same.',
    lockOn: '<b>Locked:</b> the whole panel changes finish together. Click the lock to unlock it.',
    lockOff: '<b>Unlocked:</b> only the selected section changes (for a double outline panel). Click the lock to lock it.',
    lockNone: 'One section at a time works only on a double outline panel. This panel changes finish as a whole.',
    holesOn: '<b>Include holes on:</b> a line around every outline, outer and inner. On a P: all the way around the outside and around the hole in the middle.',
    holesOff: '<b>Include holes off:</b> only the outermost outline. On a P: around the outside only; the hole is left alone.'
  };

  let openBtn = null, pop = null;

  function close() {
    if (pop) pop.hidden = true;
    if (openBtn) openBtn.classList.remove('open');
    openBtn = null;
  }

  function place() {
    if (!openBtn || !pop) return;
    const r = openBtn.getBoundingClientRect(), w = pop.offsetWidth, ph = pop.offsetHeight;
    pop.style.left = Math.max(6, Math.min(window.innerWidth - w - 6, r.left + r.width / 2 - 18)) + 'px';
    const below = r.bottom + 6;
    pop.style.top = (below + ph > window.innerHeight - 4 && r.top - ph - 6 > 0 ? r.top - ph - 6 : below) + 'px';
  }

  // q(html): a small round ? button that opens html in the popover
  function q(html, label) {
    const b = h('button', { type: 'button', class: 'qh', 'aria-label': 'Help' + (label ? ': ' + label : ''), title: 'Help', 'aria-expanded': 'false' }, '?');
    b.addEventListener('click', e => {
      e.stopPropagation();
      if (openBtn === b) { close(); return; }
      close();
      pop.innerHTML = html; pop.hidden = false;
      b.classList.add('open'); b.setAttribute('aria-expanded', 'true'); openBtn = b;
      place();
    });
    return b;
  }

  function start() {
    pop = document.getElementById('pop');
    document.addEventListener('keydown', e => { if (e.key === 'Escape') close(); });
    document.addEventListener('mousedown', e => {
      if (openBtn && !e.target.closest('#pop') && !e.target.closest('.qh')) close();
    });
    window.addEventListener('resize', place);
    const body = document.getElementById('body');
    if (body) body.addEventListener('scroll', close);
  }

  WIN.help = { TEXT, q, close, start };
})();
