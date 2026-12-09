OpenCascade for DeepCarve (exact 3D stones)

replicad_single.js and replicad_single.wasm are the package replicad-opencascadejs 1.2.1
(https://github.com/sgenoud/replicad, a build of Open CASCADE Technology, https://dev.opencascade.org).
They are distributed under the GNU Lesser General Public License version 2.1 (the file LICENSE in this
folder) and are not changed.

The library is kept as two separate, replaceable files and is loaded at run time only (by
ui\proof3d\occ\occ-worker.mjs, through a dynamic import). DeepCarve does not link it into its own code.
To use another build of the library, replace replicad_single.js and replicad_single.wasm in this folder
with a compatible build of the same names (the same exports as replicad-opencascadejs 1.2.x). If the new
build does not load, DeepCarve shows the stone with its standard 3D mesh and says so under the 3D view.

The source of this library is available from https://github.com/sgenoud/replicad (packages/replicad-opencascadejs)
and https://github.com/Open-Cascade-SAS/OCCT. On request DeepCarve provides a copy of the source of the
version shipped.

replicad (MIT, ..\replicad\LICENSE) bundles flatbush (ISC, ..\replicad\LICENSE-flatbush) and opentype.js
(MIT, ..\replicad\LICENSE-opentype).
