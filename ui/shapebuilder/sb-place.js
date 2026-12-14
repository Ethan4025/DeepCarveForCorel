/* DeepCarve Shape Builder: where each piece of an assembly sits (round 14, owner, 2026-12-08).
 * The owner's request: "Build assemblies in the 3D builder and show the assemblies on the artboard, meaning being able to put
 * a tablet or slant on top of a base." An assembly is ONE stone with several pieces: the first die is the stone's own piece
 * (ROOT, uid 'main'); every added piece is in ROOT.stack (docs\ShapeBuilder_Bridge.md, contract A1-A3).
 *
 * This file is pure: no page, no three.js, no CorelDRAW. sb-app.js uses it, and so does sb-selftest.js under node.
 *   SBPlace.placeAll(root)          -> { uid: {x, y, z} }  x = centre, y = bottom, z = centre, front is +z (as sb-3d.js)
 *   SBPlace.addPiece(root, role, p, floor) -> the new uid (re-points the chain: a new base goes under the dies on the ground
 *                                     ...); floor: the lowest uid number it may hand out (the page's high-water mark, so an
 *                                     undo that brought back an older nextUid never makes a uid be used for a second piece)
 *   SBPlace.removePiece(root, uid)  -> true when removed (the last one gone: stack, place and nextUid are deleted)
 *   SBPlace.partId(uid, pid), SBPlace.key(uid, key)   the ids the add-on sees (A2): 'main' stays, 'p2', 'p2-wingL'
 * Rules (owner, 2026-12-08):
 *   - any number of dies on one base, each with its own left-right place; a sub-base under the base is allowed;
 *   - a die sits on a base or a sub-base, a base on a sub-base or on the ground, a sub-base on the ground;
 *   - every top piece sits centred front to back unless a setback is typed; dies with no typed left-right place are spaced
 *     evenly across their support, centred as a group;
 *   - setback is measured from the support's FRONT edge to the piece's front face. Whether the owner means the front or the
 *     back edge is still being asked (docs\Later.md); change SETBACK_FROM below if the answer is the back edge.
 *   - round 14 review: pieces standing on the ground stand side by side, GROUND_GAP apart, centred as a group (a die added
 *     with no base, or a second base, no longer stands inside the first die); a typed left-right offset puts a ground piece's
 *     centre there, measured from the middle. One piece on the ground stays at x = 0, so a single stone is as before. */
(function (root) {
  'use strict';
  const SETBACK_FROM = 'front';
  const GROUND_GAP = 6;   // inches between pieces standing side by side on the ground (round 14 review)
  const NONE = () => ({ on: null, x: null, setback: null });
  const num = v => (v == null || v === '' || !isFinite(+v) ? null : +v);
  const dim = (p, k) => { const v = p && p.dims ? +p.dims[k] : NaN; return isFinite(v) && v > 0 ? Math.min(120, v) : 1; };

  /* every piece in its fixed order: the root first, then the stack as it was added (never reordered: the quote's line ids
     are copied by their order) */
  function pieces(r) {
    const out = [{ uid: 'main', role: 'die', piece: r, place: (r && r.place) || NONE() }];
    ((r && r.stack) || []).forEach(s => { if (s && s.uid && s.piece) out.push({ uid: String(s.uid), role: s.role || 'die', piece: s.piece, place: s.place || NONE() }); });
    return out;
  }
  /* owner, 2026-12-10 (the model builder): the three stacking roles are built-in anchor presets. Each says which face of its
     support it sits on and what it may sit on (owner, 2026-12-08: a die on a base or a sub-base, a base on a sub-base, a
     sub-base on the ground). A model's parts use the same anchors (modelLayout, below). */
  const PRESETS = {
    die: { face: 'top', on: ['base', 'subbase'] },
    base: { face: 'top', on: ['subbase'] },
    subbase: { face: 'top', on: [] }
  };
  // what a piece of each role may sit on (owner, 2026-12-08)
  function canSit(role, onRole) {
    const p = Object.prototype.hasOwnProperty.call(PRESETS, role) ? PRESETS[role] : null;
    return !!p && p.on.indexOf(onRole) >= 0;
  }
  /* where a box goes against a target box (owner, 2026-12-10). Boxes are { x, y, z, L, W, H }: x and z the centre, y the
     bottom, L along x, W along z (+z is the front), H up. face: which face of the target it is put against ('top',
     'bottom', 'front', 'back', 'left', 'right', or 'inside': in the target, on its bottom). align: words for the other
     two directions, 'left' / 'right', 'back' / 'front', 'bottom' / 'top' / 'middle' (none: centred, and on the bottom
     beside a side face). Gives the box's { x, y, z }. */
  function anchorAt(T, me, face, align) {
    const a = String(align || '').toLowerCase().split(/[\s,-]+/), has = w => a.indexOf(w) >= 0;
    let x = T.x, y = T.y, z = T.z;
    if (has('left')) x = T.x - T.L / 2 + me.L / 2; else if (has('right')) x = T.x + T.L / 2 - me.L / 2;
    if (has('back')) z = T.z - T.W / 2 + me.W / 2; else if (has('front')) z = T.z + T.W / 2 - me.W / 2;
    if (has('top')) y = T.y + T.H - me.H; else if (has('middle')) y = T.y + (T.H - me.H) / 2;
    if (face === 'top') y = T.y + T.H;
    else if (face === 'bottom') y = T.y - me.H;
    else if (face === 'front') z = T.z + T.W / 2 + me.W / 2;
    else if (face === 'back') z = T.z - T.W / 2 - me.W / 2;
    else if (face === 'left') x = T.x - T.L / 2 - me.L / 2;
    else if (face === 'right') x = T.x + T.L / 2 + me.L / 2;
    return { x, y, z };
  }
  /* which piece each one really sits on: a missing piece, a piece of the wrong kind or a loop means it is on the ground */
  function supports(list) {
    const by = {}, on = {};
    list.forEach(p => { by[p.uid] = p; });
    list.forEach(p => { const t = p.place && p.place.on; on[p.uid] = t && t !== p.uid && by[t] && canSit(p.role, by[t].role) ? t : null; });
    list.forEach(p => {
      const seen = []; let u = p.uid;
      while (u != null && on[u] != null) {
        if (seen.indexOf(u) >= 0) { seen.slice(seen.indexOf(u)).forEach(c => { on[c] = null; }); break; }
        seen.push(u); u = on[u];
      }
    });
    return { by, on };
  }

  // Move3D: a Free-mode place {x, y, z} (x and z the centre, y the bottom, never below the ground), or null
  function freeOf(pl) {
    const f = pl && pl.free; if (!f || typeof f !== 'object') return null;
    const x = num(f.x), y = num(f.y), z = num(f.z);
    return x == null || y == null || z == null ? null : { x, y: Math.max(0, y), z };
  }
  /* Move3D step 2 (owner, 2026-12-14): rock pitch and the spot joint.
     ROCK_HIGH: the highest a rock pitch chip stands out in the 3D view (sb-3d.js and occ-rock.js rockDisp at full depth:
     0.25 + 0.9 + 0.4 + 0.18 * 0.65). A piece on a rock pitch face rests on that, never in the rock. */
  const ROCK_HIGH = 1.667, SIDES = ['top', 'bottom', 'left', 'right', 'front', 'back'];
  function proudOf(opt, uid) {
    let f = null; try { f = opt && typeof opt.proud === 'function' ? opt.proud(uid) : null; } catch (err) { f = null; }
    const o = {}; SIDES.forEach(k => { const v = f ? +f[k] : 0; o[k] = isFinite(v) && v > 0 ? v : 0; }); return o;
  }
  /* a piece's box round its place {x, y, z} (x, z the centre, y the bottom): opt.boxes(uid) -> {x0, x1, y0, y1, z0, z1}
     from the place (the page gives the union of the piece's parts, wings included); else its length, width and height */
  function boxOf(p, at, opt) {
    let b = null; try { b = opt && typeof opt.boxes === 'function' ? opt.boxes(p.uid) : null; } catch (err) { b = null; }
    const ok = b && ['x0', 'x1', 'y0', 'y1', 'z0', 'z1'].every(k => isFinite(+b[k])) && +b.x1 > +b.x0 && +b.y1 > +b.y0 && +b.z1 > +b.z0;
    const L = dim(p.piece, 'length'), W = dim(p.piece, 'width'), H = dim(p.piece, 'height');
    const r = ok ? b : { x0: -L / 2, x1: L / 2, y0: 0, y1: H, z0: -W / 2, z1: W / 2 };
    return { x0: at.x + +r.x0, x1: at.x + +r.x1, y0: at.y + +r.y0, y1: at.y + +r.y1, z0: at.z + +r.z0, z1: at.z + +r.z1 };
  }
  const over = (a0, a1, b0, b1) => Math.min(a1, b1) - Math.max(a0, b0);
  /* setting pads under a piece: square pads 4 x 4 in (smaller under a small contact: a quarter of it), as thick as the gap,
     2 in in from the contact's edges, a front and a back row of max(2, ceil(length / 24) + 1) pads (one row when the
     contact is under 8 in deep). c: the contact area {x0, x1, z0, z1} round the piece's centre. Each pad {x, y, z, w, d, t}:
     x and z its centre and y its bottom from the piece's place, w along x, d along z, t up. */
  function spotPads(c, gap) {
    const cl = c.x1 - c.x0, cw = c.z1 - c.z0; if (!(gap > 1e-9) || !(cl > 1e-6) || !(cw > 1e-6)) return [];
    const s = Math.min(4, cl / 4, cw / 4), inX = Math.min(2, (cl - s) / 2), inZ = Math.min(2, (cw - s) / 2);
    const n = Math.max(2, Math.ceil(cl / 24 - 1e-9) + 1), xa = c.x0 + inX + s / 2, xb = c.x1 - inX - s / 2;
    const zs = cw < 8 ? [(c.z0 + c.z1) / 2] : [c.z1 - inZ - s / 2, c.z0 + inZ + s / 2];
    const pads = []; zs.forEach(z => { for (let i = 0; i < n; i++) pads.push({ x: fx(xa + (xb - xa) * i / (n - 1)), y: fx(-gap), z: fx(z), w: fx(s), d: fx(s), t: fx(gap) }); });
    return pads;
  }
  /* a rock gap between two pieces standing side by side (one against the other's rock pitch end or front): two upright pads
     at one and two thirds of the contact's height fill it, on the piece that stands against the other */
  function sideJoints(list, out, opt) {
    const set = list.filter(p => out[p.uid] && !out[p.uid].free), bx = {}, pr = {};
    set.forEach(p => { bx[p.uid] = boxOf(p, out[p.uid], opt); pr[p.uid] = proudOf(opt, p.uid); });
    const add = (u, side, gap, pads) => { const o = out[u]; o.joints = o.joints || []; const j = { h: fx(gap), side, on: null, pads }; o.joints.push(j); if (!o.spot) o.spot = j; };
    set.forEach((a, i) => set.slice(i + 1).forEach(b => {
      const A = bx[a.uid], B = bx[b.uid], yo = over(A.y0, A.y1, B.y0, B.y1); if (yo <= 0.5) return;
      [['x', 'z', 'right', 'left'], ['z', 'x', 'front', 'back']].forEach(([k, o2, hi, lo]) => {
        const oo = over(A[o2 + '0'], A[o2 + '1'], B[o2 + '0'], B[o2 + '1']); if (oo <= 0.5) return;
        // M is the piece at the low side, N the one at the high side (the joint goes on N)
        const [M, N, m, n] = (A[k + '0'] + A[k + '1']) <= (B[k + '0'] + B[k + '1']) ? [A, B, a, b] : [B, A, b, a];
        const gap = N[k + '0'] - M[k + '1'], need = pr[m.uid][hi] + pr[n.uid][lo];
        if (!(need > 1e-9) || gap < 1e-6 || gap > need + 1e-6) return;
        const y0 = Math.max(A.y0, B.y0), c0 = Math.max(A[o2 + '0'], B[o2 + '0']), s = Math.min(4, oo / 4, yo / 4), at = out[n.uid];
        const pads = [1, 2].map(t => { const q = { y: fx(y0 + yo * t / 3 - s / 2 - at.y), t: fx(s) };
          q[k] = fx(N[k + '0'] - gap / 2 - at[k]); q[o2] = fx(c0 + oo / 2 - at[o2]);
          q[k === 'x' ? 'w' : 'd'] = fx(gap); q[k === 'x' ? 'd' : 'w'] = fx(s); return q; });
        add(n.uid, lo, gap, pads);
      });
    }));
  }
  /* Move3D: a piece put down in Free mode (place.free) is at its own place and takes no room in the even spacing of the rest;
     a ground piece's place.z is its centre front to back from the middle (+ is the front). With neither, as before.
     Move3D step 2: opt (optional; none: as before) { proud(uid) -> {top, bottom, left, right, front, back}: inches a rock
     pitch face of the piece stands out (ROCK_HIGH or 0), boxes(uid) -> the piece's box round its place (boxOf) }.
     A piece on a rock pitch top sits on the rock's highest point (owner: "it should have to sit above the surface"), and
     the gap is filled by a spot joint: o.spot = {h, side: 'top', on, pads}. A rock gap at the side of a piece standing
     against another adds a side spot joint. o.joints lists them all (o.spot is the first). */
  function placeAll(r, opt) {
    const list = pieces(r), { by, on } = supports(list), out = {}, busy = {}, pr = u => proudOf(opt, u);
    // the pieces on the ground: automatic ones side by side, centred as a group; a typed x is the centre from the middle
    const ground = {};
    {
      const auto = list.filter(p => on[p.uid] == null && num((p.place || {}).x) == null && !freeOf(p.place));
      const Ls = auto.map(p => dim(p.piece, 'length')), total = Ls.reduce((a, b) => a + b, 0) + GROUND_GAP * Math.max(0, auto.length - 1);
      let at = -total / 2;
      auto.forEach((p, i) => { ground[p.uid] = auto.length === 1 ? 0 : +(at + Ls[i] / 2).toFixed(6); at += Ls[i] + GROUND_GAP; });
      list.filter(p => on[p.uid] == null && num((p.place || {}).x) != null).forEach(p => { ground[p.uid] = num(p.place.x); });
    }
    const pos = uid => {
      if (out[uid]) return out[uid];
      const me = by[uid], s = on[uid], fr = freeOf(me.place);
      // Move3D (owner, 2026-12-14): a piece put down in Free mode is where it was put; what sits on it sits on its top
      if (fr) { out[uid] = { x: fr.x, y: fr.y, z: fr.z, free: true }; return out[uid]; }
      if (s == null || busy[uid]) { const gz = num((me.place || {}).z); out[uid] = { x: ground[uid] || 0, y: 0, z: gz != null ? gz : 0 }; return out[uid]; }
      busy[uid] = true;
      const S = pos(s), sp = by[s].piece, SL = dim(sp, 'length'), SW = dim(sp, 'width'), SH = dim(sp, 'height');
      const pl = me.place || NONE(), W = dim(me.piece, 'width'), typedX = num(pl.x), sb = num(pl.setback);
      let x = S.x, wide = false;
      if (typedX != null) x = S.x + typedX;
      else {
        // the automatic pieces on this support, root first then in stack order, spread with even gaps
        const auto = list.filter(c => on[c.uid] === s && num((c.place || {}).x) == null && !freeOf(c.place));
        const Ls = auto.map(c => dim(c.piece, 'length')), n = auto.length, free = SL - Ls.reduce((a, b) => a + b, 0);
        const gap = Math.max(0, free) / (n + 1), i = auto.findIndex(c => c.uid === uid);
        let before = 0; for (let j = 0; j < i; j++) before += Ls[j];
        /* review (owner answer 3: no collisions, rock pitch included): two pieces side by side keep at least the room their
           facing rock pitch ends stand out (each end's chips go out from it, so the two add up); the row stays centred */
        const g0 = free >= 0 ? gap : 0, inner = auto.slice(1).map((c, j) => Math.max(g0, pr(auto[j].uid).right + pr(c.uid).left));
        if (inner.some(v => v > g0 + 1e-9)) {
          const total = Ls.reduce((a, b) => a + b, 0) + inner.reduce((a, b) => a + b, 0);
          let pre = 0; for (let j = 0; j < i; j++) pre += inner[j];
          x = S.x - total / 2 + before + pre + Ls[i] / 2; wide = total > SL + 1e-9;
        } else if (free >= 0) x = S.x - SL / 2 + gap * (i + 1) + before + Ls[i] / 2;
        else { x = S.x - (SL - free) / 2 + before + Ls[i] / 2; wide = true; }   // wider than the support: touching, centred
      }
      // the role's anchor preset: on the support's top, centred front to back (a typed setback moves it)
      const at = anchorAt({ x: S.x, y: S.y, z: S.z, L: SL, W: SW, H: SH }, { L: dim(me.piece, 'length'), W, H: dim(me.piece, 'height') }, (PRESETS[me.role] || PRESETS.die).face);
      let z = at.z;
      if (sb != null) z = SETBACK_FROM === 'back' ? S.z - SW / 2 + sb + W / 2 : S.z + SW / 2 - sb - W / 2;
      // Move3D step 2: on a rock pitch top (or with a rock pitch bottom) the piece sits on the highest point of the rock
      const g = pr(s).top + pr(uid).bottom, L = dim(me.piece, 'length');
      const o = { x: +x.toFixed(6), y: +(at.y + g).toFixed(6), z: +z.toFixed(6) };
      if (wide) o.wide = true;
      if (g > 1e-9) {
        // the spot joint fills the gap over the contact area: the piece's footprint on the support's top
        const c = { x0: Math.max(o.x - L / 2, S.x - SL / 2) - o.x, x1: Math.min(o.x + L / 2, S.x + SL / 2) - o.x,
          z0: Math.max(o.z - W / 2, S.z - SW / 2) - o.z, z1: Math.min(o.z + W / 2, S.z + SW / 2) - o.z };
        const pads = spotPads(c, g); if (pads.length) { o.spot = { h: fx(g), side: 'top', on: s, pads }; o.joints = [o.spot]; }
      }
      out[uid] = o; busy[uid] = false;
      return o;
    };
    list.forEach(p => pos(p.uid));
    if (opt) sideJoints(list, out, opt);
    return out;
  }

  /* ---------- models (owner, 2026-12-10: the model builder, plan step 3) ----------
     A model is a shape type of kind 'model' (sb-data.js, 'model:columbarium'): the settings the user types (params), values
     worked out from them (vars) and its parts. Each size, offset, count and "when" of a part is a rule:
       a number;
       a text sum over the settings, the vars and other parts' sizes with + - * / and brackets only, e.g. "nx*nw+(nx-1)*wall"
         or "base.height" (a part's length, width or height); nothing else is read and nothing is run as code;
       or data: {p:'nx'}, {sum:[...]}, {sub:[a, b]}, {mul:[...]}, {div:[a, b]}, {min:[...]}, {max:[...]},
         {eq:['doors', 'double']} (1 or 0), {pick:'cap', of:{flat: 0, bevel: 1}, else: 2} (by the id of a choice),
         {part:'base', dim:'height'}.
     In a sum a choice setting counts as its value (choices [{id, name, value}]; with no value, its place in the list).
     A part: {id, name, item, role, dims:{length, width, height}, anchor:{to: a part id or 'ground', face, align, offset:{x, y, z}},
       repeat:{nx, ny, gapX, gapY}, when, shape:{top, rise, profile}, finish:{face: finish}, edges:{'front~top': {type, size,
       finish, when}}}. A repeated part's copies are numbered in reading order (1 at the top left): door1, door2 ...
     modelLayout(model, given) -> { params, vars, parts:[{id, tid, name, item, role, dims, pos:[x, y, z], shape, finish, edges}],
       size, counts }. pos is the part's centre in x and z and its bottom in y; the whole model is centred on x = z = 0 and
       stands on y = 0, as a stone's parts are (sb-app.js buildParts). */
  const ID_RE = /^[A-Za-z][A-Za-z0-9_]*$/;
  const own = (o, k) => !!o && Object.prototype.hasOwnProperty.call(o, k);
  const fin = v => (typeof v === 'number' && isFinite(v) ? v : 0);
  const exprCache = new Map();
  function tokens(s) {
    const out = []; let i = 0;
    while (i < s.length) {
      const c = s[i], rest = s.slice(i);
      if (/\s/.test(c)) { i++; continue; }
      if ('+-*/()'.indexOf(c) >= 0) { out.push({ op: c }); i++; continue; }
      const n = /^(\d+\.?\d*|\.\d+)/.exec(rest); if (n) { out.push({ n: +n[1] }); i += n[1].length; continue; }
      const w = /^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z]+)?/.exec(rest); if (w) { out.push({ id: w[0] }); i += w[0].length; continue; }
      return null;
    }
    return out;
  }
  // the text of a rule as a tree ({n}, {id}, {neg}, {op, a, b}); null when it is not a sum this reads
  function parseExpr(src) {
    const key = String(src); if (exprCache.has(key)) return exprCache.get(key);
    const t = tokens(key); let i = 0, ok = !!t && t.length > 0;
    const peek = () => (t ? t[i] : null), take = () => (t ? t[i++] : null);
    const atom = () => {
      const k = take(); if (!k) { ok = false; return { n: 0 }; }
      if (k.n != null) return { n: k.n };
      if (k.id) return { id: k.id };
      if (k.op === '-') return { neg: atom() };
      if (k.op === '+') return atom();
      if (k.op === '(') { const v = sum(); const c = take(); if (!c || c.op !== ')') ok = false; return v; }
      ok = false; return { n: 0 };
    };
    const prod = () => { let a = atom(); while (peek() && (peek().op === '*' || peek().op === '/')) { const o = take().op; a = { op: o, a, b: atom() }; } return a; };
    const sum = () => { let a = prod(); while (peek() && (peek().op === '+' || peek().op === '-')) { const o = take().op; a = { op: o, a, b: prod() }; } return a; };
    const tree = ok ? sum() : null, out = ok && tree && i === t.length ? tree : null;
    if (exprCache.size > 500) exprCache.clear();
    exprCache.set(key, out);
    return out;
  }
  function runExpr(n, look) {
    if (n.n != null) return n.n;
    if (n.id) return look(n.id);
    if (n.neg) return -runExpr(n.neg, look);
    const a = runExpr(n.a, look), b = runExpr(n.b, look);
    return n.op === '+' ? a + b : n.op === '-' ? a - b : n.op === '*' ? a * b : (Math.abs(b) < 1e-12 ? 0 : a / b);
  }
  /* a rule's number. env: { num(id): a setting (a choice as its value) or a var, choice(id): a choice's id,
     part(id, 'length' | 'width' | 'height') } */
  function evalRule(r, env) {
    if (r == null) return 0;
    if (typeof r === 'number') return fin(r);
    if (typeof r === 'boolean') return r ? 1 : 0;
    if (typeof r === 'string') {
      const tr = parseExpr(r);
      return tr ? fin(runExpr(tr, id => { const k = id.indexOf('.'); return fin(k > 0 ? env.part(id.slice(0, k), id.slice(k + 1)) : env.num(id)); })) : 0;
    }
    if (Array.isArray(r) || typeof r !== 'object') return 0;
    const L = k => (Array.isArray(r[k]) ? r[k].map(x => evalRule(x, env)) : []);
    if (own(r, 'p')) return fin(env.num(String(r.p)));
    if (own(r, 'sum')) return fin(L('sum').reduce((s, v) => s + v, 0));
    if (own(r, 'mul')) return fin(L('mul').reduce((s, v) => s * v, 1));
    if (own(r, 'sub')) { const v = L('sub'); return fin((v[0] || 0) - v.slice(1).reduce((s, x) => s + x, 0)); }
    if (own(r, 'div')) { const v = L('div'); return v.length > 1 && Math.abs(v[1]) > 1e-12 ? fin(v[0] / v[1]) : 0; }
    if (own(r, 'min')) { const v = L('min'); return v.length ? Math.min(...v) : 0; }
    if (own(r, 'max')) { const v = L('max'); return v.length ? Math.max(...v) : 0; }
    if (own(r, 'eq')) { const v = Array.isArray(r.eq) ? r.eq : []; return env.choice(String(v[0])) === String(v[1]) ? 1 : 0; }
    if (own(r, 'pick')) { const c = env.choice(String(r.pick)), of = r.of && typeof r.of === 'object' ? r.of : {}; return evalRule(own(of, c) ? of[c] : r.else, env); }
    if (own(r, 'part')) return fin(env.part(String(r.part), String(r.dim || 'height')));
    return 0;
  }
  // a rule that gives a word (a shape type id, a finish): the word itself, or {pick} of words; anything else null
  function evalWord(r, env) {
    if (typeof r === 'string') return r;
    if (r && typeof r === 'object' && !Array.isArray(r) && own(r, 'pick')) { const c = env.choice(String(r.pick)), of = r.of && typeof r.of === 'object' ? r.of : {}; return evalWord(own(of, c) ? of[c] : r.else, env); }
    return null;
  }
  // a setting's choices as [{id, name, value}] (written as [id, name, value] or as objects)
  function choicesOf(p) {
    return (p && Array.isArray(p.choices) ? p.choices : []).map((c, i) => {
      if (Array.isArray(c)) return { id: String(c[0]), name: String(c[1] != null ? c[1] : c[0]), value: c[2] != null && isFinite(+c[2]) ? +c[2] : i };
      if (c && typeof c === 'object' && c.id != null) return { id: String(c.id), name: String(c.name != null ? c.name : c.id), value: c.value != null && isFinite(+c.value) ? +c.value : i };
      return null;
    }).filter(Boolean);
  }
  // a setting's value as given (else its default), held to its choices or to its min, max and step
  function paramValue(p, v) {
    const ch = choicesOf(p);
    if (ch.length) { const ids = ch.map(c => c.id); return ids.indexOf(String(v)) >= 0 ? String(v) : (ids.indexOf(String(p.def)) >= 0 ? String(p.def) : ids[0]); }
    let x = num(v); if (x == null) x = num(p.def); if (x == null) x = 0;
    const lo = num(p.min), hi = num(p.max), st = num(p.step);
    if (st != null && st > 0) x = (lo != null ? lo : 0) + Math.round((x - (lo != null ? lo : 0)) / st) * st;
    if (hi != null) x = Math.min(hi, x);
    if (lo != null) x = Math.max(lo, x);
    return +x.toFixed(6);
  }
  function modelParams(model, given) {
    const o = {};
    ((model && model.params) || []).forEach(p => { if (p && ID_RE.test(String(p.id)) && !own(o, p.id)) o[p.id] = paramValue(p, given && own(given, p.id) ? given[p.id] : undefined); });
    return o;
  }
  const MAX_PARTS = 2000;
  /* owner, 2026-12-10 (review): every table kept by an id a designer types is an empty map with nothing inherited, so a part
     or setting named valueOf, toString or constructor is an id like any other */
  const bag = () => Object.create(null);
  function modelLayout(model, given) {
    const params = modelParams(model, given), pdef = bag(), vars = {}, tpl = bag(), order = [], notes = [];
    ((model && model.params) || []).forEach(p => { if (p && own(params, p.id) && !pdef[p.id]) pdef[p.id] = p; });
    ((model && model.parts) || []).forEach(t => { if (t && ID_RE.test(String(t.id)) && !tpl[t.id]) { tpl[t.id] = t; order.push(t.id); } });
    const dimMemo = bag(), busyDim = bag(), boxMemo = bag(), busyBox = bag(), repMemo = bag();
    const env = {
      num: id => {
        if (own(params, id)) { if (typeof params[id] !== 'string') return params[id]; const c = choicesOf(pdef[id]).find(x => x.id === params[id]); return c ? c.value : 0; }
        return own(vars, id) ? vars[id] : 0;
      },
      choice: id => (own(params, id) ? String(params[id]) : ''),
      part: (id, k) => { const d = tpl[id] ? dimsOf(id) : null; return d && own(d, k) ? d[k] : 0; }
    };
    ((model && model.vars) || []).forEach(v => { if (v && ID_RE.test(String(v.id)) && !own(params, v.id) && !own(vars, v.id)) vars[v.id] = evalRule(v.rule, env); });
    function dimsOf(id) {
      if (dimMemo[id]) return dimMemo[id];
      if (busyDim[id]) return { length: 0, width: 0, height: 0 };   // a size that needs itself
      busyDim[id] = true;
      const d = tpl[id].dims || {}, o = {};
      ['length', 'width', 'height'].forEach(k => { o[k] = Math.max(0, evalRule(d[k], env)); });
      busyDim[id] = false;
      return (dimMemo[id] = o);
    }
    function repOf(id) {
      if (repMemo[id]) return repMemo[id];
      const r = tpl[id].repeat, n = v => Math.max(0, Math.min(400, Math.floor(evalRule(v == null ? 1 : v, env) + 1e-9)));
      return (repMemo[id] = r && typeof r === 'object' ? { nx: n(r.nx), ny: n(r.ny), gx: evalRule(r.gapX, env), gy: evalRule(r.gapY, env), on: true } : { nx: 1, ny: 1, gx: 0, gy: 0, on: false });
    }
    // copy k of a repeated part (reading order, 0 at the top left): its column and its row from the bottom
    const cell = (r, k) => ({ i: k % r.nx, j: r.ny - 1 - Math.floor(k / r.nx) });
    function groupBox(id) {
      if (boxMemo[id]) return boxMemo[id];
      const d = dimsOf(id), r = repOf(id);
      const me = { L: Math.max(0, r.nx * d.length + Math.max(0, r.nx - 1) * r.gx), W: d.width, H: Math.max(0, r.ny * d.height + Math.max(0, r.ny - 1) * r.gy) };
      if (busyBox[id]) return Object.assign({ x: 0, y: 0, z: 0 }, me);   // a part anchored to itself (round about): on the ground
      busyBox[id] = true;
      // owner, 2026-12-10 (bench units): the part it is set against, the face and the alignment may be picked by a choice too
      const a = tpl[id].anchor && typeof tpl[id].anchor === 'object' ? tpl[id].anchor : {}, aw = v => (v == null ? null : evalWord(v, env));
      const toW = aw(a.to), to = toW == null || toW === '' || toW === 'ground' ? null : String(toW);
      const got = to && to !== id ? boxOf(to) : null, T = got || { x: 0, y: 0, z: 0, L: 0, W: 0, H: 0 };   // the ground, or a part that is not there
      const p = anchorAt(T, me, to ? String(aw(a.face) || 'top') : 'top', aw(a.align)), off = a.offset && typeof a.offset === 'object' ? a.offset : {};
      const o = { x: p.x + evalRule(off.x, env), y: p.y + evalRule(off.y, env), z: p.z + evalRule(off.z, env), L: me.L, W: me.W, H: me.H };
      /* owner, 2026-12-10 (review): set against a copy that is not built at these settings ('door16' with fewer niches), or
         against a part that is: it has no place, so it is left out and the layout says why (never put at the middle) */
      const lost = got ? got.lost : (to && to !== id && copyRef(to) ? to : null);
      if (lost) o.lost = lost;
      busyBox[id] = false;
      return (boxMemo[id] = o);
    }
    // 'door3': a copy of a repeated part (the part's id), else null
    function copyRef(id) { const m = /^(.*?)(\d+)$/.exec(id); return m && tpl[m[1]] && tpl[m[1]].repeat ? m[1] : null; }
    // a part's box: a part id gives all its copies together, 'door3' the third copy of door
    function boxOf(id) {
      if (tpl[id]) return groupBox(id);
      const m = /^(.*?)(\d+)$/.exec(id); if (!m || !tpl[m[1]] || !tpl[m[1]].repeat) return null;
      const r = repOf(m[1]), k = +m[2] - 1; if (!(k >= 0 && k < r.nx * r.ny)) return null;
      const g = groupBox(m[1]), d = dimsOf(m[1]), c = cell(r, k);
      return { x: g.x - g.L / 2 + c.i * (d.length + r.gx) + d.length / 2, y: g.y + c.j * (d.height + r.gy), z: g.z, L: d.length, W: d.width, H: d.height, lost: g.lost };
    }
    const words = o => { const out = {}; if (o && typeof o === 'object') Object.keys(o).forEach(k => { const w = evalWord(o[k], env); if (w) out[k] = w; }); return out; };
    const parts = [], used = new Set();
    order.forEach(id => {
      const t = tpl[id], d = dimsOf(id), r = repOf(id);
      if (t.when != null && !(evalRule(t.when, env) > 0)) return;
      if (!(d.length > 1e-6 && d.width > 1e-6 && d.height > 1e-6) || r.nx < 1 || r.ny < 1) return;
      const g = groupBox(id);
      if (g.lost) { notes.push({ where: `Part "${String(t.name || id)}"`, text: `It is set against "${g.lost}", which is not built at these settings, so it is left out.` }); return; }
      const sh = t.shape && typeof t.shape === 'object' ? t.shape : {}, shape = {};
      ['top', 'profile'].forEach(k => { const w = evalWord(sh[k], env); if (w) shape[k] = w; });
      if (sh.rise != null) shape.rise = Math.max(0, evalRule(sh.rise, env));
      const edges = {};
      if (t.edges && typeof t.edges === 'object') Object.keys(t.edges).forEach(k => { const x = t.edges[k]; if (!x || typeof x !== 'object' || (x.when != null && !(evalRule(x.when, env) > 0))) return;
        const type = evalWord(x.type, env); if (type) edges[k] = { type, size: x.size == null ? '' : typeof x.size === 'string' && /^[\d.]+(x[\d.]+)?$/.test(x.size) ? x.size : String(+evalRule(x.size, env).toFixed(4)), finish: evalWord(x.finish, env) || 'polished' }; });
      for (let k = 0; k < r.nx * r.ny && parts.length < MAX_PARTS; k++) {
        const c = cell(r, k);
        let pid = r.on ? id + (k + 1) : id; while (used.has(pid)) pid += '_';
        used.add(pid);
        parts.push({ id: pid, tid: id, name: String(t.name || id) + (r.on ? ' ' + (k + 1) : ''), item: String(t.item || 'tablet'), role: String(t.role || id),
          dims: { length: d.length, width: d.width, height: d.height },
          pos: [g.x - g.L / 2 + c.i * (d.length + r.gx) + d.length / 2, g.y + c.j * (d.height + r.gy), g.z],
          shape, finish: words(t.finish), edges });
      }
    });
    // the whole model centred on x = z = 0, standing on y = 0
    let x0 = Infinity, x1 = -Infinity, y0 = Infinity, y1 = -Infinity, z0 = Infinity, z1 = -Infinity;
    parts.forEach(p => { const d = p.dims; x0 = Math.min(x0, p.pos[0] - d.length / 2); x1 = Math.max(x1, p.pos[0] + d.length / 2); y0 = Math.min(y0, p.pos[1]); y1 = Math.max(y1, p.pos[1] + d.height); z0 = Math.min(z0, p.pos[2] - d.width / 2); z1 = Math.max(z1, p.pos[2] + d.width / 2); });
    const r6 = v => +(Math.abs(v) < 5e-7 ? 0 : v).toFixed(6);
    if (parts.length) { const dx = (x0 + x1) / 2, dz = (z0 + z1) / 2; parts.forEach(p => { p.pos = [r6(p.pos[0] - dx), r6(p.pos[1] - y0), r6(p.pos[2] - dz)]; ['length', 'width', 'height'].forEach(k => { p.dims[k] = r6(p.dims[k]); }); }); }
    const size = parts.length ? { length: r6(x1 - x0), width: r6(z1 - z0), height: r6(y1 - y0) } : { length: 0, width: 0, height: 0 };
    const counts = ((model && model.counts) || []).filter(c => c && c.name).map(c => ({ name: String(c.name), one: String(c.one || c.name), n: c.role != null ? parts.filter(p => p.role === String(c.role)).length : Math.max(0, Math.round(evalRule(c.rule, env))) }));
    // the settings that matter as the others are set (a setting with show: 0 is left off the panel)
    const shown = {}; Object.keys(pdef).forEach(id => { shown[id] = pdef[id].show == null || evalRule(pdef[id].show, env) > 0; });
    // owner, 2026-12-10 (review): what is wrong at these settings only (notes), apart from mistakes in the model (problems)
    if (!parts.length && order.length) notes.unshift({ where: 'Model', text: 'At these settings it builds no parts: every part is 0 in size or not built.' });
    return { params, vars, parts, size, counts, shown, full: parts.length >= MAX_PARTS, problems: modelCheck(model), notes };
  }

  /* owner, 2026-12-10 (the model builder for every designer): what is wrong with a model, in plain words, so the Model
     Builder can say so instead of building nothing. Never throws. modelCheck(model) -> [{ where, text }]:
       a rule that is not a sum this reads ("seatL*"), a name that is not a setting, a worked-out value or a part's size,
       a worked-out value used before it is worked out, a part's size that needs itself, a part set against a part that is
       not there, parts set against each other in a loop (anchor loop), ids used twice or not usable in a sum, a setting
       whose default is outside its smallest and largest, a choice setting with no choices. */
  const FACES = ['top', 'bottom', 'front', 'back', 'left', 'right', 'inside'];
  const DIMS = ['length', 'width', 'height'];
  function modelCheck(model) {
    const out = [], say = (where, text) => { if (out.length < 60) out.push({ where, text }); };
    try {
      const m = model && typeof model === 'object' ? model : {}, params = Array.isArray(m.params) ? m.params : [], vars = Array.isArray(m.vars) ? m.vars : [], parts = Array.isArray(m.parts) ? m.parts : [];
      const pids = new Set(), vids = new Set(), tids = new Set(), choice = new Set(), nameOf = bag();
      const idOk = (id, what, where) => { if (!ID_RE.test(String(id == null ? '' : id))) { say(where, `${what} "${id == null ? '' : id}" cannot be used in a sum: start with a letter, then letters, digits or _ only.`); return false; } return true; };
      params.forEach((p, i) => {
        if (!p || typeof p !== 'object') return;
        const where = `Setting "${p.name || p.id || i + 1}"`;
        if (!idOk(p.id, 'The name', where)) return;
        if (pids.has(p.id)) { say(where, `The name "${p.id}" is used by two settings.`); return; }
        pids.add(p.id);
        const ch = choicesOf(p);
        if (Array.isArray(p.choices)) { if (!ch.length) say(where, 'It is a list with no choices.'); else { choice.add(p.id); if (p.def != null && !ch.some(c => c.id === String(p.def))) say(where, `Its default "${p.def}" is not one of its choices.`); } return; }
        const lo = num(p.min), hi = num(p.max), d = num(p.def);
        if (d == null) say(where, 'Its default is not a number.');
        if (lo != null && hi != null && lo > hi) say(where, 'Its smallest is more than its largest.');
        else if (d != null && ((lo != null && d < lo) || (hi != null && d > hi))) say(where, `Its default ${d} is outside ${lo != null ? lo : '...'} to ${hi != null ? hi : '...'}.`);
      });
      parts.forEach((t, i) => {
        if (!t || typeof t !== 'object') return;
        const where = `Part "${t.name || t.id || i + 1}"`;
        if (!idOk(t.id, 'The id', where)) return;
        if (t.id === 'ground') { say(where, 'The id "ground" is kept for the ground.'); return; }
        if (tids.has(t.id)) { say(where, `The id "${t.id}" is used by two parts.`); return; }
        tids.add(t.id); nameOf[t.id] = String(t.name || t.id);
      });
      const tplOf = ref => { if (tids.has(ref)) return ref; const mm = /^(.*?)(\d+)$/.exec(ref); return mm && tids.has(mm[1]) ? mm[1] : null; };
      // the names one rule reads; bad: the rule cannot be read at all
      function namesIn(r, acc) {
        if (r == null || typeof r === 'number' || typeof r === 'boolean') return acc;
        if (typeof r === 'string') {
          if (!r.trim()) return acc;
          const tr = parseExpr(r); if (!tr) { acc.bad.push(r); return acc; }
          const walk = n => { if (!n) return; if (n.id) acc.ids.push(n.id); if (n.neg) walk(n.neg); if (n.a) walk(n.a); if (n.b) walk(n.b); };
          walk(tr); return acc;
        }
        if (Array.isArray(r) || typeof r !== 'object') { acc.bad.push(JSON.stringify(r)); return acc; }
        if (own(r, 'p')) acc.ids.push(String(r.p));
        ['sum', 'mul', 'sub', 'div', 'min', 'max'].forEach(k => { if (own(r, k)) (Array.isArray(r[k]) ? r[k] : []).forEach(x => namesIn(x, acc)); });
        if (own(r, 'eq')) acc.choices.push(String((Array.isArray(r.eq) ? r.eq : [])[0]));
        if (own(r, 'pick')) { acc.choices.push(String(r.pick)); const of = r.of && typeof r.of === 'object' ? r.of : {}; Object.keys(of).forEach(k => namesIn(of[k], acc)); if (own(r, 'else')) namesIn(r.else, acc); }
        if (own(r, 'part')) acc.ids.push(String(r.part) + '.' + String(r.dim || 'height'));
        return acc;
      }
      const sizeDeps = bag();   // part id -> the parts whose sizes its own sizes read
      function rule(r, where, label, known, self) {
        const acc = namesIn(r, { ids: [], choices: [], bad: [] });
        acc.bad.forEach(b => say(where, `${label}: "${String(b).slice(0, 40)}" is not a sum that can be read. Use numbers, setting names, part sizes (seat.height), + - * / and brackets.`));
        acc.ids.forEach(id => {
          const k = id.indexOf('.');
          if (k > 0) {
            const ref = id.slice(0, k), dm = id.slice(k + 1), tp = tplOf(ref);
            if (!tp) say(where, `${label}: "${ref}" is not a part.`);
            else if (DIMS.indexOf(dm) < 0) say(where, `${label}: a part's size is ${ref}.length, ${ref}.width or ${ref}.height, not ${id}.`);
            else if (self && sizeDeps[self]) sizeDeps[self].add(tp);
          } else if (!pids.has(id) && !known.has(id)) say(where, vids.has(id) ? `${label}: "${id}" is used before it is worked out (move it down the list of worked-out values).` : `${label}: "${id}" is not a setting, a worked-out value or a part's size.`);
        });
        acc.choices.forEach(c => { if (!choice.has(c)) say(where, `${label}: "${c}" is not a setting with choices.`); });
      }
      const allV = new Set();
      vars.forEach(v => { if (v && ID_RE.test(String(v.id))) vids.add(v.id); });
      vars.forEach((v, i) => {
        if (!v || typeof v !== 'object') return;
        const where = `Worked-out value "${v.id || i + 1}"`;
        if (!idOk(v.id, 'The name', where)) return;
        if (pids.has(v.id) || allV.has(v.id)) { say(where, `The name "${v.id}" is already used.`); return; }
        rule(v.rule, where, 'Rule', allV, null); allV.add(v.id);
      });
      parts.forEach(t => { if (t && tids.has(t.id)) sizeDeps[t.id] = new Set(); });
      const anchorTo = bag();
      parts.forEach(t => {
        if (!t || typeof t !== 'object' || !tids.has(t.id) || anchorTo[t.id]) return;
        const where = `Part "${nameOf[t.id]}"`, d = t.dims && typeof t.dims === 'object' ? t.dims : {};
        [['length', 'Length'], ['width', 'Width'], ['height', 'Height']].forEach(([k, lab]) => { if (d[k] == null || d[k] === '') say(where, `${lab} is empty.`); else rule(d[k], where, lab, allV, t.id); });
        const a = t.anchor && typeof t.anchor === 'object' ? t.anchor : {}, off = a.offset && typeof a.offset === 'object' ? a.offset : {};
        ['x', 'y', 'z'].forEach(k => rule(off[k], where, 'Offset ' + ({ x: 'left-right', y: 'up', z: 'front-back' })[k], allV, null));
        if (t.repeat && typeof t.repeat === 'object') [['nx', 'Across'], ['ny', 'High'], ['gapX', 'Gap across'], ['gapY', 'Gap up']].forEach(([k, lab]) => rule(t.repeat[k], where, lab, allV, null));
        if (t.when != null) rule(t.when, where, 'Built when', allV, null);
        if (t.shape && typeof t.shape === 'object' && t.shape.rise != null) rule(t.shape.rise, where, 'Rise', allV, null);
        // every part it may be set against (a choice may pick among several)
        const words = v => { if (v == null) return []; if (typeof v === 'string') return [v]; if (v && typeof v === 'object' && own(v, 'pick')) { const of = v.of && typeof v.of === 'object' ? v.of : {}; return [].concat(...Object.keys(of).map(k => words(of[k])), own(v, 'else') ? words(v.else) : []); } return [null]; };
        const tos = words(a.to);
        anchorTo[t.id] = [];
        tos.forEach(w => {
          if (w === null) { say(where, 'It is set against something that is not a part id.'); return; }
          if (w === '' || w === 'ground') return;
          const tp = tplOf(w);
          if (!tp) say(where, `It is set against "${w}", which is not a part.`); else anchorTo[t.id].push(tp);
        });
        words(a.face).forEach(w => { if (w !== null && w !== '' && FACES.indexOf(w) < 0) say(where, `"${w}" is not a face (top, bottom, front, back, left, right or inside).`); });
      });
      // loops: parts set against each other round about (anchor loop), and sizes that need themselves
      const loops = (edges, text) => {
        const state = bag(), seen = new Set();
        const visit = (id, path) => {
          if (state[id] === 2) return; if (state[id] === 1) { const cyc = path.slice(path.indexOf(id)).concat([id]), key = cyc.slice(0, -1).slice().sort().join(); if (!seen.has(key)) { seen.add(key); text(cyc); } return; }
          state[id] = 1; (edges[id] ? [...edges[id]] : []).forEach(n => visit(n, path.concat([id]))); state[id] = 2;
        };
        Object.keys(edges).forEach(id => visit(id, []));
      };
      loops(anchorTo, cyc => say(`Part "${nameOf[cyc[0]]}"`, `Anchor loop: ${cyc.map(c => nameOf[c]).join(' → ')}. A part cannot be set against itself, even round about; set one of them against the ground or another part.`));
      loops(sizeDeps, cyc => say(`Part "${nameOf[cyc[0]]}"`, `Size loop: ${cyc.map(c => nameOf[c]).join(' → ')}. Each size reads the next one; give one of them a size of its own.`));
      if (!tids.size) say('Parts', 'The model has no parts.');
    } catch (err) { say('Model', 'The model could not be checked: ' + (err && err.message ? err.message : err)); }
    return out;
  }

  /* ---------- Move3D (owner, 2026-12-14; docs\Move3D-Plan.md): right-drag a piece in the 3D view ----------
     carried(root, uid)  -> [uid, and every piece that sits on it, directly or through others] (they move with it)
     dragTo(root, uid, want, opt) -> { x, y, z, place, snaps:[words] }: where the piece goes when the mouse asks for want
       {x, y, z} (x, z its centre, y its bottom, in the stone). opt: { mode: 'set' | 'free', place: placeAll's answer,
       step: 2, near: 1, shift: in Free mode it moves up or down only }.
       Set mode: on a support the piece slides on the support's top, its left-right place and setback in 2 in steps, and
       centred, flush back, flush front and flush with either end win when within 1 in; it stays over the support. On the
       ground: left-right and front-back in 2 in steps from the middle; centred, in line (z 0) and flush back or front with
       another ground piece win when within 1 in. Free mode: anywhere, to 1/4 in, never below the ground; nothing snaps.
       Step 2 (Set mode): opt.proud / opt.boxes as placeAll, opt.name(uid) for the words, opt.last (the last good answer).
       A face within 1 in of another piece's face snaps to touch it (the rock gap kept on a rock pitch face): 'Touching Base';
       an overlap is pushed out to touch, else the last good place is kept: blocked = the uid in the way, 'Blocked by Die 2'.
       On a rock pitch top y is the rock's highest point.
     moveTo(root, uid, res, place) writes res.place into the piece's place. It also types in (both modes) the current left-right
       place of the other automatic pieces on the same support (so even spacing does not move them into it); a freely placed
       piece it carries moves along with it. */
  const r4 = v => Math.round(v * 4) / 4, fx = v => +(+v).toFixed(6);
  function carried(r, uid) {
    const list = pieces(r), { on } = supports(list), out = [uid];
    for (let i = 0; i < out.length; i++) list.forEach(p => { if (on[p.uid] === out[i] && out.indexOf(p.uid) < 0) out.push(p.uid); });
    return out;
  }
  // a value on the grid, held in [lo, hi]; an anchor within near of the asked value wins (the nearest one)
  function snapTo(v, step, lo, hi, anchors, near) {
    let best = null;
    anchors.forEach(a => { const d = Math.abs(v - a.at); if (a.at >= lo - 1e-9 && a.at <= hi + 1e-9 && d <= near + 1e-9 && (!best || d < best.d)) best = { d, at: a.at, word: a.word }; });
    if (best) return { v: best.at, word: best.word };
    return { v: Math.min(hi, Math.max(lo, Math.round(v / step) * step)), word: null };
  }
  function dragTo(r, uid, want, opt) {
    const o = opt || {}, list = pieces(r), { by, on } = supports(list), at = o.place || placeAll(r), me = by[uid];
    const cur = at[uid] || { x: 0, y: 0, z: 0 }, w = { x: num(want && want.x), y: num(want && want.y), z: num(want && want.z) };
    if (w.x == null) w.x = cur.x; if (w.y == null) w.y = cur.y; if (w.z == null) w.z = cur.z;
    if (!me) return { x: cur.x, y: cur.y, z: cur.z, place: {}, snaps: [] };
    const L = dim(me.piece, 'length'), W = dim(me.piece, 'width');
    if (o.mode === 'free') {
      const x = fx(o.shift ? cur.x : r4(w.x)), z = fx(o.shift ? cur.z : r4(w.z)), y = fx(o.shift ? Math.max(0, r4(w.y)) : Math.max(0, cur.y));
      return { x, y, z, place: { free: { x, y, z } }, snaps: [] };
    }
    const step = o.step > 0 ? o.step : 2, near = o.near >= 0 ? o.near : 1, s = on[uid];
    /* Set mode, step 1: the grid and the anchors (the place asked for); step 2 (settle, below): joint together and no overlaps */
    let cx, cz, y, lim = null, fin, wx, wz;
    if (s != null) {
      const S = at[s] || { x: 0, y: 0, z: 0 }, sp = by[s].piece, SL = dim(sp, 'length'), SW = dim(sp, 'width'), SH = dim(sp, 'height');
      const lm = Math.abs(SL - L) / 2, u = snapTo(w.x - S.x, step, -lm, lm,
        [{ at: 0, word: 'Centred' }, { at: -lm, word: 'Flush left end' }, { at: lm, word: 'Flush right end' }], near);
      const back = SETBACK_FROM === 'back';
      // the setback asked for: from the support's front (or back) edge to the piece's front (or back) face
      const sbOf = z => (back ? (z - W / 2) - (S.z - SW / 2) : (S.z + SW / 2) - (z + W / 2));
      const zOf = sb => (back ? S.z - SW / 2 + sb + W / 2 : S.z + SW / 2 - sb - W / 2);
      const lo = Math.min(0, SW - W), hi = Math.max(0, SW - W), mid = (SW - W) / 2;
      const v = snapTo(sbOf(w.z), step, lo, hi, [{ at: mid, word: 'Centred front to back' }, { at: back ? 0 : SW - W, word: 'Flush back' }, { at: back ? SW - W : 0, word: 'Flush front' }], near);
      wx = u.word; wz = v.word;
      // on a rock pitch top it rests on the rock's highest point (placeAll does the same)
      y = S.y + SH + proudOf(o, s).top + proudOf(o, uid).bottom;
      cx = S.x + u.v; cz = Math.abs(v.v - mid) < 1e-9 ? S.z : zOf(v.v);
      // it stays over its support
      lim = (x, z) => Math.abs(x - S.x) <= lm + 1e-6 && sbOf(z) >= lo - 1e-6 && sbOf(z) <= hi + 1e-6;
      fin = (x, z) => { const sb = sbOf(z), centred = Math.abs(sb - mid) < 1e-6;
        return { x: fx(x), y: fx(y), z: fx(centred ? S.z : z), place: { x: fx(x - S.x), setback: centred ? null : fx(sb), free: null } }; };
    } else {
      // on the ground
      const zs = [{ at: 0, word: 'In line' }];
      list.forEach(p => { if (p.uid === uid || on[p.uid] != null || !at[p.uid] || at[p.uid].free) return; const pw = dim(p.piece, 'width'), q = at[p.uid];
        zs.push({ at: q.z - pw / 2 + W / 2, word: 'Flush back' }, { at: q.z + pw / 2 - W / 2, word: 'Flush front' }); });
      const x = snapTo(w.x, step, -1e6, 1e6, [{ at: 0, word: 'Centred' }], near), z = snapTo(w.z, step, -1e6, 1e6, zs, near);
      wx = x.word; wz = z.word;
      y = 0; cx = x.v; cz = z.v; lim = () => true;
      fin = (x, z) => ({ x: fx(x), y: 0, z: fx(z), place: { x: fx(x), z: Math.abs(z) < 1e-6 ? null : fx(z), free: null } });
    }
    /* step 2 (owner: "the pieces that are close to each other should always joint together and should not be able to collide
       with other pieces"). The piece and what it carries are boxes (boxOf); every other piece is in the way except what it
       stands on (down to the ground). A face within near of the face of another piece snaps to touch it (with the rock gap
       when either face is rock pitch); this wins over the grid and the anchors. An overlap is pushed out along the axis of
       least travel, back toward where the piece came from, to touch; if it still overlaps, the last good place is kept. */
    const mv = carried(r, uid), chain = []; for (let u = s; u != null && chain.indexOf(u) < 0; u = on[u]) chain.push(u);
    const nm = u => { let t = null; try { t = typeof o.name === 'function' ? o.name(u) : null; } catch (err) { t = null; } return t || u; };
    const bx = p => ({ uid: p.uid, b: boxOf(p, at[p.uid], o), pr: proudOf(o, p.uid) });
    const own = list.filter(p => mv.indexOf(p.uid) >= 0 && at[p.uid]).map(bx), others = list.filter(p => mv.indexOf(p.uid) < 0 && chain.indexOf(p.uid) < 0 && at[p.uid]).map(bx);
    const sh = (b, d) => ({ x0: b.x0 + d.x, x1: b.x1 + d.x, y0: b.y0 + d.y, y1: b.y1 + d.y, z0: b.z0 + d.z, z1: b.z1 + d.z });
    const AX = [['x', 'left', 'right'], ['z', 'back', 'front']];
    // how far M must go to its low side (lo < 0) or its high side (hi > 0) on each axis to clear N; null when they do not clash
    const clash = (M, mp, N, np) => {
      if (over(M.y0, M.y1, N.y0, N.y1) <= 1e-6) return null;
      const c = {}; for (const [k, l, h] of AX) {
        const lo = -(M[k + '1'] + mp[h] + np[l] - N[k + '0']), hi = N[k + '1'] + mp[l] + np[h] - M[k + '0'];
        if (lo > -1e-6 || hi < 1e-6) return null; c[k] = { lo, hi };
      }
      return c;
    };
    /* pieces overlapping before the move may stay so, or come apart, but never go further in (review): how deep a clash is =
       the least travel that clears it */
    const deep = c => Math.min(...AX.map(([k]) => Math.min(-c[k].lo, c[k].hi))), was = new Map();
    own.forEach(m => others.forEach(n => { const c = clash(m.b, m.pr, n.b, n.pr); if (c) was.set(m.uid + '|' + n.uid, deep(c)); }));
    const dOf = (x, z) => ({ x: x - cur.x, y: y - cur.y, z: z - cur.z });
    const pairs = (d, all) => { const out = []; own.forEach(m => others.forEach(n => { const w = was.get(m.uid + '|' + n.uid); if (w != null && !all) return; out.push([sh(m.b, d), m, n, w]); })); return out; };
    const gx = cx, gz = cz;
    // contact: the nearest face within near of where the mouse asks for (before the grid) on each axis
    let touch = null;
    for (const [k, l, h] of AX) {
      const o2 = k === 'x' ? 'z' : 'x', px = k === 'x' ? w.x : cx, pz = k === 'z' ? w.z : cz; let best = null;
      pairs(dOf(px, pz)).forEach(([M, m, n]) => {
        const N = n.b; if (over(M.y0, M.y1, N.y0, N.y1) <= 1e-6 || over(M[o2 + '0'], M[o2 + '1'], N[o2 + '0'], N[o2 + '1']) <= 1e-6) return;
        const low = (M[k + '0'] + M[k + '1']) <= (N[k + '0'] + N[k + '1']);
        const t = low ? (N[k + '0'] - M[k + '1']) - (m.pr[h] + n.pr[l]) : -((M[k + '0'] - N[k + '1']) - (m.pr[l] + n.pr[h]));
        if (Math.abs(t) <= near + 1e-9 && (!best || Math.abs(t) < Math.abs(best.t))) best = { t, n };
      });
      if (best) {
        const nx = k === 'x' ? px + best.t : cx, nz = k === 'z' ? pz + best.t : cz;
        if (lim(nx, nz)) { cx = nx; cz = nz; touch = best.n.uid; }
      }
    }
    // no overlaps: push out toward where it came from
    let block = null;
    for (let it = 0; it < 8; it++) {
      const hit = pairs(dOf(cx, cz), true).map(([M, m, n, w]) => ({ c: clash(M, m.pr, n.b, n.pr), m, n, w })).find(q => q.c && (q.w == null || deep(q.c) > q.w + 1e-6));
      if (!hit) { block = null; break; }
      block = hit.n.uid; if (hit.w != null) break;   // deeper into a piece it was already in: blocked, not pushed
      const S0 = hit.m.b, N = hit.n.b, mv2 = AX.map(([k]) => ((S0[k + '0'] + S0[k + '1']) <= (N[k + '0'] + N[k + '1']) ? hit.c[k].lo : hit.c[k].hi));
      const opts = [{ x: cx + mv2[0], z: cz }, { x: cx, z: cz + mv2[1] }].filter(q => lim(q.x, q.z)).sort((a, b) => (Math.abs(a.x - cx) + Math.abs(a.z - cz)) - (Math.abs(b.x - cx) + Math.abs(b.z - cz)));
      if (!opts.length) break;
      cx = opts[0].x; cz = opts[0].z; touch = hit.n.uid;
    }
    if (block) {
      const word = 'Blocked by ' + nm(block);
      if (o.last && o.last.place && !o.last.blocked) return Object.assign({}, o.last, { snaps: [word], blocked: block });
      return Object.assign(fin(cur.x, cur.z), { snaps: [word], blocked: block });
    }
    // the words of the grid and anchors stay only for an axis the contact or a push did not change
    const snaps = [touch ? 'Touching ' + nm(touch) : null, Math.abs(cx - gx) < 1e-9 ? wx : null, Math.abs(cz - gz) < 1e-9 ? wz : null].filter(Boolean);
    return Object.assign(fin(cx, cz), { snaps });
  }
  function moveTo(r, uid, res, place) {
    const list = pieces(r), { by, on } = supports(list), at = place || placeAll(r), me = by[uid];
    if (!me || !res || !res.place) return false;
    const plOf = u => { if (u === 'main') return r.place || (r.place = NONE()); const sl = (r.stack || []).find(x => x.uid === u); return sl ? (sl.place || (sl.place = NONE())) : null; };
    const pl = plOf(uid); if (!pl) return false;
    const was = at[uid] || { x: 0, y: 0, z: 0 }, d = { x: res.x - was.x, y: res.y - was.y, z: res.z - was.z };
    {
      /* the other automatic pieces beside it keep the place they have now (in Free mode too: a free piece leaves the even
         spacing, and the rest must not jump at the drop when the preview showed them still) */
      const s = on[uid];
      list.forEach(p => { if (p.uid === uid || on[p.uid] !== s || !at[p.uid] || freeOf(p.place) || num((p.place || {}).x) != null) return;
        const q = plOf(p.uid); if (q) q.x = fx(at[p.uid].x - (s != null && at[s] ? at[s].x : 0)); });
    }
    Object.keys(res.place).forEach(k => { const v = res.place[k]; if (v == null) delete pl[k]; else pl[k] = typeof v === 'object' ? Object.assign({}, v) : v; });
    if (pl.x === undefined) pl.x = null; if (pl.setback === undefined) pl.setback = null;
    // freely placed pieces it carries go with it
    carried(r, uid).slice(1).forEach(c => { const q = plOf(c), f = freeOf(q); if (f) q.free = { x: fx(f.x + d.x), y: fx(Math.max(0, f.y + d.y)), z: fx(f.z + d.z) }; });
    return true;
  }

  /* ---------- Move3D step 3 (owner, 2026-12-14; docs\Move3D-Plan.md section 4): stretch a face with its arrow ----------
     faceAxis(key) -> { axis: 'length' | 'width' | 'height', side: -1 | 1, face, dir: [x, y, z] } for a face of a piece's main
       part that has a size (left / right ends: length, front / back: width, the top and its slopes: height), else null.
     stretchPlan(root, uid, axis, side, dd, prefs, opt) -> { dd, changes: [{ uid, dims, place }], snaps, blocked }: the face
       of the piece goes out dd inches (dd < 0: in). prefs { auto, center } (Settings > Shape Builder):
         auto + center: the piece grows dd on both sides, its support (down the chain) grows the same, keeping its margins, and
           the pieces beside it move out dd on each side;
         auto only: the piece grows dd on that side (the opposite face stays), the support grows dd on that side and the
           pieces beside it on that side move dd;
         center only: grows dd on both sides, nothing else changes; neither: grows dd on that side, nothing else changes.
       "Nothing else changes" keeps every other piece where it is (pieces on the stretched piece get their place typed in).
       The top: the piece grows up (Center has no meaning; the bottom stays on its support), what sits on it rises; Auto scale
       changes no support. Sizes stay in 2 .. 120 in. opt { place, proud, boxes, name, mode }: in Set mode (the default)
       a growth that would run into another piece stops touching it ('Touching Die 2'; blocked when it cannot grow at all).
       changes: dims { axis: size } (the builder applies them with its own stretch rules) and the whole new place. */
  const MAXD = 120;
  const FACE_AXIS = { left: ['length', -1], right: ['length', 1], front: ['width', 1], back: ['width', -1], top: ['height', 1] };
  function faceAxis(key) {
    const m = /^main\.(left|right|front|back|top|t_(?:front|back|left|right|flat))$/.exec(String(key == null ? '' : key).replace(/~hole$/, ''));
    if (!m) return null;
    const face = /^t_/.test(m[1]) ? 'top' : m[1], a = FACE_AXIS[face], dir = [0, 0, 0];
    dir[{ length: 0, height: 1, width: 2 }[a[0]]] = a[1];
    return { axis: a[0], side: a[1], face, dir };
  }
  function stretchPlan(r, uid, axis, side, dd, prefs, opt) {
    const o = opt || {}, list = pieces(r), { by, on } = supports(list), me = by[uid], none = { dd: 0, changes: [], snaps: [], blocked: null };
    if (!me || !FACE_AXIS[{ length: 'left', width: 'front', height: 'top' }[axis]] || !isFinite(+dd)) return none;
    const at0 = o.place || placeAll(r, o), k = axis === 'length' ? 'x' : axis === 'width' ? 'z' : 'y', sd = side < 0 ? -1 : 1;
    const flat = k !== 'y', auto = !!(prefs && prefs.auto) && flat, both = flat && !!(prefs && prefs.center), grow = both ? 2 : 1;
    const chain = []; if (auto) for (let u = on[uid]; u != null && chain.indexOf(u) < 0; u = on[u]) chain.push(u);
    const grown = [uid].concat(chain), single = list.length < 2;
    // sizes held to 2 .. 120 in: the change steps back toward 0 in 2 in steps until every grown piece fits
    const fits = d => grown.every(u => { const v = dim(by[u].piece, axis) + grow * d; return v >= 2 - 1e-9 && v <= MAXD + 1e-9; });
    // a step is 2 in of size: 2 in of travel for a one-sided growth, 1 in for a centred one (it grows on both sides)
    const st = 2 / grow;
    let want = Math.round(+dd * 4) / 4; while (want !== 0 && !fits(want)) want = Math.abs(want) <= st ? 0 : want - Math.sign(want) * st;
    const nm = u => { let t = null; try { t = typeof o.name === 'function' ? o.name(u) : null; } catch (err) { t = null; } return t || u; };
    const pr = {}; list.forEach(p => { pr[p.uid] = proudOf(o, p.uid); });
    const box0 = {}; list.forEach(p => { if (at0[p.uid]) box0[p.uid] = boxOf(p, at0[p.uid], o); });
    // the stone with the face moved d: a copy of the root, its new sizes and where every piece is
    const build = d => {
      const c = JSON.parse(JSON.stringify(r)), L = pieces(c), B = {}; L.forEach(p => { B[p.uid] = p; });
      const plOf = u => { if (u === 'main') return c.place || (c.place = NONE()); const sl = (c.stack || []).find(x => x.uid === u); return sl ? (sl.place || (sl.place = NONE())) : null; };
      const tgt = {}, dl = {}; list.forEach(p => { const a = at0[p.uid]; if (a) tgt[p.uid] = { x: a.x, y: a.y, z: a.z }; });
      grown.forEach(u => { const p = B[u]; p.piece.dims = Object.assign({}, p.piece.dims); p.piece.dims[axis] = fx(dim(by[u].piece, axis) + grow * d); dl[u] = grow * d;
        if (flat && !both && tgt[u]) tgt[u][k] += sd * d / 2; });
      if (auto) {
        // the pieces beside each grown piece (on the same support, or on the ground with it) on the side it grows move out
        const moved = new Set(grown);
        grown.forEach(u => list.forEach(p => {
          const Y = p.uid; if (moved.has(Y) || on[Y] !== on[u] || freeOf(p.place) || !box0[Y] || !box0[u]) return;
          const X = box0[u], Yb = box0[Y], hi = Yb[k + '0'] >= X[k + '1'] - 1e-6, lo = Yb[k + '1'] <= X[k + '0'] + 1e-6;
          const m = hi && (sd > 0 || both) ? d : lo && (sd < 0 || both) ? -d : 0; if (!m) return;
          carried(r, Y).forEach(c2 => { if (!moved.has(c2) && tgt[c2]) { tgt[c2][k] += m; moved.add(c2); } });
        }));
      }
      // a height stretch lifts what sits on the piece (a freely placed piece too)
      if (k === 'y') carried(r, uid).slice(1).forEach(c2 => { if (tgt[c2]) tgt[c2].y += d; });
      // each place written so placeAll puts every piece at its target; the automatic ones that would move get theirs typed in
      let placed = placeAll(c, o);
      if (!single) for (let it = 0; it < 6; it++) {
        let ch = false;
        L.forEach(p => {
          const t = tgt[p.uid], a = placed[p.uid], pl = plOf(p.uid); if (!t || !a || !pl) return;
          if (freeOf(pl)) { if (Math.abs(a.x - t.x) + Math.abs(a.y - t.y) + Math.abs(a.z - t.z) > 1e-6) { pl.free = { x: fx(t.x), y: fx(Math.max(0, t.y)), z: fx(t.z) }; ch = true; } return; }
          const s = on[p.uid], S = s != null ? (tgt[s] || placed[s]) : null;
          // a piece whose support is not at its target yet waits for the next round (it may land right by itself)
          if (s != null && tgt[s] && placed[s] && Math.abs(placed[s].x - tgt[s].x) + Math.abs(placed[s].z - tgt[s].z) > 1e-6) { ch = true; return; }
          if (Math.abs(a.x - t.x) > 1e-6) { pl.x = fx(S ? t.x - S.x : t.x); ch = true; }
          if (Math.abs(a.z - t.z) > 1e-6) {
            if (S) { const SW = dim(B[s].piece, 'width'), W = dim(p.piece, 'width'); pl.setback = fx(SETBACK_FROM === 'back' ? (t.z - W / 2) - (S.z - SW / 2) : (S.z + SW / 2) - (t.z + W / 2)); }
            else pl.z = Math.abs(t.z) < 1e-6 ? null : fx(t.z);
            ch = true;
          }
        });
        if (!ch) break; placed = placeAll(c, o);
      }
      return { c, L, placed, dl };
    };
    // Set mode: no new overlap with another piece (pairs that overlapped before are left alone)
    const boxAt = (p, a, dl) => { const b = Object.assign({}, boxOf(p, { x: 0, y: 0, z: 0 }, o)), g = dl[p.uid] || 0;
      if (g) { if (k === 'y') b.y1 += g; else { b[k + '0'] -= g / 2; b[k + '1'] += g / 2; } }
      return { x0: a.x + b.x0, x1: a.x + b.x1, y0: a.y + b.y0, y1: a.y + b.y1, z0: a.z + b.z0, z1: a.z + b.z1 }; };
    const AX3 = [['x', 'left', 'right'], ['y', 'bottom', 'top'], ['z', 'back', 'front']];
    const hits = (A, a, Bx, b) => AX3.every(([q, l, h]) => {
      const low = (A[q + '0'] + A[q + '1']) <= (Bx[q + '0'] + Bx[q + '1']);
      return (low ? A[q + '1'] + pr[a][h] + pr[b][l] - Bx[q + '0'] : Bx[q + '1'] + pr[b][h] + pr[a][l] - A[q + '0']) > 1e-6;
    });
    const pairs0 = new Set(); list.forEach((a, i) => list.slice(i + 1).forEach(b => { if (box0[a.uid] && box0[b.uid] && hits(box0[a.uid], a.uid, box0[b.uid], b.uid)) pairs0.add(a.uid + '|' + b.uid); }));
    const clashOf = res => {
      const bx = {}; list.forEach(p => { if (res.placed[p.uid]) bx[p.uid] = boxAt(p, res.placed[p.uid], res.dl); });
      for (let i = 0; i < list.length; i++) for (let j = i + 1; j < list.length; j++) {
        const a = list[i].uid, b = list[j].uid; if (!bx[a] || !bx[b] || pairs0.has(a + '|' + b)) continue;
        if (hits(bx[a], a, bx[b], b)) return grown.indexOf(a) >= 0 || res.dl[a] ? b : a;
      }
      return null;
    };
    const set = o.mode !== 'free' && !single;
    let d = want, res = build(d), hit = set && d ? clashOf(res) : null, touch = null, block = null;
    if (hit) {
      // back in 2 in size steps to the last size with room, then out again to touch the piece in the way (to 1/4 in)
      let ok = d; do { ok = Math.abs(ok) <= st ? 0 : ok - Math.sign(ok) * st; } while (ok !== 0 && clashOf(build(ok)));
      const nx = ok === 0 ? Math.sign(d) * Math.min(st, Math.abs(d)) : ok + Math.sign(d) * st;
      let lo = ok, hi2 = nx; for (let i = 0; i < 14; i++) { const m = (lo + hi2) / 2; if (clashOf(build(m))) hi2 = m; else lo = m; }
      let best = ok + Math.sign(d) * Math.floor(Math.abs(lo - ok) * 4 + 1e-6) / 4; if (best !== ok && clashOf(build(best))) best = ok;
      d = best; res = build(d);
      if (d === 0) block = hit; else touch = hit;
    }
    const changes = [];
    if (d !== 0) res.L.forEach(p => {
      const was = by[p.uid], ch = { uid: p.uid };
      if (Math.abs(dim(was.piece, axis) - dim(p.piece, axis)) > 1e-9) ch.dims = { [axis]: dim(p.piece, axis) };
      const pa = JSON.stringify(Object.assign(NONE(), was.place || {})), pb = JSON.stringify(Object.assign(NONE(), p.place || {}));
      if (pa !== pb && !single) ch.place = JSON.parse(JSON.stringify(Object.assign(NONE(), p.place || {})));
      if (ch.dims || ch.place) changes.push(ch);
    });
    const snaps = [touch ? 'Touching ' + nm(touch) : null, block ? 'Blocked by ' + nm(block) : null].filter(Boolean);
    return { dd: d, changes, snaps, blocked: block, place: res.placed };
  }

  /* ids at the edge to the add-on (contract A2): the root's ids never change; an added piece's part 'main' is its uid */
  const partId = (uid, pid) => (uid === 'main' || !uid ? pid : (pid === 'main' ? uid : uid + '-' + pid));
  const key = (uid, k) => { if (uid === 'main' || !uid || k == null) return k; const s = String(k), i = s.indexOf('.'); return i < 0 ? partId(uid, s) : partId(uid, s.slice(0, i)) + s.slice(i); };

  // the support a new piece goes on: the first one of the kinds it may sit on, else the ground
  function firstOf(list, roles) { const f = list.find(p => roles.indexOf(p.role) >= 0); return f ? f.uid : null; }

  /* add a piece; role 'die', 'base' or 'subbase'. A new base goes under the dies on the ground (and on a sub-base on the
     ground, if there is one); a new sub-base goes under the bases on the ground (and under the dies on the ground when there
     is no base). A new die sits on the base the first die sits on, else the first base, else a sub-base. */
  function addPiece(r, role, piece, floor) {
    if (!r.stack) r.stack = [];
    if (!r.place) r.place = NONE();
    if (!(r.nextUid >= 2)) r.nextUid = 2;
    // a uid is never used twice, even after a delete
    let n = Math.max(Math.floor(r.nextUid), isFinite(+floor) ? Math.floor(+floor) : 0); const used = new Set(pieces(r).map(p => p.uid));
    while (used.has('p' + n)) n++;
    const uid = 'p' + n; r.nextUid = n + 1;
    const list = pieces(r), { on } = supports(list), slot = { uid, role, piece, place: NONE() };
    if (role === 'base') {
      list.filter(p => p.role === 'die' && on[p.uid] == null).forEach(p => { p.place.on = uid; if (p.uid === 'main') r.place = p.place; });
      const sub = list.find(p => p.role === 'subbase' && on[p.uid] == null); if (sub) slot.place.on = sub.uid;
    } else if (role === 'subbase') {
      const bases = list.filter(p => p.role === 'base' && on[p.uid] == null);
      (bases.length ? bases : list.filter(p => p.role === 'die' && on[p.uid] == null)).forEach(p => { p.place.on = uid; if (p.uid === 'main') r.place = p.place; });
    } else {
      const rootOn = on.main;
      slot.place.on = rootOn != null ? rootOn : (firstOf(list, ['base']) || firstOf(list, ['subbase']));
    }
    // every place object is stored on its own piece (pieces() may have made a fresh one)
    list.forEach(p => { if (p.uid !== 'main') { const s = r.stack.find(x => x.uid === p.uid); if (s && !s.place) s.place = p.place; } });
    r.stack.push(slot);
    return uid;
  }

  /* remove an added piece (never the root). What sat on it now sits on what it sat on. The order of the rest is kept. */
  function removePiece(r, uid) {
    if (!r || !r.stack || uid === 'main') return false;
    const i = r.stack.findIndex(s => s.uid === uid); if (i < 0) return false;
    const gone = r.stack[i], down = gone.place ? gone.place.on : null;
    r.stack.splice(i, 1);
    pieces(r).forEach(p => { if (p.place && p.place.on === uid) p.place.on = down || null; });
    if (!r.stack.length) { delete r.stack; delete r.place; delete r.nextUid; }
    return true;
  }

  root.SBPlace = { placeAll, carried, dragTo, moveTo, freeOf, faceAxis, stretchPlan, ROCK_HIGH, spotPads, boxOf, pieces, supports, canSit, addPiece, removePiece, partId, key, SETBACK_FROM, GROUND_GAP,
    PRESETS, anchorAt, parseExpr, evalRule, evalWord, choicesOf, paramValue, modelParams, modelLayout, modelCheck, MAX_PARTS };
})(typeof globalThis !== 'undefined' ? globalThis : window);
