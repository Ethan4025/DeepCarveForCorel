/* DeepCarve 3D Proof: the face designs carved into the stone, not a flat picture (owner, 2026-12-09: "can we also sink the
 * text into or the panels (based on the type) into the model to make the text look more real?").
 * The add-on gives, with each face design's picture, a MASK of the same size (Proof3D\Proof3DCarve.cs): every shape of the
 * design recoloured to one gray that names its cut class (gray = id * 17, no anti-aliasing, 0 = no design), and the classes
 * of this face: [{ id, cls, profile, depth (inches), metal }]. From it this file makes, with no three.js and no page:
 *   a height field (inches, 0 = the polished face, below 0 = cut in, above 0 = raised), from each class's profile and the
 *   distance to its edge (an exact distance transform, Felzenszwalb and Huttenlocher);
 *   a normal map (tangent space, +x right, +y up the picture, as glTF, three.js and USD read them: one picture serves all);
 *   an occlusion map (cavities and the deep parts darker; R = G = B);
 *   for leaf (gold, silver, copper): a metal and roughness map (G = roughness, B = metal, as glTF and three.js read them).
 * The stone itself is never changed (the clean welded mesh of p3-mesh.js stays as it is): the design's overlay is lit as
 * if it were cut. Checked by p3-selftest.js in node.
 *   P3Carve.PROFILES                       the profile of each class: h(d, D)
 *   P3Carve.decode(gray, alpha, w, h)      class ids (Uint8Array)
 *   P3Carve.edt(feature, w, h, wantIndex)  { d2: squared pixel distance to the nearest feature pixel, at: its index | null }
 *   P3Carve.heights(ids, w, h, classes, pxIn, open)  Float32Array of inches (open: the picture borders a design carries on
 *                                          across, ["left", "right", "top", "bottom"]: no wall there)
 *   P3Carve.normals(H, w, h, pxIn)         RGBA bytes
 *   P3Carve.occlusion(H, ids, w, h, pxIn)  { rgba, vals }
 *   P3Carve.build(gray, alpha, w, h, classes, pxIn, opts)  everything above at once
 *   P3Carve.withHeat(H, heat)              shape carving (owner 2026-12-15): the deeper of the height field and the
 *                                          heatmaps' depths (heat: Float32Array of inches, 0 = none), in place
 *   P3Carve.scaleFor(w, h)                 the scale the maps are made at (pixel budget)
 *   P3Carve.png.encode(zlib, w, h, rgba) / decode(zlib, bytes)   node only (the sample export and the self-test)
 */
(function (root) {
  'use strict';
  const STEP = 17;              // the mask's gray of class id n is n * 17 (n = 0..15)
  const MAX_ID = 15;
  const MAX_PX = 2048;          // a map is never bigger than this on either side
  const BUDGET = 1600000;       // pixels of one face's maps (about 1265 x 1265); a bigger face's maps are made smaller
  const INF = 1e20;
  const WALL = 0.04;            // a sunk panel's wall (inches across)
  const SKIN_WALL = 0.01;       // a skin cut's short wall
  const STEP_W = 0.25;          // double sinkage: the first step's width
  const EDGE = 0.02;            // a square raised letter's edge
  const AO_MAP = 0.5;           // the share of the occlusion in the ao map (the rest is in the design's colours)
  const DOME = 0.375;           // shape carving and relief: how far in the form takes to reach its full height

  const dome = t => { const x = Math.min(1, Math.max(0, t)); return Math.sqrt(1 - (1 - x) * (1 - x)); };
  /* each profile: the height (inches) at distance d (inches) inside the shape's edge, for a depth D. role: 'floor' sets the
     level of what lies on it (sunk panel, double sinkage); 'top' is measured from the face (polish, raised, relief); 'on' is
     cut into whatever it lies on (lettering, lines, frost, etching: a V-cut letter in a sunk panel is cut into its floor).
     px: inches per pixel; a wall or an edge is never narrower than 2 pixels (review 2026-12-09: a 0.04 in wall of one pixel
     flickered at a distance) */
  const wide = (v, px) => Math.max(v, 2 * (px || 0));
  const PROFILES = {
    v: { role: 'on', h: (d, D) => -Math.min(d, D) },                                   // V to the centre line, 45 degree walls
    line: { role: 'on', h: (d, D) => -Math.min(d, D) },
    u: { role: 'on', h: (d, D) => -D * dome(d / Math.max(D, 1e-6)) },                   // a rounded floor
    skin: { role: 'on', h: (d, D, px) => -D * Math.min(1, d / wide(SKIN_WALL, px)) },                // a flat floor, a short wall
    flat: { role: 'on', h: () => 0 },                                                  // frost, dusted, etching: colour only
    floor: { role: 'floor', h: (d, D, px) => -D * Math.min(1, d / wide(WALL, px)) },                 // a sunk panel: flat floor, steep wall
    double: { role: 'floor', h: (d, D, px) => -(D / 2) * Math.min(1, d / wide(WALL, px)) - (D / 2) * Math.min(1, Math.max(0, d - STEP_W) / wide(WALL, px)) },
    keep: { role: 'top', h: () => 0 },                                                 // polish: the face itself
    roundRaised: { role: 'top', h: (d, D) => D * dome(d / Math.max(D, 1e-6)) },
    squareRaised: { role: 'top', h: (d, D, px) => D * Math.min(1, d / wide(EDGE, px)) },
    shape: { role: 'on', h: (d, D) => -D + D * dome(d / DOME) },                         // carved in at its edge, modelled up
    dome: { role: 'top', h: (d, D) => D * dome(d / (2 * DOME)) }                        // bas-relief, high relief
  };

  /* the class id of each pixel: the gray rounded to its step; a clear pixel (alpha under half) is 0 */
  function decode(gray, alpha, w, h) {
    const n = w * h, ids = new Uint8Array(n);
    for (let i = 0; i < n; i++) {
      if (alpha && alpha[i] < 128) continue;
      const id = Math.round(gray[i] / STEP);
      ids[i] = id > MAX_ID ? 0 : id;
    }
    return ids;
  }

  /* one row or column: f (0 at a feature, INF elsewhere) -> d (squared distance) and arg (the nearest feature) */
  function edt1(f, n, d, arg, v, z) {
    let k = -1;
    for (let q = 0; q < n; q++) {
      if (f[q] >= INF) continue;
      let s = 0;
      while (k >= 0) {
        const p = v[k];
        s = ((f[q] + q * q) - (f[p] + p * p)) / (2 * q - 2 * p);
        if (s <= z[k]) k--; else break;
      }
      if (k < 0) { k = 0; v[0] = q; z[0] = -Infinity; z[1] = Infinity; continue; }
      k++; v[k] = q; z[k] = s; z[k + 1] = Infinity;
    }
    if (k < 0) { for (let q = 0; q < n; q++) { d[q] = INF; arg[q] = -1; } return; }
    let j = 0;
    for (let q = 0; q < n; q++) {
      while (z[j + 1] < q) j++;
      const p = v[j];
      d[q] = (q - p) * (q - p) + f[p]; arg[q] = p;
    }
  }

  /* the exact squared distance of each pixel to the nearest feature pixel (feature[i] true), and with wantIndex that
     pixel's index. No feature at all: every distance is INF and every index -1. */
  function edt(feature, w, h, wantIndex) {
    const n = w * h, m = Math.max(w, h);
    const f = new Float64Array(m), d = new Float64Array(m), arg = new Int32Array(m), v = new Int32Array(m), z = new Float64Array(m + 1);
    const col = new Float64Array(n), rowAt = wantIndex ? new Int32Array(n) : null;
    for (let x = 0; x < w; x++) {
      for (let y = 0; y < h; y++) f[y] = feature[y * w + x] ? 0 : INF;
      edt1(f, h, d, arg, v, z);
      for (let y = 0; y < h; y++) { col[y * w + x] = d[y]; if (rowAt) rowAt[y * w + x] = arg[y]; }
    }
    const d2 = new Float32Array(n), at = wantIndex ? new Int32Array(n) : null;
    for (let y = 0; y < h; y++) {
      const o = y * w;
      for (let x = 0; x < w; x++) f[x] = col[o + x];
      edt1(f, w, d, arg, v, z);
      for (let x = 0; x < w; x++) {
        d2[o + x] = d[x] >= INF ? INF : d[x];
        if (at) { const ax = arg[x]; at[o + x] = ax < 0 || d[x] >= INF ? -1 : rowAt[o + ax] * w + ax; }
      }
    }
    return { d2, at };
  }

  /* the class of each id: { profile, depth, role, metal } (unknown ids and 0: none) */
  function table(classes) {
    const t = new Array(MAX_ID + 1).fill(null);
    (classes || []).forEach(c => {
      const id = c && c.id | 0, p = c && PROFILES[c.profile];
      if (!(id >= 1 && id <= MAX_ID) || !p) return;
      const D = Math.min(1, Math.max(0, +c.depth || 0));
      t[id] = { profile: p, depth: D, role: p.role, metal: !!c.metal, cls: String(c.cls || c.profile) };
    });
    return t;
  }

  /* the borders of the picture that are open: a band wrapped round a tablet's corner (docs\BandBuilder-Plan.md B5 step 9,
     2026-12-14: "pass an open-border flag ... so the carve does not put a wall at the wrapped corner") carries on across
     them onto the next face, so they are no shape's edge and no sunk panel's wall. */
  function openSides(open) {
    const o = { left: false, right: false, top: false, bottom: false };
    (Array.isArray(open) ? open : []).forEach(k => { if (typeof k === 'string' && k in o) o[k] = true; });
    return o;
  }

  /* the height (inches) of each pixel. pxIn: inches per pixel. open: the picture borders carried on across (openSides). */
  function heights(ids, w, h, classes, pxIn, open) {
    const n = w * h, T = table(classes), H = new Float32Array(n), O = openSides(open);
    // a pixel on a closed border of the picture (the picture's row 0 is the face's top)
    const atBorder = (x, y) => (x === 0 && !O.left) || (x === w - 1 && !O.right) || (y === 0 && !O.top) || (y === h - 1 && !O.bottom);
    const cls = i => T[ids[i]];
    let anyFloor = false, anyOn = false, any = false;
    for (let i = 0; i < n; i++) { const c = cls(i); if (!c) continue; any = true; if (c.role === 'floor') anyFloor = true; else if (c.role === 'on') anyOn = true; }
    if (!any) return H;
    // A: each shape's own edge (any change of class, or the picture's border)
    const edge = new Uint8Array(n);
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
      const i = y * w + x, id = ids[i];
      if (atBorder(x, y)) { if (id) edge[i] = 1; continue; }
      // a neighbour across an open border is the same shape carried on
      if ((x > 0 && ids[i - 1] !== id) || (x < w - 1 && ids[i + 1] !== id) || (y > 0 && ids[i - w] !== id) || (y < h - 1 && ids[i + w] !== id)) edge[i] = 1;
    }
    const A = edt(edge, w, h, false).d2;
    const own = i => (Math.sqrt(A[i]) + 0.5) * pxIn;
    // B: a sunk panel's wall is at the edge of the panel and what is cut into it, not round each letter in it
    let floorH = null;
    if (anyFloor) {
      const out = new Uint8Array(n);
      for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
        const i = y * w + x, c = cls(i);
        if (!c || c.role === 'top') out[i] = 1;
        else if (c.role === 'floor' && atBorder(x, y)) out[i] = 1;
      }
      const B = edt(out, w, h, false).d2;
      floorH = new Float32Array(n);
      for (let i = 0; i < n; i++) { const c = cls(i); if (c && c.role === 'floor') floorH[i] = c.profile.h((Math.sqrt(B[i]) + 0.5) * pxIn, c.depth, pxIn); }
    }
    // C: what a cut lies on: the floor of the nearest pixel that is not itself cut into something
    let base = null;
    if (anyFloor && anyOn) {
      const notOn = new Uint8Array(n);
      for (let i = 0; i < n; i++) { const c = cls(i); if (!c || c.role !== 'on') notOn[i] = 1; }
      const C = edt(notOn, w, h, true).at;
      base = new Float32Array(n);
      for (let i = 0; i < n; i++) { const c = cls(i); if (c && c.role === 'on' && C[i] >= 0) base[i] = floorH[C[i]]; }
    }
    for (let i = 0; i < n; i++) {
      const c = cls(i); if (!c) continue;
      if (c.role === 'floor') H[i] = floorH[i];
      else if (c.role === 'top') H[i] = c.profile.h(own(i), c.depth, pxIn);
      else H[i] = (base ? base[i] : 0) + c.profile.h(own(i), c.depth, pxIn);
    }
    return H;
  }

  /* the normal map (RGBA bytes): Sobel slopes of the height field, +x right, +y UP the picture (the picture's top row is
     the face's top), z out of the face; a flat pixel is (128, 128, 255) */
  function normals(H, w, h, pxIn) {
    const out = new Uint8ClampedArray(w * h * 4), k = 1 / (8 * pxIn);
    const at = (x, y) => H[Math.min(h - 1, Math.max(0, y)) * w + Math.min(w - 1, Math.max(0, x))];
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
      const gx = (at(x + 1, y - 1) + 2 * at(x + 1, y) + at(x + 1, y + 1) - at(x - 1, y - 1) - 2 * at(x - 1, y) - at(x - 1, y + 1)) * k;
      const gyDown = (at(x - 1, y + 1) + 2 * at(x, y + 1) + at(x + 1, y + 1) - at(x - 1, y - 1) - 2 * at(x, y - 1) - at(x + 1, y - 1)) * k;
      // the surface z = H(x, up): n ~ (-dH/dx, -dH/dup, 1), and dH/dup = -dH/ddown
      let nx = -gx, ny = gyDown, nz = 1;
      const l = Math.hypot(nx, ny, nz); nx /= l; ny /= l; nz /= l;
      const o = (y * w + x) * 4;
      out[o] = Math.round((nx + 1) * 127.5); out[o + 1] = Math.round((ny + 1) * 127.5); out[o + 2] = Math.round((nz + 1) * 127.5); out[o + 3] = 255;
    }
    return out;
  }

  /* a separable box blur of radius r (pixels), edges held */
  function blur(src, w, h, r) {
    const tmp = new Float32Array(w * h), out = new Float32Array(w * h), span = 2 * r + 1;
    for (let y = 0; y < h; y++) {
      const o = y * w; let s = 0;
      for (let x = -r; x <= r; x++) s += src[o + Math.min(w - 1, Math.max(0, x))];
      for (let x = 0; x < w; x++) {
        tmp[o + x] = s / span;
        s += src[o + Math.min(w - 1, x + r + 1)] - src[o + Math.max(0, x - r)];
      }
    }
    for (let x = 0; x < w; x++) {
      let s = 0;
      for (let y = -r; y <= r; y++) s += tmp[Math.min(h - 1, Math.max(0, y)) * w + x];
      for (let y = 0; y < h; y++) {
        out[y * w + x] = s / span;
        s += tmp[Math.min(h - 1, y + r + 1) * w + x] - tmp[Math.max(0, y - r) * w + x];
      }
    }
    return out;
  }

  /* the occlusion (0..1, 1 = open): a cavity (lower than what is round it, within about 0.08 in) and the depth of a cut;
     never under 0.3. strength (0..1, default 1): how much of it the map (rgba) carries; vals are always all of it.
     -> { vals: Float32Array, rgba } */
  function occlusion(H, ids, w, h, pxIn, strength) {
    const k = strength == null ? 1 : Math.min(1, Math.max(0, strength));
    const r = Math.max(1, Math.min(24, Math.round(0.08 / pxIn)));
    const B = blur(H, w, h, r), vals = new Float32Array(w * h), rgba = new Uint8ClampedArray(w * h * 4);
    for (let i = 0; i < w * h; i++) {
      let a = 1;
      if (H[i] !== 0 || B[i] !== 0) {
        const cav = Math.max(0, B[i] - H[i]);
        a = 1 - Math.min(0.55, cav / 0.06 * 0.55);
        if (H[i] < 0) a *= 1 - 0.35 * Math.min(1, -H[i] / 0.25);
        a = Math.max(0.3, Math.min(1, a));
      }
      vals[i] = a;
      const g = Math.round((1 - k * (1 - a)) * 255), o = i * 4;
      rgba[o] = rgba[o + 1] = rgba[o + 2] = g; rgba[o + 3] = 255;
    }
    return { vals, rgba };
  }

  /* leaf: metal and low roughness (G = roughness, B = metal; R unused, 255); the rest keeps the design's roughness */
  function metalRough(ids, classes, w, h, rough) {
    const T = table(classes);
    if (!T.some(c => c && c.metal)) return null;
    const out = new Uint8ClampedArray(w * h * 4), r0 = Math.round(Math.min(1, Math.max(0, rough == null ? 0.6 : rough)) * 255);
    for (let i = 0; i < w * h; i++) {
      const c = T[ids[i]], metal = !!(c && c.metal), o = i * 4;
      out[o] = 255; out[o + 1] = metal ? 64 : r0; out[o + 2] = metal ? 255 : 0; out[o + 3] = 255;
    }
    return out;
  }

  /* the scale a face's maps are made at: 1, or less so they stay within BUDGET pixels and MAX_PX on a side */
  function scaleFor(w, h) {
    let s = 1;
    if (w * h > BUDGET) s = Math.sqrt(BUDGET / (w * h));
    s = Math.min(s, MAX_PX / Math.max(w, 1), MAX_PX / Math.max(h, 1));
    return Math.min(1, s);
  }

  /* shape carving (owner 2026-12-15: "create a heatmap to sink down the areas that will be shaped"): the heatmaps' depths
     (inches, below 0 = sunk; Float32Array of the maps' size, P3Map.heatField) sink the design where they are deeper than its
     own cuts. -> H */
  function withHeat(H, heat) {
    if (!heat || heat.length !== H.length) return H;
    for (let i = 0; i < H.length; i++) if (heat[i] < H[i]) H[i] = heat[i];
    return H;
  }

  /* everything for one face. gray / alpha: the mask's pixels (alpha may be null); pxIn: inches per pixel; opts.rough: the
     design's roughness; opts.aoStrength: how much occlusion the ao map carries (default AO_MAP: the other half goes into the
     design's colours, P3Map.carveMaps, so a viewer that reads the map and one that ignores it both look right and the cuts
     are never darkened twice); opts.open: the picture borders a wrapped band carries on across (heights); opts.heat: the shape
     carving heatmaps' depths (withHeat).
     -> { w, h, ids, H, normal, ao, aoVals, mr, stats } */
  function build(gray, alpha, w, h, classes, pxIn, opts) {
    const ids = decode(gray, alpha, w, h);
    const H = withHeat(heights(ids, w, h, classes, pxIn, opts && opts.open), opts && opts.heat);
    const N = normals(H, w, h, pxIn), O = occlusion(H, ids, w, h, pxIn, opts && opts.aoStrength != null ? opts.aoStrength : AO_MAP);
    const mr = metalRough(ids, classes, w, h, opts && opts.rough);
    let min = 0, max = 0, cut = 0;
    for (let i = 0; i < H.length; i++) { if (H[i] < min) min = H[i]; if (H[i] > max) max = H[i]; if (H[i] < -1e-6) cut++; }
    const used = [...new Set(Array.from(ids).filter(Boolean))].sort((a, b) => a - b);
    return { w, h, ids, H, normal: N, ao: O.rgba, aoVals: O.vals, mr, stats: { min: +min.toFixed(4), max: +max.toFixed(4), cut, ids: used } };
  }

  /* ------------------------------------------------------------ PNG in node (zlib given): the sample and the self-test */
  let crcT = null;
  function crc(buf) {
    if (!crcT) { crcT = new Uint32Array(256); for (let i = 0; i < 256; i++) { let c = i; for (let k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ (c >>> 1) : c >>> 1; crcT[i] = c >>> 0; } }
    let c = 0xFFFFFFFF; for (let i = 0; i < buf.length; i++) c = crcT[(c ^ buf[i]) & 0xFF] ^ (c >>> 8); return (c ^ 0xFFFFFFFF) >>> 0;
  }
  function chunk(type, data) {
    const out = new Uint8Array(12 + data.length), dv = new DataView(out.buffer);
    dv.setUint32(0, data.length);
    for (let i = 0; i < 4; i++) out[4 + i] = type.charCodeAt(i);
    out.set(data, 8);
    dv.setUint32(8 + data.length, crc(out.subarray(4, 8 + data.length)));
    return out;
  }
  /* rgba (w * h * 4) or gray (w * h, channels 1) -> PNG bytes */
  function encodePng(zlib, w, h, px, channels) {
    const ch = channels || 4, raw = new Uint8Array((w * ch + 1) * h);
    for (let y = 0; y < h; y++) { raw[y * (w * ch + 1)] = 0; raw.set(px.subarray(y * w * ch, (y + 1) * w * ch), y * (w * ch + 1) + 1); }
    const ihdr = new Uint8Array(13), dv = new DataView(ihdr.buffer);
    dv.setUint32(0, w); dv.setUint32(4, h); ihdr[8] = 8; ihdr[9] = ch === 1 ? 0 : ch === 3 ? 2 : 6;
    const parts = [new Uint8Array([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr), chunk('IDAT', new Uint8Array(zlib.deflateSync(raw))), chunk('IEND', new Uint8Array(0))];
    const out = new Uint8Array(parts.reduce((s, p) => s + p.length, 0)); let at = 0; parts.forEach(p => { out.set(p, at); at += p.length; });
    return out;
  }
  /* PNG bytes (8 bit gray, gray+alpha, RGB or RGBA, not interlaced) -> { w, h, rgba } */
  function decodePng(zlib, bytes) {
    const b = bytes instanceof Uint8Array ? bytes : new Uint8Array(bytes), dv = new DataView(b.buffer, b.byteOffset, b.byteLength);
    let at = 8, w = 0, h = 0, type = 0, depth = 0, inter = 0; const idat = [];
    while (at < b.length) {
      const len = dv.getUint32(at), t = String.fromCharCode(b[at + 4], b[at + 5], b[at + 6], b[at + 7]), d = b.subarray(at + 8, at + 8 + len);
      if (t === 'IHDR') { w = dv.getUint32(at + 8); h = dv.getUint32(at + 12); depth = d[8]; type = d[9]; inter = d[12]; }
      else if (t === 'IDAT') idat.push(d);
      else if (t === 'IEND') break;
      at += 12 + len;
    }
    if (depth !== 8 || inter || ![0, 2, 4, 6].includes(type)) throw new Error('PNG kind not read (depth ' + depth + ', type ' + type + ')');
    const ch = { 0: 1, 2: 3, 4: 2, 6: 4 }[type], stride = w * ch;
    const all = new Uint8Array(idat.reduce((s, p) => s + p.length, 0)); let p = 0; idat.forEach(x => { all.set(x, p); p += x.length; });
    const raw = new Uint8Array(zlib.inflateSync(all)), px = new Uint8Array(stride * h);
    for (let y = 0; y < h; y++) {
      const f = raw[y * (stride + 1)], src = raw.subarray(y * (stride + 1) + 1, (y + 1) * (stride + 1)), o = y * stride;
      for (let x = 0; x < stride; x++) {
        const a = x >= ch ? px[o + x - ch] : 0, up = y ? px[o - stride + x] : 0, c = y && x >= ch ? px[o - stride + x - ch] : 0;
        let v = src[x];
        if (f === 1) v += a; else if (f === 2) v += up; else if (f === 3) v += (a + up) >> 1;
        else if (f === 4) { const pp = a + up - c, pa = Math.abs(pp - a), pb = Math.abs(pp - up), pc = Math.abs(pp - c); v += pa <= pb && pa <= pc ? a : pb <= pc ? up : c; }
        px[o + x] = v & 255;
      }
    }
    const rgba = new Uint8ClampedArray(w * h * 4);
    for (let i = 0; i < w * h; i++) {
      const s = i * ch, o = i * 4;
      if (ch === 1 || ch === 2) { rgba[o] = rgba[o + 1] = rgba[o + 2] = px[s]; rgba[o + 3] = ch === 2 ? px[s + 1] : 255; }
      else { rgba[o] = px[s]; rgba[o + 1] = px[s + 1]; rgba[o + 2] = px[s + 2]; rgba[o + 3] = ch === 4 ? px[s + 3] : 255; }
    }
    return { w, h, rgba };
  }

  root.P3Carve = { STEP, MAX_ID, MAX_PX, BUDGET, AO_MAP, PROFILES, decode, edt, table, heights, withHeat, normals, occlusion, metalRough, blur, scaleFor, build,
    png: { encode: encodePng, decode: decodePng } };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.P3Carve;
})(typeof window !== 'undefined' ? window : globalThis);
