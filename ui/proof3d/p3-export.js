/* DeepCarve 3D Proof: Save Picture and Make AR file, the page's part (batch p3c, docs\Proof3D.md).
 * The stones on screen (p3-view.js root) become a plain scene (no three.js) that P3Glb and P3Usdz write: every mesh with
 * its place in the stack, inches made meters, centered left to right and front to back with the lowest point on the
 * ground (y = 0), y up, the front towards +z. Each granite picture is a JPEG (longest side at most 1024 px), each face
 * design a PNG (at most 2048 px); a file over 8 MB is made again at half that, and one still over 15 MB is refused.
 *   P3Export.finish(parts, images)        // pure: parts in inches -> the scene (checked in node by p3-selftest.js)
 *   P3Export.caption(order, names)        // the words across the bottom of the picture
 *   await P3Export.arFiles(root, T)       // { glb, usdz } Uint8Arrays, each read back and checked before they are sent
 *                                         // (optional 3rd argument: called as soon as the scene has been read, review 2026-12-08)
 *   await P3Export.picture(shot, words)   // the PNG bytes of the picture with its caption (shot: a canvas of the view)
 *   P3Export.base64(bytes)                // for sending the bytes to the add-on in pieces
 */
(function (root) {
  'use strict';
  const M = 0.0254;                                   // one inch in meters
  const AIM = 8 * 1024 * 1024, MAX = 15 * 1024 * 1024;
  const stop = text => { const e = new Error(text); e.stop = true; return e; };
  const clamp01 = v => Math.min(1, Math.max(0, v));

  /* ---------------------------------------------------------------- pure: parts (inches) -> scene (meters) */
  // parts: [{ pos, nrm, uv, idx, mat: { color: [r,g,b] (0..1), alpha, emissive, rough, tex, wrap, blend, double } }];
  //          tex is an index into images ([{ mime, bytes }] or null when that picture could not be made).
  // color and emissive are already linear: three.js r128 (the bundled one) has no color management, so material and
  // vertex colors go into its shaders as linear values and outputEncoding sRGB makes them sRGB on screen. glTF and
  // UsdPreviewSurface also take linear colors, so they are passed as they are (decoding them again made them darker).
  function finish(parts, images) {
    const list = (parts || []).filter(p => p && p.pos && p.pos.length >= 9);
    const mn = [Infinity, Infinity, Infinity], mx = [-Infinity, -Infinity, -Infinity];
    list.forEach(p => { for (let i = 0; i < p.pos.length; i += 3) for (let k = 0; k < 3; k++) { mn[k] = Math.min(mn[k], p.pos[i + k]); mx[k] = Math.max(mx[k], p.pos[i + k]); } });
    const off = list.length ? [(mn[0] + mx[0]) / 2, mn[1], (mn[2] + mx[2]) / 2] : [0, 0, 0];
    const imgs = [], imgOf = {};
    // owner, 2026-12-08 (the Shape Builder's Export 3D): a picture that could not be written comes as { mean, design } with no
    // bytes. A granite picture is then left out and its face takes the picture's mean color (or a granite gray when even that
    // could not be read), never plain white; a face design with no picture is left out (it would cover its face in white).
    const noBytes = t => t != null && images && images[t] && !images[t].bytes;
    const GRAY = [0.33, 0.33, 0.34];
    const imageIndex = t => {
      if (t == null || !images || !images[t] || !images[t].bytes) return null;
      if (imgOf[t] === undefined) { imgs.push(images[t]); imgOf[t] = imgs.length - 1; }
      return imgOf[t];
    };
    const materials = [], matOf = {};
    const meshes = list.filter(p => !(p.mat && noBytes(p.mat.tex) && images[p.mat.tex].design)).map(p => {
      const m = p.mat || {};
      const im = imageIndex(m.tex);
      const lost = noBytes(m.tex) ? (images[m.tex].mean || GRAY) : null;
      const mat = {
        color: (m.color || [1, 1, 1]).slice(0, 3).map((v, k) => +clamp01(lost ? v * lost[k] : v).toFixed(5)),
        alpha: m.alpha == null ? 1 : +clamp01(m.alpha).toFixed(4),
        emissive: (m.emissive || [0, 0, 0]).slice(0, 3).map(v => +clamp01(v).toFixed(5)),
        rough: m.rough == null ? 1 : +clamp01(m.rough).toFixed(3),
        tex: im == null ? null : { image: im, wrap: m.wrap === 'clamp' ? 'clamp' : 'repeat' },
        blend: !!m.blend, double: !!m.double
      };
      const key = JSON.stringify(mat);
      if (matOf[key] === undefined) { materials.push(mat); matOf[key] = materials.length - 1; }
      const n = p.pos.length / 3;
      const pos = new Float32Array(p.pos.length);
      for (let i = 0; i < p.pos.length; i += 3) for (let k = 0; k < 3; k++) pos[i + k] = (p.pos[i + k] - off[k]) * M;
      const idx = p.idx ? Uint32Array.from(p.idx) : Uint32Array.from({ length: n }, (_, i) => i);
      return {
        pos, idx, mat: matOf[key],
        nrm: p.nrm && p.nrm.length === p.pos.length ? Float32Array.from(p.nrm) : null,
        uv: mat.tex && p.uv && p.uv.length === n * 2 ? Float32Array.from(p.uv) : null
      };
    });
    return { meshes, materials, images: imgs, size: list.length ? [mx[0] - mn[0], mx[1] - mn[1], mx[2] - mn[2]] : [0, 0, 0] };
  }

  function caption(order, names) {
    const n = (names || []).map(s => String(s || '').trim()).filter(Boolean);
    return ['Order ' + String(order || '').trim(), n.join(', '), 'Colors are approximate'].filter(s => s && s !== 'Order ').join('  ·  ');
  }

  function base64(bytes) {
    let s = '';
    for (let i = 0; i < bytes.length; i += 0x8000) s += String.fromCharCode.apply(null, bytes.subarray(i, i + 0x8000));
    return btoa(s);
  }

  /* ---------------------------------------------------------------- the stones on screen -> parts (three.js) */
  function collect(rootObj, T) {
    rootObj.updateMatrixWorld(true);
    const parts = [], textures = [], texOf = new Map();
    const nm = new T.Matrix3(), v = new T.Vector3();
    rootObj.traverse(o => {
      if (!o.isMesh || !o.geometry || !o.material) return;
      for (let p = o; p; p = p.parent) if (p.visible === false) return;
      const mat = Array.isArray(o.material) ? o.material[0] : o.material;
      if (!mat || mat.visible === false) return;
      let g = o.geometry;
      if (!g.attributes || !g.attributes.position || g.attributes.position.count < 3) return;
      const flat = !!mat.flatShading;
      if (flat && g.index) g = g.toNonIndexed();
      if (flat || !g.attributes.normal) { if (g === o.geometry) g = g.clone(); g.computeVertexNormals(); }
      const P = g.attributes.position, N = g.attributes.normal, U = g.attributes.uv;
      const pos = new Float32Array(P.count * 3), nrm = new Float32Array(P.count * 3);
      nm.getNormalMatrix(o.matrixWorld);
      for (let i = 0; i < P.count; i++) {
        v.fromBufferAttribute(P, i).applyMatrix4(o.matrixWorld); pos[i * 3] = v.x; pos[i * 3 + 1] = v.y; pos[i * 3 + 2] = v.z;
        v.fromBufferAttribute(N, i).applyMatrix3(nm).normalize(); nrm[i * 3] = v.x; nrm[i * 3 + 1] = v.y; nrm[i * 3 + 2] = v.z;
      }
      // the picture's repeat and offset baked into the uv (three.js draws uv through map.matrix)
      const map = mat.map && mat.map.image ? mat.map : null;
      let uv = null, tex = null;
      if (map && U) {
        const img = map.image, w = img.naturalWidth || img.videoWidth || img.width, h = img.naturalHeight || img.videoHeight || img.height;
        if (w > 0 && h > 0 && img.complete !== false) {
          map.updateMatrix();
          const e = map.matrix.elements;
          uv = new Float32Array(U.count * 2);
          for (let i = 0; i < U.count; i++) {
            const a = U.getX(i), b = U.getY(i);
            uv[i * 2] = e[0] * a + e[3] * b + e[6]; uv[i * 2 + 1] = e[1] * a + e[4] * b + e[7];
          }
          if (!texOf.has(map)) { textures.push({ image: img, design: !!(o.userData && o.userData.p3art) }); texOf.set(map, textures.length - 1); }
          tex = texOf.get(map);
        } else {
          // owner, 2026-12-08: a picture not loaded yet is said as lost (encode): granite takes a gray, a design is left out
          if (!texOf.has(map)) { textures.push({ image: img, design: !!(o.userData && o.userData.p3art), lost: true }); texOf.set(map, textures.length - 1); }
          tex = texOf.get(map);
        }
      }
      // the chips' own shading of the builder's rock look: their average color
      let tint = [1, 1, 1];
      const C = g.attributes.color;
      if (mat.vertexColors && C && C.count) {
        tint = [0, 0, 0];
        for (let i = 0; i < C.count; i++) { tint[0] += C.getX(i); tint[1] += C.getY(i); tint[2] += C.getZ(i); }
        tint = tint.map(t => t / C.count);
      }
      const col = mat.color ? [mat.color.r * tint[0], mat.color.g * tint[1], mat.color.b * tint[2]] : tint;
      const ei = mat.emissiveIntensity == null ? 1 : mat.emissiveIntensity;
      parts.push({
        pos, nrm, uv, idx: g.index ? Array.from(g.index.array) : null,
        mat: {
          color: col, alpha: mat.transparent ? (mat.opacity == null ? 1 : mat.opacity) : 1,
          emissive: mat.emissive ? [mat.emissive.r * ei, mat.emissive.g * ei, mat.emissive.b * ei] : [0, 0, 0],
          rough: typeof mat.roughness === 'number' ? mat.roughness : 1,
          tex, wrap: map && map.wrapS === T.ClampToEdgeWrapping ? 'clamp' : 'repeat',
          blend: !!mat.transparent, double: mat.side === T.DoubleSide
        }
      });
      if (g !== o.geometry) g.dispose();
    });
    return { parts, textures };
  }

  function blobBytes(canvas, type, q) {
    return new Promise((res, rej) => canvas.toBlob(b => {
      if (!b) { rej(new Error('the picture could not be made')); return; }
      b.arrayBuffer().then(a => res(new Uint8Array(a)), rej);
    }, type, q));
  }

  // each picture redrawn at most side px: granite as JPEG, the face designs (with their clear parts) as PNG
  async function encode(textures, designSide, graniteSide) {
    const out = [];
    for (const t of textures) {
      if (t.lost) { out.push({ mean: null, design: !!t.design }); continue; }
      try {
        const img = t.image, w = img.naturalWidth || img.width, h = img.naturalHeight || img.height;
        const k = Math.min(1, (t.design ? designSide : graniteSide) / Math.max(w, h));
        const c = document.createElement('canvas');
        c.width = Math.max(1, Math.round(w * k)); c.height = Math.max(1, Math.round(h * k));
        c.getContext('2d').drawImage(img, 0, 0, c.width, c.height);
        out.push(t.design ? { mime: 'image/png', bytes: await blobBytes(c, 'image/png') } : { mime: 'image/jpeg', bytes: await blobBytes(c, 'image/jpeg', 0.85) });
      } catch (e) {
        console.warn('3D Proof: a picture was left out of the AR file', e);
        // its mean color when its pixels can still be read (owner, 2026-12-08), so a granite face is not exported white
        let mean = null;
        try {
          const c = document.createElement('canvas'); c.width = c.height = 8;
          const x = c.getContext('2d'); x.drawImage(t.image, 0, 0, 8, 8);
          const d = x.getImageData(0, 0, 8, 8).data; const sum = [0, 0, 0]; let n = 0;
          for (let i = 0; i < d.length; i += 4) if (d[i + 3] > 0) { sum[0] += d[i]; sum[1] += d[i + 1]; sum[2] += d[i + 2]; n++; }
          // sRGB picture to the linear colors the writers take
          if (n) mean = sum.map(v => Math.pow(v / n / 255, 2.2));
        } catch (e2) { mean = null; }
        out.push({ mean, design: !!t.design });
      }
    }
    return out;
  }

  async function arFiles(rootObj, T, onRead) {
    let c;
    // review, owner 2026-12-08: the Shape Builder lends its scene only while it is read, so it can put it back at once
    try { c = collect(rootObj, T); } finally { if (onRead) { try { onRead(); } catch (e) { console.warn('3D export: the scene was not given back', e); } } }
    if (!c.parts.length) throw stop('There is no stone to make an AR file of. Click Load Again first.');
    for (const [ds, gs] of [[2048, 1024], [1024, 512]]) {
      const scene = finish(c.parts, await encode(c.textures, ds, gs));
      const glb = window.P3Glb.write(scene), usdz = window.P3Usdz.write(scene);
      const big = Math.max(glb.length, usdz.length);
      if (big > AIM && ds === 2048) continue;
      if (big > MAX) throw stop('The AR file would be too big to send (over 15 MB).');
      const bad = window.P3Glb.check(glb) || window.P3Usdz.check(usdz);
      if (bad) { console.error('3D Proof: AR file check: ' + bad); throw stop('The AR file did not pass its check and was not saved.'); }
      return { glb, usdz, size: scene.size };
    }
    throw stop('The AR file would be too big to send (over 15 MB).');
  }

  // the picture with a caption band across its bottom (order, stones, "Colors are approximate")
  async function picture(shot, words) {
    const band = Math.round(shot.height * 0.045);
    const c = document.createElement('canvas');
    c.width = shot.width; c.height = shot.height + band;
    const x = c.getContext('2d');
    x.fillStyle = '#ffffff'; x.fillRect(0, 0, c.width, c.height);
    x.drawImage(shot, 0, 0);
    x.fillStyle = '#e5e7eb'; x.fillRect(0, shot.height, c.width, Math.max(2, Math.round(band * 0.03)));
    let size = Math.round(band * 0.42);
    try { await document.fonts.load('500 ' + size + 'px Geist'); } catch (e) { /* the system font */ }
    const font = s => '500 ' + s + 'px Geist, "Segoe UI", sans-serif';
    x.font = font(size);
    while (size > 10 && x.measureText(words).width > c.width - band) { size--; x.font = font(size); }
    x.fillStyle = '#111827'; x.textBaseline = 'middle';
    x.fillText(words, Math.round(band / 2), shot.height + band / 2);
    return blobBytes(c, 'image/png');
  }

  root.P3Export = { finish, caption, base64, collect, arFiles, picture, METER: M };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.P3Export;
})(typeof window !== 'undefined' ? window : globalThis);
