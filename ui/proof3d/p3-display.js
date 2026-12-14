/* DeepCarve 3D Proof: Add to Display, the pure part (owner, 2026-12-12: "a button of 'Add to Display' ... it will ask if we
 * want to include text or not, the design or not. and then it will move the file into the display library, where it can
 * be placed later"). No page, no three.js: p3-selftest.js checks it in node.
 *   P3Display.filter(arts, want)    // arts: { stone: [face art] } as faceArt gave them; want: { text, design } ->
 *                                   //   { arts (copies, only the shapes wanted), left: [face labels left bare] }
 *                                   //   Lettering is live CorelDRAW text (each vector shape's text flag, Proof3D\FaceVector.cs);
 *                                   //   everything else on a face page is the design (lettering turned into curves too). A face
 *                                   //   whose design is a picture made the old way cannot be split: it goes only when both are wanted.
 *   P3Display.counts(arts)          // { text, design }: how many lettering and design shapes the faces have
 *   P3Display.size(meters)          // [x, y, z] (P3Export: width, height, front to back) -> [w, h, d] rounded to the mm, or null
 *   P3Display.name(order, names)    // the name the library shows first: the order and the stones
 *   P3Display.details(stones, opts) // the finishing details the shop reads with each quote request (each piece's size and
 *                                   //   what is not standard, paint, services, notes), or null
 *   P3Display.packet(stones, opts)  // the add-on's design package kept with the library item (never shown), or null
 *   P3Display.picks(list, last)     // the dialog's Display drop-down: the shop's displays, then "Library only"
 */
(function (root) {
  'use strict';

  function filter(arts, want) {
    const text = !!(want && want.text), design = !!(want && want.design);
    const out = {}, left = [];
    Object.keys(arts || {}).forEach(stone => {
      const list = [];
      (arts[stone] || []).forEach(a => {
        if (!a) return;
        const label = a.label || a.key || 'face';
        if (!a.vec || a.url) {
          // a picture (the old way): all or nothing
          if (text && design) list.push(a); else left.push(label);
          return;
        }
        const shapes = (Array.isArray(a.vec.shapes) ? a.vec.shapes : []).filter(s => s && (s.text ? text : design));
        if (!shapes.length) return;
        const all = shapes.length === (a.vec.shapes || []).length;
        // a new hash when shapes were left out, so the page never reuses the whole design's carving maps
        const vec = Object.assign({}, a.vec, { shapes, hash: all ? a.vec.hash : String(a.vec.hash || '') + '|dsp' + (text ? 't' : '') + (design ? 'd' : '') });
        list.push(Object.assign({}, a, { vec }));
      });
      if (list.length) out[stone] = list;
    });
    return { arts: out, left };
  }

  function counts(arts) {
    let text = 0, design = 0, pictures = 0;
    Object.keys(arts || {}).forEach(stone => (arts[stone] || []).forEach(a => {
      if (!a) return;
      if (!a.vec || a.url) { pictures++; return; }
      (a.vec.shapes || []).forEach(s => { if (s && s.text) text++; else if (s) design++; });
    }));
    return { text, design, pictures };
  }

  function size(m) {
    if (!Array.isArray(m) || m.length !== 3) return null;
    const v = m.map(x => Math.round(+x * 1000) / 1000);
    return v.every(x => isFinite(x) && x > 0) ? v : null;
  }

  function name(order, names) {
    const n = (names || []).filter(Boolean);
    const stones = n.length > 3 ? n.slice(0, 3).join(', ') + ' and ' + (n.length - 3) + ' more' : n.join(', ');
    const t = [order ? String(order) : '', stones].filter(Boolean).join(' ').replace(/\s+/g, ' ').trim();
    return (t || 'Monument').slice(0, 100);
  }

  /* ---------------------------------------------------------------- finishing details and the design packet
     (owner, 2026-12-12, through the Virtual Display: "send everything that is not standard"; deepcarve-showroom
     docs\CorelDRAW-Library-API.md 3a). stones: [{ stone, name, quote }] where quote is P3Engine.build's quote (SBCore.exportAll:
     the parts with their sizes, and per part only the faces that are not at the shop's standard finish, every edge, border and
     addition, the services). paint: { "stone|part": [{ paint, sqIn }] } (the add-on's paint count). The shop reads these to
     price the job; the packet is kept for later and never shown. Limits as the Display's: 20 groups, 60 lines, 200 characters,
     32 KB of details; 64 KB of packet. */
  const MAX_GROUPS = 20, MAX_LINES = 60, MAX_TEXT = 200, MAX_DETAILS = 32 * 1024, MAX_PACKET = 64 * 1024;

  const cut = (t, n) => { const s = String(t == null ? '' : t).replace(/[\r\n\t]+/g, ' ').replace(/\s+/g, ' ').trim(); return s.length > n ? s.slice(0, n - 1).trimEnd() + '…' : s; };
  const bytes = s => typeof TextEncoder !== 'undefined' ? new TextEncoder().encode(s).length : unescape(encodeURIComponent(s)).length;
  const cap = s => s ? s.charAt(0).toUpperCase() + s.slice(1) : s;

  /** Inches as a shop writes them: feet-inches to the eighth ("3-0", "0-8", "2-4 1/2"). */
  function feetInches(inches) {
    const v = +inches;
    if (!isFinite(v) || v <= 0) return '';
    let eighths = Math.round(v * 8), ft = Math.floor(eighths / 96);
    eighths -= ft * 96;
    const whole = Math.floor(eighths / 8);
    let f = eighths - whole * 8, d = 8;
    while (f && f % 2 === 0) { f /= 2; d /= 2; }
    return ft + '-' + whole + (f ? ' ' + f + '/' + d : '');
  }
  const inch = v => { const r = Math.round(+v * 8) / 8; return String(r); };

  function finishLine(a) {
    const fin = a.finishName || a.finish || '';
    if (a.kind === 'edge') {
      const more = [fin, a.size ? a.size + ' in' : '', a.run ? 'from ' + inch(a.run.from) + ' to ' + inch(a.run.to) + ' in' : ''].filter(Boolean);
      return { label: a.label || 'Edge', value: more.join(', ') };
    }
    if (a.kind === 'addition') {
      const q = +a.qty > 1 ? a.qty + ' x ' : '';
      return { label: a.label || 'Addition', value: [q + (a.variant || a.label || ''), fin].filter(Boolean).join(', ') };
    }
    return { label: a.label || cap(a.face || '') || 'Finish', value: fin };
  }

  function partTitle(st, p, many, stonesMany) {
    const own = p.name || cap(p.role || '') || st.name || 'Stone';
    return stonesMany && st.name && st.name !== own ? st.name + ', ' + own : own;
  }

  function details(stones, opts) {
    const o = opts || {}, groups = [], services = [], paintLines = [], notes = [];
    const list = (stones || []).filter(s => s && s.quote && Array.isArray(s.quote.parts));
    const stonesMany = list.length > 1;
    list.forEach(st => {
      const q = st.quote;
      q.parts.forEach(p => {
        const title = partTitle(st, p, q.many, stonesMany), ask = (q.asks && q.asks[p.id]) || {}, lines = [];
        const d = p.dims;
        if (d && d.length && d.width && d.height)
          lines.push({ label: 'Size', value: [d.length, d.width, d.height].map(feetInches).join(' x ') + ' (' + [d.length, d.width, d.height].map(inch).join(' x ') + ' in, W x T x H)' });
        if (p.item) lines.push({ label: 'Item type', value: p.item });
        if (p.granite) lines.push({ label: 'Granite', value: p.granite });
        const sh = ask.shape || {};
        if (sh.outline === 'special') lines.push({ label: 'Shape', value: 'Special outline' });
        else if (sh.topName) lines.push({ label: 'Top shape', value: sh.topName });
        [['left', 'Left end'], ['right', 'Right end']].forEach(([k, label]) => {
          const id = sh[k];
          if (id && id !== 'side:straight') lines.push({ label, value: cap(String(id).replace(/^side:/, '').replace(/[-_]/g, ' ')) });
        });
        const fin = Array.isArray(ask.finishing) ? ask.finishing : [];
        fin.forEach(a => { if (a) lines.push(finishLine(a)); });
        if (!fin.some(a => a && a.kind === 'face')) lines.push({ label: 'Faces', value: 'Shop standard' });
        groups.push({ title, lines });
        (Array.isArray(ask.services) ? ask.services : []).forEach(s => services.push({ label: title, value: String(s) }));
        const uses = (o.paint && o.paint[st.stone + '|' + p.id]) || [];
        uses.forEach(u => { if (u && u.paint) paintLines.push({ label: (stonesMany || q.parts.length > 1 ? title + ': ' : '') + u.paint, value: (Math.round(+u.sqIn * 10) / 10) + ' sq in' }); });
      });
    });
    if (!groups.length) return null;
    if (o.text && o.design) { if (paintLines.length) groups.push({ title: 'Paint', lines: paintLines }); }
    else notes.push({ label: '', value: 'Paint is not listed: the ' + (!o.text && !o.design ? 'lettering and the design were' : !o.text ? 'lettering was' : 'design was') + ' left off this model.' });
    if (services.length) groups.push({ title: 'Services', lines: services });
    if (o.text === false) notes.push({ label: '', value: 'Lettering is not on this model.' });
    if (o.design === false) notes.push({ label: '', value: 'The design is not on this model.' });
    (o.left || []).forEach(l => notes.push({ label: 'Left off', value: l + ' (a design made as a picture cannot be split)' }));
    if (notes.length) groups.push({ title: 'Notes', lines: notes });
    return fit(groups);
  }

  /** The details within the Display's limits: texts cut to 200, at most 60 lines a group (the last says how many more) and
   *  20 groups, and groups dropped from the end until the JSON is 32 KB or less. */
  function fit(groups) {
    let out = groups.slice(0, MAX_GROUPS).map(g => {
      let lines = (g.lines || []).map(l => ({ label: cut(l.label, MAX_TEXT), value: cut(l.value, MAX_TEXT) })).filter(l => l.label || l.value);
      if (lines.length > MAX_LINES) lines = lines.slice(0, MAX_LINES - 1).concat([{ label: '', value: (lines.length - MAX_LINES + 1) + ' more not listed' }]);
      return { title: cut(g.title, MAX_TEXT), lines };
    }).filter(g => g.title || g.lines.length);
    while (out.length && bytes(JSON.stringify(out)) > MAX_DETAILS) out = out.slice(0, -1);
    return out.length ? out : null;
  }

  /** The add-on's own design package: what the details were made from, for later use. Null when there is nothing or it is
   *  over 64 KB (then it is sent without the finishing lists, else not at all). */
  function packet(stones, opts) {
    const o = opts || {};
    const list = (stones || []).filter(s => s && s.quote && Array.isArray(s.quote.parts));
    if (!list.length) return null;
    const make = withAsks => ({
      version: 1, source: 'DeepCarve for CorelDRAW', units: 'in', withText: !!o.text, withDesign: !!o.design,
      stones: list.map(s => Object.assign({ stone: String(s.stone || ''), name: String(s.name || ''), many: !!s.quote.many, parts: s.quote.parts },
        withAsks ? { asks: s.quote.asks || {} } : {})),
      paint: o.text && o.design ? (o.paint || {}) : {}
    });
    for (const withAsks of [true, false]) {
      const p = make(withAsks);
      if (bytes(JSON.stringify(p)) <= MAX_PACKET) return p;
    }
    return null;
  }

  /* The dialog's Display pick (owner, 2026-12-14: "select the display they want to save to using a drop down of all of
     their available displays"). list: the add-on's displayList answer { supported, displays: [{ id, name, published }] };
     last: the id picked last time on this PC. -> { show, options: [{ value, label }], value, hint }. An older Virtual Display
     with no list: no pick (the library only, as before). The last option always sends to the library only. */
  const LIBRARY_ONLY = 'Library only (no display)';
  function picks(list, last) {
    if (!list || !list.supported) return { show: false, options: [], value: '', hint: '' };
    const ds = (Array.isArray(list.displays) ? list.displays : []).filter(d => d && d.id);
    const options = ds.map(d => ({ value: String(d.id), label: cut(d.name || 'Display', 100) + (d.published ? '' : ' (not published)') }));
    options.push({ value: '', label: LIBRARY_ONLY });
    const value = options.some(o => o.value === last) ? last : options[0].value;
    const hint = ds.length ? '' : 'You have no display yet. Make one in your Virtual Display to send monuments straight to it.';
    return { show: true, options, value, hint };
  }

  const api = { filter, counts, size, name, details, packet, feetInches, picks };
  if (typeof module === 'object' && module.exports) module.exports = api;
  root.P3Display = api;
})(typeof window !== 'undefined' ? window : globalThis);
