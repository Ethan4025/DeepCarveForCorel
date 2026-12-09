/* DeepCarve window: number boxes and the focus guard.
 *
 * A number box applies when you finish an edit (owner answer 3, 2026-12-06):
 *   Enter, Tab, clicking away (leaving the box), or 1 second without typing. Each change is ONE Undo, never one per key.
 *   Up / Down arrows nudge the number (Shift: 10 times as much); the nudge applies after the same 1 second pause.
 *   Esc puts the old value back.
 * The value is sent as typed ("1.5", "90%"); the host (WindowUnits.cs) reads it by the one rule for typed sizes (whole
 * numbers and decimals only, owner Q4 / B36; ui\common\length.js is the page's copy) and answers with the error words
 * ("Type a number like 1.5.") when it cannot, and the box gets its old value back.
 *
 * Focus guard: a new view never overwrites the box that has the keyboard or holds an edit not sent yet. That box
 * takes the newest value when it loses the keyboard (if its own edit was not sent).
 * Every edit remembers which selection it was typed for; an edit for an earlier selection is never sent
 * (window.js checks it, and the host checks the seq again).
 */
(function () {
  'use strict';
  const { h } = WIN;
  const IDLE_MS = 1000;                // owner answer 3: one second without typing
  const edits = {};                    // field -> { timer, sel, label }
  const pending = new Set();           // promises of edits on their way
  const STEP = { in: [0.01, 0.1], mm: [0.5, 5], pct: [1, 10], deg: [1, 10], int: [1, 10], x: [0.05, 0.5], text: null };
  const DECIMALS = { in: 3, mm: 1, pct: 0, deg: 1, int: 0, x: 2 };

  function fmt(v, kind, decimals) {
    if (v == null || v === '') return '';
    if (typeof v !== 'number') return String(v);
    if (!isFinite(v)) return '';
    const d = decimals != null ? decimals : (DECIMALS[kind] != null ? DECIMALS[kind] : 3);
    return v.toFixed(d);
  }

  const find = field => document.querySelector('#body [data-field="' + CSS.escape(field) + '"]');
  const isDirty = el => el && el.classList.contains('dirty');

  // num('size.w', 36, { unit: 'in', label: 'Width', kind: 'in' })  -> an <input> (put a unit after it yourself or use numRow)
  function num(field, value, o) {
    o = o || {};
    const kind = o.kind || 'in';
    const shown = fmt(value, kind, o.decimals);
    const el = h('input', {
      type: 'text', class: 'num' + (o.wide ? ' hex' : ''), 'data-field': field, 'data-kind': kind, 'data-label': o.label || field,
      'data-orig': shown, value: shown, placeholder: value == null && !o.noMixed ? 'Mixed' : (o.placeholder || ''),
      spellcheck: 'false', autocomplete: 'off', 'aria-label': o.label || field, title: o.title || null,
      disabled: !!o.disabled, maxlength: o.maxlength || null, style: o.style || null
    });
    if (o.commit) el._commit = o.commit;           // a custom sender (contour size, hex color); default: WIN.edit
    el.addEventListener('input', () => touched(el));
    el.addEventListener('keydown', e => key(e, el));
    el.addEventListener('focus', () => {
      if (el._restoring) { el._restoring = false; return; }   // the same box again after a re-render: keep the caret
      setTimeout(() => { try { if (document.activeElement === el) el.select(); } catch (x) { /* ignore */ } }, 0);
    });
    el.addEventListener('blur', () => {
      if (WIN.rendering || !el.isConnected) return;             // removed by a re-render; the new box carries on
      if (isDirty(el)) commit(field);
      else if (el.dataset.held === '1') { el.value = el.dataset.latest || ''; el.dataset.orig = el.value; el.dataset.held = ''; }
    });
    return el;
  }

  function touched(el) {
    const f = el.dataset.field;
    const e = edits[f] || (edits[f] = {});
    if (!isDirty(el)) { e.sel = WIN.selKey ? WIN.selKey() : null; e.seq = WIN.S ? WIN.S.view.seq : null; }   // the selection this edit is for
    el.classList.add('dirty'); el.classList.remove('bad');
    clearTimeout(e.timer);
    e.timer = setTimeout(() => commit(f), IDLE_MS);
  }

  function key(e, el) {
    const f = el.dataset.field;
    if (e.key === 'Enter') { e.preventDefault(); commit(f); }
    else if (e.key === 'Tab') { if (isDirty(el)) commit(f); }
    else if (e.key === 'Escape') {
      e.preventDefault(); e.stopPropagation();
      el.value = el.dataset.orig || ''; el.classList.remove('dirty', 'bad');
      if (edits[f]) clearTimeout(edits[f].timer);
    } else if (e.key === 'ArrowUp' || e.key === 'ArrowDown') {
      const st = STEP[el.dataset.kind];
      const n = DCLength.parse(el.value);
      if (!st || n == null || /["”″]\s*$/.test(el.value)) return;
      e.preventDefault();
      const step = st[e.shiftKey ? 1 : 0] * (e.key === 'ArrowUp' ? 1 : -1);
      const d = DECIMALS[el.dataset.kind] != null ? DECIMALS[el.dataset.kind] : 3;
      el.value = (Math.round((n + step) * 1e6) / 1e6).toFixed(d);
      touched(el);
    }
  }

  // send the box's value now (if it changed); resolves when the host has answered
  function commit(field) {
    const el = find(field);
    const e = edits[field] || {};
    clearTimeout(e.timer);
    if (!el || !isDirty(el)) return Promise.resolve();
    el.classList.remove('dirty');
    const raw = String(el.value).trim();
    const orig = el.dataset.orig || '';
    if (raw === '' || raw === orig) { el.value = orig; return Promise.resolve(); }
    const sender = el._commit || ((f, v, label, sel, seq) => WIN.edit(f, v, label, { sel, seq }));
    const p = Promise.resolve(sender(field, raw, el.dataset.label, e.sel, e.seq)).then(ok => {
      const now = find(field);
      if (ok === false) { if (now) { now.value = orig; now.classList.add('bad'); setTimeout(() => now.classList.remove('bad'), 1600); } }
      else if (now && !isDirty(now)) now.dataset.orig = raw;
    }).finally(() => pending.delete(p));
    pending.add(p);
    return p;
  }

  // send every box with an unsent edit, and wait for the answers (used before a button runs a tool)
  function flush() {
    document.querySelectorAll('#body input.num.dirty').forEach(el => commit(el.dataset.field));
    return Promise.all(Array.from(pending));
  }

  // before a re-render: what box has the keyboard, what it holds.
  // The keyboard counts only while the DeepCarve window itself has it (document.hasFocus()): while you work in CorelDRAW
  // (typing names with the Text tool) the last box used is still document.activeElement, and giving it the keyboard back
  // after every redraw disturbed the typing (2026-12-06). A half-typed value in it is still kept and sent (1 second).
  function snapshot() {
    const a = document.activeElement;
    const body = document.getElementById('body');
    let kb = true;
    try { kb = document.hasFocus(); } catch (e) { /* ignore */ }
    const s = { scroll: body ? body.scrollTop : 0, lists: {}, kb };
    document.querySelectorAll('#body [data-keep-scroll]').forEach(x => { s.lists[x.dataset.keepScroll] = x.scrollTop; });
    if (a && a.dataset && a.dataset.field && body && body.contains(a) && (kb || isDirty(a))) {
      s.field = a.dataset.field; s.value = a.value; s.dirty = isDirty(a);
      try { s.start = a.selectionStart; s.end = a.selectionEnd; } catch (e) { /* select boxes have none */ }
    } else if (kb && a && a.id && body && body.contains(a)) {
      s.id = a.id; s.value = a.value;
      try { s.start = a.selectionStart; s.end = a.selectionEnd; } catch (e) { /* ignore */ }
    }
    return s;
  }

  // after a re-render: give the box back its keyboard and its typed text; it takes the new value when it loses the keyboard
  function restore(s) {
    const body = document.getElementById('body');
    if (!s || !body) return;
    for (const [k, v] of Object.entries(s.lists)) { const x = body.querySelector('[data-keep-scroll="' + k + '"]'); if (x) x.scrollTop = v; }
    body.scrollTop = s.scroll;
    let el = null;
    if (s.field) {
      el = find(s.field);
      if (!el && s.dirty) {                                      // the box is gone (other selection): its edit is not sent
        const e = edits[s.field]; if (e) clearTimeout(e.timer);
        if (WIN.foot) WIN.foot('Selection changed; not applied', 'bad');
      }
      if (el && el.classList.contains('num') && !el.disabled) {
        if (s.dirty || s.value !== el.value) {
          el.dataset.latest = el.value; el.dataset.held = '1';
          if (s.dirty) el.classList.add('dirty'); else el.dataset.orig = s.value;
          el.value = s.value;
          if (s.dirty) { const e = edits[s.field]; if (e) { clearTimeout(e.timer); e.timer = setTimeout(() => commit(s.field), IDLE_MS); } }
        }
      }
    } else if (s.id) {
      el = document.getElementById(s.id);
      if (el && 'value' in el && s.value != null && el.tagName === 'INPUT') el.value = s.value;
    }
    let kb = s.kb !== false;
    try { kb = kb && document.hasFocus(); } catch (e) { /* ignore */ }
    if (el && !el.disabled && kb) {
      el._restoring = true;
      el.focus({ preventScroll: true });
      try { if (s.start != null) el.setSelectionRange(s.start, s.end); } catch (e) { /* ignore */ }
    }
  }

  WIN.fields = { num, commit, flush, snapshot, restore, fmt, IDLE_MS };
})();
