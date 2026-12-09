/* DeepCarve Pricing docker: page self-test (node ui\pricing\pr-selftest.js; docs\Pricing-Docker-Plan.md E5).
 * The suggestions and the row order (pr-suggest.js), and that the fixtures in ui\pricing\fixtures are the same JSON as
 * src\DeepCarveForCorel\Pricing\PricingFixtures.cs (the C# self-test reads that copy). Prints "pricing page self-test OK"
 * or the problems, and exits 1 on a problem. Reads files only; never calls anything.
 */
'use strict';
const fs = require('fs');
const path = require('path');
const S = require('./pr-suggest.js');

const fails = [];
function check(ok, what) { if (!ok) fails.push(what); }

// suggestions: lower case, no punctuation, without top/side/sides/finish; words in common first, then fewest letters apart
const tops = ['Flat Top', 'Serp Top', 'Oval Top', 'Half Serp Top', 'Gable Top', 'Roof Top', 'Face'];
const french = S.suggest('French Curve (3/4 Serp)', tops);
check(french.length >= 2 && french.slice(0, 2).sort().join('|') === 'Half Serp Top|Serp Top', '"French Curve (3/4 Serp)" suggests Half Serp Top and Serp Top first (got ' + french.join(', ') + ')');
check(S.suggest('Gothic Top', tops).length === 0, 'a name with nothing in common gets no suggestion (top is not a word that counts)');
check(S.suggest('Straight Sides', ['Straight Side', 'Tapered Sides', 'Face'])[0] === 'Straight Side', 'Straight Sides suggests Straight Side first');
check(S.suggest('Steeled', ['Steled', 'Polish']).join() === 'Steled', 'a typing slip is still suggested');
check(S.suggest('Serp', ['Serp Top', 'Serp Top', 'Half Serp Top', 'Oval Serp', 'Serp Special']).length === 3, 'at most 3 suggestions, each once');
check(S.words('2" Margins finish').join(' ') === '2 margins', 'words: lower case, no punctuation, without finish');

// row order: not matched first, then built in, then the shop table (the order within each kept)
const rows = [
  { key: 'a', state: 'confirmed' }, { key: 'b', state: 'builtin' }, { key: 'c', state: 'unmatched' },
  { key: 'd', state: 'builtin' }, { key: 'e', state: 'unmatched' }
];
check(S.sortRows(rows).map(r => r.key).join('') === 'cebda', 'unmatched rows first, then built in, then confirmed');

// only groups with a rate for the item type are offered
const fx = name => JSON.parse(fs.readFileSync(path.join(__dirname, 'fixtures', name), 'utf8'));
const rates = fx('finish-rates.json');
const base = S.groupsWithRate(rates, 16), tablet = S.groupsWithRate(rates, 14);
check(base.includes('Straight Side') && base.includes('2" Margins') && base.includes('Face'), 'Base: Straight Side, 2" Margins and Face have a rate');
check(tablet.join('|') === 'Straight Side', 'Tablet: only Straight Side has a rate (no group without a rate is offered)');
check(S.suggest('2" Margin edge', tablet).length === 0, 'a group with no rate for the type is never suggested');

// the fixtures: sanitized, and the same JSON as PricingFixtures.cs
const files = { 'item-types.json': 'ItemTypes', 'stones.json': 'Stones', 'price-matrix.json': 'PriceMatrix', 'finish-rates.json': 'FinishRates', 'services.json': 'Services', 'adjustment-types.json': 'AdjustmentTypes' };
const csPath = path.join(__dirname, '..', '..', 'src', 'DeepCarveForCorel', 'Pricing', 'PricingFixtures.cs');
const cs = fs.readFileSync(csPath, 'utf8');
const consts = {};
const re = /internal const string (\w+) = @"((?:[^"]|"")*)";/g;
let m;
while ((m = re.exec(cs))) consts[m[1]] = m[2].replace(/""/g, '"');
const NOTE = 'Shape per QuoteIntegration; values illustrative; read 2026-12-09';
const BAD = /email|token|password|phone|created_by|updated_by|Central Granite/i;
for (const [file, name] of Object.entries(files)) {
  let text;
  try { text = fs.readFileSync(path.join(__dirname, 'fixtures', file), 'utf8'); } catch (e) { fails.push('fixture ' + file + ' missing'); continue; }
  const j = JSON.parse(text);
  check(j._note === NOTE, file + ': _note is "' + NOTE + '"');
  check(!BAD.test(text), file + ': no person or supplier details');
  check(name in consts, 'PricingFixtures.' + name + ' missing');
  if (name in consts) check(JSON.stringify(JSON.parse(consts[name])) === JSON.stringify(j), file + ' and PricingFixtures.' + name + ' are not the same JSON');
}
check(Object.keys(consts).length === Object.keys(files).length, 'PricingFixtures.cs has exactly the ' + Object.keys(files).length + ' fixtures');

if (fails.length) { fails.forEach(f => console.log('FAILED: ' + f)); process.exit(1); }
console.log('pricing page self-test OK');
