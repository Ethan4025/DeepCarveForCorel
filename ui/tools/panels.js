/* Panels tab: the Standard panels settings with Build and Save as defaults, exact spacing between objects, and
 * Split into lines. Talks to Tools/Panels/PanelsPanel.cs. Every value is in inches, shown and typed (owner Q12,
 * 2026-12-07: inches only, the mm choice is gone; a saved mm choice reads as inches). Boxes take whole numbers and
 * decimals only (DCLength). */
(function () {
  'use strict';
  const { h, call, note, act, sec, tip } = DCT;

  const TYPES = [
    ['frost', 'Steeled panel only'],
    ['single', 'Single line'],
    ['single-frost', 'Single line and steeled band'],
    ['double', 'Double line'],
    // round 6, 2026-12-09 (owner Q10-2): no lines, and a very light shadow inside the panel
    ['sunk', 'Sunk panel'],
  ];
  const ACROSS = [['objects', 'Objects'], ['left', 'Left edges'], ['centers', 'Centers'], ['right', 'Right edges']];
  const DOWN = [['objects', 'Objects'], ['top', 'Top edges'], ['centers', 'Centers'], ['bottom', 'Bottom edges'],
    ['text-top', 'Text top'], ['text-bottom', 'Text bottom']];

  const units = 'in';
  const lengths = [];   // every length box: { input, get(), set(v), optional }

  // "0.25", ".5", "-0.1" or "0.5\"" -> inches (null when not a number). The one rule for typed sizes
  // (ui\common\length.js, owner Q4 / B36): whole numbers and decimals only; no fractions, feet or typed units.
  function parse(text) {
    return DCLength.parse(String(text || '').trim());
  }

  function show(inches) {
    if (inches == null) return '';
    return String(Math.round(inches * 10000) / 10000);
  }

  // a labelled length box; optional = may be left empty for "auto"
  function length(label, help, optional) {
    const input = h('input', { class: 'tinput', 'aria-label': label, placeholder: optional ? 'auto' : '' });
    const unit = h('span', { class: 'tunit' }, units);
    let value = null;
    const box = {
      input, unit, optional,
      get() {
        const t = input.value.trim();
        if (!t && optional) { input.classList.remove('bad'); return null; }
        const v = parse(t);
        if (v == null) { input.classList.add('bad'); throw new Error(label + ': ' + DCLength.MESSAGE); }
        input.classList.remove('bad');
        return v;
      },
      set(v) { value = v; input.value = show(v); },
      refresh() { input.value = show(value); unit.textContent = units; },
    };
    input.addEventListener('change', () => { try { value = box.get(); input.value = show(value); } catch (e) { note(e.message, 'error'); } });
    input.addEventListener('keydown', e => { if (e.key === 'Enter') input.blur(); });
    lengths.push(box);
    const row = h('div', { class: 'trow' }, h('label', {}, label), input, unit);
    if (help) row.append(tip(help));
    box.row = row;
    return box;
  }

  function check(label, help) {
    const input = h('input', { type: 'checkbox' });
    const row = h('label', { class: 'tcheck' }, input, h('span', {}, label), help ? tip(help) : null);
    return { input, row };
  }

  function select(options, cls) {
    return h('select', { class: 'tinput ' + (cls || '') }, options.map(([v, t]) => h('option', { value: v }, t)));
  }

  // a segmented choice; returns { el, get(), set(v) }
  function seg(options, onchange, cls) {
    const el = h('div', { class: 'tseg ' + (cls || ''), role: 'group' });
    let current = options[0][0];
    const buttons = options.map(([v, t, tip]) => h('button', { type: 'button', title: tip || '', 'aria-pressed': 'false',
      onclick: () => { set(v); if (onchange) onchange(v); } }, t));
    function set(v) { current = v; buttons.forEach((b, i) => b.setAttribute('aria-pressed', String(options[i][0] === v))); }
    el.append(...buttons);
    set(current);
    return { el, get: () => current, set };
  }

  function mount(el) {
    // ---------------------------------------------------------------- standard panels (every size in inches)
    const type = select(TYPES, 'wide');
    const hard = length('Line Width', 'Width of each black line.');
    const frost = length('Steeled band', 'Outer steeled band (Single line and steeled band).');
    const bar = length('Bar line', 'Steeled bar between the two lines (Double line).');
    const scallop = check('Scallop corners', 'Cuts concave quarter-round corners.');
    const radius = length('Radius', 'Scallop radius.');
    radius.row.classList.add('tsub');
    const inside = check('To inside', 'Builds the lines inward, so the outer edge stays on your shape.');
    const filled = check('Filled panel', 'On: separate solid pieces in the Steeled shade and black (K100). Off: one combined outline for cutting.');
    const recreate = check('Re-create panel', 'Replaces the panel shape with its bounding rectangle. Turn off for arched or serpentine panels.');
    const offset = length('Offset', 'Builds the panel this far outside (+) or inside (−) the selected shape. The shape is kept.');
    const textSp = length('Text spacing', 'From the baseline of one line to the capital height of the next.');
    const panelSp = length('Panel spacing', 'Above the first line and below the last. Empty = the text spacing.', true);
    const endSp = length('End spacing', 'F: the margin at each end (empty = the largest capital height). E: the value is the whole panel width.', true);
    const fe = seg([['F', 'F', 'F: the value is the margin at each end'], ['E', 'E', 'E: the value is the whole panel width']], v => {
      endSp.row.querySelector('label').textContent = v === 'E' ? 'Panel width' : 'End spacing';
    }, 'panels-fe');
    endSp.row.insertBefore(fe.el, endSp.row.lastChild);

    function showRows() {
      const t = type.value;
      hard.row.classList.toggle('trow-hidden', t === 'frost' || t === 'sunk');
      frost.row.classList.toggle('trow-hidden', t !== 'single-frost');
      bar.row.classList.toggle('trow-hidden', t !== 'double');
      radius.row.classList.toggle('trow-hidden', !scallop.input.checked);
    }
    type.addEventListener('change', showRows);
    scallop.input.addEventListener('change', showRows);

    function read() {
      return {
        Type: type.value,
        Hard: hard.get(), Frost: frost.get(), Bar: bar.get(),
        Scallop: scallop.input.checked, Radius: radius.get(),
        Inside: inside.input.checked, Filled: filled.input.checked, Recreate: recreate.input.checked,
        Offset: offset.get(), TextSpacing: textSp.get(), PanelSpacing: panelSp.get(),
        EndSpacing: endSp.get(), FixedWidth: fe.get() === 'E', Units: units,
      };
    }

    function fill(o) {
      // o.Units is no longer read: a saved "mm" shows inches like any other (the values were always kept in inches)
      type.value = o.Type;
      hard.set(o.Hard); frost.set(o.Frost); bar.set(o.Bar);
      scallop.input.checked = !!o.Scallop; radius.set(o.Radius);
      inside.input.checked = !!o.Inside; filled.input.checked = !!o.Filled; recreate.input.checked = !!o.Recreate;
      offset.set(o.Offset); textSp.set(o.TextSpacing); panelSp.set(o.PanelSpacing); endSp.set(o.EndSpacing);
      fe.set(o.FixedWidth ? 'E' : 'F');
      endSp.row.querySelector('label').textContent = o.FixedWidth ? 'Panel width' : 'End spacing';
      lengths.forEach(b => b.refresh());
      showRows();
    }

    function withOptions(button, action) {
      let options;
      try { options = read(); } catch (e) { note(e.message, 'error'); return; }
      act(button, 'panels', action, { options }, r => { if (r && r.note) note(r.note); });
    }

    const build = h('button', { class: 'btn-navy', type: 'button', title: 'Build a panel around the selection with the values above.', onclick: () => withOptions(build, 'build') }, 'Build panel');
    const save = h('button', { class: 'btn-sec', type: 'button', title: 'Keep these values for next time, and for Build panel on the toolbar.', onclick: () => withOptions(save, 'save') }, 'Save as defaults');

    const panelSec = sec('Standard panels', {
      tip: 'Select the lettering, a panel shape, or both, then Build panel. Lettering outside a panel gets a new panel and its lines are respaced (the top line stays put). Lettering already inside a panel is not moved. Select an old panel\'s lines with it to rebuild that panel. Ctrl+Z undoes the whole build. Build panel on the toolbar uses the saved defaults.',
      article: 'panels' },
      h('div', { class: 'trow' }, type),
      hard.row, frost.row, bar.row,
      scallop.row, radius.row, inside.row, filled.row, recreate.row,
      offset.row, textSp.row, panelSp.row, endSp.row,
      h('div', { class: 'tbtns' }, build, save));

    // ---------------------------------------------------------------- spacing
    const acrossGap = length('Gap', 'Space between the objects, left to right.');
    const acrossMode = select(ACROSS, 'panels-mode');
    const downGap = length('Gap', 'Space between the objects, top to bottom.');
    const downMode = select(DOWN, 'panels-mode');

    function space(button, dir, gapBox, mode) {
      let gap;
      try { gap = gapBox.get(); } catch (e) { note(e.message, 'error'); return; }
      act(button, 'panels', 'space', { dir, gap, mode: mode.value }, r => { if (r && r.note) note(r.note); });
    }
    const acrossBtn = h('button', { class: 'btn-sec', type: 'button', onclick: () => space(acrossBtn, 'across', acrossGap, acrossMode) }, 'Horizontal');
    const downBtn = h('button', { class: 'btn-sec', type: 'button', onclick: () => space(downBtn, 'down', downGap, downMode) }, 'Vertical');
    const spreadBtn = h('button', { class: 'btn-sec', type: 'button', title: 'Click two points on the drawing: the selected objects are spaced evenly between them. Esc stops.', onclick: () => {
      note('Click the start, then the end of the space on the drawing. Esc stops.');
      act(spreadBtn, 'panels', 'spread', {}, r => { if (r && r.note) note(r.note); });
    } }, 'Space between points');
    const splitBtn = h('button', { class: 'btn-sec', type: 'button', title: 'One text object per line, each where its line was, with the same font, size and alignment.', onclick: () =>
      act(splitBtn, 'panels', 'split', {}, r => { if (r && r.note) note(r.note); }) }, 'Split into lines');

    const spaceSec = sec('Spacing', {
      tip: 'The leftmost or topmost object stays; the others move. For lettering, Objects measures from the baseline of the upper line to the capital height of the lower one. Text top: capital height to capital height. Text bottom: baseline to baseline.',
      article: 'panels' },
      h('div', { class: 'trow' }, h('label', {}, 'Horizontal, between'), acrossMode),
      acrossGap.row,
      h('div', { class: 'tbtns' }, acrossBtn),
      h('div', { class: 'trow', style: { marginTop: '12px' } }, h('label', {}, 'Vertical, between'), downMode),
      downGap.row,
      h('div', { class: 'tbtns' }, downBtn),
      h('div', { class: 'tbtns' }, spreadBtn));

    const textSec = sec('Text', { tip: 'Turns paragraph text and text with several lines into one text object per line, each where its line was, with the same font, size and alignment.', article: 'panels' },
      h('div', { class: 'tbtns' }, splitBtn));

    // ---------------------------------------------------------------- fit and check (tools in Tools/Panels, run by id)
    const fitSec = sec('Fit and check', {
      tip: 'Fit, swap and check work on the selected panel or the lettering in it. Each one is a single Ctrl+Z.',
      article: 'panels' },
      h('div', { class: 'tbtns' },
        DCT.toolButton('panels.fit', 'Resizes the selected panel around its lettering with the margins from Settings. Line widths stay the same.'),
        DCT.toolButton('panels.swap-finish-piece', 'Polished becomes steeled and steeled becomes polished, on the selected piece only. Painted shapes (paint or leaf) are left alone.')),
      h('div', { class: 'tbtns' },
        DCT.toolButton('panels.swap-finish', 'Swaps polished and steeled on the selected piece and on every steeled or polished shape inside it: panels, steeled lines and lettering, including letters with the same finish as their panel. Dusted letters become polished, and polished letters become dusted. Painted letters (paint or leaf) are left alone.')),
      h('div', { class: 'tbtns' },
        DCT.toolButton('panels.check', 'Flags panels whose lettering is too crowded or too lost, and selects them.'),
        DCT.toolButton('panels.kind', 'Marks the selected shape as a family name panel, a names and dates panel or an epitaph panel.')));

    el.append(panelSec, spaceSec, textSec, fitSec);

    call('panels', 'load').then(d => {
      fill(d.options);
      acrossGap.set(d.across.gap); acrossMode.value = d.across.mode;
      downGap.set(d.down.gap); downMode.value = d.down.mode;
      lengths.forEach(b => b.refresh());
    }).catch(e => note(e.message, 'error'));
  }

  DCT.panel('panels', { mount });
})();
