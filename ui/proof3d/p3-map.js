/* DeepCarve 3D Proof: each face page's design on its side of the stone (batch p3b, docs\Proof3D.md).
 * The add-on gives a picture of each face page's design and where it sits on the face (Proof3D\Proof3DArt.cs:
 * rect = [x, y, w, h] in inches from the face outline's bottom-left, y up). The face itself comes from the Shape Builder
 * that built the stone (SBCore.facesSVG(...).facets): the same laid-flat face the face page was made from, so the
 * picture lands exactly where it was drawn. A point (u, v) of the laid-flat face is put on the stone the way the Shape
 * Builder's own faceToWorld does it (sb-app.js): the face's piece o under u, the source point (u - o.x + o.x0, v + o.y0),
 * then o.src.cap(point) for a flat face (front, back, ends, a flat top) or the strip's quads (o.src.quads: p2 on the
 * page, p3 on the stone) for a sloping or curved one; plus the part's place f.pos. A wing face has neither in the
 * Shape Builder: it is given the front's cap on the wing's own plane (wingCap). Rock pitch, and a face with neither,
 * are left plain, with a note. Since round 14 an edge strip (the narrow face round a chamfered edge) comes with its quads
 * and "exact": a straight chamfer (exact true) carries its design, a rounded or ogee edge (exact false) stays plain.
 * The pure part (no three.js, no page) is checked by p3-selftest.js in node:
 *   P3Map.facetData(f)                       // a plain copy of one Shape Builder facet (keeps its cap function)
 *   P3Map.pointOnStone(fd, u, v)             // [x, y, z]: where (u, v) of the laid-flat face is on the stone
 *   P3Map.overlay(fd, tri)                   // { pos, uv, nrm } triangles over the face, pushed out 0.02 in, or { none }
 *   P3Map.composeRect(fd, rect, ppi)          // where the picture goes on the face's canvas (y flipped)
 *   P3Map.aligned(boxA, boxB, tol)           // the overlay sits on the stone's own face
 *   P3Map.alignedIn(boxA, boxB, out, tol)    // the same for a face made of several pieces under one key (winged back)
 *   P3Map.wingCap(fd, faces, wingBox)        // a wing face made able to carry a design (the front's cap, set in)
 * The three.js part (in the docker): P3Map.dress(T, built, arts, opts) -> notes.
 * Carving (owner, 2026-12-09: "sink the text ... into the model to make the text look more real"): a design that comes with a
 * mask (art.carve, Proof3DCarve.cs) gets a normal map, an occlusion map and, for leaf, a metal map made by p3-carve.js, so
 * its letters and panels are lit as cut into the face (or raised); the stone's own mesh is not changed. A mask that cannot
 * be read leaves the design flat, with a note.
 * Leaf shine (owner, 2026-12-15: "The leaf is also not shiny any more on the 3D proof"): leaf is whole metal and reflects a
 * surroundings picture made here (P3Map.envPixels: sky, ground, soft lights; P3Map.leafEnv), carved or flat; a design with
 * no leaf is lit as before.
 */
(function (root) {
  'use strict';
  const PUSH = 0.02;          // the design sits 0.02 in (0.5 mm) off the face, so it never flickers into the stone
  const SIZE_TOL = 0.02;      // the face page's face and the stone's face must be this close in size (inches)
  const ALIGN_TOL = 0.05;     // the design's box and the stone face's box must be this close (inches, plus PUSH)
  const MAX_PX = 2048, MAX_PPI = 150;

  const sub3 = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
  const cross3 = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
  const dot3 = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
  const unit3 = a => { const l = Math.hypot(a[0], a[1], a[2]) || 1; return [a[0] / l, a[1] / l, a[2] / l]; };
  const pt = q => ({ x: +q.x, y: +q.y });

  /* a plain copy of one facet of SBCore.facesSVG(e, parts).facets: what the overlay needs, nothing of the page around it */
  function facetData(f) {
    if (!f || !Array.isArray(f.items)) return null;
    return {
      key: String(f.key || ''), name: String(f.name || ''), look: String(f.look || ''), w: +f.w, h: +f.h,
      pos: Array.isArray(f.pos) ? f.pos.slice(0, 3).map(Number) : [0, 0, 0],
      items: f.items.map(o => {
        const s = o.src || {};
        // round 14 (owner, 2026-12-08): an edge strip (a chamfer round the face, sb-flatten.js runs()) now comes with its
        // quads and says whether laying it flat is exact. Only an exact one (a straight chamfer) carries a design; a
        // rounded or ogee edge (exact false) stays plain with a note, until its curve is sampled (docs\Later.md). A
        // sloping or curved face that does not say (no "exact") is mapped by its quads as before.
        const strip = Object.prototype.hasOwnProperty.call(s, 'exact');
        const exact = strip ? s.exact === true : null;
        const kind = typeof s.cap === 'function' ? 'cap' : Array.isArray(s.quads) && s.quads.length && exact !== false ? 'quads' : 'none';
        return {
          x: +o.x, w: +o.w, h: +o.h, x0: +o.x0, y0: +o.y0, kind, exact,
          poly: (s.poly || []).map(pt), holes: (s.holes || []).map(hh => hh.map(pt)),
          cap: kind === 'cap' ? s.cap : null, n: Array.isArray(s.n) ? s.n.slice(0, 3) : [0, 0, 1],
          quads: kind === 'quads' ? s.quads.map(q => ({ p2: q.p2.map(pt), p3: q.p3.map(p => p.slice(0, 3).map(Number)) })) : null,
          C: Array.isArray(s.C) ? s.C.slice(0, 3) : [0, 0, 0]
        };
      })
    };
  }

  /* the laid-flat face's (u, v) for a source point of piece o, and back */
  const toPage = (o, q) => [q.x - o.x0 + o.x, q.y - o.y0];
  const toSource = (o, u, v) => ({ x: u - o.x + o.x0, y: v + o.y0 });

  function itemAt(fd, u) {
    return fd.items.find(i => u >= i.x - 1e-6 && u <= i.x + i.w + 1e-6)
      || fd.items.reduce((b, i) => Math.abs(u - (i.x + i.w / 2)) < Math.abs(u - (b.x + b.w / 2)) ? i : b);
  }

  /* where (u, v) of the laid-flat face is on the stone (the Shape Builder's faceToWorld, for the checks); null when the
     face cannot carry a design */
  function pointOnStone(fd, u, v) {
    if (!fd || !fd.items.length) return null;
    const o = itemAt(fd, u), p = toSource(o, u, v), P0 = fd.pos;
    let w = null;
    if (o.kind === 'cap') w = o.cap(p);
    else if (o.kind === 'quads') {
      let best = null;
      o.quads.forEach(q => [[0, 1, 2], [0, 2, 3]].forEach(t => {
        const a = q.p2[t[0]], b = q.p2[t[1]], c = q.p2[t[2]], den = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
        if (Math.abs(den) < 1e-12) return;
        const l1 = ((b.y - c.y) * (p.x - c.x) + (c.x - b.x) * (p.y - c.y)) / den, l2 = ((c.y - a.y) * (p.x - c.x) + (a.x - c.x) * (p.y - c.y)) / den, l3 = 1 - l1 - l2;
        const off = Math.max(0, -l1, -l2, -l3);
        if (!best || off < best.off) best = { off, l: [l1, l2, l3], A: q.p3[t[0]], B: q.p3[t[1]], C: q.p3[t[2]] };
      }));
      if (best) w = [0, 1, 2].map(k => best.l[0] * best.A[k] + best.l[1] * best.B[k] + best.l[2] * best.C[k]);
    }
    return w ? [w[0] + P0[0], w[1] + P0[1], w[2] + P0[2]] : null;
  }

  /* the triangles that carry the design: each piece of the face triangulated on the page and put on the stone, every
     triangle turned to face out of the stone and pushed PUSH out along its normal. tri(contour, holes) -> [[a, b, c]]
     (three.js ShapeUtils.triangulateShape in the docker; it may change the arrays it is given, so copies are passed).
     -> { pos: [x, y, z ...], uv: [u, v ...], nrm: [x, y, z ...], count } (not indexed), or { none: true } */
  function overlay(fd, tri) {
    if (!fd || !fd.items.length || !(fd.w > 0) || !(fd.h > 0)) return { none: true };
    if (fd.items.some(o => o.kind === 'none')) return { none: true };
    const pos = [], uv = [], nrm = [], P0 = fd.pos;
    function add(A, B, C, ua, ub, uc, out) {
      let n = cross3(sub3(B, A), sub3(C, A));
      if (Math.hypot(n[0], n[1], n[2]) < 1e-12) return;
      if (dot3(n, out) < 0) { const t = B; B = C; C = t; const s = ub; ub = uc; uc = s; n = n.map(k => -k); }
      n = unit3(n);
      [[A, ua], [B, ub], [C, uc]].forEach(([p, q]) => {
        pos.push(p[0] + P0[0] + n[0] * PUSH, p[1] + P0[1] + n[1] * PUSH, p[2] + P0[2] + n[2] * PUSH);
        uv.push(q[0] / fd.w, q[1] / fd.h);
        nrm.push(n[0], n[1], n[2]);
      });
    }
    for (const o of fd.items) {
      if (o.kind === 'cap') {
        const contour = o.poly.map(pt), holes = o.holes.map(hh => hh.map(pt));
        const faces = tri(contour, holes) || [];
        const all = contour.concat(...holes);
        faces.forEach(f => {
          const a = all[f[0]], b = all[f[1]], c = all[f[2]];
          if (!a || !b || !c) return;
          add(o.cap(a), o.cap(b), o.cap(c), toPage(o, a), toPage(o, b), toPage(o, c), o.n);
        });
      } else {
        o.quads.forEach(q => [[0, 1, 2], [0, 2, 3]].forEach(t => {
          const A = q.p3[t[0]], B = q.p3[t[1]], C = q.p3[t[2]];
          const mid = [(A[0] + B[0] + C[0]) / 3, (A[1] + B[1] + C[1]) / 3, (A[2] + B[2] + C[2]) / 3];
          add(A, B, C, toPage(o, q.p2[t[0]]), toPage(o, q.p2[t[1]]), toPage(o, q.p2[t[2]]), sub3(mid, o.C));
        }));
      }
    }
    return pos.length ? { pos, uv, nrm, count: pos.length / 3 } : { none: true };
  }

  /* the canvas for one face (exactly the face, transparent) and where the design's picture goes on it, in pixels: the
     canvas's top row is the face's top (v = h), so y is flipped */
  function composeRect(fd, rect, ppi) {
    const k = ppi || Math.min(MAX_PX / Math.max(fd.w, fd.h, 0.01), MAX_PPI);
    const cw = Math.max(1, Math.round(fd.w * k)), ch = Math.max(1, Math.round(fd.h * k));
    const [x, y, w, h] = rect;
    return { cw, ch, ppi: k, dx: x * k, dy: (fd.h - (y + h)) * k, dw: w * k, dh: h * k };
  }

  function boxOf(pos) {
    const min = [Infinity, Infinity, Infinity], max = [-Infinity, -Infinity, -Infinity];
    for (let i = 0; i < pos.length; i += 3) for (let k = 0; k < 3; k++) { min[k] = Math.min(min[k], pos[i + k]); max[k] = Math.max(max[k], pos[i + k]); }
    return { min, max };
  }

  /* the overlay's box sits on the stone face's own box (both [x, y, z] min / max) */
  function aligned(a, b, tol) {
    const t = tol == null ? ALIGN_TOL + PUSH : tol;
    if (!a || !b) return false;
    for (let k = 0; k < 3; k++) if (!(Math.abs(a.min[k] - b.min[k]) <= t && Math.abs(a.max[k] - b.max[k]) <= t)) return false;
    return true;
  }

  /* for a face whose box on the stone is made of several pieces under one key (a winged back: the main back and the
     wing backs set in behind it, sb-3d.js): the overlay sits inside that box, and on its outer side along the face's
     outward normal out ([x, y, z], or null for a curved face) */
  function alignedIn(a, b, out, tol) {
    const t = tol == null ? ALIGN_TOL + PUSH : tol;
    if (!a || !b) return false;
    for (let k = 0; k < 3; k++) {
      if (!(a.min[k] >= b.min[k] - t && a.max[k] <= b.max[k] + t)) return false;
      if (out && out[k] > 0.5 && !(Math.abs(a.max[k] - b.max[k]) <= t)) return false;
      if (out && out[k] < -0.5 && !(Math.abs(a.min[k] - b.min[k]) <= t)) return false;
    }
    return true;
  }

  /* the face's outward normal when every piece is flat with the same normal, else null */
  function outOf(fd) {
    if (!fd || !fd.items.length || fd.items.some(o => o.kind !== 'cap')) return null;
    const n = fd.items[0].n;
    return fd.items.every(o => o.n.every((v, k) => Math.abs(v - n[k]) < 1e-9)) ? n : null;
  }

  /* a wing face (key ending .wingL / .wingR, sb-flatten.js: laid flat with no cap) given the front's own cap, on the
     wing's plane: the wing's outline is drawn in the front's frame (sb-app.js), and the wing sits flat, set in from the
     front (sb-3d.js: z = W/2 - rd). box: the wing's own box on the stone (P3Engine.build keyBoxes), which gives that
     plane; it must be flat and face the front. -> a copy of fd that can carry a design, or null */
  function wingCap(fd, faces, box) {
    if (!fd || !/\.wing[LR]$/.test(fd.key) || !fd.items.length || fd.items.some(o => o.kind !== 'none')) return null;
    if (!box || !(Math.abs(box.max[2] - box.min[2]) <= 1e-3)) return null;
    const front = (faces || []).find(f => f && f.key === fd.key.replace(/\.wing[LR]$/, '.front'));
    const fo = front && front.items.find(o => o.kind === 'cap' && o.n[2] > 0.5);
    if (!fo || front.pos.some((v, k) => Math.abs(v - fd.pos[k]) > 1e-9)) return null;
    const z = box.max[2] - fd.pos[2], fcap = fo.cap;
    const cap = q => { const p = fcap(q); return [p[0], p[1], z]; };
    return Object.assign({}, fd, { items: fd.items.map(o => Object.assign({}, o, { kind: 'cap', cap, n: [0, 0, 1] })) });
  }

  /* the face page key of a 3D mesh key (round 14, bridge A2): an assembly's meshes are keyed "uid|<part>.<face>" in the
     piece's own part ids; the face pages use the stone's part ids, "main" for the first die's parts (unchanged) and
     uid or uid-<part> for an added piece ("p2|main.front" -> "p2.front", "p2|wingL.front" -> "p2-wingL.front").
     A key with no "|" (every stone before round 14) is kept as it is. */
  function faceKey(k) {
    const s = String(k == null ? '' : k), bar = s.indexOf('|');
    if (bar < 0) return s;
    const uid = s.slice(0, bar), rest = s.slice(bar + 1);
    if (!uid || uid === 'main') return rest;
    const dot = rest.indexOf('.');
    if (dot <= 0) return rest;
    const part = rest.slice(0, dot);
    // already in the stone's ids (the builder may prefix a key it has renamed)
    if (part === uid || part.startsWith(uid + '-')) return rest;
    return (part === 'main' ? uid : uid + '-' + part) + rest.slice(dot);
  }

  /* each face key's box, mesh count and roughness on a built stone (moved here from p3-engine.js, owner 2026-12-08, so the
     Shape Builder's own 3D view lines the designs up the same way). group: the stone's meshes; keyOf: a mesh key -> its face
     page key (default faceKey; the builder's own view names the piece being worked on, whose keys have no "uid|").
     Boxes are in the group's own frame. -> { keyBoxes: { key: {min, max} }, keyParts: { key: n }, rough: { key: r } } */
  function keyInfo(T, group, keyOf) {
    const kOf = keyOf || faceKey, keyBoxes = {}, rough = {}, keyParts = {};
    group.updateMatrixWorld(true);
    const inv = new T.Matrix4().copy(group.matrixWorld).invert(), v = new T.Vector3();
    group.traverse(m => {
      if (!m.isMesh || !m.userData || !m.userData.key || m.userData.p3art) return;
      // owner, 2026-12-08: the walls of a hole through the stone (sb-3d.js, keyed "<face>~hole") run the stone's whole depth;
      // counted under the front they made its box as deep as the stone, so no design on a holed front ever lined up
      if (isHoleKey(m.userData.key)) return;
      const k = kOf(m.userData.key); if (!k || isHoleKey(k)) return;
      // every point, as Box3.setFromObject does (exact), in the group's own frame
      const to = new T.Matrix4().multiplyMatrices(inv, m.matrixWorld), pos = m.geometry && m.geometry.attributes && m.geometry.attributes.position;
      const b = new T.Box3();
      if (pos) for (let i = 0; i < pos.count; i++) b.expandByPoint(v.fromBufferAttribute(pos, i).applyMatrix4(to));
      if (b.isEmpty()) return;
      keyParts[k] = (keyParts[k] || 0) + 1;
      const o = keyBoxes[k];
      keyBoxes[k] = o ? { min: o.min.map((v, i) => Math.min(v, b.min.getComponent(i))), max: o.max.map((v, i) => Math.max(v, b.max.getComponent(i))) }
        : { min: b.min.toArray(), max: b.max.toArray() };
      if (m.material && typeof m.material.roughness === 'number' && rough[k] === undefined) rough[k] = m.material.roughness;
    });
    return { keyBoxes, keyParts, rough };
  }

  const isHoleKey = k => /~hole$/.test(String(k || ''));
  const sameSize = (fd, w, h) => !(typeof w === 'number' && Math.abs(fd.w - w) > SIZE_TOL) && !(typeof h === 'number' && Math.abs(fd.h - h) > SIZE_TOL);

  /* ------------------------------------------------------------ carving (p3-carve.js) */
  function carveLib() { return root.P3Carve || (typeof require === 'function' ? require('./p3-carve.js') : null); }
  function vecLib() { return root.P3Vec || (typeof require === 'function' ? require('./p3-vec.js') : null); }

  /* the note of a face drawn from vectors that could not all be read (design 2026-12-09): shown flat; the words are
     P3Vec.flatNote's, the same as the Shape Builder's (owner test 2026-12-09: plain lettering was said to be a picture) */
  function vecNote(label, why) {
    const V = vecLib();
    if (V && V.flatNote) return V.flatNote(label, why);
    return 'The ' + label + ' design could not all be read, so it is shown flat.';
  }

  /* the granite pictures a face's vectors name, loaded (a picture that does not load is left out: the shape's own colour) */
  async function vecFills(vec, load) {
    const urls = [...new Set(((vec && vec.shapes) || []).map(s => s && s.granite && s.granite.url).filter(u => typeof u === 'string' && u))];
    const got = new Map();
    for (const u of urls) { try { got.set(u, await load(u)); } catch (e) { /* the shape's own colour */ } }
    return got;
  }

  /* review 2026-12-09: the maps of a face depend only on its mask, its classes (depths), its place on the face's canvas and
     its roughness, never on the stone, so the Shape Builder's redraw after each edit (sb-corel.js artSoon) does not make
     them again (about 0.4 s a big face): the last CARVE_KEEP made are kept (pixels only; the textures are made each time,
     as the old ones are freed with their meshes) */
  const CARVE_KEEP = 6, carveKept = new Map();
  function carveKeyOf(carve, r, rough, w, h, mask) {
    const mw = mask && (mask.naturalWidth || mask.width), mh = mask && (mask.naturalHeight || mask.height);
    return JSON.stringify([carve && carve.mask, mw, mh, carve && carve.classes, r.cw, r.ch, r.dx, r.dy, r.dw, r.dh, r.ppi, rough, w, h, (carve && carve.open) || null,
      (carve && Array.isArray(carve.heat) && carve.heat.length) ? carve.heat : null]);
  }

  /* shape carving (owner 2026-12-15): the heatmap pictures of a face loaded ({ url, depth, at } from the add-on: at = [x, y,
     w, h] in inches from the lower left of the design's box, Proof3D\Proof3DArt.cs or FaceVector.cs). One that does not load
     is left out with a console note (the rest of the design still carves). -> [{ img, depth, at }] */
  async function loadHeat(heat, load) {
    const out = [];
    for (const h of (Array.isArray(heat) ? heat : [])) {
      if (!h || typeof h.url !== 'string' || !Array.isArray(h.at) || h.at.length !== 4 || !(+h.depth > 0)) continue;
      try { out.push({ img: await load(h.url), depth: Math.min(2, +h.depth), at: h.at.map(Number) }); }
      catch (e) { console.warn('3D Proof: a shape carving heatmap was not read', e && e.message); }
    }
    return out;
  }

  /* the heatmaps drawn at the maps' size (w x h, scale s of the face's canvas r) and read back as depths: inches, below 0
     where a heatmap is darker than white (dark = deep: depth at black), 0 elsewhere; the deeper of two overlapping ones.
     -> Float32Array, or null when none sinks anything */
  function heatField(opts, r, s, w, h, heat) {
    if (!Array.isArray(heat) || !heat.length) return null;
    const c = opts.canvas(); c.width = w; c.height = h;
    const x = c.getContext('2d');
    if (!x || typeof x.getImageData !== 'function') throw new Error('no canvas pixels');
    const H = new Float32Array(w * h), k = r.ppi * s, bottom = (r.dy + r.dh) * s;
    let any = false;
    for (const it of heat) {
      const [ax, ay, aw, ah] = it.at;
      if (!(aw > 0 && ah > 0)) continue;
      x.clearRect(0, 0, w, h);
      x.imageSmoothingEnabled = true;
      x.drawImage(it.img, r.dx * s + ax * k, bottom - (ay + ah) * k, aw * k, ah * k);
      const px = x.getImageData(0, 0, w, h).data;
      for (let i = 0; i < w * h; i++) {
        if (px[i * 4 + 3] < 128) continue;
        const v = -(1 - px[i * 4] / 255) * it.depth;
        if (v < H[i]) { H[i] = v; any = true; }
      }
    }
    return any ? H : null;
  }

  /* the textures of a carved design (three.js), each freed once: the design's own picture and its carving maps */
  function freeArt(mat) {
    if (!mat) return;
    const seen = new Set();
    ['map', 'normalMap', 'aoMap', 'roughnessMap', 'metalnessMap'].forEach(k => {
      const t = mat[k];
      if (t && !seen.has(t) && typeof t.dispose === 'function') { seen.add(t); t.dispose(); }
    });
  }

  /* the carving maps of one face design, made on canvases the size of the face's canvas r (or smaller, P3Carve.scaleFor).
     mask: the loaded mask picture; carve: { classes }; cv: the face's colour canvas (darkened a little in the cuts here, so
     the look holds where a viewer ignores occlusion). -> { normal, ao, mr, stats, w, h } (three.js CanvasTextures), or throws */
  function carveMaps(T, opts, r, mask, carve, cv, rough, heat) {
    const K = carveLib();
    if (!K) throw new Error('p3-carve.js is not loaded');
    const s = K.scaleFor(r.cw, r.ch), w = Math.max(1, Math.round(r.cw * s)), h = Math.max(1, Math.round(r.ch * s));
    const key = carveKeyOf(carve, r, rough, w, h, mask);
    // the mask picture drawn at the maps' size and read back (only when the maps are not kept already)
    const decode = () => {
      const mc = opts.canvas(); mc.width = w; mc.height = h;
      const mx = mc.getContext('2d');
      if (!mx || typeof mx.getImageData !== 'function' || typeof mx.putImageData !== 'function') throw new Error('no canvas pixels');
      mx.clearRect(0, 0, w, h);
      mx.imageSmoothingEnabled = false;                      // class ids are never blended
      mx.drawImage(mask, r.dx * s, r.dy * s, r.dw * s, r.dh * s);
      const px = mx.getImageData(0, 0, w, h).data, gray = new Uint8Array(w * h), alpha = new Uint8Array(w * h);
      for (let i = 0; i < w * h; i++) { gray[i] = px[i * 4]; alpha[i] = px[i * 4 + 3]; }
      return { gray, alpha };
    };
    return carveMapsFrom(T, opts, r, decode, null, w, h, carve.classes, cv, rough, key, carve.open, heat);
  }

  /* the carving maps from class ids already decoded (gray, alpha: w x h bytes; gray may be a function giving { gray, alpha },
     called only when the maps of this key are not kept): the mask picture's (carveMaps) or the vectors' (P3Vec.ids, design
     2026-12-09). key: the cache key (the same face drawn again with nothing changed reuses its maps). open: the borders of
     the face a wrapped band carries on across (["left", ...]: no wall there; docs\BandBuilder-Plan.md B5 step 9,
     2026-12-14); the caller puts them in the key. -> as carveMaps */
  function carveMapsFrom(T, opts, r, gray, alpha, w, h, classes, cv, rough, key, open, heat) {
    const K = carveLib();
    if (!K) throw new Error('p3-carve.js is not loaded');
    const s = K.scaleFor(r.cw, r.ch);           // the same scale the caller made w x h at
    let m = key != null ? carveKept.get(key) : null;
    if (m) { carveKept.delete(key); carveKept.set(key, m); }
    else {
      if (typeof gray === 'function') { const g = gray(); gray = g.gray; alpha = g.alpha; }
      const b = K.build(gray, alpha, w, h, classes, 1 / (r.ppi * s), { rough, open: Array.isArray(open) ? open : null, heat: heatField(opts, r, s, w, h, heat) });
      m = { normal: b.normal, ao: b.ao, aoVals: b.aoVals, mr: b.mr, stats: b.stats };
      if (key != null) {
        carveKept.set(key, m);
        while (carveKept.size > CARVE_KEEP) carveKept.delete(carveKept.keys().next().value);
      }
    }
    const aoShare = 1 - (K.AO_MAP == null ? 0.5 : K.AO_MAP);
    const tex = rgba => {
      const c = opts.canvas(); c.width = w; c.height = h;
      const x = c.getContext('2d'), im = x.createImageData(w, h); im.data.set(rgba); x.putImageData(im, 0, 0);
      const t = new T.CanvasTexture(c); t.wrapS = t.wrapT = T.ClampToEdgeWrapping; t.anisotropy = 4;
      return t;
    };
    // the cuts' floors a little darker in the design's own colours: the share of the occlusion the ao map does not carry
    // (P3Carve.AO_MAP), so a viewer that reads the map darkens the cuts once, not twice
    try {
      const cx = cv.getContext('2d'), cd = cx.getImageData(0, 0, r.cw, r.ch), d = cd.data;
      for (let y = 0; y < r.ch; y++) {
        const my = Math.min(h - 1, Math.floor(y * s)) * w;
        for (let x = 0; x < r.cw; x++) {
          const o = (y * r.cw + x) * 4; if (!d[o + 3]) continue;
          const k = 1 - aoShare * (1 - m.aoVals[my + Math.min(w - 1, Math.floor(x * s))]);
          if (k < 1) { d[o] *= k; d[o + 1] *= k; d[o + 2] *= k; }
        }
      }
      cx.putImageData(cd, 0, 0);
    } catch (e) { /* the colours stay as they are */ }
    return { normal: tex(m.normal), ao: tex(m.ao), mr: m.mr ? tex(m.mr) : null, stats: m.stats, w, h };
  }

  /* ------------------------------------------------------------ leaf's surroundings (pure) */
  /* leaf shine (owner, 2026-12-15): metal shows what is round it, and the app's views had nothing round the stone, so leaf
     (half metal then) looked like flat paint. This is a surroundings picture for leaf to reflect: an equirectangular
     picture (three.js's layout: column u = atan2(z, x) / 2pi + 0.5, row 0 the top, y up), w x h sRGB bytes: a bright sky
     above the horizon, a darker ground below, soft lights (the strongest high in front, where the stone faces), and a dark
     wall to one side, so a carved letter's walls, each turned its own way, catch light and dark as real leaf does.
     -> Uint8ClampedArray (w * h * 4) */
  const ENV_W = 512, ENV_H = 256;
  const ENV_LIGHTS = [
    { d: [0.35, 0.55, 0.75], r: 0.32, k: 1.0 },     // the main soft light, high in front
    { d: [-0.3, 0.85, 0.45], r: 0.10, k: 1.0 },     // the sun, small and high
    { d: [-0.85, 0.3, 0.42], r: 0.42, k: 0.65 },    // a fill light to the left
    { d: [0.2, 0.35, -0.92], r: 0.40, k: 0.8 }      // behind, for the back and the edges
  ];
  const ENV_DARK = [{ d: [0.92, 0.12, 0.35], r: 0.38, k: 0.65 }];   // a dark wall to the right
  function envPixels(w, h) {
    w = Math.max(2, w | 0); h = Math.max(2, h | 0);
    const out = new Uint8ClampedArray(w * h * 4);
    const norm = v => { const l = Math.hypot(v[0], v[1], v[2]) || 1; return [v[0] / l, v[1] / l, v[2] / l]; };
    const lights = ENV_LIGHTS.map(l => Object.assign({}, l, { d: norm(l.d) })), darks = ENV_DARK.map(l => Object.assign({}, l, { d: norm(l.d) }));
    const mix = (a, b, t) => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
    const HOR = [236, 237, 238], ZEN = [150, 172, 205], NEAR = [150, 143, 132], FAR = [72, 69, 65];
    for (let y = 0; y < h; y++) {
      const lat = (0.5 - (y + 0.5) / h) * Math.PI, cl = Math.cos(lat), sl = Math.sin(lat);
      for (let x = 0; x < w; x++) {
        const lon = ((x + 0.5) / w - 0.5) * 2 * Math.PI, dir = [cl * Math.cos(lon), sl, cl * Math.sin(lon)];
        const t = lat / (Math.PI / 2);
        let c = t >= 0 ? mix(HOR, ZEN, Math.pow(t, 0.6)) : mix(NEAR, FAR, Math.pow(-t, 0.5));
        // a soft horizon, not a hard line
        if (Math.abs(t) < 0.04) c = mix(NEAR, HOR, (t + 0.04) / 0.08);
        for (const d of darks) {
          const ang = Math.acos(Math.max(-1, Math.min(1, dir[0] * d.d[0] + dir[1] * d.d[1] + dir[2] * d.d[2])));
          const f = d.k * Math.exp(-(ang * ang) / (2 * d.r * d.r));
          c = mix(c, [40, 40, 42], f);
        }
        for (const l of lights) {
          const ang = Math.acos(Math.max(-1, Math.min(1, dir[0] * l.d[0] + dir[1] * l.d[1] + dir[2] * l.d[2])));
          const f = l.k * Math.exp(-(ang * ang) / (2 * l.r * l.r));
          c = mix(c, [255, 252, 246], Math.min(1, f));
        }
        const o = (y * w + x) * 4;
        out[o] = c[0]; out[o + 1] = c[1]; out[o + 2] = c[2]; out[o + 3] = 255;
      }
    }
    return out;
  }

  /* ------------------------------------------------------------ in the docker (three.js) */
  // leaf shine (2026-12-15): leaf is whole metal in the app's views now that it has surroundings to reflect (leafEnv); half
  // (as before) only where that picture cannot be made, so it is never nearly black. The AR files keep whole metal.
  const APP_METAL = 1, APP_METAL_NO_ENV = 0.5, LEAF_ENV_LIGHT = 1.4;
  const envKept = new WeakMap();
  /* the surroundings leaf reflects (envPixels) as a three.js texture, made once per three.js and reused by every design (never
     freed with a design: P3Map.freeArt leaves envMap alone); three.js r128 turns an equirectangular envMap into a cube map
     with its own mip levels, so rough leaf blurs it. null when no canvas with pixels can be had. */
  function leafEnv(T, opts) {
    if (!T || typeof T.CanvasTexture !== 'function') return null;
    const key = typeof T === 'object' || typeof T === 'function' ? T : null;
    if (key && envKept.has(key)) return envKept.get(key);
    let t = null;
    try {
      const c = opts && typeof opts.canvas === 'function' ? opts.canvas() : null;
      const x = c && c.getContext && c.getContext('2d');
      if (x && typeof x.createImageData === 'function' && typeof x.putImageData === 'function') {
        c.width = ENV_W; c.height = ENV_H;
        const im = x.createImageData(ENV_W, ENV_H); im.data.set(envPixels(ENV_W, ENV_H)); x.putImageData(im, 0, 0);
        t = new T.CanvasTexture(c);
        t.mapping = T.EquirectangularReflectionMapping;
        t.encoding = T.sRGBEncoding;
        t.userData = Object.assign({}, t.userData, { p3leafEnv: true });
      }
    } catch (e) { t = null; }
    if (key && t) envKept.set(key, t);
    return t;
  }

  /* the surroundings light only the leaf (review, 2026-12-15): three.js r128 lights every pixel of a material with an envMap
     by it (the reflection, and the surroundings' light on the paint's colour), so the paint, polish and granite of a design
     with leaf would be lit brighter than the same design with no leaf and than the stone round it. Here both are scaled by
     the pixel's metal (the leaf map's B: 1 on leaf, 0 elsewhere), so only leaf shows them. */
  const LEAF_ONLY_GLSL = '#include <lights_fragment_maps>\n\tiblIrradiance *= metalnessFactor;\n\tradiance *= metalnessFactor;';
  function leafOnly(mat) {
    mat.onBeforeCompile = shader => {
      if (shader && typeof shader.fragmentShader === 'string')
        shader.fragmentShader = shader.fragmentShader.replace('#include <lights_fragment_maps>', LEAF_ONLY_GLSL);
    };
    mat.customProgramCacheKey = () => 'p3leafOnly';
    return mat;
  }

  /* a w x h rgba map as a three.js texture (the carving maps' way) */
  function rgbaTex(T, opts, rgba, w, h) {
    const c = opts.canvas(); c.width = w; c.height = h;
    const x = c.getContext('2d'), im = x.createImageData(w, h); im.data.set(rgba); x.putImageData(im, 0, 0);
    const t = new T.CanvasTexture(c); t.wrapS = t.wrapT = T.ClampToEdgeWrapping; t.anisotropy = 4;
    return t;
  }

  // the host of a picture address, for a note (never the whole address)
  function hostOf(url) { try { return new URL(url, (typeof location !== 'undefined' && location.href) || 'https://deepcarve.local/').host || '?'; } catch (e) { return '?'; } }

  function loadImage(url) {
    return new Promise((res, rej) => {
      const img = new Image();
      // owner, 2026-12-09: the pictures come from the add-on's own host (https://dcart.local), another origin: read with
      // CORS (set before src), or the canvas the design is drawn on could not be used as a texture
      img.crossOrigin = 'anonymous';
      img.onload = () => res(img);
      img.onerror = () => rej(new Error('not loaded: ' + hostOf(url)));
      img.src = url;
    });
  }

  /* puts the face designs on one built stone.
     built: { group, faces: [facetData], keyBoxes: { key: {min, max} }, rough: { key: roughness } } (P3Engine.build)
     arts:  [{ key, label, url, rect, face: [w, h] }] for this stone (faceArt)
     opts:  { T, canvas: () => HTMLCanvasElement, name: the stone's name when several are shown,
              load: url -> Promise<image> (optional: the Shape Builder keeps the pictures it read; else read each time),
              into: the group the designs go in (optional, default built.group) }
     -> { notes: [...], quiet: [...] (why a design is shown flat: for the log only), placed: ['Front', ...] (labels, as the 3D Proof shows them), placedKeys: [key ...],
          dropped: [{ key, label, reason, detail }], carved: [key ...] (the designs shown carved) }
     arts may carry carve: { mask, classes } (Proof3DCarve.cs); opts.carve false shows every design flat.
     Since 2026-12-09 an art usually comes as vectors instead (vec, no url: Proof3D\FaceVector.cs, drawn by p3-vec.js); one
     the add-on could not read whole is shown flat with reason 'vector' (detail { skipped, partial }); owner, 2026-12-10: that
     says nothing on the page (no note; "quiet" holds the words for the log). An art with url (a picture) is still drawn.
     owner, 2026-12-08: every design left off says why (reason: 'gone' not a face of this stone, 'size' the page and the face
     differ (detail { page: [w, h], face: [w, h] }), 'rock', 'edge' a rounded edge, 'surface', 'align', 'picture'), so the
     Shape Builder can say it under its 3D view instead of only in the console */
  async function dress(built, arts, opts) {
    const T = opts.T, notes = [], quiet = [], placed = [], placedKeys = [], dropped = [], carved = [];
    let cur = null;
    // hush: said in the log only (owner, 2026-12-10: a design shown flat has no note on the page)
    const say = (t, reason, detail, hush) => {
      (hush ? quiet : notes).push(opts.name ? '"' + opts.name + '": ' + t : t);
      if (cur) dropped.push({ key: cur.key, label: cur.label, reason: reason || 'other', detail: detail || null, text: t });
    };
    /* owner, 2026-12-08 ("I want to see the engraving" on the 3D view): three.js r128's triangulateShape calls .equals on
       every outline's last point, so the plain { x, y } points given here threw on every flat face (front, back, ends) and
       no design was ever put on one. The repeated end point is dropped here (from the arrays given, as three.js itself would,
       so overlay's point numbers stay right) and the points go in as THREE.Vector2. */
    const tri = (c, h) => {
      const dedup = a => { const l = a.length; if (l > 2 && Math.abs(a[l - 1].x - a[0].x) < 1e-12 && Math.abs(a[l - 1].y - a[0].y) < 1e-12) a.pop(); return a; };
      const v2 = a => dedup(a).map(p => new T.Vector2(p.x, p.y));
      return T.ShapeUtils.triangulateShape(v2(c), (h || []).map(v2));
    };
    for (const a of arts || []) {
      const label = a.label || a.key;
      cur = { key: a.key, label };
      let fd = (built.faces || []).find(f => f.key === a.key);
      if (!fd) { say('The ' + label + ' page is not a face of this stone any more, so its design is left off. Update the face pages from the Shape Builder.', 'gone'); continue; }
      if (!sameSize(fd, a.face && a.face[0], a.face && a.face[1])) {
        say('The ' + label + ' design does not match the stone any more, so it is left off. Update the stone from the Shape Builder, then click Load Again.',
          'size', { page: [+(a.face && a.face[0]), +(a.face && a.face[1])], face: [fd.w, fd.h] });
        continue;
      }
      // rock pitch is broken stone: a design is not shown on it (its mesh is not flat, so it would not line up either)
      if (fd.look === 'rock') { say('The ' + label + ' design cannot be placed on that surface (rock pitch), so it is left off.', 'rock'); continue; }
      const kb = built.keyBoxes && built.keyBoxes[a.key];
      fd = wingCap(fd, built.faces, kb) || fd;
      const g = overlay(fd, tri);
      if (g.none) {
        // a rounded or ogee edge strip: said apart, it is not mapped yet (round 14)
        if (fd.items.some(o => o.exact === false)) say('The ' + label + ' design is on a rounded edge, which the 3D Proof does not show yet, so it is left off.', 'edge');
        else say('The ' + label + ' design cannot be placed on that surface, so it is left off.', 'surface');
        continue;
      }
      const ob = boxOf(g.pos), parts = (built.keyParts && built.keyParts[a.key]) || 1;
      if (!aligned(ob, kb) && !(parts > 1 && alignedIn(ob, kb, outOf(fd)))) {
        console.warn('3D Proof: overlay box', JSON.stringify(boxOf(g.pos)), 'face box', JSON.stringify(built.keyBoxes && built.keyBoxes[a.key]));
        say('The ' + label + ' design could not be lined up exactly, so it is left off.', 'align', { design: ob, face: kb || null });
        continue;
      }
      const rough = built.rough && typeof built.rough[a.key] === 'number' ? built.rough[a.key] : 0.6;
      let r, cv, carve = null, leafMap = null;
      if (a.vec && !a.url) {
        // design 2026-12-09: the design read as vectors (Proof3D\FaceVector.cs): drawn here, and its carving mask made here
        const V = vecLib(), vec = a.vec;
        if (!V) { say('The ' + label + ' design could not be drawn (p3-vec.js is not loaded), so it is left off.', 'picture', { error: 'p3-vec.js' }); continue; }
        const why = V.flatWhy(vec);
        if (why) say(vecNote(label, why), 'vector', { skipped: why.skipped, partial: why.partial }, !!(V.flatQuiet && V.flatQuiet(why)));
        if (!Array.isArray(vec.shapes) || !vec.shapes.length) continue;
        r = composeRect(fd, Array.isArray(vec.box) && vec.box.length === 4 ? vec.box : [0, 0, fd.w, fd.h]);
        cv = opts.canvas();
        cv.width = r.cw; cv.height = r.ch;
        const cx = cv.getContext('2d');
        cx.clearRect(0, 0, r.cw, r.ch);
        const classes = Array.isArray(vec.classes) ? vec.classes : [];
        const willCarve = !why && opts.carve !== false && (classes.length > 0 || (Array.isArray(vec.heat) && vec.heat.length > 0));
        V.drawColour(cx, vec, r, await vecFills(vec, opts.load || loadImage), { carve: willCarve });
        if (willCarve) {
          try {
            const K = carveLib(), s = K.scaleFor(r.cw, r.ch), w = Math.max(1, Math.round(r.cw * s)), h = Math.max(1, Math.round(r.ch * s));
            const m = { ppi: r.ppi * s, ox: r.dx * s, oy: (r.dy + r.dh) * s };
            const open = Array.isArray(vec.open) ? vec.open : null;
            const heat = await loadHeat(vec.heat, opts.load || loadImage);
            carve = carveMapsFrom(T, opts, r, () => V.ids(vec, w, h, m), null, w, h, classes, cv, rough, 'vec:' + a.key + '|' + vec.hash + '|' + rough + '|' + w + 'x' + h
              // correctness review 2026-12-09: where and how big the design sits on the canvas (a resized face draws anew)
              + '|' + [r.ppi, r.dx, r.dy, r.dw, r.dh].map(v => Math.round(v * 1000) / 1000).join(',') + '|' + (open ? open.join(',') : '') + '|' + heat.length, open, heat);
          } catch (e) {
            carve = null;
            console.warn('3D Proof: the ' + label + ' carving was not made', e && e.message);
            quiet.push((opts.name ? '"' + opts.name + '": ' : '') + 'The ' + label + ' design is shown flat (its carving could not be read).');
          }
        }
        // leaf shine (owner, 2026-12-15): leaf shines when the design is not carved too (shown flat, or carving off), or
        // when the carving's classes did not say leaf (an older add-on): its metal map from the leaf shapes themselves
        if (!(carve && carve.mr) && typeof V.metalMap === 'function') {
          try {
            const K = carveLib(), s = K ? K.scaleFor(r.cw, r.ch) : 1, w = Math.max(1, Math.round(r.cw * s)), h = Math.max(1, Math.round(r.ch * s));
            const rgba = V.metalMap(vec, w, h, { ppi: r.ppi * s, ox: r.dx * s, oy: (r.dy + r.dh) * s }, rough);
            if (rgba) leafMap = rgbaTex(T, opts, rgba, w, h);
          } catch (e) { leafMap = null; console.warn('3D Proof: the ' + label + ' leaf map was not made', e && e.message); }
        }
      } else {
      let img;
      try { img = await (opts.load || loadImage)(a.url); }
      catch (e) { say('The ' + label + ' design picture could not be read, so it is left off.', 'picture', { error: String((e && e.message) || 'not loaded') }); continue; }
      r = composeRect(fd, a.rect);
      cv = opts.canvas();
      cv.width = r.cw; cv.height = r.ch;
      const cx = cv.getContext('2d');
      cx.clearRect(0, 0, r.cw, r.ch);
      cx.imageSmoothingQuality = 'high';
      cx.drawImage(img, r.dx, r.dy, r.dw, r.dh);
      // carving (owner, 2026-12-09): the mask made into normal, occlusion and leaf maps. Never a silent drop: a mask that
      // cannot be read leaves the design flat, with a note (the design itself is still placed)
      if (a.carve && a.carve.mask && opts.carve !== false) {
        try {
          const mimg = await (opts.load || loadImage)(a.carve.mask);
          const heat = await loadHeat(a.carve.heat, opts.load || loadImage);
          carve = carveMaps(T, opts, r, mimg, a.carve, cv, rough, heat);
        } catch (e) {
          carve = null;
          console.warn('3D Proof: the ' + label + ' carving was not read', e && e.message);
          quiet.push((opts.name ? '"' + opts.name + '": ' : '') + 'The ' + label + ' design is shown flat (its carving could not be read).');
        }
      }
      }
      const tex = new T.CanvasTexture(cv);
      tex.encoding = T.sRGBEncoding;
      tex.wrapS = tex.wrapT = T.ClampToEdgeWrapping;
      tex.anisotropy = 4;
      const geo = new T.BufferGeometry();
      geo.setAttribute('position', new T.Float32BufferAttribute(g.pos, 3));
      geo.setAttribute('normal', new T.Float32BufferAttribute(g.nrm, 3));
      geo.setAttribute('uv', new T.Float32BufferAttribute(g.uv, 2));
      const mat = new T.MeshStandardMaterial({
        map: tex, transparent: true, depthWrite: false, metalness: 0, roughness: rough,
        polygonOffset: true, polygonOffsetFactor: -2, polygonOffsetUnits: -2, side: T.FrontSide
      });
      if (carve) {
        mat.normalMap = carve.normal; mat.normalScale = new T.Vector2(1, 1);
        // three.js r128 reads the occlusion through the second uv set: the same uv
        mat.aoMap = carve.ao; mat.aoMapIntensity = 1;
        geo.setAttribute('uv2', new T.Float32BufferAttribute(g.uv, 2));
      }
      // leaf: metal in the map, shining with the surroundings it reflects (leafEnv; owner, 2026-12-15); whole metal in the
      // AR files too (P3Export.collect: Quick Look and model-viewer light it)
      const mr = (carve && carve.mr) || leafMap;
      if (mr) {
        const env = leafEnv(T, opts);
        mat.roughnessMap = mr; mat.metalnessMap = mr; mat.roughness = 1;
        mat.metalness = env ? APP_METAL : APP_METAL_NO_ENV;
        if (env) { mat.envMap = env; mat.envMapIntensity = LEAF_ENV_LIGHT; leafOnly(mat); }
      }
      const mesh = new T.Mesh(geo, mat);
      mesh.renderOrder = 2;
      mesh.userData = { key: a.key, p3art: true };
      if (carve) { mesh.userData.p3carve = { normal: true, ao: true, metal: !!carve.mr, size: [carve.w, carve.h], stats: carve.stats }; carved.push(a.key); }
      if (mr) mesh.userData.p3leaf = { env: !!mat.envMap, carved: !!(carve && carve.mr) };
      (opts.into || built.group).add(mesh);
      placed.push(label); placedKeys.push(a.key);
    }
    return { notes, quiet, placed, placedKeys, dropped, carved };
  }

  root.P3Map = { carveMaps, carveMapsFrom, heatField, loadHeat, vecNote, freeArt, APP_METAL, APP_METAL_NO_ENV, LEAF_ENV_LIGHT, ENV_W, ENV_H, envPixels, leafEnv, leafOnly, LEAF_ONLY_GLSL, facetData, pointOnStone, overlay, composeRect, boxOf, aligned, alignedIn, outOf, wingCap, sameSize, isHoleKey, faceKey, keyInfo, dress, loadImage, hostOf, PUSH, SIZE_TOL, ALIGN_TOL };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.P3Map;
})(typeof window !== 'undefined' ? window : globalThis);
