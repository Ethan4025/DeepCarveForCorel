/* DeepCarve 3D Proof: where each stone stands when the drawing has several (owner, 2026-12-07: every stone together,
 * stacked as they will be set). Pure, so p3-selftest.js checks it in node. Inches, y up, the front faces +z.
 *   items: [{ id, tier: 'base' | 'top' | 'beside', name?, kind?, min: [x, y, z], max: [x, y, z] }] in the order the add-on gives
 *          (Proof3DStone: left to right as drawn). min / max: the stone's box as the Shape Builder built it.
 *   -> { moves: { id: [dx, dy, dz] }, min, max }: the move for each stone and the box of them all.
 * The base row stands on the ground, side by side, except that a sub-base goes under the other bases; the top row (dies, slants, bevels ...) stands on the base row, or on
 * the ground when there is no base; "beside" stones (a set with its own base, a ledger, a bench) stand on the ground to
 * the right. Each row is centered left to right and front to back.
 */
(function (root) {
  'use strict';
  const GAP = 4, BESIDE_GAP = 12;

  function layout(items, gap, besideGap) {
    gap = gap == null ? GAP : gap; besideGap = besideGap == null ? BESIDE_GAP : besideGap;
    const list = (items || []).filter(i => i && i.min && i.max);
    const moves = {};
    const rows = { base: [], top: [], beside: [] };
    list.forEach(i => (rows[i.tier] || rows.top).push(i));
    const w = i => i.max[0] - i.min[0], hgt = i => i.max[1] - i.min[1];
    const rowWidth = r => r.reduce((s, i) => s + w(i), 0) + gap * Math.max(0, r.length - 1);
    function place(row, startX, floor) {
      let x = startX;
      row.forEach(i => {
        moves[i.id] = [x - i.min[0], floor - i.min[1], -(i.min[2] + i.max[2]) / 2];
        x += w(i) + gap;
      });
    }
    // a sub-base goes under the other bases (sub-base, then base, then die), each row centered; with no sub-base (or
    // only sub-bases) the bases stand side by side on the ground
    const subs = rows.base.filter(isSub), upper = rows.base.filter(i => !isSub(i));
    const tall = r => r.reduce((m, i) => Math.max(m, hgt(i)), 0);
    let baseTop;
    if (subs.length && upper.length) {
      place(subs, -rowWidth(subs) / 2, 0);
      place(upper, -rowWidth(upper) / 2, tall(subs));
      baseTop = tall(subs) + tall(upper);
    } else {
      place(rows.base, -rowWidth(rows.base) / 2, 0);
      baseTop = tall(rows.base);
    }
    place(rows.top, -rowWidth(rows.top) / 2, baseTop);
    const half = Math.max(rowWidth(subs.length && upper.length ? subs : rows.base), rowWidth(upper), rowWidth(rows.top)) / 2;
    place(rows.beside, rows.base.length || rows.top.length ? half + besideGap : -rowWidth(rows.beside) / 2, 0);
    const min = [Infinity, Infinity, Infinity], max = [-Infinity, -Infinity, -Infinity];
    list.forEach(i => {
      const m = moves[i.id];
      for (let k = 0; k < 3; k++) { min[k] = Math.min(min[k], i.min[k] + m[k]); max[k] = Math.max(max[k], i.max[k] + m[k]); }
    });
    return { moves, min, max };
  }

  /* The row for one stone. The add-on decides it from the parts' roles (Proof3DStone.Tier), but the Shape Builder gives
   * the role "base" only to its own Base item type: a shop's own item type gets "custom". So a stone the add-on put in the
   * top row whose parts are all "custom" (or have no role) goes in the base row when its item type is called a base
   * ("Base", "Sub-base", "Serp Top Base"; not "Baseline" or "Vase"). Assemblies (family "assembly") are left as they are.
   *   tierOf('top', ['custom'], { id, name, family }) -> 'base' | the tier given */
  const BASE_WORD = /(^|[^a-z])(sub[\s-]?)?base([^a-z]|$)/i;

  /* A sub-base: a base-row stone whose item type (kind: its name and id) or name says sub-base. It goes under the
   * other bases. */
  const SUB_WORD = /(^|[^a-z])sub[\s_-]?base([^a-z]|$)/i;
  function isSub(i) { return !!i && (SUB_WORD.test(String(i.kind || '')) || SUB_WORD.test(String(i.name || ''))); }
  function tierOf(tier, roles, item) {
    if (tier !== 'top' || !item || item.family === 'assembly') return tier;
    const list = (roles || []).map(r => String(r || '').trim().toLowerCase()).filter(Boolean);
    if (!list.every(r => r === 'custom')) return tier;
    return BASE_WORD.test(String(item.name || '')) || BASE_WORD.test(String(item.id || '')) ? 'base' : tier;
  }

  /* Round 14 (owner, 2026-12-08: the face designs show on the 3D stone by themselves): what the page does when the add-on
   * says the drawing changed (Proof3DDocker, some time after the last edit).
   *   whenChanged({ busy, saving, hidden }) -> 'skip' (reading, saving, or the page not on screen) | 'read'
   *   afterRead(lastMark, newMark)          -> true when the stones must load again (the drawing's mark changed)
   * An assembly is one stone: layout moves it as a whole, so the places the owner typed for its pieces stay. */
  function whenChanged(st) {
    const s = st || {};
    return s.busy || s.saving || s.hidden ? 'skip' : 'read';
  }
  function afterRead(lastMark, newMark) {
    return (lastMark || null) !== (newMark || null);
  }

  root.P3Stack = { layout, tierOf, isSub, whenChanged, afterRead, GAP, BESIDE_GAP };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.P3Stack;
})(typeof window !== 'undefined' ? window : globalThis);
