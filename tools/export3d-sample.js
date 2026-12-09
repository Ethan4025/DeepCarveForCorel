/* DeepCarve: a sample of the Shape Builder's Export 3D made in node (owner, 2026-12-09: "the 3D export did not render right
 * on iPhone Quick Look"). The builder is loaded with the real three.js (ui\shapebuilder\sb-nodekit.js), a French-top tablet
 * 36 x 24 x 8 is set on a base 48 x 14 x 8, its 3D view is built as on screen, and the AR files are made from it the way
 * Export 3D makes them (P3Export collect and finish, P3Glb, P3Usdz). The granite pictures are read from ui\shapebuilder\granites.
 * No face designs (they come from CorelDRAW), unless --carve: then a made-up design (owner, 2026-12-09: the engraving carved
 * in 3D) is put on the tablet's front as the add-on would send it: its colour picture and its class mask (a sunk panel with
 * polish letters left standing in it, V-cut lettering under it, a gold leaf line), carved by ui\proof3d\p3-carve.js into
 * normal, occlusion and leaf maps, written with the stones. Nothing outside the output folder is written.
 *
 *   node tools\export3d-sample.js [output folder] [--carve]     (default: .\export3d-sample)
 *   -> sample.glb, sample.usdz, report.json (each stone's numbers as drawn and as written, and the files' own checks);
 *      with --carve also design.png, design.mask.png, normal.png, occlusion.png, leaf.png (the maps as written)
 */
'use strict';
const fs = require('fs'), path = require('path');
const ui = path.join(__dirname, '..', 'ui');
const kit = require(path.join(ui, 'shapebuilder', 'sb-nodekit.js'));
const X = require(path.join(ui, 'proof3d', 'p3-export.js')), G = require(path.join(ui, 'proof3d', 'p3-glb.js')), U = require(path.join(ui, 'proof3d', 'p3-usdz.js'));
const M = require(path.join(ui, 'proof3d', 'p3-mesh.js'));

const args = process.argv.slice(2), carve = args.includes('--carve');
const out = path.resolve(args.filter(a => !a.startsWith('--'))[0] || 'export3d-sample');
fs.mkdirSync(out, { recursive: true });

const { C, win, THREE: T } = kit.loadBuilder({ real: true, pictures: true });
if (!C || !C.T3 || !C.T3.ok) throw new Error('the builder 3D view did not start in node');
const P = C.newPiece('tablet'); P.top = 'top:french'; P.dims.length = 36; P.dims.height = 24; P.dims.width = 8; C.P = P; C.refresh(true);
const b = C.newPiece('base'); b.dims.length = 48; b.dims.width = 14; b.dims.height = 8; win.SBPlace.addPiece(C.ROOT, 'base', b); C.refresh(true);

const root = new T.Group(); root.add(C.T3.group);
const carved = carve ? carveDesign() : null;
const c = X.collect(root, T);
// the granite pictures as the page would send them (the file's own bytes)
const images = c.textures.map(t => {
  const src = t.image && t.image.src ? String(t.image.src) : '';
  const f = src && !/^[a-z]+:/i.test(src) ? path.join(ui, src) : '';
  if (f && fs.existsSync(f)) return { mime: /\.png$/i.test(f) ? 'image/png' : 'image/jpeg', bytes: new Uint8Array(fs.readFileSync(f)) };
  if (t.image && t.image.bytes) return { mime: 'image/png', bytes: t.image.bytes };     // --carve: the design's pictures
  return { mean: null, design: !!t.design };
});
const scene = X.finish(c.parts, images);
const glb = G.write(scene), usdz = U.write(scene);
fs.writeFileSync(path.join(out, 'sample.glb'), glb);
fs.writeFileSync(path.join(out, 'sample.usdz'), usdz);

const asDrawn = {};
for (const k of [...new Set(c.parts.filter(p => p.kind === 'stone').map(p => p.piece))]) {
  const ps = c.parts.filter(p => p.kind === 'stone' && p.piece === k);
  asDrawn[ps[0].pieceName || 'Stone' + k] = Object.assign({ meshes: ps.length }, M.statsOfParts(ps));
}
const report = {
  made: new Date().toISOString(), stones: 'French-top tablet 36 x 24 x 8 on a base 48 x 14 x 8',
  sizeInches: scene.size.map(v => +v.toFixed(3)), meshes: scene.meshes.map(m => ({ name: m.name, kind: m.kind || 'part', triangles: m.idx.length / 3, groups: m.groups ? m.groups.length : 1 })),
  asDrawn, written: scene.report, carve: carved ? carveReport(carved, glb, usdz) : undefined, problems: X.problems(scene.report), glbCheck: G.check(glb), usdzCheck: U.check(usdz), glbBytes: glb.length, usdzBytes: usdz.length
};
fs.writeFileSync(path.join(out, 'report.json'), JSON.stringify(report, null, 2));
console.log(JSON.stringify({ out, meshes: report.meshes, written: report.written.stones.map(s => ({ name: s.name, tris: s.tris, inward: s.inward, slivers: s.slivers, open: s.open, closed: s.closed })),
  problems: report.problems, glbCheck: report.glbCheck, usdzCheck: report.usdzCheck, carve: report.carve }, null, 1));
if (report.problems || report.glbCheck || report.usdzCheck || (report.carve && report.carve.problems.length)) process.exitCode = 1;

/* --carve: a made-up face design, 28 x 14 in on the tablet's front (its polished face is z = 4), as the add-on sends it: a
   colour picture and a mask of the same size (gray = class id * 17, no anti-aliasing) with the face's classes. The maps are
   made by P3Carve.build as P3Map.dress makes them on the page, and put on the design's overlay the same way. */
function carveDesign() {
  const zlib = require('zlib');
  require(path.join(ui, 'proof3d', 'p3-carve.js'));
  const K = globalThis.P3Carve;
  const W = 28, H = 14, ppi = 25, w = W * ppi, h = H * ppi, pxIn = 1 / ppi;
  const classes = [
    { id: 1, cls: 'sunkpanel', profile: 'floor', depth: 0.25, metal: false },
    { id: 2, cls: 'polish', profile: 'keep', depth: 0, metal: false },
    { id: 3, cls: 'vcut', profile: 'v', depth: 0.125, metal: false },
    { id: 4, cls: 'vcut', profile: 'v', depth: 0.125, metal: true }
  ];
  const ids = new Uint8Array(w * h);
  const box = (x0, y0, x1, y1, id) => {                       // inches from the design's top left
    for (let y = Math.round(y0 * ppi); y < Math.round(y1 * ppi); y++) for (let x = Math.round(x0 * ppi); x < Math.round(x1 * ppi); x++) ids[y * w + x] = id;
  };
  box(1, 0.5, 27, 7.5, 1);                                    // the sunk panel
  for (let i = 0; i < 5; i++) { box(3 + i * 4.6, 1.5, 3.6 + i * 4.6, 6.5, 2); box(3 + i * 4.6, 1.5, 5.6 + i * 4.6, 2.1, 2); }   // polish letters in it
  for (let i = 0; i < 8; i++) { box(2 + i * 3.1, 9, 2.45 + i * 3.1, 12, 3); box(2 + i * 3.1, 10.3, 4 + i * 3.1, 10.7, 3); }      // V-cut lettering
  box(4, 13, 24, 13.35, 4);                                   // a gold leaf line
  const gray = new Uint8Array(w * h), alpha = new Uint8Array(w * h), mask = new Uint8Array(w * h * 4), col = new Uint8Array(w * h * 4);
  const shade = { 1: [196, 196, 192], 2: [28, 28, 30], 3: [200, 200, 198], 4: [212, 175, 55] };
  for (let i = 0; i < w * h; i++) {
    const id = ids[i];
    gray[i] = id * K.STEP; alpha[i] = id ? 255 : 0;
    mask[i * 4] = mask[i * 4 + 1] = mask[i * 4 + 2] = gray[i]; mask[i * 4 + 3] = alpha[i];
    if (id) { const c = shade[id]; col[i * 4] = c[0]; col[i * 4 + 1] = c[1]; col[i * 4 + 2] = c[2]; col[i * 4 + 3] = 255; }
  }
  const t0 = Date.now();
  const m = K.build(gray, alpha, w, h, classes, pxIn, { rough: 0.6 });
  const ms = Date.now() - t0;
  for (let i = 0; i < w * h; i++) if (col[i * 4 + 3]) { const k = 0.5 + 0.5 * m.aoVals[i]; for (let c = 0; c < 3; c++) col[i * 4 + c] = Math.round(col[i * 4 + c] * k); }
  const png = px => K.png.encode(zlib, w, h, px, 4);
  const files = { 'design.png': png(col), 'design.mask.png': png(mask), 'normal.png': png(m.normal), 'occlusion.png': png(m.ao) };
  if (m.mr) files['leaf.png'] = png(m.mr);
  for (const [n, b] of Object.entries(files)) fs.writeFileSync(path.join(out, n), b);
  const tex = name => { const t = new T.Texture({ width: w, height: h, naturalWidth: w, naturalHeight: h, complete: true, bytes: files[name] }); t.wrapS = t.wrapT = T.ClampToEdgeWrapping; return t; };
  const mat = new T.MeshStandardMaterial({ map: tex('design.png'), normalMap: tex('normal.png'), aoMap: tex('occlusion.png'), transparent: true, roughness: 1, metalness: m.mr ? 1 : 0 });
  if (m.mr) { mat.metalnessMap = mat.roughnessMap = tex('leaf.png'); }
  const g = new T.PlaneGeometry(W, H);
  g.setAttribute('uv2', g.attributes.uv);
  const art = new T.Mesh(g, mat);
  art.position.set(0, 8 + 2 + H / 2, 4.02);
  art.userData = { p3art: true, key: 'main.front' };
  root.add(art);
  return { w, h, ppi, ms, stats: m.stats, files: Object.keys(files), leaf: !!m.mr, meanAo: m.aoVals.reduce((a, v) => a + v, 0) / m.aoVals.length };
}

// what the files say of the design: its material's maps, the pictures' sizes, the USD shader connections
function carveReport(cv, glb, usdz) {
  const problems = [];
  const dv = new DataView(glb.buffer, glb.byteOffset, glb.byteLength), jl = dv.getUint32(12, true);
  const J = JSON.parse(Buffer.from(glb.subarray(20, 20 + jl)).toString('utf8'));
  const artMat = (J.materials || []).find(mt => mt.normalTexture);
  if (!artMat) problems.push('no material with a normal map in the GLB');
  else {
    if (!artMat.occlusionTexture) problems.push('the design has no occlusion map in the GLB');
    if (cv.leaf && !(artMat.pbrMetallicRoughness || {}).metallicRoughnessTexture) problems.push('the leaf has no metal map in the GLB');
  }
  const bin = glb.subarray(20 + jl + 8);
  const sizes = (J.images || []).map(im => {
    const bv = J.bufferViews[im.bufferView], b = bin.subarray(bv.byteOffset || 0, (bv.byteOffset || 0) + bv.byteLength);
    return im.mimeType === 'image/png' ? [new DataView(b.buffer, b.byteOffset).getUint32(16), new DataView(b.buffer, b.byteOffset).getUint32(20)] : 'jpeg';
  });
  const designPics = sizes.filter(s => Array.isArray(s) && s[0] === cv.w && s[1] === cv.h).length;
  if (designPics !== cv.files.length - 1) problems.push('the GLB has ' + designPics + ' design-sized pictures, not ' + (cv.files.length - 1));
  const text = Buffer.from(usdz).toString('latin1');
  for (const k of ['inputs:normal.connect', 'inputs:occlusion.connect', 'sourceColorSpace = "raw"']) if (text.indexOf(k) < 0) problems.push('the USDZ has no ' + k);
  if (cv.leaf && text.indexOf('inputs:metallic.connect') < 0) problems.push('the USDZ leaf has no metallic connection');
  return { designPx: [cv.w, cv.h], ppi: cv.ppi, mapsMs: cv.ms, heights: cv.stats, meanOcclusion: +cv.meanAo.toFixed(3), files: cv.files,
    glbImages: sizes, glbDesignMaterial: artMat ? { normal: !!artMat.normalTexture, occlusion: !!artMat.occlusionTexture, metalRough: !!(artMat.pbrMetallicRoughness || {}).metallicRoughnessTexture } : null,
    problems };
}
