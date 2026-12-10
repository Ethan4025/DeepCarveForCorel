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
 *   P3Export.gaps(report)                 // plain words for a stone not quite closed (owner, 2026-12-10), else ''
 */
(function (root) {
  'use strict';
  const M = 0.0254;                                   // one inch in meters
  const AIM = 8 * 1024 * 1024, MAX = 15 * 1024 * 1024;
  const stop = text => { const e = new Error(text); e.stop = true; return e; };
  const clamp01 = v => Math.min(1, Math.max(0, v));

  /* ---------------------------------------------------------------- pure: parts (inches) -> scene (meters) */
  // parts: [{ pos, nrm, uv, idx, mat: { color: [r,g,b] (0..1), alpha, emissive, rough, tex, wrap, blend, double,
  //                                     ntex, aotex, mrtex (a carved face design's normal, occlusion and leaf maps) },
  //           kind, piece, pieceName, rock, smooth }];
  //          tex is an index into images ([{ mime, bytes }] or null when that picture could not be made).
  //          kind (collect, owner 2026-12-09): 'stone' parts of one piece (the same piece value) become ONE mesh (P3Mesh.clean:
  //          welded, every face out, the face lying on another stone left out, even triangles, a group per finish); 'art' (a face
  //          design) and 'overlay' (a cut-out shade) stay meshes of their own, each triangle turned away from the stone. A part
  //          with no kind is written as it is. scene.report: each stone's P3Mesh.stats.
  // color and emissive are already linear: three.js r128 (the bundled one) has no color management, so material and
  // vertex colors go into its shaders as linear values and outputEncoding sRGB makes them sRGB on screen. glTF and
  // UsdPreviewSurface also take linear colors, so they are passed as they are (decoding them again made them darker).
  function finish(parts, images, cache) {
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
    // owner, 2026-12-09: every face of a stone, face design and cut-out shade now points out of the stone, so none is drawn
    // from both sides (a face drawn from both sides hid that it pointed in, and Quick Look draws one side anyway)
    const materialOf = p => {
      const m = p.mat || {};
      const im = imageIndex(m.tex);
      const lost = noBytes(m.tex) ? (images[m.tex].mean || GRAY) : null;
      const mat = {
        color: (m.color || [1, 1, 1]).slice(0, 3).map((v, k) => +clamp01(lost ? v * lost[k] : v).toFixed(5)),
        alpha: m.alpha == null ? 1 : +clamp01(m.alpha).toFixed(4),
        emissive: (m.emissive || [0, 0, 0]).slice(0, 3).map(v => +clamp01(v).toFixed(5)),
        rough: m.rough == null ? 1 : +clamp01(m.rough).toFixed(3),
        tex: im == null ? null : { image: im, wrap: m.wrap === 'clamp' ? 'clamp' : 'repeat' },
        blend: !!m.blend, double: p.kind ? false : !!m.double
      };
      // carving (owner, 2026-12-09): a face design's normal, occlusion and leaf (metal, roughness) maps, kept only with its picture
      if (im != null) {
        const role = t => { const i = imageIndex(t); return i == null ? null : { image: i, wrap: 'clamp' }; };
        const n = role(m.ntex), o = role(m.aotex), r = role(m.mrtex);
        if (n) mat.ntex = n;
        if (o) mat.aotex = o;
        if (r) { mat.mrtex = r; mat.metal = 1; mat.rough = 1; }
      }
      const key = JSON.stringify(mat);
      if (matOf[key] === undefined) { materials.push(mat); matOf[key] = materials.length - 1; }
      return matOf[key];
    };
    // the same material with no picture: for a mesh that has no uv (a picture with no uv is refused by glTF validators)
    const plain = mi => {
      const m = materials[mi]; if (!m.tex) return mi;
      const q = Object.assign({}, m, { tex: null }); delete q.ntex; delete q.aotex; delete q.mrtex; delete q.metal;
      if (m.mrtex) q.rough = 1;
      const key = JSON.stringify(q);
      if (matOf[key] === undefined) { materials.push(q); matOf[key] = materials.length - 1; }
      return matOf[key];
    };
    const toMeters = (P, n) => { const pos = new Float32Array(n * 3); for (let i = 0; i < n; i++) for (let k = 0; k < 3; k++) pos[i * 3 + k] = (P(i)[k] - off[k]) * M; return pos; };
    const kept = list.filter(p => !(p.mat && noBytes(p.mat.tex) && images[p.mat.tex].design));
    const meshes = [], report = { stones: [], hidden: 0 };

    // parts with no kind (written before 2026-12-09, and the self-test's plain parts): each written as it is
    kept.filter(p => !p.kind).forEach(p => {
      const n = p.pos.length / 3, hasUv = !!(p.uv && p.uv.length === n * 2);
      let mi = materialOf(p); if (!hasUv) mi = plain(mi);
      const mat = materials[mi];
      meshes.push({
        pos: toMeters(i => [p.pos[i * 3], p.pos[i * 3 + 1], p.pos[i * 3 + 2]], n),
        idx: p.idx ? Uint32Array.from(p.idx) : Uint32Array.from({ length: n }, (_, i) => i), mat: mi,
        nrm: p.nrm && p.nrm.length === p.pos.length ? Float32Array.from(p.nrm) : null,
        uv: mat.tex && p.uv && p.uv.length === n * 2 ? Float32Array.from(p.uv) : null
      });
    });

    // the stones: one welded mesh per stone, every face pointing out, even triangles, one group per finish (P3Mesh).
    // (review 2026-12-09) The stones do not depend on the pictures' size, so they are made once per collect: cache (an object
    // the caller keeps between calls, arFiles) holds them, and only the finish of each group is chosen again here.
    const X = mesh();
    const stoneParts = kept.filter(p => p.kind === 'stone');
    const look = p => { const m = p.mat || {}; return JSON.stringify([m.color, m.alpha, m.emissive, m.rough, m.tex, m.wrap, m.blend]); };
    const lookId = new Map(), lookPart = [];
    stoneParts.forEach(p => { const k = look(p); if (!lookId.has(k)) { lookId.set(k, lookPart.length); lookPart.push(p); } });
    let made = cache && cache.stones && cache.parts === parts ? cache.stones : null;
    if (!made) {
      const pieces = [], pieceOf = new Map();
      stoneParts.forEach(p => {
        const k = p.piece == null ? 'auto' : p.piece;
        if (!pieceOf.has(k)) { pieceOf.set(k, pieces.length); pieces.push({ key: k, name: p.pieceName || null, parts: [] }); }
        const tex = p.mat && p.mat.tex != null && images && images[p.mat.tex];
        pieces[pieceOf.get(k)].parts.push({ pos: p.pos, nrm: p.nrm, uv: tex ? p.uv : null, idx: p.idx, mat: lookId.get(look(p)), rock: !!p.rock, smooth: !!p.smooth, exact: !!p.exact });
      });
      // no piece group known: the parts that share points are one stone
      const split = [];
      pieces.forEach(pc => { if (pc.key === 'auto') X.components(pc.parts).forEach(ps => split.push({ name: null, parts: ps })); else split.push(pc); });
      // a stone made only of exact OpenCascade faces (sb-3d.js occSwap) is already closed with its points shared: it is not
      // drawn again with even triangles (review 2026-12-09: on a polish band 0.004 in wide that took 20 s and broke it)
      split.forEach(pc => { pc.exact = pc.parts.length > 0 && pc.parts.every(q => q.exact); });
      const stones = split.length ? X.clean(split) : [];
      made = { stones, hidden: stones.hidden || 0, stats: stones.map(S => X.stats(S)), solid: stones.length ? X.solidIndex(stones) : null };
      if (cache) { cache.parts = parts; cache.stones = made; }
    }
    report.hidden = made.hidden;
    const names = new Set();
    made.stones.forEach((S, si) => {
      // each finish of this stone as a material of these pictures (a picture left out: the same finish without it)
      const finOf = lookPart.map(p => materialOf(p));
      const anyUv = S.T.some(t => t.uv && materials[finOf[t.mat]].tex);
      const tris = S.T.map(t => ({ t, mat: anyUv ? finOf[t.mat] : plain(finOf[t.mat]) }));
      tris.sort((x, y) => (x.mat - y.mat) || 0);
      const groups = [];
      tris.forEach((x, i) => { const g = groups[groups.length - 1]; if (g && g.mat === x.mat) g.count++; else groups.push({ mat: x.mat, start: i, count: 1 }); });
      let name = S.name || 'Stone' + (si + 1), k = 2; while (names.has(name)) name = (S.name || 'Stone') + ' ' + k++;
      names.add(name);
      const nt = tris.length, idx = new Uint32Array(nt * 3), cnrm = new Float32Array(nt * 9), cuv = anyUv ? new Float32Array(nt * 6) : null;
      tris.forEach((x, i) => {
        const t = x.t;
        for (let c = 0; c < 3; c++) {
          idx[i * 3 + c] = t.v[c];
          for (let k2 = 0; k2 < 3; k2++) cnrm[i * 9 + c * 3 + k2] = t.n[c][k2];
          if (cuv && t.uv) { cuv[i * 6 + c * 2] = t.uv[c][0]; cuv[i * 6 + c * 2 + 1] = t.uv[c][1]; }
        }
      });
      meshes.push({ name, kind: 'stone', pos: toMeters(i => S.P[i], S.P.length), idx, cnrm, cuv, groups, mat: groups.length ? groups[0].mat : null });
      report.stones.push(Object.assign({ name }, made.stats[si]));
    });

    // face designs and the cut-out shades: separate meshes, each triangle facing out of the stone it lies on
    const solid = made.solid;
    let nd = 0, nm = 0;
    kept.filter(p => p.kind === 'art' || p.kind === 'overlay').forEach(p => {
      const mi = materialOf(p), mat = materials[mi], n = p.pos.length / 3, nt = p.idx ? Math.floor(p.idx.length / 3) : Math.floor(n / 3);
      const pos = [], nrm = [], uv = [];
      const at = (a, i, w) => [a[i * w], a[i * w + 1], a[i * w + 2]].slice(0, w);
      for (let t = 0; t < nt; t++) {
        let ids = p.idx ? [p.idx[t * 3], p.idx[t * 3 + 1], p.idx[t * 3 + 2]] : [t * 3, t * 3 + 1, t * 3 + 2];
        let P = ids.map(i => at(p.pos, i, 3));
        const cr = cross(sub(P[1], P[0]), sub(P[2], P[0])), l = Math.hypot(cr[0], cr[1], cr[2]);
        if (!(l / 2 >= 1e-8)) continue;
        let fn = [cr[0] / l, cr[1] / l, cr[2] / l];
        const sn = p.nrm && p.nrm.length === p.pos.length ? ids.map(i => at(p.nrm, i, 3)) : null;
        let turn = sn ? (sn[0][0] + sn[1][0] + sn[2][0]) * fn[0] + (sn[0][1] + sn[1][1] + sn[2][1]) * fn[1] + (sn[0][2] + sn[1][2] + sn[2][2]) * fn[2] < 0 : false;
        if (turn) { ids = [ids[0], ids[2], ids[1]]; P = [P[0], P[2], P[1]]; fn = fn.map(v => -v); }
        if (solid && X.facesIntoStone(P[0], P[1], P[2], solid, 0.1)) { ids = [ids[0], ids[2], ids[1]]; P = [P[0], P[2], P[1]]; fn = fn.map(v => -v); }
        P.forEach(q => pos.push(q[0], q[1], q[2]));
        ids.forEach(() => nrm.push(fn[0], fn[1], fn[2]));
        if (mat.tex && p.uv && p.uv.length === n * 2) ids.forEach(i => uv.push(p.uv[i * 2], p.uv[i * 2 + 1]));
      }
      if (!pos.length) return;
      const c = pos.length / 3, mi2 = uv.length === c * 2 ? mi : plain(mi);
      meshes.push({
        name: p.kind === 'art' ? 'Design' + (++nd) : 'Mark' + (++nm), kind: p.kind,
        pos: toMeters(i => [pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2]], c), idx: Uint32Array.from({ length: c }, (_, i) => i), mat: mi2,
        nrm: Float32Array.from(nrm), uv: uv.length === c * 2 ? Float32Array.from(uv) : null
      });
    });
    return { meshes, materials, images: imgs, size: list.length ? [mx[0] - mn[0], mx[1] - mn[1], mx[2] - mn[2]] : [0, 0, 0], report };
  }
  const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
  const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
  // P3Mesh: on the page it is loaded first (proof3d.html, shapebuilder.html); in node it is read here
  function mesh() {
    const X = root.P3Mesh || (typeof require === 'function' ? require('./p3-mesh.js') : null);
    if (!X) throw new Error('p3-mesh.js is not loaded');
    return X;
  }
  // what is wrong with an AR file's stones, said in words (null when nothing is). A few faces pointing in (at most 4, or 0.5%
  // of the stone's) are only logged (warn): a doubtful ray on an unusual shape must not leave the customer with no file
  // (review 2026-12-09); more than that refuses the file.
  function problems(report, warn) {
    const bad = [];
    ((report && report.stones) || []).forEach(s => {
      const few = Math.max(4, Math.floor((s.tris || 0) * 0.005));
      if (s.inward > few) bad.push(s.name + ': ' + s.inward + ' faces point into the stone');
      else if (s.inward && warn) warn(s.name + ': ' + s.inward + ' faces may point into the stone');
      if (s.zero) bad.push(s.name + ': ' + s.zero + ' faces have no size');
      if (s.closed && !(s.volume > 0)) bad.push(s.name + ': the stone is inside out');
    });
    return bad.length ? bad.join('; ') : null;
  }

  // owner, 2026-12-10: a stone whose surface is not closed for a reason other than a face left out on purpose (the bottom of
  // a tablet on its base: P3Mesh.stats leftOut), said in plain words; empty when there is none. It never stops the file.
  // (stats gaps: how many places, each a run of open edges; an edge more than two faces share is not one, third review)
  function gaps(report) {
    let all = 0;
    const said = ((report && report.stones) || []).filter(s => s.gaps > 0).map(s => {
      const n = s.gaps; all += n;
      return s.name + ' is not quite closed: ' + n + (n === 1 ? ' small gap' : ' small gaps') + ' in its surface';
    });
    return said.length ? said.join('; ') + '. The file was made anyway; a 3D printer or an AR viewer may show ' + (all === 1 ? 'it.' : 'them.') : '';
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
    const parts = [], textures = [], texOf = new Map(), pieceIds = new Map(); let nextPiece = 0;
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
      // owner, 2026-12-09: which stone (the builder's piece group, sb-3d.js rebuild3D) and what the part is
      let piece = null;
      for (let q = o.parent; q && q !== rootObj.parent; q = q.parent) if (q.userData && q.userData.piece !== undefined) { piece = q; break; }
      const ud = o.userData || {};
      // owner, 2026-12-10 (review): a mesh that names its own stone (a part of a model, sb-3d.js) is a stone of its own in its piece
      let pid = null;
      if (piece) { if (!pieceIds.has(piece)) pieceIds.set(piece, new Map()); const sub = pieceIds.get(piece), sk = ud.stone != null ? String(ud.stone) : ''; if (!sub.has(sk)) sub.set(sk, nextPiece++); pid = sub.get(sk); }
      const kind = ud.p3art ? 'art' : (mat.isMeshBasicMaterial || (mat.transparent && !ud.key)) ? 'overlay' : 'stone';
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
      // carving (owner, 2026-12-09): a face design's normal, occlusion and leaf maps (P3Map.dress), each its own lossless picture
      const role = (t, r) => {
        if (tex == null || !t || !t.image) return null;
        const img = t.image, w = img.naturalWidth || img.width, h = img.naturalHeight || img.height;
        if (!texOf.has(t)) { textures.push({ image: img, design: true, role: r, lost: !(w > 0 && h > 0) || img.complete === false }); texOf.set(t, textures.length - 1); }
        return texOf.get(t);
      };
      const ntex = ud.p3art ? role(mat.normalMap, 'normal') : null, aotex = ud.p3art ? role(mat.aoMap, 'ao') : null;
      const mrtex = ud.p3art && mat.metalnessMap ? role(mat.metalnessMap, 'mr') : null;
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
        kind, piece: pid, pieceName: piece && piece.userData.name ? String(piece.userData.name) + (ud.stone != null ? ' ' + String(ud.stone) : '') : null,
        key: ud.key || null, look: ud.look || null, exact: !!ud.occ, rock: !!(o.geometry.userData && o.geometry.userData.rock), smooth: !flat && (!!o.geometry.index || !!(o.geometry.userData && o.geometry.userData.smooth)),
        mat: {
          color: col, alpha: mat.transparent ? (mat.opacity == null ? 1 : mat.opacity) : 1,
          emissive: mat.emissive ? [mat.emissive.r * ei, mat.emissive.g * ei, mat.emissive.b * ei] : [0, 0, 0],
          rough: typeof mat.roughness === 'number' ? mat.roughness : 1,
          tex, wrap: map && map.wrapS === T.ClampToEdgeWrapping ? 'clamp' : 'repeat', ntex, aotex, mrtex,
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
    const cache = {};      // the stones are made once, whatever the pictures' size (review 2026-12-09)
    // review 2026-12-09: the carving maps (three more design-sized pictures a face) are the first thing given up when the
    // file would be too big: a last try shows the designs flat (their colours keep the cuts' shading) and says so
    const carvedParts = c.parts.some(p => p.mat && (p.mat.ntex != null || p.mat.aotex != null || p.mat.mrtex != null));
    const flatParts = () => c.parts.map(p => {
      if (!p.mat || (p.mat.ntex == null && p.mat.aotex == null && p.mat.mrtex == null)) return p;
      const mat = Object.assign({}, p.mat, { ntex: null, aotex: null, mrtex: null });
      return Object.assign({}, p, { mat });
    });
    const flatTextures = () => c.textures.map(t => t && t.role ? Object.assign({}, t, { lost: true }) : t);
    const tries = [[2048, 1024, false], [1024, 512, false]].concat(carvedParts ? [[1024, 512, true]] : []);
    for (const [ds, gs, flat] of tries) {
      const scene = finish(flat ? flatParts() : c.parts, await encode(flat ? flatTextures() : c.textures, ds, gs), cache);
      const glb = window.P3Glb.write(scene), usdz = window.P3Usdz.write(scene);
      const big = Math.max(glb.length, usdz.length);
      if (big > AIM && ds === 2048) continue;
      if (big > MAX && !flat && carvedParts) { console.warn('3D Proof: AR file over 15 MB with the carving maps; trying the designs flat'); continue; }
      if (big > MAX) throw stop('The AR file would be too big to send (over 15 MB).');
      // owner, 2026-12-09: the stones are checked as Quick Look will draw them (one side of each face only)
      const wrong = problems(scene.report, w => console.warn('3D Proof: AR file stones: ' + w));
      if (wrong) { console.error('3D Proof: AR file stones: ' + wrong); throw stop('The stones in the AR file did not pass their check (' + wrong + ') and it was not saved.'); }
      console.info('3D Proof: AR file stones: ' + JSON.stringify(scene.report));
      const bad = window.P3Glb.check(glb) || window.P3Usdz.check(usdz);
      if (bad) { console.error('3D Proof: AR file check: ' + bad); throw stop('The AR file did not pass its check and was not saved.'); }
      if (flat) console.info('3D Proof: AR file made with the face designs flat (the carving maps made it too big)');
      // owner, 2026-12-10: a stone not closed (other than where a face was left out on purpose) is said, never refused
      const gap = gaps(scene.report);
      if (gap) console.warn('3D Proof: AR file stones: ' + gap);
      return { glb, usdz, size: scene.size, flat: !!flat, gaps: gap,
        note: [flat ? 'The face designs are flat in the AR file (with their carving it would be over 15 MB).' : '', gap].filter(Boolean).join(' ') };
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

  root.P3Export = { finish, caption, base64, collect, arFiles, picture, problems, gaps, METER: M };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.P3Export;
})(typeof window !== 'undefined' ? window : globalThis);
