/* DeepCarve exact 3D (OpenCascade, branch opencascade): one keyed mesh from the worker (occ\occ-mesh.js) as a three.js
 * geometry, as sb-3d.js makes its own (position, normal, uv in inches, an index; smooth, so Export 3D keeps its normals).
 *   OccThree.geometry(THREE, m) -> THREE.BufferGeometry      m: { pos, nrm, uv, idx, rock } (typed arrays)
 * owner, 2026-12-10: a rock pitch face the worker chipped (m.rock, occ\occ-rock.js) is made as the builder makes its own
 * chips (sb-3d.js rockGeo): every facet flat with corners of its own and its own tone (a color per corner), flagged rock,
 * so the view, the 3D Proof and Export 3D treat it as the builder's rock pitch.
 */
(function (root) {
  'use strict';
  function rng(seed) { return function () { seed |= 0; seed = seed + 0x6D2B79F5 | 0; let t = Math.imul(seed ^ seed >>> 15, 1 | seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }
  function chips(T, m) {
    let h = 0x811c9dc5; const k = String(m.key || ''); for (let i = 0; i < k.length; i++) { h ^= k.charCodeAt(i); h = Math.imul(h, 0x01000193) >>> 0; }
    const rnd = rng(h), P = [], U = [], C = [], I = m.idx;
    for (let i = 0; i < I.length; i += 3) {
      const sh = 0.8 + rnd() * 0.34, warm = 0.985 + rnd() * 0.03;
      for (let c = 0; c < 3; c++) { const j = I[i + c]; P.push(m.pos[j * 3], m.pos[j * 3 + 1], m.pos[j * 3 + 2]); U.push(m.uv[j * 2], m.uv[j * 2 + 1]); C.push(sh * warm, sh, sh * (2 - warm)); }
    }
    const g = new T.BufferGeometry();
    g.setAttribute('position', new T.Float32BufferAttribute(P, 3));
    g.setAttribute('uv', new T.Float32BufferAttribute(U, 2));
    g.setAttribute('color', new T.Float32BufferAttribute(C, 3));
    g.computeVertexNormals(); g.userData.rock = true; g.userData.occ = true;
    return g;
  }
  function geometry(T, m) {
    if (m.rock) return chips(T, m);
    const g = new T.BufferGeometry();
    g.setAttribute('position', new T.Float32BufferAttribute(m.pos, 3));
    g.setAttribute('normal', new T.Float32BufferAttribute(m.nrm, 3));
    g.setAttribute('uv', new T.Float32BufferAttribute(m.uv, 2));
    g.setIndex(new T.BufferAttribute(m.idx instanceof Uint32Array ? m.idx : Uint32Array.from(m.idx), 1));
    g.userData.smooth = true; g.userData.occ = true;
    return g;
  }
  root.OccThree = { geometry };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.OccThree;
})(typeof window !== 'undefined' ? window : globalThis);
