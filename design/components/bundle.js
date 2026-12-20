/* @ds-bundle: {"format":4,"namespace":"TwErp","components":[{"name":"ShellBar"},{"name":"Button"},{"name":"Field"},{"name":"StatusBadge"},{"name":"MessageStrip"},{"name":"Tabs"},{"name":"ObjectHeader"},{"name":"DataTable"},{"name":"CalcSchema"},{"name":"Tile"},{"name":"TouchAction"}]} */
(function () {
  'use strict';
  var React = window.React;
  var h = React.createElement;

  function cx() {
    var out = [];
    for (var i = 0; i < arguments.length; i++) { if (arguments[i]) out.push(arguments[i]); }
    return out.join(' ');
  }
  function omit(obj, keys) {
    var out = {};
    for (var k in obj) { if (Object.prototype.hasOwnProperty.call(obj, k) && keys.indexOf(k) < 0) out[k] = obj[k]; }
    return out;
  }

  /* Zahlen immer deutsch: 1.234,56 */
  function formatNumber(value, digits) {
    if (value === null || value === undefined || value === '') return '';
    if (typeof value !== 'number') return String(value);
    var d = digits === undefined ? 2 : digits;
    return value.toLocaleString('de-DE', { minimumFractionDigits: d, maximumFractionDigits: d });
  }
  function formatCurrency(value, currency) {
    if (typeof value !== 'number') return value === undefined || value === null ? '' : String(value);
    return formatNumber(value, 2) + '\u00a0' + (currency || '\u20ac');
  }

  var TONES = ['neutral', 'information', 'positive', 'warning', 'negative'];
  function tone(t) { return TONES.indexOf(t) >= 0 ? t : 'neutral'; }

  /* ShellBar: Kopfleiste mit Produkt, Mandant, Transaktionscode, Suche, Benutzer */
  function ShellBar(p) {
    var st = React.useState('');
    var code = st[0], setCode = st[1];
    function onKey(e) {
      if (e.key === 'Enter') {
        if (p.onTcode) p.onTcode(code);
        setCode('');
      }
    }
    return h('header', { className: 'tw-shell', role: 'banner' },
      h('span', { className: 'tw-shell-product' }, p.product || 'TW-ERP'),
      p.tenant ? h('span', { className: 'tw-shell-tenant' }, 'Mandant ' + p.tenant) : null,
      p.demo ? h('span', { className: 'tw-shell-demo', title: 'Demomandant: Daten sind Beispieldaten' }, 'DEMO') : null,
      h('input', { className: 'tw-shell-input tw-shell-tcode', 'aria-label': 'Transaktionscode', placeholder: '/n …', value: code, onChange: function (e) { setCode(e.target.value); }, onKeyDown: onKey }),
      h('input', { className: 'tw-shell-input tw-shell-search', type: 'search', 'aria-label': 'Suche', placeholder: p.searchPlaceholder || 'Kunden, Angebote, Artikel suchen' }),
      h('span', { className: 'tw-shell-spacer' }),
      p.children,
      h('span', { className: 'tw-shell-user', title: p.userName || '', 'aria-label': 'Benutzer ' + (p.userName || p.user || '') }, p.user || '?')
    );
  }

  /* Button */
  function Button(p) {
    var variant = p.variant || 'default';
    var rest = omit(p, ['variant', 'size', 'shortcut', 'className', 'children']);
    return h('button', Object.assign({ type: 'button' }, rest, {
      className: cx('tw-btn', variant !== 'default' && 'tw-btn-' + variant, p.size === 'cozy' && 'tw-btn-cozy', p.className)
    }), p.children, p.shortcut ? h('span', { className: 'tw-btn-key', 'aria-hidden': 'true' }, p.shortcut) : null);
  }

  /* Field: Beschriftung, Eingabe, Einheit, Meldung */
  var fieldSeq = 0;
  function Field(p) {
    var idRef = React.useRef(null);
    if (idRef.current === null) { fieldSeq += 1; idRef.current = p.id || 'tw-field-' + fieldSeq; }
    var id = idRef.current;
    var state = p.state || 'none';
    var msgId = p.message ? id + '-msg' : undefined;
    var rest = omit(p, ['label', 'required', 'unit', 'state', 'message', 'align', 'className', 'id', 'style']);
    return h('div', { className: cx('tw-field', state !== 'none' && 'tw-field-' + state, p.readOnly && 'tw-field-readonly', p.className), style: p.style },
      h('label', { className: 'tw-label', htmlFor: id }, p.label, p.required ? h('span', { className: 'tw-req', 'aria-hidden': 'true' }, '*') : null),
      h('div', { className: 'tw-control' },
        h('input', Object.assign({}, rest, {
          id: id, className: cx('tw-input', p.align === 'end' && 'tw-input-end'),
          'aria-required': p.required ? 'true' : undefined,
          'aria-invalid': state === 'error' ? 'true' : undefined,
          'aria-describedby': msgId
        })),
        p.unit ? h('span', { className: 'tw-unit' }, p.unit) : null
      ),
      p.message ? h('span', { className: 'tw-msg', id: msgId }, p.message) : null
    );
  }

  /* StatusBadge: Objektstatus, immer mit Text */
  function StatusBadge(p) {
    var t = tone(p.tone);
    return h('span', { className: cx('tw-badge', 'tw-badge-' + t, p.inverted && 'tw-badge-inv') },
      p.inverted ? null : h('span', { className: 'tw-badge-dot', 'aria-hidden': 'true' }),
      p.children);
  }

  /* MessageStrip: Meldung in einer Seite */
  var STRIP_ICON = { information: 'i', positive: '\u2713', warning: '!', negative: '\u00d7' };
  function MessageStrip(p) {
    var t = p.tone && p.tone !== 'neutral' ? p.tone : 'information';
    var vis = React.useState(true);
    if (!vis[0]) return null;
    return h('div', { className: 'tw-strip tw-strip-' + t, role: t === 'negative' ? 'alert' : 'status' },
      h('span', { className: 'tw-strip-icon', 'aria-hidden': 'true' }, STRIP_ICON[t]),
      h('div', { className: 'tw-strip-body' },
        p.title ? h('span', { className: 'tw-strip-title' }, p.title) : null,
        p.children),
      p.closable ? h('button', { type: 'button', className: 'tw-strip-close', 'aria-label': 'Meldung schließen', onClick: function () { vis[1](false); if (p.onClose) p.onClose(); } }, '\u00d7') : null
    );
  }

  /* Tabs: Reiter einer Objektseite */
  function Tabs(p) {
    var items = p.items || [];
    var st = React.useState(p.defaultSelected || (items[0] && items[0].id));
    var sel = p.selected !== undefined ? p.selected : st[0];
    function pick(id) { st[1](id); if (p.onSelect) p.onSelect(id); }
    function onKey(e, i) {
      var n = items.length; if (!n) return;
      var j = e.key === 'ArrowRight' ? (i + 1) % n : e.key === 'ArrowLeft' ? (i - 1 + n) % n : -1;
      if (j < 0) return;
      e.preventDefault(); pick(items[j].id);
      var el = e.currentTarget.parentNode.children[j]; if (el) el.focus();
    }
    return h('div', { className: 'tw-tabs', role: 'tablist', 'aria-label': p.label },
      items.map(function (it, i) {
        var on = it.id === sel;
        return h('button', { key: it.id, type: 'button', role: 'tab', className: 'tw-tab', 'aria-selected': on ? 'true' : 'false', tabIndex: on ? 0 : -1, onClick: function () { pick(it.id); }, onKeyDown: function (e) { onKey(e, i); } },
          it.label, it.count !== undefined ? h('span', { className: 'tw-tab-count' }, it.count) : null);
      }));
  }

  /* ObjectHeader: Kopf einer Objektseite mit Kennzahlen */
  function ObjectHeader(p) {
    return h('section', { className: 'tw-objhead', 'aria-label': p.title },
      h('div', { className: 'tw-objhead-main' },
        h('div', { className: 'tw-objhead-titlerow' },
          h('h1', { className: 'tw-objhead-title' }, p.title),
          p.objectId ? h('span', { className: 'tw-objhead-id' }, p.objectId) : null,
          p.status ? h(StatusBadge, { tone: p.status.tone }, p.status.label) : null),
        p.subtitle ? h('p', { className: 'tw-objhead-sub' }, p.subtitle) : null),
      p.figures && p.figures.length ? h('div', { className: 'tw-objhead-figures' },
        p.figures.map(function (f, i) {
          return h('div', { key: i, className: cx('tw-figure', f.emphasis && 'tw-figure-emph') },
            h('div', { className: 'tw-figure-label' }, f.label),
            h('div', { className: 'tw-figure-value' }, typeof f.value === 'number' ? formatNumber(f.value, f.digits) : f.value,
              f.unit ? h('span', { className: 'tw-figure-unit' }, f.unit) : null));
        })) : null,
      p.actions ? h('div', { className: 'tw-objhead-actions' }, p.actions) : null
    );
  }

  /* DataTable: dichte Liste im ALV-Stil */
  function cell(col, row) {
    var v = row[col.key];
    if (col.render) return col.render(v, row);
    if (typeof v === 'number') return col.currency ? formatCurrency(v, col.currency) : formatNumber(v, col.digits);
    return v;
  }
  function DataTable(p) {
    var cols = p.columns || [], rows = p.rows || [];
    var st = React.useState(p.defaultSelected !== undefined ? p.defaultSelected : -1);
    var sel = p.selected !== undefined ? p.selected : st[0];
    function pick(i) { st[1](i); if (p.onSelect) p.onSelect(i, rows[i]); }
    return h('div', { className: 'tw-table-wrap' },
      h('table', { className: cx('tw-table', p.zebra && 'tw-table-zebra'), 'aria-label': p.label },
        h('thead', null, h('tr', null, cols.map(function (c) {
          return h('th', { key: c.key, scope: 'col', className: c.align === 'end' ? 'tw-end' : undefined, style: c.width ? { width: c.width } : undefined }, c.label);
        }))),
        h('tbody', null, rows.map(function (r, i) {
          return h('tr', { key: r.id !== undefined ? r.id : i, tabIndex: 0, 'aria-selected': i === sel ? 'true' : 'false', onClick: function () { pick(i); }, onKeyDown: function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); pick(i); } } },
            cols.map(function (c) { return h('td', { key: c.key, className: c.align === 'end' ? 'tw-end' : undefined }, cell(c, r)); }));
        })),
        p.sumRow ? h('tfoot', null, h('tr', null, cols.map(function (c) {
          return h('td', { key: c.key, className: c.align === 'end' ? 'tw-end' : undefined }, cell(c, p.sumRow));
        }))) : null));
  }

  /* CalcSchema: Kalkulationsschema mit Rechenweg */
  function CalcSchema(p) {
    var rows = p.rows || [], cur = p.currency || '\u20ac';
    return h('table', { className: 'tw-calc', 'aria-label': p.label || 'Kalkulationsschema' },
      h('thead', null, h('tr', null,
        h('th', { scope: 'col' }, 'Zeile'),
        h('th', { scope: 'col' }, 'Position'),
        h('th', { scope: 'col', className: 'tw-end' }, 'Basis'),
        h('th', { scope: 'col', className: 'tw-end' }, 'Satz'),
        h('th', { scope: 'col', className: 'tw-end' }, 'Betrag je Stück'))),
      h('tbody', null, rows.map(function (r, i) {
        var kind = r.kind || 'line';
        return h('tr', { key: i, className: kind !== 'line' ? 'tw-calc-' + kind : undefined },
          h('td', { className: 'tw-calc-key' }, r.key || ''),
          h('td', null, r.label, r.note ? h('span', { className: 'tw-calc-note' }, r.note) : null),
          h('td', { className: 'tw-end tw-calc-base' }, typeof r.base === 'number' ? formatCurrency(r.base, cur) : (r.base || '')),
          h('td', { className: 'tw-end tw-calc-rate' }, typeof r.rate === 'number' ? formatNumber(r.rate, 1) + '\u00a0%' : (r.rate || '')),
          h('td', { className: 'tw-end' }, formatCurrency(r.value, cur)));
      })));
  }

  /* Tile: Kachel im Launchpad */
  function Tile(p) {
    return h('button', { type: 'button', className: 'tw-tile', onClick: p.onClick },
      h('span', { className: 'tw-tile-title' }, p.title),
      p.subtitle ? h('span', { className: 'tw-tile-sub' }, p.subtitle) : null,
      p.value !== undefined ? h('span', { className: 'tw-tile-value' }, typeof p.value === 'number' ? formatNumber(p.value, p.digits || 0) : p.value,
        p.unit ? h('span', { className: 'tw-tile-unit' }, p.unit) : null) : h('span', { style: { marginTop: 'auto' } }),
      h('span', { className: 'tw-tile-foot' },
        h('span', null, p.footer || ''),
        p.tcode ? h('span', { className: 'tw-tile-tcode' }, p.tcode) : null));
  }

  /* TouchAction: großer Statusknopf am Werker-Terminal */
  function TouchAction(p) {
    var rest = omit(p, ['tone', 'pressed', 'children', 'className']);
    return h('button', Object.assign({ type: 'button' }, rest, {
      className: cx('tw-touch', 'tw-touch-' + tone(p.tone), p.className),
      'aria-pressed': p.pressed ? 'true' : 'false'
    }), h('span', { className: 'tw-touch-mark', 'aria-hidden': 'true' }), p.children);
  }

  var api = {
    ShellBar: ShellBar, Button: Button, Field: Field, StatusBadge: StatusBadge, MessageStrip: MessageStrip,
    Tabs: Tabs, ObjectHeader: ObjectHeader, DataTable: DataTable, CalcSchema: CalcSchema, Tile: Tile,
    TouchAction: TouchAction, formatNumber: formatNumber, formatCurrency: formatCurrency
  };
  window.TwErp = window.TwErp || {};
  Object.assign(window.TwErp, api);
})();
