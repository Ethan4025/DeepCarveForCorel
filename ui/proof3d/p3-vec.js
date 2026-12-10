/* DeepCarve 3D views: a face design drawn from its VECTORS (design 2026-12-09, owner: "It crashed when I tried to put text on
 * the tablet"; CorelDRAW closed right after the automatic refresh copied the design into a temporary document). The add-on
 * now only reads each design shape where it is (Proof3D\FaceVector.cs) and sends:
 *   vec: { v: 1, box: [0, 0, w, h], hash, partial, shapes: [{ d, rule, fill, granite, a, line, id, src, shadow }] (back to
 *          front), classes: [{ id, cls, profile, depth, metal }], skipped: { bitmap, powerclip, effect, texture, shape, text,
 *          textfit, textpath, texteffect, textframe, textfont, textpage, back } }
 * in inches, y up, from the face outline's bottom-left. This file draws the colour picture on the face's canvas and makes the
 * carving mask (class ids, the same as the add-on's old mask PNG: gray = id * 17) with no canvas, so it runs in node too.
 *   P3Vec.parse(d)                       sub-paths [{ start: [x, y], segs: [{ t: 'L', p } | { t: 'C', c1, c2, p }], closed }]
 *   P3Vec.flatten(sub, tol)              the sub-path as points [[x, y] ...] (cubics split until within tol)
 *   P3Vec.drawColour(cx, vec, r, fills, opts)   the picture on a 2D context (r: P3Map.composeRect of vec.box)
 *   P3Vec.ids(vec, w, h, m)              { gray, alpha } of w x h pixels (m: { ppi, ox, oy }: pixel = ox + x * ppi, oy - y * ppi)
 *   P3Vec.flatWhy(vec)                   null, or why the face is shown flat ({ skipped, partial })
 *   P3Vec.flatNote(label, why)           that reason in words (the note under the 3D views)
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

  /* the button under the 3D view (design 2026-12-09): a face the vectors could not show whole can have its picture made the
     old way (faceArtPicture, only on a click). pics: Map 'stone|key' -> { hash, art } (the vec hash when it was clicked, the
     picture's art). An art whose design did not change since (the same hash) is shown from its picture; one that changed
     drops its picture (the vectors again). -> the arts to dress (pics is pruned in place) */
  const PICTURE_WARN = 'CorelDRAW has closed while doing this before. Save your drawing first.';
  function withPictures(arts, pics, stone) {
    if (!pics || !pics.size) return arts || [];
    return (arts || []).map(a => {
      const k = (a.stone || stone || '') + '|' + a.key, p = pics.get(k);
      if (!p || !a.vec) return a;
      if (p.hash !== a.vec.hash) { pics.delete(k); return a; }
      return Object.assign({}, p.art, { stone: a.stone || p.art.stone, key: a.key, label: a.label || p.art.label });
    });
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
  /* the kinds the picture the old way can show (it copies the design while its face page is in front) */
  const OLD_WAY = ['bitmap', 'powerclip', 'effect', 'texture', 'shape', 'text', 'textfit', 'textpath', 'texteffect', 'textframe', 'textfont'];
  const kindsOf = sk => Object.keys(sk || {}).filter(k => +sk[k] > 0);
  /* whether Make picture the old way is offered for a face shown flat (pure): not for a face only unread because its page
     is not in front (the old way needs that page in front too, so the note says to click its tab instead) */
  function oldWayHelps(why) {
    if (!why) return false;
    const ks = kindsOf(why.skipped);
    if (!ks.length) return !!why.partial;
    return ks.some(k => OLD_WAY.indexOf(k) >= 0);
  }
  /* the note of a face drawn from vectors that could not all be read (pure; sb-corel.js dropText and p3-map.js vecNote) */
  function flatNote(label, why) {
    const lab = label || 'Face', sk = (why && why.skipped) || {}, ks = kindsOf(sk);
    if (+sk.back > 0) return lab + ' design not shown: CorelDRAW could not read it while its face page is not in front. Click the ' + lab + ' page tab in CorelDRAW to see it.';
    if (!ks.length) return lab + ' design shown flat: it is too detailed for the live 3D view.' + (why && why.partial ? ' Click Make picture the old way to see all of it.' : '');
    const says = ks.filter(k => SKIP_SAYS[k]).map(k => SKIP_SAYS[k]);
    let t = lab + ' design shown flat:';
    if (says.length) t += ' it has ' + (says.length === 1 ? says[0] : says.slice(0, -1).join(', ') + ' and ' + says[says.length - 1]) + ', which the live 3D view cannot read.';
    if (+sk.textpage > 0) t += ' ' + (says.length ? 'Its' : 'its') + ' lettering can only be read while the ' + lab + ' page is in front in CorelDRAW: click the ' + lab + ' page tab to see it.';
    if (oldWayHelps(why)) t += ' Click Make picture the old way to see it.';
    return t;
  }

  /* the faces dress showed flat or left off for the vectors (reason 'vector'), each once: [{ stone, key, label }]. A face the
     old way cannot help (only unread while its page is not in front) is left out, so no button is offered for it */
  function flatFaces(dropped, stone) {
    const seen = new Set(), out = [];
    for (const d of dropped || []) {
      if (!d || d.reason !== 'vector' || !d.key) continue;
      if (d.detail && d.detail.skipped && !oldWayHelps(d.detail)) continue;
      const k = (stone || '') + '|' + d.key;
      if (seen.has(k)) continue;
      seen.add(k); out.push({ stone: stone || '', key: d.key, label: d.label || d.key });
    }
    return out;
  }

  root.P3Vec = { STEP, parse, flatten, fillable, drawColour, ids, flatWhy, scanFill, withPictures, flatFaces, flatNote, oldWayHelps, PICTURE_WARN };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.P3Vec;
})(typeof window !== 'undefined' ? window : globalThis);
