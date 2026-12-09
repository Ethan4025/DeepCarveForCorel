/* DeepCarve Pricing docker: the suggestions for a row that is not matched, and the row order (docs\Pricing-Docker-Plan.md
 * E2; owner, 2026-12-09). Pure: no page, no host (pr-selftest.js runs it in node).
 *
 *   PRSuggest.suggest('French Curve (3/4 Serp)', ['Half Serp Top', 'Serp Top', 'Flat Top'])  -> up to 3 DeepCarve names
 *   PRSuggest.sortRows(rows)               -> not matched first, then built in, then the shop table (same order within)
 *   PRSuggest.groupsWithRate(entries, id)  -> the finishing group names with a rate for that item type (as PricingCopy)
 *
 * A suggestion is only offered: it is never confirmed for the shop. Words are compared in lower case, without punctuation
 * and without the words top, side, sides and finish; ranked by words in common, then by how few letters differ.
 */
(function (root) {
  'use strict';

  const DROP = new Set(['top', 'side', 'sides', 'finish']);

  function words(s) {
    return String(s == null ? '' : s).toLowerCase().replace(/[^a-z0-9]+/g, ' ').trim().split(' ').filter(w => w && !DROP.has(w));
  }

  // letters to change, add or remove to turn a into b
  function distance(a, b) {
    if (a === b) return 0;
    const m = a.length, n = b.length;
    let prev = new Array(n + 1), cur = new Array(n + 1);
    for (let j = 0; j <= n; j++) prev[j] = j;
    for (let i = 1; i <= m; i++) {
      cur[0] = i;
      for (let j = 1; j <= n; j++) cur[j] = Math.min(prev[j] + 1, cur[j - 1] + 1, prev[j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1));
      [prev, cur] = [cur, prev];
    }
    return prev[n];
  }

  function suggest(name, options, max) {
    max = max || 3;
    const mine = words(name), key = mine.join(' ');
    const seen = new Set();
    const scored = [];
    (options || []).forEach((o, i) => {
      const label = typeof o === 'string' ? o : (o && o.name);
      if (!label || seen.has(label.toLowerCase())) return;
      seen.add(label.toLowerCase());
      const theirs = words(label);
      const common = theirs.filter(w => mine.includes(w)).length;
      const d = distance(key, theirs.join(' '));
      // nothing in common: offered only when it is nearly the same word (a typing slip)
      if (common === 0 && !(key.length > 3 && d <= Math.max(1, Math.floor(key.length / 5)))) return;
      scored.push({ o, common, d, i });
    });
    scored.sort((a, b) => b.common - a.common || a.d - b.d || a.i - b.i);
    return scored.slice(0, max).map(x => x.o);
  }

  const RANK = { unmatched: 0, builtin: 1, confirmed: 2 };

  function sortRows(rows) {
    return (rows || []).map((r, i) => ({ r, i }))
      .sort((a, b) => ((RANK[a.r.state] ?? 0) - (RANK[b.r.state] ?? 0)) || a.i - b.i)
      .map(x => x.r);
  }

  function groupsWithRate(answer, itemTypeId) {
    const entries = Array.isArray(answer) ? answer : (answer && (answer.entries || (answer.data && answer.data.entries))) || [];
    const out = [];
    entries.forEach(g => {
      if (!g || !g.name) return;
      const has = (g.rates || []).some(r => itemTypeId == null || String((r.itemType || {}).id) === String(itemTypeId));
      if (has && !out.some(n => n.toLowerCase() === g.name.toLowerCase())) out.push(g.name);
    });
    return out;
  }

  const api = { words, distance, suggest, sortRows, groupsWithRate };
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.PRSuggest = api;
})(typeof window !== 'undefined' ? window : globalThis);
