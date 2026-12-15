/* DeepCarve 3D views: a face design drawn from its VECTORS (design 2026-12-09, owner: "It crashed when I tried to put text on
 * the tablet"; CorelDRAW closed right after the automatic refresh copied the design into a temporary document). The add-on
 * now only reads each design shape where it is (Proof3D\FaceVector.cs) and sends:
 *   vec: { v: 1, box: [0, 0, w, h], hash, partial, shapes: [{ d, rule, fill, granite, a, line, id, src, shadow, grad, metal }]
 *          (back to front; grad: a linear fountain { angle, stops: [[#rrggbb, 0..100] ...] }, fill then its average; metal:
 *          leaf), classes: [{ id, cls, profile, depth, metal }], skipped: { bitmap, powerclip, effect, texture, shape, text,
 *          textfit, textpath, texteffect, textframe, textfont, textpage, back } }
 * in inches, y up, from the face outline's bottom-left. This file draws the colour picture on the face's canvas and makes the
 * carving mask (class ids, the same as the add-on's old mask PNG: gray = id * 17) with no canvas, so it runs in node too.
 *   P3Vec.parse(d)                       sub-paths [{ start: [x, y], segs: [{ t: 'L', p } | { t: 'C', c1, c2, p }], closed }]
 *   P3Vec.flatten(sub, tol)              the sub-path as points [[x, y] ...] (cubics split until within tol)
 *   P3Vec.drawColour(cx, vec, r, fills, opts)   the picture on a 2D context (r: P3Map.composeRect of vec.box)
 *   P3Vec.ids(vec, w, h, m)              { gray, alpha } of w x h pixels (m: { ppi, ox, oy }: pixel = ox + x * ppi, oy - y * ppi)
 *   P3Vec.metalMap(vec, w, h, m, rough)  leaf's metal and roughness map (rgba, as P3Carve.metalRough) with no carving, or null
 *   P3Vec.gradLine(box, angle)           a linear fountain's start and end points across a box [x0, y0, x1, y1]
 *   P3Vec.flatWhy(vec)                   null, or why the face is shown flat ({ skipped, partial })
 *   P3Vec.flatNote(label, why)           that reason in words (the log; the page shows it only for a design not shown at all)
 *   P3Vec.flatQuiet(why)                 whether that reason is only logged (the design is shown flat, with no note)
 * Checked by p3-selftest.js.
 */
(function (root) {
  'use strict';
  const STEP = 17;           // p3-carve.js STEP, Proof3DCarve.Step
  const MAX_DEPTH = 16;      // a cubic is split at most this deep

  /* the add-on's path data (absolute M, L, C, Z, numbers separated by spaces; also commas and the lower-case forms, to be safe) */
  function parse(d) {
    const out = [];
    const tok = String(d || '').match(/[MmLlCcZzHhVv]|-?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?/g) || [];
    let i = 0, cmd = '', cur = null, x = 0, y = 0;
    const num = () => { const v = +tok[i++]; return isFinite(v) ? v : 0; };
    const isNum = () => i < tok.length && !/^[A-Za-z]$/.test(tok[i]);
    while (i < tok.length) {
      if (/^[A-Za-z]$/.test(tok[i])) cmd = tok[i++];
      const rel = cmd === cmd.toLowerCase(), C = cmd.toUpperCase();
      if (C === 'Z') { if (cur) { cur.closed = true; x = cur.start[0]; y = cur.start[1]; } cur = null; continue; }
      if (!isNum()) { i++; continue; }
      if (C === 'M') {
        const nx = num() + (rel ? x : 0), ny = num() + (rel ? y : 0);
        x = nx; y = ny; cur = { start: [x, y], segs: [], closed: false }; out.push(cur);
        cmd = rel ? 'l' : 'L';                       // more pairs after M are lines
      } else {
        if (!cur) { cur = { start: [x, y], segs: [], closed: false }; out.push(cur); }
        if (C === 'L') { const nx = num() + (rel ? x : 0), ny = num() + (rel ? y : 0); x = nx; y = ny; cur.segs.push({ t: 'L', p: [x, y] }); }
        else if (C === 'H') { x = num() + (rel ? x : 0); cur.segs.push({ t: 'L', p: [x, y] }); }
        else if (C === 'V') { y = num() + (rel ? y : 0); cur.segs.push({ t: 'L', p: [x, y] }); }
        else if (C === 'C') {
          const bx = rel ? x : 0, by = rel ? y : 0;
          const c1 = [num() + bx, num() + by], c2 = [num() + bx, num() + by], p = [num() + bx, num() + by];
          x = p[0]; y = p[1]; cur.segs.push({ t: 'C', c1, c2, p });
        } else i++;
      }
    }
    return out;
  }

  /* one cubic's points (not its start), split in two until its controls are within tol of its chord */
  function cubic(p0, c1, c2, p3, tol, out, depth) {
    const dx = p3[0] - p0[0], dy = p3[1] - p0[1], len = Math.hypot(dx, dy);
    const dist = q => len < 1e-12 ? Math.hypot(q[0] - p0[0], q[1] - p0[1]) : Math.abs((q[0] - p0[0]) * dy - (q[1] - p0[1]) * dx) / len;
    if (depth >= MAX_DEPTH || Math.max(dist(c1), dist(c2)) <= tol) { out.push([p3[0], p3[1]]); return; }
    const m = (a, b) => [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2];
    const a = m(p0, c1), b = m(c1, c2), c = m(c2, p3), ab = m(a, b), bc = m(b, c), mid = m(ab, bc);
    cubic(p0, a, ab, mid, tol, out, depth + 1);
    cubic(mid, bc, c, p3, tol, out, depth + 1);
  }

  /* a sub-path as points; tol in the path's own units */
  function flatten(sub, tol) {
    const t = tol > 0 ? tol : 0.01, pts = [[sub.start[0], sub.start[1]]];
    let at = sub.start;
    for (const s of sub.segs) {
      if (s.t === 'C') cubic(at, s.c1, s.c2, s.p, t, pts, 0);
      else pts.push([s.p[0], s.p[1]]);
      at = s.p;
    }
    return pts;
  }

  /* why a face is shown flat (the add-on could not read all of it), or null */
  function flatWhy(vec) {
    if (!vec) return { skipped: {}, partial: false };
    const sk = vec.skipped && typeof vec.skipped === 'object' ? vec.skipped : {};
    const any = Object.keys(sk).some(k => +sk[k] > 0);
    return any || vec.partial ? { skipped: sk, partial: !!vec.partial } : null;
  }

  /* whether a sub-path is filled (correctness review 2026-12-09): CorelDRAW paints the fill of closed paths only; a path
     whose last point is back on its first counts as closed too */
  function fillable(sub) {
    if (!sub) return false;
    if (sub.closed) return true;
    const n = sub.segs.length, e = n ? sub.segs[n - 1].p : null;
    return n > 1 && Math.abs(e[0] - sub.start[0]) < 1e-6 && Math.abs(e[1] - sub.start[1]) < 1e-6;
  }

  /* fillOnly: only the sub-paths that are filled (fillable) */
  function tracePath(cx, d, fillOnly) {
    cx.beginPath();
    for (const sub of parse(d)) {
      if (fillOnly && !fillable(sub)) continue;
      cx.moveTo(sub.start[0], sub.start[1]);
      for (const s of sub.segs) {
        if (s.t === 'C') cx.bezierCurveTo(s.c1[0], s.c1[1], s.c2[0], s.c2[1], s.p[0], s.p[1]);
        else cx.lineTo(s.p[0], s.p[1]);
      }
      if (sub.closed) cx.closePath();
    }
  }

  /* a path's box [x0, y0, x1, y1] (its points and curve controls: a little wide on a curve, as a fountain fill's box), or null */
  function pathBox(d) {
    let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
    const add = p => { if (p[0] < x0) x0 = p[0]; if (p[0] > x1) x1 = p[0]; if (p[1] < y0) y0 = p[1]; if (p[1] > y1) y1 = p[1]; };
    for (const sub of parse(d)) { add(sub.start); for (const s of sub.segs) { if (s.c1) { add(s.c1); add(s.c2); } add(s.p); } }
    return x0 <= x1 ? [x0, y0, x1, y1] : null;
  }

  /* leaf shine (owner 2026-12-15: "The leaf is also not shiny any more on the 3D proof"): a CorelDRAW linear fountain at angle
     degrees (counter-clockwise, y up) runs across the shape's box through its middle, from its start colour to its end one
     (FillsPaints.Put: leaf at 45 degrees, no pad). -> [x0, y0, x1, y1] in the box's units */
  function gradLine(box, angle) {
    const a = (+angle || 0) * Math.PI / 180, ux = Math.cos(a), uy = Math.sin(a);
    const cx = (box[0] + box[2]) / 2, cy = (box[1] + box[3]) / 2;
    const half = (Math.abs(ux) * (box[2] - box[0]) + Math.abs(uy) * (box[3] - box[1])) / 2;
    return [cx - ux * half, cy - uy * half, cx + ux * half, cy + uy * half];
  }

  /* the shape's gradient on cx (stops from FaceVector.cs, positions 0..100), or null when it has none or cx cannot make one */
  function gradStyle(cx, s) {
    const g = s && s.grad;
    if (!g || !Array.isArray(g.stops) || g.stops.length < 2 || typeof cx.createLinearGradient !== 'function') return null;
    const box = pathBox(s.d);
    if (!box) return null;
    const L = gradLine(box, g.angle);
    const lg = cx.createLinearGradient(L[0], L[1], L[2], L[3]);
    let n = 0;
    for (const st of g.stops) {
      if (!Array.isArray(st) || typeof st[0] !== 'string' || !/^#[0-9a-fA-F]{6}$/.test(st[0])) continue;
      try { lg.addColorStop(Math.max(0, Math.min(1, (+st[1] || 0) / 100)), st[0]); n++; } catch (e) { /* that stop is left out */ }
    }
    return n >= 2 ? lg : null;
  }

  /* leaf with no carving (the design shown flat, or "Show the engraving carved in 3D" off): its metal and roughness map from
     the shapes that are leaf (s.metal, or a metal class), drawn back to front as the mask is; G = roughness, B = metal, as
     P3Carve.metalRough. -> rgba (w x h x 4), or null when no shape is leaf */
  function metalMap(vec, w, h, m, rough) {
    const shapes = (vec && Array.isArray(vec.shapes)) ? vec.shapes : [];
    const cls = new Map(((vec && Array.isArray(vec.classes)) ? vec.classes : []).filter(c => c && c.metal).map(c => [c.id, true]));
    const isMetal = s => !!(s && (s.metal || (s.id > 0 && cls.get(s.id))));
    if (!shapes.some(isMetal)) return null;
    // ids 1 metal, 2 any other shape over it (a later shape hides the leaf under it); a drawn shadow is left out
    const two = { shapes: shapes.map(s => s && Object.assign({}, s, { id: s.shadow ? 0 : isMetal(s) ? 1 : 2 })) };
    const got = ids(two, w, h, m).ids;
    const out = new Uint8ClampedArray(w * h * 4), r0 = Math.round(Math.min(1, Math.max(0, rough == null ? 0.6 : rough)) * 255);
    let any = false;
    for (let i = 0; i < w * h; i++) {
      const metal = got[i] === 1, o = i * 4;
      if (metal) any = true;
      out[o] = 255; out[o + 1] = metal ? 64 : r0; out[o + 2] = metal ? 255 : 0; out[o + 3] = 255;
    }
    return any ? out : null;
  }

  /* the colour picture on the face's canvas (cx, cleared by the caller). r: P3Map.composeRect(fd, vec.box) (ppi, dx, dy, dh).
     fills: granite url -> loaded picture (or a function url -> picture), else the shape's own colour is used.
     opts.carve: the design is shown carved, so a sunk panel's drawn shadow is left off (the carving makes the real one). */
  function drawColour(cx, vec, r, fills, opts) {
    if (!cx || !vec || !Array.isArray(vec.shapes)) return 0;
    const carve = !!(opts && opts.carve);
    const pic = url => !url ? null : typeof fills === 'function' ? fills(url) : fills && (fills instanceof Map ? fills.get(url) : fills[url]);
    let n = 0;
    cx.save();
    cx.setTransform(r.ppi, 0, 0, -r.ppi, r.dx, r.dy + r.dh);
    cx.lineJoin = 'round';
    for (const s of vec.shapes) {
      if (!s || typeof s.d !== 'string' || !s.d) continue;
      if (s.shadow && carve) continue;
      cx.globalAlpha = typeof s.a === 'number' ? Math.max(0, Math.min(1, s.a)) : 1;
      let fillStyle = s.fill || null;
      // leaf shine (2026-12-15): a linear fountain (leaf's light and dark bands) is drawn as its gradient, not its average
      if (fillStyle && s.grad) fillStyle = gradStyle(cx, s) || fillStyle;
      const g = s.granite, img = g && pic(g.url);
      if (img && typeof cx.createPattern === 'function') {
        const p = cx.createPattern(img, 'repeat');
        const iw = img.naturalWidth || img.width || 1, ih = img.naturalHeight || img.height || 1;
        const tw = +g.tileIn > 0 ? +g.tileIn : 12, th = +g.tileH > 0 ? +g.tileH : tw * ih / iw;
        if (p && typeof p.setTransform === 'function' && typeof DOMMatrix !== 'undefined') p.setTransform(new DOMMatrix().scale(tw / iw, th / ih));
        if (p) fillStyle = p;
      }
      const line = s.line && s.line.color && +s.line.w > 0 ? s.line : null;
      const stroke = () => { if (!line) return; cx.lineWidth = +line.w; cx.strokeStyle = line.color; cx.stroke(); };
      const traceLine = () => { if (line) tracePath(cx, s.d, false); };
      if (line && line.behind) { traceLine(); stroke(); }
      if (fillStyle) { tracePath(cx, s.d, true); cx.fillStyle = fillStyle; cx.fill(s.rule === 'nonzero' ? 'nonzero' : 'evenodd'); }
      if (line && !line.behind) { traceLine(); stroke(); }
      n++;
    }
    cx.restore();
    return n;
  }

  /* fills one polygon set into ids (pixel centres, no anti-aliasing): polys [[[x, y] ...] ...] in pixels. rule 'nonzero'
     (a font's letters, correctness review 2026-12-09: overlapping strokes are not holes) or even-odd (any other value) */
  function scanFill(ids, w, h, polys, id, rule) {
    const nonzero = rule === 'nonzero';
    const edges = [];
    let y0 = Infinity, y1 = -Infinity;
    for (const pts of polys) {
      for (let i = 0; i < pts.length; i++) {
        const a = pts[i], b = pts[(i + 1) % pts.length];
        if (a[1] === b[1]) continue;
        const lo = a[1] < b[1] ? a : b, hi = a[1] < b[1] ? b : a;
        edges.push({ ylo: lo[1], yhi: hi[1], x: lo[0], k: (hi[0] - lo[0]) / (hi[1] - lo[1]), dir: b[1] > a[1] ? 1 : -1 });
        y0 = Math.min(y0, lo[1]); y1 = Math.max(y1, hi[1]);
      }
    }
    if (!edges.length) return;
    const r0 = Math.max(0, Math.ceil(y0 - 0.5)), r1 = Math.min(h - 1, Math.floor(y1 - 0.5));
    edges.sort((p, q) => p.ylo - q.ylo);
    let next = 0;
    const active = [], xs = [];
    for (let row = r0; row <= r1; row++) {
      const yc = row + 0.5;
      while (next < edges.length && edges[next].ylo <= yc) active.push(edges[next++]);
      xs.length = 0;
      for (let i = active.length - 1; i >= 0; i--) {
        const e = active[i];
        if (e.yhi <= yc) { active.splice(i, 1); continue; }
        if (e.ylo <= yc) xs.push({ x: e.x + (yc - e.ylo) * e.k, dir: e.dir });
      }
      xs.sort((p, q) => p.x - q.x);
      const base = row * w;
      const span = (x0, x1) => {
        const a = Math.max(0, Math.ceil(x0 - 0.5)), b = Math.min(w - 1, Math.ceil(x1 - 0.5) - 1);
        for (let x = a; x <= b; x++) ids[base + x] = id;
      };
      if (!nonzero) { for (let i = 0; i + 1 < xs.length; i += 2) span(xs[i].x, xs[i + 1].x); continue; }
      let wind = 0, from = 0;
      for (const c of xs) {
        const was = wind;
        wind += c.dir;
        if (was === 0 && wind !== 0) from = c.x;
        else if (was !== 0 && wind === 0) span(from, c.x);
      }
    }
  }

  /* the carving mask from the vectors: each shape (back to front, a later one over an earlier one) writes its class id on the
     pixels it covers (its fill rule, closed sub-paths only; its outline pen too); a drawn shadow (id 0) is left off.
     -> { gray, alpha, ids } */
  function ids(vec, w, h, m) {
    const out = new Uint8Array(w * h);
    const ppi = m && m.ppi > 0 ? m.ppi : 1, ox = (m && m.ox) || 0, oy = m && typeof m.oy === 'number' ? m.oy : h;
    const px = p => [ox + p[0] * ppi, oy - p[1] * ppi];
    for (const s of (vec && vec.shapes) || []) {
      if (!s || !(s.id > 0) || typeof s.d !== 'string') continue;
      const subs = parse(s.d), tol = 0.25 / ppi;
      const flat = subs.map(sub => flatten(sub, tol));
      const id = Math.min(255, s.id);
      if (s.fill || s.granite) scanFill(out, w, h, flat.filter((pts, j) => fillable(subs[j])).map(pts => pts.map(px)), id, s.rule === 'nonzero' ? 'nonzero' : 'evenodd');
      const line = s.line && +s.line.w > 0 ? +s.line.w : 0;
      if (line) {
        // the outline pen: a band of the pen's width along each segment (each band filled on its own)
        const half = line / 2;
        flat.forEach((pts, j) => {
          const n = subs[j].closed ? pts.length : pts.length - 1;
          for (let i = 0; i < n; i++) {
            const a = pts[i], b = pts[(i + 1) % pts.length], dx = b[0] - a[0], dy = b[1] - a[1], l = Math.hypot(dx, dy);
            if (l < 1e-12) continue;
            const nx = -dy / l * half, ny = dx / l * half, ex = dx / l * half, ey = dy / l * half;
            scanFill(out, w, h, [[[a[0] + nx - ex, a[1] + ny - ey], [b[0] + nx + ex, b[1] + ny + ey], [b[0] - nx + ex, b[1] - ny + ey], [a[0] - nx - ex, a[1] - ny - ey]].map(px)], id);
          }
        });
      }
    }
    const gray = new Uint8Array(w * h), alpha = new Uint8Array(w * h);
    for (let i = 0; i < w * h; i++) { gray[i] = Math.min(255, out[i] * STEP); alpha[i] = out[i] ? 255 : 0; }
    return { gray, alpha, ids: out };
  }

  /* why a face is flat, in words (owner test 2026-12-09: a plain Family name was said to have "a picture, a PowerClip or an
     effect"). The add-on's skipped kinds (Proof3D\FaceVector.cs, FaceVectorPure.SkipKinds): what the 3D view could not read.
     The text kinds name their own reason; textpage is a text read only while its face page is in front (or, with the stone's
     page in front, from its linked copy when that is surely in step): clicking its face page tab always reads it. */
  const SKIP_SAYS = {
    bitmap: 'a picture', powerclip: 'a PowerClip', effect: 'an effect', texture: 'a texture fill', shape: 'a shape it cannot read',
    text: 'a text that could not be read', textfit: 'a text whose letters could not be matched to its font', textpath: 'a text fitted to a path', texteffect: 'a text with an envelope, a perspective or another text effect',
    textframe: 'a paragraph text (in a frame; Convert to Artistic Text in CorelDRAW reads it)', textfont: 'a text whose font could not be used (the live 3D view reads only fonts installed in Windows)'
  };
  const kindsOf = sk => Object.keys(sk || {}).filter(k => +sk[k] > 0);
  /* whether a text the live view could not read was left off (not textpage: that one says to click the page tab) */
  const TEXT_KINDS = ['text', 'textfit', 'textpath', 'texteffect', 'textframe', 'textfont'];
  const textLost = sk => TEXT_KINDS.some(k => +(sk || {})[k] > 0);
  /* the note of a face drawn from vectors that could not all be read (pure; sb-corel.js dropText and p3-map.js vecNote) */
  function flatNote(label, why) {
    const lab = label || 'Face', sk = (why && why.skipped) || {}, ks = kindsOf(sk);
    if (+sk.back > 0) return lab + ' design not shown: CorelDRAW could not read it while its face page is not in front. Click the ' + lab + ' page tab in CorelDRAW to see it.';
    if (!ks.length) return lab + ' design shown flat: it is too detailed for the live 3D view.';
    const says = ks.filter(k => SKIP_SAYS[k]).map(k => SKIP_SAYS[k]);
    // owner 2026-12-15 ("When I scale text up it is not showing on the monument face"): lettering left off says so plainly
    let t = lab + (textLost(sk) ? ' lettering not shown on the 3D view:' : ' design shown flat:');
    if (says.length) t += ' it has ' + (says.length === 1 ? says[0] : says.slice(0, -1).join(', ') + ' and ' + says[says.length - 1]) + ', which the live 3D view cannot read.';
    if (+sk.textpage > 0) t += ' ' + (says.length ? 'Its' : 'its') + ' lettering can only be read while the ' + lab + ' page is in front in CorelDRAW: click the ' + lab + ' page tab to see it.';
    return t;
  }

  /* owner, 2026-12-10 ("we also can remove the button and yellow text for make picture the old way"): whether a design the
     vectors could not all show says nothing on the page (pure): it is shown flat and only the log says why. One that is not
     shown at all (its face page behind: skipped.back), or whose lettering is missing until its page is in front
     (skipped.textpage), still says to click its page tab. Owner 2026-12-15 ("When I scale text up it is not showing on
     the monument face"): lettering the live view could not read is never left off in silence either. */
  function flatQuiet(why) {
    return !!why && !(why.skipped && (+why.skipped.back > 0 || +why.skipped.textpage > 0 || textLost(why.skipped)));
  }

  root.P3Vec = { STEP, parse, flatten, fillable, drawColour, ids, flatWhy, scanFill, flatNote, flatQuiet, pathBox, gradLine, metalMap };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.P3Vec;
})(typeof window !== 'undefined' ? window : globalThis);
