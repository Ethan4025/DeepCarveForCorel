/* Help tab of the DeepCarve Tools docker: the knowledge base.
 *
 * The articles are plain text files in ui/help/ (one .md file each), listed in ui/help/index.json:
 *   { "groups": ["Start here", ...], "articles": [ { "id", "title", "group", "file", "summary", "keywords" } ] }
 * To add an article: write ui/help/<id>.md and add a line to index.json. No program change is needed.
 *
 * The files use a small part of Markdown, drawn by render() below (no outside library):
 *   # Title   ## Heading   ### Small heading
 *   - bullet  /  1. numbered          (one level)
 *   **bold**  *italic*  `code`  [[Ctrl+Z]] (a key)
 *   [text](#article-id)              a link to another article
 *   > a tip                          (a shaded box)
 *   | a | table |  with a |---| line under the header
 *   a blank line ends a paragraph.
 *
 * DCT.help('granite') or ToolsDocker.Show("help/granite") opens one article.
 */
(function () {
  'use strict';
  const { h, note } = DCT;
  const P = 'help';

  let root, listBox, docBox, searchInput, index = null, bodies = {}, loading = null, currentId = null, wanted = null;

  // ------------------------------------------------------------------ loading

  function fetchText(url) {
    return fetch(url, { cache: 'no-cache' }).then(r => { if (!r.ok) throw new Error(url + ': ' + r.status); return r.text(); });
  }

  function load() {
    if (loading) return loading;
    loading = fetchText('help/index.json')
      .then(t => { index = JSON.parse(t); })
      .then(() => Promise.all(index.articles.map(a =>
        fetchText('help/' + a.file).then(t => { bodies[a.id] = t; }).catch(() => { bodies[a.id] = '# ' + a.title + '\n\nThis article could not be read (help/' + a.file + ').'; }))))
      .catch(e => { index = null; throw e; });
    return loading;
  }

  // ------------------------------------------------------------------ the little Markdown renderer

  function esc(s) { return String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;'); }

  function inline(text) {
    let s = esc(text);
    const codes = [];
    s = s.replace(/`([^`]+)`/g, (m, c) => { codes.push('<code>' + c + '</code>'); return '\u0000' + (codes.length - 1) + '\u0000'; });
    s = s.replace(/\[\[([^\]]+)\]\]/g, '<kbd>$1</kbd>');
    s = s.replace(/\[([^\]]+)\]\(#([a-z0-9-]+)\)/g, '<a data-article="$2">$1</a>');
    s = s.replace(/\[([^\]]+)\]\(([^)]+)\)/g, '$1');                 // other links: text only (the docker opens no web pages)
    s = s.replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>');
    s = s.replace(/(^|[^*\w])\*([^*\s][^*]*?)\*(?!\w)/g, '$1<em>$2</em>');
    s = s.replace(/\u0000(\d+)\u0000/g, (m, i) => codes[Number(i)]);
    return s;
  }

  function render(md) {
    const lines = String(md).replace(/\r\n?/g, '\n').split('\n');
    const out = [];
    let para = [], list = null, quote = [], table = null;

    function flushPara() { if (para.length) { out.push('<p>' + inline(para.join(' ')) + '</p>'); para = []; } }
    function flushList() { if (list) { out.push('<' + list.tag + '>' + list.items.map(i => '<li>' + inline(i) + '</li>').join('') + '</' + list.tag + '>'); list = null; } }
    function flushQuote() { if (quote.length) { out.push('<blockquote>' + render(quote.join('\n')) + '</blockquote>'); quote = []; } }
    function flushTable() {
      if (!table) return;
      const cells = r => r.replace(/^\s*\|/, '').replace(/\|\s*$/, '').split('|').map(c => c.trim());
      const [head, ...rows] = table;
      out.push('<table><thead><tr>' + cells(head).map(c => '<th>' + inline(c) + '</th>').join('') + '</tr></thead><tbody>' +
        rows.map(r => '<tr>' + cells(r).map(c => '<td>' + inline(c) + '</td>').join('') + '</tr>').join('') + '</tbody></table>');
      table = null;
    }
    function flushAll() { flushPara(); flushList(); flushQuote(); flushTable(); }

    for (const raw of lines) {
      const line = raw.replace(/\s+$/, '');
      let m;
      if (/^>\s?/.test(line)) { flushPara(); flushList(); flushTable(); quote.push(line.replace(/^>\s?/, '')); continue; }
      if (quote.length) flushQuote();
      if (/^\s*\|/.test(line)) {
        flushPara(); flushList();
        if (/^\s*\|[\s|:-]+\|?\s*$/.test(line) && table) continue;  // the |---| line under the header
        (table = table || []).push(line); continue;
      }
      if (table) flushTable();
      if (!line.trim()) { flushPara(); flushList(); continue; }
      if ((m = line.match(/^(#{1,3})\s+(.*)$/))) { flushAll(); const n = m[1].length; out.push('<h' + n + '>' + inline(m[2]) + '</h' + n + '>'); continue; }
      if ((m = line.match(/^\s*[-*]\s+(.*)$/))) { flushPara(); if (!list || list.tag !== 'ul') { flushList(); list = { tag: 'ul', items: [] }; } list.items.push(m[1]); continue; }
      if ((m = line.match(/^\s*\d+[.)]\s+(.*)$/))) { flushPara(); if (!list || list.tag !== 'ol') { flushList(); list = { tag: 'ol', items: [] }; } list.items.push(m[1]); continue; }
      if (list && /^\s{2,}\S/.test(raw)) { list.items[list.items.length - 1] += ' ' + line.trim(); continue; }   // a wrapped bullet
      flushList();
      para.push(line.trim());
    }
    flushAll();
    return out.join('\n');
  }

  // plain text of an article, for search and snippets
  function plain(md) {
    return String(md).replace(/`/g, '').replace(/\[\[([^\]]+)\]\]/g, '$1').replace(/\[([^\]]+)\]\([^)]+\)/g, '$1')
      .replace(/[#*>|]/g, ' ').replace(/-{3,}/g, ' ').replace(/\s+/g, ' ').trim();
  }

  // ------------------------------------------------------------------ list and search

  function words(q) { return q.toLowerCase().split(/\s+/).filter(Boolean); }

  // one pass over the plain text with all words at once (longest first), escaping as it goes: a later word never
  // matches inside an earlier <mark> or inside an escaped &amp; / &lt;
  function mark(text, ws) {
    const raw = String(text == null ? '' : text);
    const list = (ws || []).filter(Boolean).slice().sort((a, b) => b.length - a.length)
      .map(w => w.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'));
    if (!list.length) return esc(raw);
    const re = new RegExp(list.join('|'), 'ig');
    let out = '', last = 0, m;
    while ((m = re.exec(raw))) {
      if (!m[0].length) { re.lastIndex++; continue; }
      out += esc(raw.slice(last, m.index)) + '<mark>' + esc(m[0]) + '</mark>';
      last = m.index + m[0].length;
    }
    return out + esc(raw.slice(last));
  }

  function snippet(body, ws) {
    const text = plain(body), low = text.toLowerCase();
    let at = -1;
    for (const w of ws) { const i = low.indexOf(w); if (i >= 0 && (at < 0 || i < at)) at = i; }
    if (at < 0) return '';
    const from = Math.max(0, at - 30);
    return (from > 0 ? '…' : '') + text.slice(from, from + 120) + '…';
  }

  function drawList() {
    listBox.textContent = '';
    docBox.hidden = true; listBox.hidden = false;
    currentId = null;
    if (!index) return;
    const ws = words(searchInput.value);
    if (!ws.length) {
      for (const g of index.groups) {
        const items = index.articles.filter(a => a.group === g);
        if (!items.length) continue;
        listBox.append(h('div', { class: 'help-group' }, g));
        const list = h('div', { class: 'tlist' });
        for (const a of items) list.append(item(a, a.summary || '', []));
        listBox.append(list);
      }
      return;
    }
    const scored = [];
    for (const a of index.articles) {
      const title = a.title.toLowerCase(), keys = (a.keywords || '').toLowerCase(), body = plain(bodies[a.id] || '').toLowerCase();
      if (!ws.every(w => title.includes(w) || keys.includes(w) || body.includes(w))) continue;
      let score = 0;
      for (const w of ws) { if (title.includes(w)) score += 10; if (keys.includes(w)) score += 5; score += Math.min(5, body.split(w).length - 1); }
      scored.push({ a, score });
    }
    scored.sort((x, y) => y.score - x.score);
    if (!scored.length) { listBox.append(h('div', { class: 'tempty' }, 'Nothing in Help matches "' + searchInput.value.trim() + '".')); return; }
    listBox.append(h('div', { class: 'help-group' }, scored.length === 1 ? '1 article' : scored.length + ' articles'));
    const list = h('div', { class: 'tlist' });
    for (const { a } of scored) list.append(item(a, snippet(bodies[a.id] || '', ws) || a.summary || '', ws));
    listBox.append(list);
  }

  function item(a, sub, ws) {
    const b = h('button', { type: 'button', class: 'help-item', onclick: () => open(a.id) });
    b.innerHTML = '<b>' + mark(a.title, ws) + '</b>' + (sub ? '<span>' + mark(sub, ws) + '</span>' : '');
    return b;
  }

  // ------------------------------------------------------------------ one article

  function open(id) {
    if (!index) { wanted = id; return; }
    const a = index.articles.find(x => x.id === id);
    if (!a) { note('That help article was not found.'); drawList(); return; }
    currentId = id;
    const doc = h('div', { class: 'help-doc' });
    doc.innerHTML = render(bodies[id] || '');
    doc.querySelectorAll('a[data-article]').forEach(link => link.addEventListener('click', e => { e.preventDefault(); open(link.dataset.article); }));
    const back = h('button', { type: 'button', class: 'tlink', onclick: () => drawList() }, '‹ All help');
    docBox.replaceChildren(h('div', { class: 'help-bar' }, back, h('span', { class: 'spacer' }), h('span', { class: 'thelp', style: { margin: 0 } }, a.group)), doc);
    listBox.hidden = true; docBox.hidden = false;
    document.querySelector('.tools-main').scrollTop = 0;
  }

  // ------------------------------------------------------------------ the tab

  function mount(el) {
    root = el;
    searchInput = h('input', { class: 'tinput wide help-search', type: 'search', placeholder: 'Search help: proof, snap, granite…', 'aria-label': 'Search help',
      oninput: () => drawList() });
    listBox = h('div');
    docBox = h('div', { hidden: true });
    root.append(h('div', { class: 'tsec' }, searchInput, listBox, docBox));
    listBox.append(h('div', { class: 'tempty' }, 'Loading help…'));
    load().then(() => {
      if (wanted) { const w = wanted; wanted = null; open(w); } else drawList();
    }).catch(e => {
      listBox.textContent = '';
      listBox.append(h('div', { class: 'tempty' }, 'Help could not be read. (' + e.message + ')'));
    });
  }

  function shown(article) {
    if (article) { if (index) open(article); else wanted = article; }
    else if (index && currentId == null) drawList();
    setTimeout(() => { if (!article && searchInput && currentId == null) searchInput.focus(); }, 0);
  }

  DCT.panel(P, { mount, shown });
  // for the main docker or a test page: the same renderer
  DCT.renderHelp = render;
})();
