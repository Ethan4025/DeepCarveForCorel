/* DeepCarve window, nothing selected: the Page tab and the Order tab.
 * view.data: { page:{w,h,orient:"portrait"|"landscape",preset:"<name>"|"Custom"}, grey:bool, order?:{...} }
 * Page: preset drop-down (shop presets, Fit page to artwork, Custom), W, H, Portrait / Landscape, Set Grayscale
 *   (pressed look while the drawing is gray; click again to bring the granite back), Make proof (primary).
 * Order: read only (never writes to the server). Asked for while the tab is open: win.order -> {order} (or a patch).
 *   order: null = no order; {no, status:{word,cls}, family, monument, proof:{word,cls}}
 */
(function () {
  'use strict';
  const { h } = WIN;
  const ui = () => WIN.ui;
  let orderAskedFor = null;   // the seq the order was last asked for

  function pageTab(d) {
    const p = d.page || {};
    const presets = (WIN.lists().presets || []);
    const opts = presets.map(x => ({ value: x.fit ? '__fit' : x.name, text: x.name }));
    opts.push({ value: 'Custom', text: 'Custom', disabled: true });
    const cur = p.preset && presets.some(x => x.name === p.preset && !x.fit) ? p.preset : 'Custom';
    const pick = v => {
      if (v === '__fit') return WIN.edit('page.fit', true, 'Fit page to artwork');
      return WIN.edit('page.preset', v, 'Page size');
    };
    const grayCap = WIN.caption('fills.to-grey');
    return h('div', {},
      ui().sec('Page size', null,
        ui().row('Preset', ui().select('page.preset', opts, cur, 'Preset', { onpick: pick })),
        h('div', { class: 'row' }, h('label', { class: 'short' }, 'W'), WIN.fields.num('page.w', p.w, { label: 'Page width' }), h('span', { class: 'unit' }, WIN.units()),
          h('label', { class: 'auto' }, 'H'), WIN.fields.num('page.h', p.h, { label: 'Page height' }), h('span', { class: 'unit' }, WIN.units())),
        ui().row('Orientation', ui().seg('page.orient', [{ value: 'portrait', text: 'Portrait' }, { value: 'landscape', text: 'Landscape' }], p.orient, 'Orientation'))),
      ui().btns(
        ui().btn(grayCap, () => d.grey
          ? WIN.panel('fills', 'restore', {}, WIN.caption('fills.restore'))
          : WIN.panel('fills', 'grey', {}, grayCap),
        { pressed: !!d.grey, title: d.grey ? 'The granite is gray now. Click to bring the granite back.' : 'Turn the granite pictures in the drawing gray.' }),
        ui().btn(WIN.caption('plot.proof'), () => WIN.run('plot.proof'), { primary: true })));
  }

  function orderTab(d) {
    const seq = WIN.S.view.seq;
    if (!('order' in d) && orderAskedFor !== seq) {
      orderAskedFor = seq;
      WIN.call('win', 'order', {}).then(r => {
        if (r && 'order' in r && WIN.S.view.seq === seq && WIN.S.view.kind === 'none') { WIN.S.view.data = Object.assign({}, WIN.S.view.data, { order: r.order }); WIN.render(); }
      }).catch(e => { if (WIN.S.view.seq === seq) { WIN.S.view.data = Object.assign({}, WIN.S.view.data, { order: { error: e.message } }); WIN.render(); } });
    }
    const st = WIN.status.st;
    const o = d.order;
    let inner;
    if (o === undefined) inner = [ui().row('Order no.', st(null))];
    else if (o === null) inner = [ui().row('Order no.', st('No order')), h('div', { class: 'why' }, 'This drawing is not part of an order.')];
    else if (o.error) inner = [ui().row('Order no.', st({ word: 'Can\'t read', cls: 'bad' })), h('div', { class: 'why' }, o.error)];
    else inner = [
      ui().row('Order no.', h('b', {}, o.no || ''), ' ', o.status ? st(o.status) : null),
      o.family ? ui().row('Family', h('b', {}, o.family)) : null,
      o.monument ? ui().row('Monument', h('span', { class: 'grow' }, o.monument)) : null,
      ui().row('Proof', st(o.proof || 'Not sent'))
    ];
    return h('div', {},
      ui().sec('Current order', null, ...inner),
      ui().btns(
        ui().btn('Open in DeepCarve Orders docker', () => WIN.call('win', 'openOrders', {}).catch(e => WIN.foot(e.message, 'bad')), { primary: true }),
        ui().btn(WIN.caption('plot.area'), () => WIN.run('plot.area'))));
  }

  WIN.views = WIN.views || {};
  WIN.views.none = {
    tabs: [
      { id: 'page', label: 'Page', render: pageTab },
      { id: 'order', label: 'Order', render: orderTab }
    ]
  };
})();
