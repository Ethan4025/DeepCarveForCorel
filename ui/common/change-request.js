/* DeepCarve pages: the order change request window (round 7, batch cr; owner answer 5), shared by the Shape Builder
 * (ui/shapebuilder/sb-corel.js, Request Change on an order's stone) and the Orders docker (ui/app.js, after a new proof
 * on an order already in Confirmed or later). The add-on works out the changes (Connection\OrderChange.cs); this only
 * shows them and asks.
 *
 *   DCChange.run({
 *     call(action, payload) -> Promise,     // the page's own call to the add-on; a failure may reject or resolve { error }
 *     actions: { draft, send, cancel, open },  // the page's action names ('change.draft' ... or 'changeRequest.draft' ...);
 *                                           // open: the order's Change Request page after the add-on's copy failed (round 9 review)
 *     first: { ... },                       // what the first draft call sends
 *     note(text, kind)                      // the page's note ('' | 'ok' | 'error')
 *   }) -> Promise<'sent' | 'copied' | ''>
 *   DCChange.ask(text, yes, no) -> Promise<boolean>   // a small yes / no window (yes is navy)
 *
 * The window: the title, a table What | On the order | In this drawing, the reason (prefilled, selected; DeepCarve needs
 * one), Cancel and one navy button. Switched off (the add-on's setting; the default), the navy button is Copy Change
 * Request: the reason and the changes go on the clipboard and the add-on opens the order's Change Request page in the
 * default browser (round 9, owner answer 7); nothing is sent. Switched on, the navy button stays Send Change Request.
 */
(function () {
  'use strict';

  var NAVY = '#173C79';
  var CSS = [
    'dialog.dcchg{font-family:"Geist",system-ui,"Segoe UI",sans-serif;font-size:13px;line-height:1.45;color:#111827;border:1px solid #d1d5db;',
    'border-radius:8px;padding:16px;max-width:560px;width:calc(100vw - 48px);box-shadow:0 10px 30px rgba(0,0,0,.18)}',
    'dialog.dcchg::backdrop{background:rgba(17,24,39,.35)}',
    'dialog.dcchg h2{margin:0 0 6px;font-size:15px;font-weight:600}',
    'dialog.dcchg p{margin:0 0 8px}',
    'dialog.dcchg table{width:100%;border-collapse:collapse;margin:6px 0 10px;font-size:12.5px}',
    'dialog.dcchg th,dialog.dcchg td{text-align:left;padding:4px 6px;border-bottom:1px solid #e5e7eb;vertical-align:top}',
    'dialog.dcchg th{font-weight:600;color:#374151;background:#f9fafb}',
    'dialog.dcchg label{display:block;font-weight:600;margin:6px 0 4px}',
    'dialog.dcchg textarea{width:100%;box-sizing:border-box;min-height:72px;font:inherit;padding:6px 8px;border:1px solid #d1d5db;border-radius:6px;resize:vertical}',
    'dialog.dcchg select{width:100%;font:inherit;padding:4px 6px;border:1px solid #d1d5db;border-radius:6px;margin-bottom:6px}',
    'dialog.dcchg .acts{display:flex;justify-content:flex-end;gap:8px;margin-top:12px}',
    'dialog.dcchg button{font:inherit;font-weight:600;padding:6px 14px;border-radius:6px;border:1px solid #d1d5db;background:#fff;color:#111827;cursor:pointer}',
    'dialog.dcchg button.primary{background:' + NAVY + ';border-color:' + NAVY + ';color:#fff}',
    'dialog.dcchg button:disabled{opacity:.5;cursor:default}',
    'dialog.dcchg .st{display:flex;gap:8px;align-items:baseline;margin:0 0 8px}',
    'dialog.dcchg .w{font-weight:600;white-space:nowrap}',
    'dialog.dcchg .w.amber{color:#b45309}dialog.dcchg .w.red{color:#b91c1c}dialog.dcchg .w.gray{color:#6b7280}',
    'dialog.dcchg .err{color:#b91c1c;margin:6px 0 0}',
    'dialog.dcchg .muted{color:#6b7280}'
  ].join('');

  function style() {
    if (document.getElementById('dcchgCss')) return;
    var s = document.createElement('style'); s.id = 'dcchgCss'; s.textContent = CSS; document.head.appendChild(s);
  }
  function el(tag, cls, text) {
    var n = document.createElement(tag);
    if (cls) n.className = cls;
    if (text != null) n.textContent = text;
    return n;
  }
  function button(text, primary) { var b = el('button', primary ? 'primary' : null, text); b.type = 'button'; return b; }
  function dialog(id) {
    style();
    var d = document.getElementById(id);
    if (!d) { d = document.createElement('dialog'); d.id = id; d.className = 'dcchg'; document.body.appendChild(d); }
    d.textContent = '';
    return d;
  }
  // a status line: one word in a color, then the plain words
  function status(word, color, text) {
    var p = el('p', 'st'); p.appendChild(el('span', 'w ' + color, word)); p.appendChild(el('span', null, text)); return p;
  }

  // the page's call, always resolving: { error } for a failure
  function caller(o) {
    return function (action, payload) {
      var p;
      try { p = Promise.resolve(o.call(action, payload)); } catch (e) { p = Promise.reject(e); }
      return p.then(function (r) { return r || { error: 'The add-on did not answer.' }; },
                    function (e) { return { error: (e && e.message) || 'The add-on did not answer.' }; });
    };
  }

  function ask(text, yes, no) {
    return new Promise(function (res) {
      var d = dialog('dcchgAsk'), answer = false;
      var y = button(yes || 'Yes', true), n = button(no || 'Cancel');
      y.addEventListener('click', function () { answer = true; d.close(); });
      n.addEventListener('click', function () { d.close(); });
      d.appendChild(el('p', null, text));
      var acts = el('div', 'acts'); acts.appendChild(n); acts.appendChild(y); d.appendChild(acts);
      d.addEventListener('close', function () { res(answer); }, { once: true });
      d.showModal();
      y.focus();
    });
  }

  // Which order item each piece is, when the add-on cannot tell: resolves { part: lineId } or null (Cancel)
  function pick(r) {
    return new Promise(function (res) {
      var d = dialog('dcchgPick'), answer = null, sels = [];
      d.appendChild(el('h2', null, 'Which order item is this stone?'));
      (r.choose || []).forEach(function (a) {
        var lab = el('label', null, a.name || 'Piece'), s = el('select');
        s.appendChild(new Option('Choose the order item', ''));
        (a.lines || []).forEach(function (l) { s.appendChild(new Option(l.words, l.id)); });
        s.setAttribute('aria-label', 'Order item for ' + (a.name || 'the piece'));
        d.appendChild(lab); d.appendChild(s);
        sels.push({ part: a.part, s: s });
      });
      var next = button('Next', true), cancel = button('Cancel');
      function paint() { next.disabled = sels.some(function (x) { return !x.s.value; }); next.title = next.disabled ? 'Choose the order item of each piece.' : ''; }
      sels.forEach(function (x) { x.s.addEventListener('change', paint); });
      next.addEventListener('click', function () {
        if (next.disabled) return;
        answer = {}; sels.forEach(function (x) { answer[x.part] = x.s.value; }); d.close();
      });
      cancel.addEventListener('click', function () { d.close(); });
      var acts = el('div', 'acts'); acts.appendChild(cancel); acts.appendChild(next); d.appendChild(acts);
      paint();
      d.addEventListener('close', function () { res(answer); }, { once: true });
      d.showModal();
    });
  }

  function table(diffs) {
    var t = el('table'), head = el('tr');
    ['What', 'On the order', 'In this drawing'].forEach(function (h) { head.appendChild(el('th', null, h)); });
    t.appendChild(head);
    (diffs || []).forEach(function (x) {
      var tr = el('tr');
      tr.appendChild(el('td', null, x.label)); tr.appendChild(el('td', null, x.old)); tr.appendChild(el('td', null, x['new']));
      t.appendChild(tr);
    });
    return t;
  }

  // the window itself: resolves 'sent', 'copied' or '' (Cancel)
  function windowOf(o, call, r) {
    return new Promise(function (res) {
      var d = dialog('dcchgMain'), outcome = '', busy = false, another = false, edited = false;
      var copy = r.mode !== 'send';
      d.appendChild(el('h2', null, r.title || 'Ask DeepCarve to change the order'));
      d.appendChild(el('p', null, r.intro || ''));
      var tbl = table(r.diffs); d.appendChild(tbl);
      (r.notes || []).forEach(function (n) { d.appendChild(el('p', 'muted', n)); });
      if (copy) d.appendChild(status('Copy only', 'amber', r.off || 'Change requests are not switched on yet. Copy Change Request copies the reason and opens this order\'s Change Request page in DeepCarve.'));
      if (r.waiting) d.appendChild(status('Waiting', 'amber', 'Order ' + r.order + ' already has change request ' + r.waiting + ' waiting in DeepCarve.'));
      var lab = el('label', null, 'Reason for the change (DeepCarve needs one)');
      var box = el('textarea'); box.id = 'dcchgReason'; box.maxLength = 1000; box.value = r.reason || ''; lab.htmlFor = box.id;
      d.appendChild(lab); d.appendChild(box);
      var err = el('p', 'err'); err.setAttribute('role', 'alert'); err.hidden = true; d.appendChild(err);
      var cancel = button('Cancel'), go = button(copy ? 'Copy Change Request' : 'Send Change Request', true);
      // round 9 (owner answer 7): Copy also opens this order's Change Request page in DeepCarve (the add-on opens it)
      go.title = copy ? 'Copies the reason and the changes, then opens this order\'s Change Request page in DeepCarve. Nothing is sent.' : 'Sends the change request to DeepCarve. Nothing on the order changes until DeepCarve accepts it.';
      var tipOn = go.title;
      function paint() {
        var empty = !box.value.trim();
        go.disabled = busy || empty;
        go.title = empty ? 'Say why the order changes.' : busy ? 'DeepCarve is taking the change request.' : tipOn;
      }
      function say(text) { err.textContent = text || ''; err.hidden = !text; }
      box.addEventListener('input', function () { edited = true; paint(); });
      cancel.addEventListener('click', function () { d.close(); });
      go.addEventListener('click', function () {
        if (go.disabled) return;
        busy = true; paint(); say('');
        call(o.actions.send, { id: r.id, reason: box.value, another: another }).then(function (a) {
          busy = false; paint();
          if (a.error) { say(a.error); return; }
          if (a.ask) {
            ask(a.ask, 'Send another', 'Cancel').then(function (yes) { if (yes) { another = true; go.click(); } });
            return;
          }
          if (a.changed) {
            // the order changed in DeepCarve while the window was open: the new changes, the window stays
            var t2 = table(a.diffs); d.replaceChild(t2, tbl); tbl = t2;
            if (!edited && a.reason) box.value = a.reason;
            say(a.message);
            return;
          }
          if (a.copied !== undefined) {
            if (a.copied) { outcome = 'copied'; d.close(); o.note(a.message, 'ok'); return; }
            // the add-on could not reach the clipboard: the page tries, BEFORE the browser opens (round 9 review: a browser
            // taking the focus makes this copy fail), then asks the add-on for the order's Change Request page (once per window)
            var w = navigator.clipboard && navigator.clipboard.writeText ? navigator.clipboard.writeText(a.text || '') : Promise.reject();
            var page = function (copied) {
              if (!o.actions.open) return Promise.resolve({});
              return call(o.actions.open, { id: r.id, copied: copied }).then(function (p) { return p || {}; }, function () { return {}; });
            };
            // the add-on still holds the open window when its own copy failed: let it go (cancel keeps nothing)
            w.then(function () {
              outcome = 'copied';
              return page(true).then(function (p) { call(o.actions.cancel, { id: r.id }); d.close(); o.note(p.message || a.copiedMessage || a.message, 'ok'); });
            }, function () {
              return page(false).then(function (p) { say(p.error || p.message || a.message); });
            });
            return;
          }
          if (a.ok) { outcome = 'sent'; d.close(); o.note(a.message, 'ok'); return; }
          say('DeepCarve gave no answer that could be read.');
        });
      });
      var acts = el('div', 'acts'); acts.appendChild(cancel); acts.appendChild(go); d.appendChild(acts);
      paint();
      d.addEventListener('close', function () {
        if (!outcome) call(o.actions.cancel, { id: r.id });
        res(outcome);
      }, { once: true });
      d.showModal();
      box.focus(); box.select();
    });
  }

  function run(o) {
    var call = caller(o);
    return call(o.actions.draft, o.first || {}).then(function step(r) {
      if (r.error) { o.note(r.error, 'error'); return ''; }
      if (r.choose) {
        return pick(r).then(function (chosen) {
          if (!chosen) { call(o.actions.cancel, { id: r.id }); o.note('No change request was made.', ''); return ''; }
          return call(o.actions.draft, { id: r.id, chosen: chosen }).then(step);
        });
      }
      return windowOf(o, call, r);
    });
  }

  window.DCChange = { run: run, ask: ask };
})();
