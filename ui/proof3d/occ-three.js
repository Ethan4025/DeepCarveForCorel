/* DeepCarve exact 3D (OpenCascade, branch opencascade): one keyed mesh from the worker (occ\occ-mesh.js) as a three.js
 * geometry, as sb-3d.js makes its own (position, normal, uv in inches, an index; smooth, so Export 3D keeps its normals).
 *   OccThree.geometry(THREE, m) -> THREE.BufferGeometry      m: { pos, nrm, uv, idx } (typed arrays)
 */
(function (root) {
  'use strict';
  function geometry(T, m) {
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
