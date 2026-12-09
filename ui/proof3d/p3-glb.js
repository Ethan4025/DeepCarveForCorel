/* DeepCarve 3D Proof: our own glTF 2.0 binary (.glb) writer for Make AR file (batch p3c, docs\Proof3D.md). Pure: no page,
 * no three.js; p3-selftest.js writes a file and reads it back in node.
 *   const bytes = P3Glb.write(scene);   // Uint8Array; scene from P3Export (meters, y up, front +z)
 *   const g = P3Glb.read(bytes);        // { json, bin } (throws when it is not a .glb)
 *   P3Glb.check(bytes)                  // null when good, else what is wrong
 * scene = { meshes: [{ pos: Float32Array, nrm: Float32Array, uv: Float32Array | null, idx: Uint32Array, mat, name }
 *                    | { name, kind: 'stone', pos (shared points), idx, cnrm (3 per corner), cuv (2 per corner) | null,
 *                        groups: [{ mat, start, count }] (triangles) }],   a stone (owner, 2026-12-09): one node, one primitive
 *                                                                          per finish, its corners shared within the finish
 *           materials: [{ color: [r, g, b], alpha, emissive: [r, g, b], rough, tex: { image, wrap: 'repeat' | 'clamp' } | null,
 *                         blend, double, ntex, aotex, mrtex ({ image, wrap } | absent: a carved design's normal, occlusion
 *                         and leaf maps, written as normalTexture, occlusionTexture and metallicRoughnessTexture), metal }],
 *           images: [{ mime: 'image/png' | 'image/jpeg', bytes: Uint8Array }] }
 * Colors are linear. uv is three.js's (v up from the picture's bottom); glTF's v runs down, so v is written as 1 - v.
 */
(function (root) {
  'use strict';
  const MAGIC = 0x46546C67, JSON_CHUNK = 0x4E4F534A, BIN_CHUNK = 0x004E4942;
  const FLOAT = 5126, USHORT = 5123, UINT = 5125, ARRAY = 34962, ELEMENTS = 34963;
  const REPEAT = 10497, CLAMP = 33071, LINEAR = 9729, LINEAR_MIPMAP_LINEAR = 9987;

  const pad4 = n => (4 - (n % 4)) % 4;

  function write(scene) {
    const parts = [];                 // pieces of the BIN chunk
    let binLen = 0;
    const views = [], accessors = [];
    function view(bytes, target) {
      const off = binLen;
      parts.push(bytes);
      binLen += bytes.byteLength;
      const p = pad4(binLen);
      if (p) { parts.push(new Uint8Array(p)); binLen += p; }
      const v = { buffer: 0, byteOffset: off, byteLength: bytes.byteLength };
      if (target) v.target = target;
      views.push(v);
      return views.length - 1;
    }
    const u8 = a => new Uint8Array(a.buffer, a.byteOffset, a.byteLength);
    function accessor(arr, type, comp, target, minmax) {
      const a = { bufferView: view(u8(arr), target), componentType: comp, count: arr.length / (type === 'VEC3' ? 3 : type === 'VEC2' ? 2 : 1), type };
      if (minmax) {
        const mn = [Infinity, Infinity, Infinity], mx = [-Infinity, -Infinity, -Infinity];
        for (let i = 0; i < arr.length; i += 3) for (let k = 0; k < 3; k++) { mn[k] = Math.min(mn[k], arr[i + k]); mx[k] = Math.max(mx[k], arr[i + k]); }
        a.min = mn.map(Math.fround); a.max = mx.map(Math.fround);
      }
      accessors.push(a);
      return accessors.length - 1;
    }

    const images = (scene.images || []).map(im => ({ bufferView: view(im.bytes), mimeType: im.mime }));
    const samplers = [], textures = [], texOf = {};
    function texture(t) {
      const k = t.image + '|' + t.wrap;
      if (texOf[k] !== undefined) return texOf[k];
      const w = t.wrap === 'clamp' ? CLAMP : REPEAT;
      let s = samplers.findIndex(x => x.wrapS === w);
      if (s < 0) { samplers.push({ magFilter: LINEAR, minFilter: LINEAR_MIPMAP_LINEAR, wrapS: w, wrapT: w }); s = samplers.length - 1; }
      textures.push({ sampler: s, source: t.image });
      return (texOf[k] = textures.length - 1);
    }
    const materials = (scene.materials || []).map((m, i) => {
      const pbr = { baseColorFactor: [m.color[0], m.color[1], m.color[2], m.alpha == null ? 1 : m.alpha], metallicFactor: 0, roughnessFactor: m.rough == null ? 1 : m.rough };
      if (m.tex && images[m.tex.image]) pbr.baseColorTexture = { index: texture(m.tex) };
      // carving (owner, 2026-12-09): leaf's metal and roughness (G roughness, B metal), the normal map (+y up the picture, glTF's
      // own convention) and the occlusion (R); all linear PNGs on TEXCOORD_0
      if (m.mrtex && images[m.mrtex.image]) { pbr.metallicRoughnessTexture = { index: texture(m.mrtex) }; pbr.metallicFactor = m.metal == null ? 1 : m.metal; }
      const o = { name: 'M' + i, pbrMetallicRoughness: pbr, alphaMode: m.blend ? 'BLEND' : 'OPAQUE', doubleSided: !!m.double };
      if (m.ntex && images[m.ntex.image]) o.normalTexture = { index: texture(m.ntex), scale: 1 };
      if (m.aotex && images[m.aotex.image]) o.occlusionTexture = { index: texture(m.aotex), strength: 1 };
      if (m.emissive && m.emissive.some(v => v > 0)) o.emissiveFactor = m.emissive.slice(0, 3);
      return o;
    });

    const usesTex = mt => !!(mt && (mt.pbrMetallicRoughness.baseColorTexture || mt.pbrMetallicRoughness.metallicRoughnessTexture || mt.normalTexture || mt.occlusionTexture));
    const meshes = [], nodes = [];
    function primitive(pos, nrm, uv, idx, mat, n) {
      const attributes = { POSITION: accessor(pos, 'VEC3', FLOAT, ARRAY, true) };
      if (nrm) attributes.NORMAL = accessor(nrm, 'VEC3', FLOAT, ARRAY);
      if (uv) {
        const u = new Float32Array(uv.length);
        for (let k = 0; k < u.length; k += 2) { u[k] = uv[k]; u[k + 1] = 1 - uv[k + 1]; }
        attributes.TEXCOORD_0 = accessor(u, 'VEC2', FLOAT, ARRAY);
      }
      const ix = n < 65536 ? Uint16Array.from(idx) : Uint32Array.from(idx);
      const prim = { attributes, indices: accessor(ix, 'SCALAR', n < 65536 ? USHORT : UINT, ELEMENTS), mode: 4 };
      if (mat != null && materials[mat]) prim.material = mat;
      return prim;
    }
    // a stone's finish: its own corners, one per point, normal and uv (so a finish's edge stays sharp and its picture its own)
    function group(m, g) {
      const map = new Map(), pos = [], nrm = [], uv = [], idx = [], q = v => Math.round(v * 1e4), qu = v => Math.round(v * 1e6);
      for (let t = g.start; t < g.start + g.count; t++) for (let c = 0; c < 3; c++) {
        const k = t * 3 + c, p = m.idx[k];
        const n = [m.cnrm[k * 3], m.cnrm[k * 3 + 1], m.cnrm[k * 3 + 2]], u = m.cuv ? [m.cuv[k * 2], m.cuv[k * 2 + 1]] : null;
        const key = p + '|' + q(n[0]) + ',' + q(n[1]) + ',' + q(n[2]) + (u ? '|' + qu(u[0]) + ',' + qu(u[1]) : '');
        let j = map.get(key);
        if (j === undefined) {
          j = pos.length / 3; map.set(key, j);
          pos.push(m.pos[p * 3], m.pos[p * 3 + 1], m.pos[p * 3 + 2]); nrm.push(n[0], n[1], n[2]); if (u) uv.push(u[0], u[1]);
        }
        idx.push(j);
      }
      const tex = m.cuv && usesTex(materials[g.mat]);
      return primitive(new Float32Array(pos), new Float32Array(nrm), tex ? new Float32Array(uv) : null, idx, g.mat, pos.length / 3);
    }
    (scene.meshes || []).forEach((m, i) => {
      if (m.groups) {
        const prims = m.groups.filter(g => g.count > 0).map(g => group(m, g));
        if (!prims.length) return;
        meshes.push({ name: m.name || 'Stone' + i, primitives: prims });
        nodes.push({ name: m.name || 'Stone' + i, mesh: meshes.length - 1 });
        return;
      }
      const attributes = { POSITION: accessor(m.pos, 'VEC3', FLOAT, ARRAY, true) };
      if (m.nrm) attributes.NORMAL = accessor(m.nrm, 'VEC3', FLOAT, ARRAY);
      if (m.uv) {
        const uv = new Float32Array(m.uv.length);
        for (let k = 0; k < uv.length; k += 2) { uv[k] = m.uv[k]; uv[k + 1] = 1 - m.uv[k + 1]; }
        attributes.TEXCOORD_0 = accessor(uv, 'VEC2', FLOAT, ARRAY);
      }
      const n = m.pos.length / 3;
      const idx = n < 65536 ? Uint16Array.from(m.idx) : Uint32Array.from(m.idx);
      const prim = { attributes, indices: accessor(idx, 'SCALAR', n < 65536 ? USHORT : UINT, ELEMENTS), mode: 4 };
      if (m.mat != null && materials[m.mat]) prim.material = m.mat;
      meshes.push({ name: m.name || 'Stone' + i, primitives: [prim] });
      nodes.push({ name: m.name || 'Stone' + i, mesh: meshes.length - 1 });
    });

    const json = { asset: { version: '2.0', generator: 'DeepCarve 3D Proof' }, scene: 0, scenes: [{ name: 'Proof', nodes: nodes.map((_, i) => i) }], nodes, meshes };
    if (materials.length) json.materials = materials;
    if (textures.length) { json.textures = textures; json.samplers = samplers; }
    if (images.length) json.images = images;
    json.accessors = accessors;
    json.bufferViews = views;
    json.buffers = [{ byteLength: binLen }];

    let jb = new TextEncoder().encode(JSON.stringify(json));
    const jp = pad4(jb.length);
    if (jp) { const t = new Uint8Array(jb.length + jp); t.set(jb); t.fill(0x20, jb.length); jb = t; }
    const total = 12 + 8 + jb.length + 8 + binLen;
    const out = new Uint8Array(total), dv = new DataView(out.buffer);
    dv.setUint32(0, MAGIC, true); dv.setUint32(4, 2, true); dv.setUint32(8, total, true);
    dv.setUint32(12, jb.length, true); dv.setUint32(16, JSON_CHUNK, true); out.set(jb, 20);
    let at = 20 + jb.length;
    dv.setUint32(at, binLen, true); dv.setUint32(at + 4, BIN_CHUNK, true); at += 8;
    parts.forEach(p => { out.set(p, at); at += p.byteLength; });
    return out;
  }

  function read(bytes) {
    const b = bytes instanceof Uint8Array ? bytes : new Uint8Array(bytes);
    const dv = new DataView(b.buffer, b.byteOffset, b.byteLength);
    if (b.length < 20 || dv.getUint32(0, true) !== MAGIC) throw new Error('not a .glb');
    const version = dv.getUint32(4, true), length = dv.getUint32(8, true);
    const jl = dv.getUint32(12, true);
    if (dv.getUint32(16, true) !== JSON_CHUNK) throw new Error('the first chunk is not JSON');
    const json = JSON.parse(new TextDecoder().decode(b.subarray(20, 20 + jl)));
    let bin = new Uint8Array(0), binLen = 0, at = 20 + jl;
    if (at < b.length) {
      binLen = dv.getUint32(at, true);
      if (dv.getUint32(at + 4, true) !== BIN_CHUNK) throw new Error('the second chunk is not BIN');
      bin = b.subarray(at + 8, at + 8 + binLen);
    }
    return { json, bin, version, length, jsonLength: jl, binLength: binLen };
  }

  // the same checks the add-on runs before it writes the file (Proof3DFiles.CheckGlb)
  function check(bytes) {
    try {
      const g = read(bytes);
      if (g.version !== 2) return 'not version 2';
      if (g.length !== bytes.length) return 'the length is not the byte count';
      if (g.jsonLength % 4 || g.binLength % 4) return 'a chunk is not 4-byte aligned';
      if (20 + g.jsonLength + 8 + g.binLength !== bytes.length) return 'the BIN chunk is not the rest of the file';
      if (!g.json.asset || g.json.asset.version !== '2.0') return 'the asset version is not 2.0';
      for (const v of g.json.bufferViews || []) if ((v.byteOffset || 0) % 4 || (v.byteOffset || 0) + v.byteLength > g.binLength) return 'a buffer view is outside the BIN chunk';
      if (!(g.json.meshes || []).length) return 'no mesh';
      const acc = g.json.accessors || [], mats = g.json.materials || [];
      for (const m of g.json.meshes) for (const p of m.primitives || []) {
        const a = acc[p.attributes.POSITION];
        if (!a || !a.min || !a.max) return 'a POSITION has no min and max';
        // owner, 2026-12-09 (a stone has a primitive per finish): each one's material, counts and index range
        if (p.material != null && !mats[p.material]) return 'a primitive names a material that is not there';
        for (const k of Object.keys(p.attributes)) { const b = acc[p.attributes[k]]; if (!b || b.count !== a.count) return 'the ' + k + ' count of a primitive is not its POSITION count'; }
        if (p.indices != null) {
          const ia = acc[p.indices]; if (!ia || ia.count % 3) return 'the indices of a primitive are not whole triangles';
          const ix = values(g, p.indices); for (const v of ix) if (v >= a.count) return 'an index of a primitive is past its points';
        }
      }
      for (const n of g.json.nodes || []) if (n.mesh != null && !g.json.meshes[n.mesh]) return 'a node names a mesh that is not there';
      // owner, 2026-12-09 (carving): every texture a material names is there, with its picture, and is read through a uv
      const texs = g.json.textures || [], imgs = g.json.images || [];
      for (const t of texs) if (!(t.source >= 0 && imgs[t.source])) return 'a texture has no picture';
      for (const im of imgs) if (!(im.bufferView >= 0 && g.json.bufferViews[im.bufferView])) return 'a picture is not in the BIN chunk';
      const named = mt => [mt.pbrMetallicRoughness && mt.pbrMetallicRoughness.baseColorTexture, mt.pbrMetallicRoughness && mt.pbrMetallicRoughness.metallicRoughnessTexture, mt.normalTexture, mt.occlusionTexture].filter(Boolean);
      for (const mt of mats) for (const r of named(mt)) if (!(r.index >= 0 && texs[r.index])) return 'a material names a texture that is not there';
      for (const m of g.json.meshes) for (const p of m.primitives || []) if (p.material != null && named(mats[p.material]).length && p.attributes.TEXCOORD_0 == null) return 'a primitive with a picture has no uv';
      return null;
    } catch (e) { return 'unreadable: ' + e.message; }
  }

  // an accessor's numbers, read back (for the self-test)
  function values(g, i) {
    const a = g.json.accessors[i], v = g.json.bufferViews[a.bufferView];
    const n = a.count * (a.type === 'VEC3' ? 3 : a.type === 'VEC2' ? 2 : 1);
    const at = g.bin.byteOffset + (v.byteOffset || 0);
    const buf = g.bin.buffer.slice(at, at + v.byteLength);
    const A = a.componentType === FLOAT ? Float32Array : a.componentType === USHORT ? Uint16Array : Uint32Array;
    return Array.from(new A(buf, 0, n));
  }

  root.P3Glb = { write, read, check, values };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.P3Glb;
})(typeof window !== 'undefined' ? window : globalThis);
