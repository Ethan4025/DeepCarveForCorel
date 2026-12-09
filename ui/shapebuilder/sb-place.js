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
  // what a piece of each role may sit on (owner, 2026-12-08)
  function canSit(role, onRole) {
    if (role === 'die') return onRole === 'base' || onRole === 'subbase';
    if (role === 'base') return onRole === 'subbase';
    return false;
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

  function placeAll(r) {
    const list = pieces(r), { by, on } = supports(list), out = {}, busy = {};
    // the pieces on the ground: automatic ones side by side, centred as a group; a typed x is the centre from the middle
    const ground = {};
    {
      const auto = list.filter(p => on[p.uid] == null && num((p.place || {}).x) == null);
      const Ls = auto.map(p => dim(p.piece, 'length')), total = Ls.reduce((a, b) => a + b, 0) + GROUND_GAP * Math.max(0, auto.length - 1);
      let at = -total / 2;
      auto.forEach((p, i) => { ground[p.uid] = auto.length === 1 ? 0 : +(at + Ls[i] / 2).toFixed(6); at += Ls[i] + GROUND_GAP; });
      list.filter(p => on[p.uid] == null && num((p.place || {}).x) != null).forEach(p => { ground[p.uid] = num(p.place.x); });
    }
    const pos = uid => {
      if (out[uid]) return out[uid];
      const me = by[uid], s = on[uid];
      if (s == null || busy[uid]) { out[uid] = { x: ground[uid] || 0, y: 0, z: 0 }; return out[uid]; }
      busy[uid] = true;
      const S = pos(s), sp = by[s].piece, SL = dim(sp, 'length'), SW = dim(sp, 'width'), SH = dim(sp, 'height');
      const pl = me.place || NONE(), W = dim(me.piece, 'width'), typedX = num(pl.x), sb = num(pl.setback);
      let x = S.x, wide = false;
      if (typedX != null) x = S.x + typedX;
      else {
        // the automatic pieces on this support, root first then in stack order, spread with even gaps
        const auto = list.filter(c => on[c.uid] === s && num((c.place || {}).x) == null);
        const Ls = auto.map(c => dim(c.piece, 'length')), n = auto.length, free = SL - Ls.reduce((a, b) => a + b, 0);
        const gap = Math.max(0, free) / (n + 1), i = auto.findIndex(c => c.uid === uid);
        let before = 0; for (let j = 0; j < i; j++) before += Ls[j];
        if (free >= 0) x = S.x - SL / 2 + gap * (i + 1) + before + Ls[i] / 2;
        else { x = S.x - (SL - free) / 2 + before + Ls[i] / 2; wide = true; }   // wider than the support: touching, centred
      }
      let z = S.z;
      if (sb != null) z = SETBACK_FROM === 'back' ? S.z - SW / 2 + sb + W / 2 : S.z + SW / 2 - sb - W / 2;
      const o = { x: +x.toFixed(6), y: +(S.y + SH).toFixed(6), z: +z.toFixed(6) };
      if (wide) o.wide = true;
      out[uid] = o; busy[uid] = false;
      return o;
    };
    list.forEach(p => pos(p.uid));
    return out;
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

  root.SBPlace = { placeAll, pieces, supports, canSit, addPiece, removePiece, partId, key, SETBACK_FROM, GROUND_GAP };
})(typeof globalThis !== 'undefined' ? globalThis : window);
