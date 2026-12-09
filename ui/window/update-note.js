/* DeepCarve window: the update note above the tabs (owner, 2026-12-09: "Ask, install on close").
 * Host to page: {type:"update", state, version, notes, message, percent}  (Updates\UpdateService.cs via WindowDocker)
 *   ready        "DeepCarve <ver> is ready."  Update / Later / What's new
 *   downloading  "Downloading DeepCarve <ver>... <n>%"
 *   waiting      "DeepCarve <ver> will install when you close CorelDRAW. Save your work as usual."  Cancel update
 *   error        the message, and a close (x)
 *   none, checking, off: no note
 * Page to host: {type:"update", act:"install"|"later"|"notes"|"cancel"}.
 * The notes are shown as plain text (textContent), never as HTML.
 */
(function () {
  'use strict';
  const S = { state: 'none', version: '', notes: '', message: '', percent: 0, open: false };

  function act(a) { WIN.send({ type: 'update', act: a }); }

  function button(text, cls, fn, title) {
    const b = document.createElement('button');
    b.type = 'button'; b.className = 'btn' + (cls ? ' ' + cls : ''); b.textContent = text;
    if (title) b.title = title;
    b.addEventListener('click', fn);
    return b;
  }

  function draw() {
    const note = document.getElementById('noteUpdate');
    if (!note) return;
    note.textContent = '';
    note.classList.remove('bad');
    const ver = S.version || '';
    const line = document.createElement('div');
    line.className = 'urow';
    const text = document.createElement('span');
    text.className = 'grow';
    line.append(text);
    note.append(line);
    switch (S.state) {
      case 'ready':
        text.textContent = 'DeepCarve ' + ver + ' is ready.';
        line.append(
          button('Update', 'primary', () => act('install'), 'Download it now; it installs when you close CorelDRAW'),
          button('Later', '', () => act('later'), 'Ask again the next time CorelDRAW opens'),
          button("What's new", S.open ? 'pressed' : '', () => { S.open = !S.open; act('notes'); draw(); }));
        break;
      case 'downloading':
        text.textContent = 'Downloading DeepCarve ' + ver + '... ' + Math.max(0, Math.min(100, S.percent | 0)) + '%';
        break;
      case 'waiting':
        text.textContent = 'DeepCarve ' + ver + ' will install when you close CorelDRAW. Save your work as usual.';
        line.append(button('Cancel update', '', () => act('cancel'), 'Keep this version; nothing is installed'));
        break;
      case 'error':
        note.classList.add('bad');
        text.textContent = S.message || 'The update did not work.';
        line.append(button('×', 'x', () => act('later'), 'Close'));
        break;
      default:
        note.hidden = true;
        return;
    }
    if (S.message && S.state !== 'error') {
      const m = document.createElement('p');
      m.className = 'umsg';
      m.textContent = S.message;
      note.append(m);
    }
    if (S.state === 'ready' && S.open) {
      const n = document.createElement('p');
      n.className = 'unotes';
      n.textContent = String(S.notes || '').trim() || 'No notes for this update.';
      note.append(n);
    }
    note.hidden = false;
  }

  WIN.on('update', m => {
    if (m.state !== S.state || m.version !== S.version) S.open = false;
    S.state = String(m.state || 'none');
    S.version = String(m.version || '');
    S.notes = String(m.notes || '');
    S.message = String(m.message || '');
    S.percent = +m.percent || 0;
    draw();
  });
  WIN.updateNote = { draw, state: S };
})();
