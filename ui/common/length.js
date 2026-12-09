/* The one rule for a typed length or size (owner, Q4 / B36, 2026-12-07), for every DeepCarve page:
 * whole numbers and decimals only, like 12 or 1.5, in inches. A leading dot (.5), a minus sign (offsets and positions;
 * each box checks its own range), spaces around it and an inch mark after it (1.5") are taken. Fractions (1 1/2), feet
 * and inches (3'6"), units (mm, cm, in), commas and anything else are refused with DCLength.MESSAGE.
 * The add-on's copy of this rule is Tools\LengthText.cs; keep the two the same.
 * The Shape Builder's granite size boxes use DCLength.parseGranite instead (owner Q12): fractions and feet and inches too.
 *
 *   DCLength.parse(' 1.5" ')  -> 1.5
 *   DCLength.parse('1 1/2')   -> null
 *   DCLength.MESSAGE          -> 'Type a number like 1.5.'
 */
(function (root) {
  'use strict';
  const MESSAGE = 'Type a number like 1.5.';
  const PLAIN = /^-?(\d+\.?\d*|\.\d+)$/;

  function parse(text) {
    let t = String(text == null ? '' : text).trim();
    if (/["”″]$/.test(t)) t = t.slice(0, -1).trimEnd();
    if (!t || !PLAIN.test(t)) return null;
    const v = Number(t);
    return isFinite(v) ? v : null;
  }

  /* Granite sizes (owner Q12, 2026-12-07): the Shape Builder's granite size boxes also take fractions and feet and
     inches, feet first. Inches: 36, 36.5, 36 1/2, 1/2, 36". Feet and inches: 3', 3'6, 3' 6", 3'6", 1' - 6", 1'-6, and
     with a dash only, 1-8, 2-6, 3-4 (feet - inches). The inches after feet are under 12 (1-13 is refused). Negative
     sizes, letters, units (ft, mm), commas and fractions of 1 or more (3/2) are refused with GRANITE_MESSAGE. A dash
     followed by a fraction alone (1-1/2) is refused too: it could mean 1 1/2" or 1' 1/2". Same as LengthText.Granite. */
  const GRANITE_MESSAGE = 'Type inches like 36 or 36 1/2, or feet and inches like 3-6 or 3\' 6".';
  const G_IN = /^(\d+\.?\d*|\.\d+)(?:\s+(\d+)\/(\d+))?$/;
  const G_FR = /^(\d+)\/(\d+)$/;
  const G_FT = /^(\d+\.?\d*|\.\d+)\s*'(.*)$/;
  const G_DASH = /^(\d+)\s*-\s*(.+)$/;

  // inches with an optional fraction after a whole number (a bare fraction only when bare is true); null when not
  function inchPart(t, bare) {
    let m = G_IN.exec(t);
    if (m) {
      let v = Number(m[1]);
      if (m[2] != null) { const n = +m[2], d = +m[3]; if (!/^\d+$/.test(m[1]) || !d || n >= d) return null; v += n / d; }
      return isFinite(v) ? v : null;
    }
    if (bare && (m = G_FR.exec(t))) { const n = +m[1], d = +m[2]; return d && n < d ? n / d : null; }
    return null;
  }

  function parseGranite(text) {
    let t = String(text == null ? '' : text).trim().replace(/[‘’′`]/g, '\'').replace(/[“”″]/g, '"');
    if (/"$/.test(t)) t = t.slice(0, -1).trimEnd();
    if (!t || t.indexOf('"') >= 0) return null;
    let m = G_FT.exec(t);
    if (m) {
      const ft = Number(m[1]), rest = m[2].trim();
      if (!isFinite(ft)) return null;
      if (!rest) return ft * 12;
      if (!/^\d+$/.test(m[1])) return null;          // decimal feet only alone (2.5')
      const inch = inchPart(rest.replace(/^-\s*/, ''), true);
      return inch == null || inch >= 12 ? null : ft * 12 + inch;
    }
    if (t.indexOf('\'') >= 0) return null;
    m = G_DASH.exec(t);
    if (m) { const inch = inchPart(m[2].trim(), false); return inch == null || inch >= 12 ? null : Number(m[1]) * 12 + inch; }
    return inchPart(t, true);
  }

  // the same examples as LengthText.SelfTest; returns the problems (an empty list when all is well)
  function selfTest() {
    const fails = [];
    const gTake = [['36', 36], ['36.5', 36.5], ['36 1/2', 36.5], ['36 1/2"', 36.5], ['36"', 36], ['.5', 0.5], ['1/2', 0.5],
      ['1\' - 6"', 18], ['1\'6"', 18], ['1\' 6', 18], ['1\'-6', 18], ['1-8', 20], ['2-6', 30], ['3-4', 40], ['3\'', 36],
      ['3\'6', 42], ['3\' 6 1/2"', 42.5], ['2-6 1/2', 30.5], ['2-6.5', 30.5], ['1 - 8', 20], ['2.5\'', 30], ['3’ 6”', 42],
      ['0-11', 11], ['  24  ', 24]];
    const gRefuse = ['', '"', '1-13', '1-12', '1\'12', '-1', '-36', '-1-6', '1--6', 'abc', '36in', '2 ft', '12mm', '3 ft 6 in',
      '1-1/2', '3/2', '1/0', '36 3/2', '36.5 1/2', '1.5-6', '2.5\'6', '1,5', '3\'-', '3-', '3\'6"6', '1e3', '+1', 'x-6', '3\'\'6'];
    for (const [t, want] of gTake) { const v = parseGranite(t); if (v == null || Math.abs(v - want) > 1e-9) fails.push('granite size ' + JSON.stringify(t) + ' should read as ' + want); }
    for (const t of gRefuse) if (parseGranite(t) != null) fails.push('granite size ' + JSON.stringify(t) + ' should be refused');
    const take = [['12', 12], ['1.5', 1.5], ['.5', 0.5], ['  1.5  ', 1.5], ['1.5"', 1.5], ['1.5 "', 1.5], ['1.5”', 1.5],
      ['0', 0], ['-0.25', -0.25], ['36.', 36], ['007', 7]];
    const refuse = ['', '   ', '"', '1 1/2', '1/2', '1-1/2', '3\'6"', '3\'', '2 ft', '12mm', '2.5 cm', '1.5 in', '1,5', '1,250', 'abc',
      '1.2.3', '+1', '1e3', '--1', '.', '-', '1 .5', '0x10', 'NaN', 'Infinity', '1.5""'];
    for (const [t, want] of take) { const v = parse(t); if (v == null || Math.abs(v - want) > 1e-9) fails.push(JSON.stringify(t) + ' should read as ' + want); }
    for (const t of refuse) if (parse(t) != null) fails.push(JSON.stringify(t) + ' should be refused');
    return fails;
  }

  root.DCLength = { parse, MESSAGE, parseGranite, GRANITE_MESSAGE, selfTest };
})(typeof window !== 'undefined' ? window : globalThis);
