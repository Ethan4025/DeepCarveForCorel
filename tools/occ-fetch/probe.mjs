// Headless probe: load replicad + OpenCascade wasm in Node, build a 24x8x36 stone with a filleted top edge and
// a sunk rectangular pocket, mesh it, export STEP. Read-only research; run: node probe.mjs
import { performance } from "node:perf_hooks";
import fs from "node:fs";
import opencascade from "replicad-opencascadejs";
import * as R from "replicad";

const t = () => performance.now();
const ms = (a) => (performance.now() - a).toFixed(0) + " ms";
const tris = (m) => m.triangles.length / 3;

let a = t();
const oc = await opencascade(); // Node: wasm read from file next to the .js (import.meta.url); browser: fetch + locateFile
R.setOC(oc);
console.log("init", ms(a), "wasm heap MB", (oc.wasmMemory.buffer.byteLength / 1048576).toFixed(0), "rss MB", (process.memoryUsage().rss / 1048576).toFixed(0));

// 1. the box: X width 24, Y thickness 8, Z height 36 (makeBaseBox centres X/Y, sits on z=0)
a = t();
let stone = R.makeBaseBox(24, 8, 36);
// 2. fillet the top edges (edges lying in the plane z=36), radius 1.5
stone = stone.fillet(1.5, (e) => e.inPlane("XY", 36));
// 3. sunk "text-like" pocket on the front face (y=-4): 12 x 3, 0.375 deep
const pocket = R.makeBox([-6, -4.5, 24], [6, -4 + 0.375, 27]);
stone = stone.cut(pocket);
console.log("build box+fillet+pocket", ms(a));

a = t();
const m = stone.mesh({ tolerance: 0.01, angularTolerance: 0.1 });
const e = stone.meshEdges({ tolerance: 0.01, angularTolerance: 0.1 });
console.log("mesh", ms(a), "verts", m.vertices.length / 3, "tris", tris(m), "faces", m.faceGroups.length, "edge segs", e.lines.length / 6);
console.log("faceGroup[0]", JSON.stringify(m.faceGroups[0]), "first tri", m.triangles.slice(0, 3));

// face tagging: the front face(s) and the pocket floor by FaceFinder, matched to faceGroups by hash
// replicad "XZ" plane normal is -Y, so inPlane("XZ", d) is the plane y = -d
const front = new R.FaceFinder().inPlane("XZ", 4).find(stone);
const floor = new R.FaceFinder().inPlane("XZ", 4 - 0.375).find(stone);
const topRound = new R.FaceFinder().ofSurfaceType("CYLINDRE").find(stone);
const tag = new Map(); for (const f of front) tag.set(f.hashCode, "polish"); for (const f of floor) tag.set(f.hashCode, "pocket"); for (const f of topRound) tag.set(f.hashCode, "round");
const tagged = m.faceGroups.map((g) => tag.get(g.faceId) || "-");
console.log("front faces", front.length, "pocket floor", floor.length, "fillet faces", topRound.length, "faceGroup tags", tagged.join(","));

// 4. any outline: serpentine-ish top drawn with beziers, polish band by 2D offset, chamfered top edges
a = t();
const outline = R.draw([-12, 0]).lineTo([12, 0]).lineTo([12, 30])
  .cubicBezierCurveTo([0, 34], [8, 36], [4, 30]).cubicBezierCurveTo([-12, 30], [-4, 30], [-8, 36]).close();
const tablet = outline.sketchOnPlane("XZ").extrude(-8); // XZ plane normal is -Y; extrude toward +Y... sign checked below
const band = outline.offset(-1); // margin/polish band: inner outline 1 in. in
const bandSolid = band.sketchOnPlane("XZ", -0.001).extrude(0.25); // thin raised/sunk band test
const chamf = tablet.chamfer(0.5, (f) => f.inDirection("Y").not((g) => g.inPlane("XY", 0)));
const mt = chamf.mesh({ tolerance: 0.01, angularTolerance: 0.1 });
console.log("serpentine tablet+offset+chamfer", ms(a), "tris", tris(mt), "bbox", JSON.stringify(tablet.boundingBox.bounds), "band faces", bandSolid.faces.length);

// 5. edge profile swept around a closed planar path (a bullnose quarter-round 'tool' around a rectangle top)
a = t();
try {
  const path = R.drawRoundedRectangle(20, 6, 0.01).sketchOnPlane("XY", 36).wire;
  const prof = R.drawCircle(0.5).sketchOnPlane(new R.Plane([10, 0, 36], [0, 1, 0], [0, 0, 1].map((x) => x))).wire;
  const ring = R.genericSweep(prof, path, { frenet: true });
  console.log("sweep around closed path", ms(a), "valid", ring.solids.length, "tris", tris(ring.mesh({ tolerance: 0.02 })));
} catch (err) { console.log("sweep failed", ms(a), String(err && err.message || err)); }

// 6. revolve (vase/urn style)
a = t();
const vase = R.draw([0, 0]).lineTo([3, 0]).cubicBezierCurveTo([2, 8], [5, 3], [1, 6]).lineTo([0, 8]).close()
  .sketchOnPlane("XZ").revolve([0, 0, 1]);
console.log("revolve", ms(a), "tris", tris(vase.mesh({ tolerance: 0.01 })));

// 7. real sunk text: font outline -> extrude -> cut (V-cut would need draft or a loft; this is a flat-bottom pocket)
const fontFile = "C:/Windows/Fonts/times.ttf";
if (fs.existsSync(fontFile)) {
  a = t();
  const buf = fs.readFileSync(fontFile);
  await R.loadFont(buf.buffer.slice(buf.byteOffset, buf.byteOffset + buf.byteLength), "times");
  const txt = R.drawText("SMITH", { fontSize: 3, fontFamily: "times" }).translate(-6, 14);
  const cutter = txt.sketchOnPlane("XZ", 3.75).extrude(0.5); // y=-3.75 .. -4.25: 0.25 deep into the front face y=-4
  let lettered = R.makeBaseBox(24, 8, 36).cut(cutter);
  const ml = lettered.mesh({ tolerance: 0.005, angularTolerance: 0.1 });
  console.log("text cut", ms(a), "tris", tris(ml), "faces", ml.faceGroups.length);
}

// 8. STEP export
a = t();
const step = stone.blobSTEP();
const txt = await step.text();
console.log("STEP", ms(a), "bytes", txt.length, txt.slice(0, 13));
console.log("rss MB", (process.memoryUsage().rss / 1048576).toFixed(0), "wasm heap MB", (oc.wasmMemory.buffer.byteLength / 1048576).toFixed(0));
