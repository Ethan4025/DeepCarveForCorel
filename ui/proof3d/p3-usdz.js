/* DeepCarve 3D Proof: our own .usdz writer for Make AR file (batch p3c, docs\Proof3D.md), for AR Quick Look on an iPhone
 * or iPad. Pure: no page, no three.js; p3-selftest.js writes a file and reads it back in node.
 *   const text = P3Usdz.usda(scene, names);  // the scene as USD text (meters, y up, front +z)
 *   const bytes = P3Usdz.write(scene);       // Uint8Array: a zip, every entry stored (no compression), each entry's data
 *                                            // starting at a multiple of 64 bytes, proof.usda first, then textures/tN.png|jpg
 *   P3Usdz.read(bytes)                       // [{ name, at, data, crc, crcOk }] (throws when it is not a zip like that)
 *   P3Usdz.check(bytes)                      // null when good, else what is wrong (the add-on checks again: Proof3DFiles.CheckUsdz)
 *   P3Usdz.crc32(bytes)                      // crc32("123456789") = 0xCBF43926
 * The scene is the one P3Glb takes (colors linear; uv as three.js has it, v up, which is USD's st too). A stone (owner,
 * 2026-12-09) is one Mesh named after it, its points shared, normals and st per corner (faceVarying, so a finish's edge
 * stays sharp), drawn from the front only, with one GeomSubset per finish bound to its material.
 * A carved face design (owner, 2026-12-09) also has its normal map (inputs:normal, raw, scale 2 bias -1), its occlusion
 * (inputs:occlusion from r) and for leaf its roughness (g) and metal (b); AR Quick Look may leave the occlusion unused.
 */
(function (root) {
  'use strict';
  let table = null;
  function crc32(b) {
    if (!table) {
      table = new Uint32Array(256);
      for (let i = 0; i < 256; i++) { let c = i; for (let k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ (c >>> 1) : c >>> 1; table[i] = c >>> 0; }
    }
    let c = 0xFFFFFFFF;
    for (let i = 0; i < b.length; i++) c = table[(c ^ b[i]) & 0xFF] ^ (c >>> 8);
    return (c ^ 0xFFFFFFFF) >>> 0;
  }

  const num = (v, d) => { const s = (+v).toFixed(d).replace(/\.?0+$/, ''); return s === '-0' ? '0' : s; };
  const tuple = (a, d) => '(' + a.map(v => num(v, d)).join(', ') + ')';
  function list(arr, size, d) {
    const out = [];
    for (let i = 0; i < arr.length; i += size) out.push(size === 1 ? String(arr[i]) : tuple(Array.from(arr.subarray ? arr.subarray(i, i + size) : arr.slice(i, i + size)), d));
    return '[' + out.join(', ') + ']';
  }

  function imageName(scene, i) { const im = scene.images[i]; return 'textures/t' + i + (im.mime === 'image/png' ? '.png' : '.jpg'); }

  function usda(scene) {
    const L = [];
    L.push('#usda 1.0', '(', '    defaultPrim = "Root"', '    metersPerUnit = 1', '    upAxis = "Y"', '    doc = "DeepCarve 3D Proof"', ')', '');
    L.push('def Xform "Root"', '{');
    L.push('    def Scope "Materials"', '    {');
    (scene.materials || []).forEach((m, i) => {
      const P = '/Root/Materials/M' + i;
      const tex = m.tex && scene.images && scene.images[m.tex.image] ? m.tex : null;
      // carving (owner, 2026-12-09): a carved design's normal, occlusion and leaf maps, only with its picture
      const has = t => tex && t && scene.images && scene.images[t.image] ? t : null;
      const ntex = has(m.ntex), aotex = has(m.aotex), mrtex = has(m.mrtex);
      L.push('        def Material "M' + i + '"', '        {');
      L.push('            token outputs:surface.connect = <' + P + '/Surface.outputs:surface>');
      L.push('            def Shader "Surface"', '            {');
      L.push('                uniform token info:id = "UsdPreviewSurface"');
      if (tex) L.push('                color3f inputs:diffuseColor.connect = <' + P + '/Picture.outputs:rgb>');
      else L.push('                color3f inputs:diffuseColor = ' + tuple(m.color, 5));
      if (m.emissive && m.emissive.some(v => v > 0)) L.push('                color3f inputs:emissiveColor = ' + tuple(m.emissive, 5));
      if (mrtex) {
        L.push('                float inputs:roughness.connect = <' + P + '/Leaf.outputs:g>');
        L.push('                float inputs:metallic.connect = <' + P + '/Leaf.outputs:b>');
      } else {
        L.push('                float inputs:roughness = ' + num(m.rough == null ? 1 : m.rough, 3));
        L.push('                float inputs:metallic = 0');
      }
      if (ntex) L.push('                normal3f inputs:normal.connect = <' + P + '/Normal.outputs:rgb>');
      if (aotex) L.push('                float inputs:occlusion.connect = <' + P + '/Occlusion.outputs:r>');
      if (tex && m.blend) L.push('                float inputs:opacity.connect = <' + P + '/Picture.outputs:a>');
      else if (m.blend) L.push('                float inputs:opacity = ' + num(m.alpha == null ? 1 : m.alpha, 4));
      L.push('                token outputs:surface', '            }');
      if (tex) {
        const w = tex.wrap === 'clamp' ? 'clamp' : 'repeat';
        L.push('            def Shader "Picture"', '            {');
        L.push('                uniform token info:id = "UsdUVTexture"');
        L.push('                asset inputs:file = @' + imageName(scene, tex.image) + '@');
        L.push('                float2 inputs:st.connect = <' + P + '/St.outputs:result>');
        L.push('                token inputs:wrapS = "' + w + '"', '                token inputs:wrapT = "' + w + '"');
        L.push('                token inputs:sourceColorSpace = "sRGB"');
        // a tint, and the material's own see-through amount on the picture's alpha (the .glb keeps it in baseColorFactor)
        const a = m.blend && m.alpha != null ? m.alpha : 1;
        if (m.color.some(v => Math.abs(v - 1) > 1e-4) || a < 1 - 1e-4) L.push('                float4 inputs:scale = ' + tuple([m.color[0], m.color[1], m.color[2], a], 5));
        L.push('                float3 outputs:rgb', '                float outputs:a', '            }');
        // the maps are data, not colour (raw); the normal map's 0..1 made -1..1 (scale 2, bias -1), +y up the picture
        const map = (name, t, outs, normal) => {
          L.push('            def Shader "' + name + '"', '            {');
          L.push('                uniform token info:id = "UsdUVTexture"');
          L.push('                asset inputs:file = @' + imageName(scene, t.image) + '@');
          L.push('                float2 inputs:st.connect = <' + P + '/St.outputs:result>');
          L.push('                token inputs:wrapS = "clamp"', '                token inputs:wrapT = "clamp"');
          L.push('                token inputs:sourceColorSpace = "raw"');
          if (normal) L.push('                float4 inputs:scale = (2, 2, 2, 1)', '                float4 inputs:bias = (-1, -1, -1, 0)');
          outs.forEach(o => L.push('                ' + o));
          L.push('            }');
        };
        if (ntex) map('Normal', ntex, ['float3 outputs:rgb'], true);
        if (aotex) map('Occlusion', aotex, ['float outputs:r'], false);
        if (mrtex) map('Leaf', mrtex, ['float outputs:g', 'float outputs:b'], false);
        L.push('            def Shader "St"', '            {');
        L.push('                uniform token info:id = "UsdPrimvarReader_float2"');
        L.push('                string inputs:varname = "st"');
        L.push('                float2 outputs:result', '            }');
      }
      L.push('        }');
    });
    L.push('    }');
    const used = new Set();
    (scene.meshes || []).forEach((m, i) => {
      const mn = [Infinity, Infinity, Infinity], mx = [-Infinity, -Infinity, -Infinity];
      for (let k = 0; k < m.pos.length; k += 3) for (let j = 0; j < 3; j++) { mn[j] = Math.min(mn[j], m.pos[k + j]); mx[j] = Math.max(mx[j], m.pos[k + j]); }
      const mat = m.mat != null && scene.materials && scene.materials[m.mat] ? scene.materials[m.mat] : null;
      const name = primName(m.name || 'Stone' + i, used);
      if (m.groups) { stone(L, m, name, mn, mx, scene); return; }
      L.push('    def Mesh "' + name + '" (', '        prepend apiSchemas = ["MaterialBindingAPI"]', '    )', '    {');
      L.push('        uniform bool doubleSided = ' + (mat && mat.double ? 1 : 0));
      L.push('        float3[] extent = [' + tuple(mn, 6) + ', ' + tuple(mx, 6) + ']');
      L.push('        int[] faceVertexCounts = [' + new Array(m.idx.length / 3).fill(3).join(', ') + ']');
      L.push('        int[] faceVertexIndices = ' + list(m.idx, 1));
      L.push('        point3f[] points = ' + list(m.pos, 3, 6));
      if (m.nrm) L.push('        normal3f[] normals = ' + list(m.nrm, 3, 4) + ' (', '            interpolation = "vertex"', '        )');
      if (m.uv) L.push('        texCoord2f[] primvars:st = ' + list(m.uv, 2, 5) + ' (', '            interpolation = "vertex"', '        )');
      L.push('        uniform token subdivisionScheme = "none"');
      if (mat) L.push('        rel material:binding = </Root/Materials/M' + m.mat + '>');
      L.push('    }');
    });
    L.push('}', '');
    return L.join('\n');
  }

  // a prim name USD takes (letters, digits, _; not starting with a digit), never used twice
  function primName(n, used) {
    let s = String(n || 'Stone').replace(/[^A-Za-z0-9_]/g, '_'); if (!/^[A-Za-z_]/.test(s)) s = '_' + s;
    let out = s, k = 2; while (used.has(out)) out = s + '_' + k++;
    used.add(out); return out;
  }
  function stone(L, m, name, mn, mx, scene) {
    const nt = m.idx.length / 3;
    L.push('    def Mesh "' + name + '" (', '        prepend apiSchemas = ["MaterialBindingAPI"]', '    )', '    {');
    L.push('        uniform bool doubleSided = 0');
    L.push('        float3[] extent = [' + tuple(mn, 6) + ', ' + tuple(mx, 6) + ']');
    L.push('        int[] faceVertexCounts = [' + new Array(nt).fill(3).join(', ') + ']');
    L.push('        int[] faceVertexIndices = ' + list(m.idx, 1));
    L.push('        point3f[] points = ' + list(m.pos, 3, 6));
    L.push('        normal3f[] normals = ' + list(m.cnrm, 3, 4) + ' (', '            interpolation = "faceVarying"', '        )');
    const tex = m.cuv && m.groups.some(g => scene.materials && scene.materials[g.mat] && scene.materials[g.mat].tex);
    if (tex) L.push('        texCoord2f[] primvars:st = ' + list(m.cuv, 2, 5) + ' (', '            interpolation = "faceVarying"', '        )');
    L.push('        uniform token subdivisionScheme = "none"');
    L.push('        uniform token subsetFamily:materialBind:familyType = "partition"');
    m.groups.filter(g => g.count > 0).forEach(g => {
      L.push('', '        def GeomSubset "M' + g.mat + '" (', '            prepend apiSchemas = ["MaterialBindingAPI"]', '        )', '        {');
      L.push('            uniform token elementType = "face"', '            uniform token familyName = "materialBind"');
      const ix = []; for (let t = g.start; t < g.start + g.count; t++) ix.push(t);
      L.push('            int[] indices = [' + ix.join(', ') + ']');
      if (scene.materials && scene.materials[g.mat]) L.push('            rel material:binding = </Root/Materials/M' + g.mat + '>');
      L.push('        }');
    });
    L.push('    }');
  }

  // a zip with every entry stored and its data at a multiple of 64 bytes (the .usdz rule), padded in the extra field
  function zip(entries) {
    const enc = new TextEncoder();
    const locals = [], central = [];
    let at = 0;
    entries.forEach(e => {
      const name = enc.encode(e.name), data = e.data, crc = crc32(data);
      let pad = (64 - ((at + 30 + name.length) % 64)) % 64;
      if (pad > 0 && pad < 4) pad += 64;             // an extra field needs at least its 4-byte header
      const h = new Uint8Array(30 + name.length + pad), dv = new DataView(h.buffer);
      dv.setUint32(0, 0x04034b50, true); dv.setUint16(4, 10, true); dv.setUint16(6, 0, true); dv.setUint16(8, 0, true);
      dv.setUint16(10, 0, true); dv.setUint16(12, 33, true);    // 1980-01-01 00:00
      dv.setUint32(14, crc, true); dv.setUint32(18, data.length, true); dv.setUint32(22, data.length, true);
      dv.setUint16(26, name.length, true); dv.setUint16(28, pad, true);
      h.set(name, 30);
      if (pad) { dv.setUint16(30 + name.length, 0x1986, true); dv.setUint16(32 + name.length, pad - 4, true); }
      const c = new Uint8Array(46 + name.length), cv = new DataView(c.buffer);
      cv.setUint32(0, 0x02014b50, true); cv.setUint16(4, 20, true); cv.setUint16(6, 10, true); cv.setUint16(8, 0, true);
      cv.setUint16(10, 0, true); cv.setUint16(12, 0, true); cv.setUint16(14, 33, true);
      cv.setUint32(16, crc, true); cv.setUint32(20, data.length, true); cv.setUint32(24, data.length, true);
      cv.setUint16(28, name.length, true); cv.setUint32(42, at, true);
      c.set(name, 46);
      locals.push(h, data); central.push(c);
      at += h.length + data.length;
    });
    const cdAt = at, cdLen = central.reduce((s, c) => s + c.length, 0);
    const end = new Uint8Array(22), ev = new DataView(end.buffer);
    ev.setUint32(0, 0x06054b50, true); ev.setUint16(8, entries.length, true); ev.setUint16(10, entries.length, true);
    ev.setUint32(12, cdLen, true); ev.setUint32(16, cdAt, true);
    const out = new Uint8Array(cdAt + cdLen + 22);
    let p = 0;
    locals.concat(central, [end]).forEach(x => { out.set(x, p); p += x.length; });
    return out;
  }

  function write(scene) {
    const entries = [{ name: 'proof.usda', data: new TextEncoder().encode(usda(scene)) }];
    (scene.images || []).forEach((im, i) => entries.push({ name: imageName(scene, i), data: im.bytes }));
    return zip(entries);
  }

  function read(bytes) {
    const b = bytes instanceof Uint8Array ? bytes : new Uint8Array(bytes);
    const dv = new DataView(b.buffer, b.byteOffset, b.byteLength);
    const eocd = b.length - 22;
    if (eocd < 0 || dv.getUint32(eocd, true) !== 0x06054b50) throw new Error('no end of central directory');
    const count = dv.getUint16(eocd + 10, true), cdAt = dv.getUint32(eocd + 16, true);
    const out = [];
    let p = 0;
    while (p < cdAt) {
      if (dv.getUint32(p, true) !== 0x04034b50) throw new Error('no local header at ' + p);
      const flags = dv.getUint16(p + 6, true), method = dv.getUint16(p + 8, true), crc = dv.getUint32(p + 14, true);
      const size = dv.getUint32(18 + p, true), usize = dv.getUint32(22 + p, true);
      const nl = dv.getUint16(p + 26, true), el = dv.getUint16(p + 28, true);
      const name = new TextDecoder().decode(b.subarray(p + 30, p + 30 + nl)), at = p + 30 + nl + el;
      const data = b.subarray(at, at + size);
      out.push({ name, at, data, crc, crcOk: crc32(data) === crc, stored: method === 0 && flags === 0 && size === usize, header: p });
      p = at + size;
    }
    if (out.length !== count) throw new Error('the central directory count does not match');
    let c = cdAt;
    for (let i = 0; i < count; i++) {
      if (dv.getUint32(c, true) !== 0x02014b50) throw new Error('no central header');
      const nl = dv.getUint16(c + 28, true), el = dv.getUint16(c + 30, true), cl = dv.getUint16(c + 32, true);
      if (dv.getUint32(c + 42, true) !== out[i].header) throw new Error('central entry ' + i + ' points elsewhere');
      c += 46 + nl + el + cl;
    }
    return out;
  }

  function check(bytes) {
    try {
      const e = read(bytes);
      if (!e.length || !/\.usda$/.test(e[0].name)) return 'the first entry is not a .usda';
      for (const x of e) {
        if (!x.stored) return x.name + ' is compressed';
        if (x.at % 64) return x.name + ' is not 64-byte aligned';
        if (!x.crcOk) return x.name + ' CRC is wrong';
      }
      const text = new TextDecoder().decode(e[0].data);
      if (!/^#usda 1\.0/.test(text) || text.indexOf('metersPerUnit = 1') < 0 || text.indexOf('upAxis = "Y"') < 0) return 'the .usda has no meters or no Y up';
      // owner, 2026-12-09 (carving): every picture the .usda names is in the file
      const names = new Set(e.map(x => x.name));
      for (const a of text.matchAll(/@([^@]+)@/g)) if (!names.has(a[1])) return 'the .usda names a picture that is not in the file: ' + a[1];
      return meshCheck(text);
    } catch (err) { return 'unreadable: ' + err.message; }
  }

  // owner, 2026-12-09: each Mesh's counts agree (faceVarying arrays one per corner, subset faces within the mesh)
  function meshCheck(text) {
    const count = s => s ? (s.match(/\(/g) || []).length : 0;
    for (const m of text.matchAll(/def Mesh "(\w+)"[\s\S]*?\n    \}/g)) {
      const b = m[0], name = m[1], cut = b.indexOf('def GeomSubset'), own = cut >= 0 ? b.slice(0, cut) : b;
      const fc = (own.match(/int\[\] faceVertexCounts = \[([^\]]*)\]/) || [])[1], fi = (own.match(/int\[\] faceVertexIndices = \[([^\]]*)\]/) || [])[1];
      const pts = count((own.match(/point3f\[\] points = \[([^\]]*)\]/) || [])[1]);
      if (fc == null || fi == null || !pts) return name + ' has no faces or points';
      const faces = fc.split(',').length, idx = fi.split(',').map(Number);
      const corners = fc.split(',').reduce((a, v) => a + +v, 0);
      if (idx.length !== corners) return name + ': the face corners and indices do not agree';
      if (idx.some(v => !(v >= 0 && v < pts))) return name + ': an index is past its points';
      for (const [k, re] of [['normals', /normal3f\[\] normals = \[([^\]]*)\]\s*\(\s*interpolation = "(\w+)"/], ['st', /texCoord2f\[\] primvars:st = \[([^\]]*)\]\s*\(\s*interpolation = "(\w+)"/]]) {
        const a = own.match(re); if (!a) continue;
        const want = a[2] === 'faceVarying' ? corners : a[2] === 'vertex' ? pts : a[2] === 'uniform' ? faces : 1;
        if (count(a[1]) !== want) return name + ': the ' + k + ' count is not one per ' + (a[2] === 'faceVarying' ? 'corner' : 'point');
      }
      const seen = new Set();
      for (const sm of b.slice(Math.max(0, cut)).matchAll(/int\[\] indices = \[([^\]]*)\]/g)) {
        for (const f of sm[1].split(',').map(Number)) { if (!(f >= 0 && f < faces)) return name + ': a finish names a face that is not there'; if (seen.has(f)) return name + ': a face is in two finishes'; seen.add(f); }
      }
    }
    return null;
  }

  root.P3Usdz = { usda, write, read, check, crc32, zip };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.P3Usdz;
})(typeof window !== 'undefined' ? window : globalThis);
