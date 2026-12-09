/* DeepCarve: a sample of the Shape Builder's Export 3D made in node (owner, 2026-12-09: "the 3D export did not render right
 * on iPhone Quick Look"). The builder is loaded with the real three.js (ui\shapebuilder\sb-nodekit.js), a French-top tablet
 * 36 x 24 x 8 is set on a base 48 x 14 x 8, its 3D view is built as on screen, and the AR files are made from it the way
 * Export 3D makes them (P3Export collect and finish, P3Glb, P3Usdz). The granite pictures are read from ui\shapebuilder\granites.
 * No face designs (they come from CorelDRAW). Nothing outside the output folder is written.
 *
 *   node tools\export3d-sample.js [output folder]     (default: .\export3d-sample)
 *   -> sample.glb, sample.usdz, report.json (each stone's numbers as drawn and as written, and the files' own checks)
 */
'use strict';
const fs = require('fs'), path = require('path');
const ui = path.join(__dirname, '..', 'ui');
const kit = require(path.join(ui, 'shapebuilder', 'sb-nodekit.js'));
const X = require(path.join(ui, 'proof3d', 'p3-export.js')), G = require(path.join(ui, 'proof3d', 'p3-glb.js')), U = require(path.join(ui, 'proof3d', 'p3-usdz.js'));
const M = require(path.join(ui, 'proof3d', 'p3-mesh.js'));

const out = path.resolve(process.argv[2] || 'export3d-sample');
fs.mkdirSync(out, { recursive: true });

const { C, win, THREE: T } = kit.loadBuilder({ real: true, pictures: true });
if (!C || !C.T3 || !C.T3.ok) throw new Error('the builder 3D view did not start in node');
const P = C.newPiece('tablet'); P.top = 'top:french'; P.dims.length = 36; P.dims.height = 24; P.dims.width = 8; C.P = P; C.refresh(true);
const b = C.newPiece('base'); b.dims.length = 48; b.dims.width = 14; b.dims.height = 8; win.SBPlace.addPiece(C.ROOT, 'base', b); C.refresh(true);

const root = new T.Group(); root.add(C.T3.group);
const c = X.collect(root, T);
// the granite pictures as the page would send them (the file's own bytes)
const images = c.textures.map(t => {
  const src = t.image && t.image.src ? String(t.image.src) : '';
  const f = src && !/^[a-z]+:/i.test(src) ? path.join(ui, src) : '';
  if (f && fs.existsSync(f)) return { mime: /\.png$/i.test(f) ? 'image/png' : 'image/jpeg', bytes: new Uint8Array(fs.readFileSync(f)) };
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
  asDrawn, written: scene.report, problems: X.problems(scene.report), glbCheck: G.check(glb), usdzCheck: U.check(usdz), glbBytes: glb.length, usdzBytes: usdz.length
};
fs.writeFileSync(path.join(out, 'report.json'), JSON.stringify(report, null, 2));
console.log(JSON.stringify({ out, meshes: report.meshes, written: report.written.stones.map(s => ({ name: s.name, tris: s.tris, inward: s.inward, slivers: s.slivers, open: s.open, closed: s.closed })),
  problems: report.problems, glbCheck: report.glbCheck, usdzCheck: report.usdzCheck }, null, 1));
if (report.problems || report.glbCheck || report.usdzCheck) process.exitCode = 1;
