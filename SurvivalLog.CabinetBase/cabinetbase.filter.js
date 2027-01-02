/* CabinetBase 运行时标签筛选控件（Trade / DroneHub 页脚挂载 + body fixed 弹层防遮挡） */
(function () {
  if (window.__CABBASE_FLT__) return;

  var FS_SVGS = {
    all: '<svg viewBox="0 0 24 24"><path d="M3 5h18v2H3zm0 6h18v2H3zm0 6h18v2H3z"/></svg>',
    food: '<svg viewBox="0 0 24 24"><path d="M2.6 10.6h18.8a9.4 9.4 0 0 1-18.8 0z"/><rect x="1.4" y="19.8" width="21.2" height="2.3" rx="1.15"/><rect x="7.6" y="2.2" width="1.9" height="5.6" rx=".95" opacity=".6"/><rect x="14.5" y="2.2" width="1.9" height="5.6" rx=".95" opacity=".6"/></svg>',
    material: '<svg viewBox="0 0 24 24"><rect x="1.6" y="13.6" width="9.6" height="7.4" rx="1.2"/><rect x="12.8" y="13.6" width="9.6" height="7.4" rx="1.2"/><rect x="7.2" y="5" width="9.6" height="7.4" rx="1.2" opacity=".78"/></svg>',
    med: '<svg viewBox="0 0 24 24"><rect x="3.5" y="5.5" width="17" height="13" rx="2.6"/><rect x="11" y="8.4" width="2" height="7.2" fill="#fff"/><rect x="8.4" y="11" width="7.2" height="2" fill="#fff"/></svg>',
    daily: '<svg viewBox="0 0 24 24"><path d="M9.6 1.8h4.8v3.4l2.6 3.4a4 4 0 0 1 .8 2.4v9a2 2 0 0 1-2 2H8.2a2 2 0 0 1-2-2v-9a4 4 0 0 1 .8-2.4l2.6-3.4z"/><rect x="7.4" y="13" width="9.2" height="1.8" fill="#fff" opacity=".45"/></svg>',
    fuel: '<svg viewBox="0 0 24 24"><rect x="6" y="8" width="12" height="13" rx="2"/><rect x="9.5" y="5.5" width="5" height="3"/><path d="M12 1.5c2.4 2 3.4 3.4 3.4 4.7A3.4 3.4 0 0 1 12 9.6 3.4 3.4 0 0 1 8.6 6.2c0-1.3 1-2.7 3.4-4.7z" opacity=".55"/></svg>',
    book: '<svg viewBox="0 0 24 24"><path d="M4 3.5h7.2v17H4z"/><path d="M12.8 3.5H20v17h-7.2z" opacity=".72"/><rect x="11.2" y="3.5" width="1.6" height="17" opacity=".4"/></svg>',
    fertilizer: '<svg viewBox="0 0 24 24"><path d="M2.4 21.5a9.6 6 0 0 1 19.2 0z"/><rect x="11.1" y="11.8" width="1.8" height="7.2"/><path d="M11.1 13.2c-2.4 0-4.2-1.7-4.6-4.3 2.9-.3 4.6 1.3 4.6 4.3z"/><path d="M12.9 13.2c2.4 0 4.2-1.7 4.6-4.3-2.9-.3-4.6 1.3-4.6 4.3z" opacity=".72"/></svg>',
    seed: '<svg viewBox="0 0 24 24"><rect x="11" y="9.5" width="2" height="11.5"/><path d="M11 11C8 11 5.5 9 5 5.6c3.6-.4 6 1.6 6 5.4z"/><path d="M13 11c3 0 5.5-2 6-5.4-3.6-.4-6 1.6-6 5.4z" opacity=".72"/></svg>',
    repair: '<svg viewBox="0 0 24 24"><path d="M15.6 2.4a5.2 5.2 0 0 0-4.9 6.9L2.9 17.1 2.7 19.6l1.7 1.7 2.5-.2 7.8-7.8a5.2 5.2 0 0 0 6.9-4.9l-.1-1-3 3-2.6-.6-.6-2.6 3-3z"/></svg>',
    defense: '<svg viewBox="0 0 24 24"><path d="M12 2.2 20 5v7.2c0 4.6-3.2 8.2-8 9.6-4.8-1.4-8-5-8-9.6V5z"/><path d="M12 6.5v11" stroke="#fff" stroke-width="1.6" opacity=".5"/></svg>',
    tool: '<svg viewBox="0 0 24 24"><rect x="3.5" y="3" width="17" height="5.4" rx="1.4"/><rect x="9.6" y="8.4" width="4.8" height="12.6" rx="1"/></svg>',
    misc: '<svg viewBox="0 0 24 24"><circle cx="7" cy="7" r="3.2"/><rect x="13.4" y="3.8" width="6.6" height="6.6" rx="1.4"/><rect x="4" y="13.6" width="6.6" height="6.6" rx="1.4" opacity=".72"/><circle cx="17" cy="17" r="3.2" opacity=".72"/></svg>'
  };

  var FS_CATS = [
    { sel: '0', label: '\u5168\u90e8', icon: 'all', color: '' },
    { sel: 'food', label: '\u98df\u7269', icon: 'food', color: '#E8A33D' },
    { tagKey: 'material', fallbackId: '1012', label: '\u6750\u6599', color: '#A8825C' },
    { tagKey: 'med', fallbackId: '1009', label: '\u836f\u54c1', color: '#D9544F' },
    { tagKey: 'daily', fallbackId: '1010', label: '\u65e5\u7528\u54c1', color: '#66A6C9' },
    { tagKey: 'fuel', fallbackId: '1013', label: '\u71c3\u6599', color: '#E2703A' },
    { tagKey: 'book', fallbackId: '1015', label: '\u4e66\u520a', color: '#8E7CC3' },
    { tagKey: 'fertilizer', fallbackId: '1019', label: '\u80a5\u6599', color: '#8A6D3B' },
    { tagKey: 'seed', fallbackId: '1007', label: '\u79cd\u5b50', color: '#7CB342' },
    { tagKey: 'repair', fallbackId: '1033', label: '\u9632\u5fa1\u8017\u6750', color: '#B07A55' },
    { tagKey: 'defense', fallbackId: '1014', label: '\u6218\u6597\u7528\u54c1', color: '#6D8FB0' },
    { tagKey: 'tool', fallbackId: '1011', label: '\u5de5\u5177', color: '#9E9E9E' },
    { tagKey: 'misc', fallbackId: '1018', label: '\u6742\u9879', color: '#7E7E7E' },
    { sel: 'other', label: '\u5176\u4ed6', icon: 'misc', color: '#7E7E7E' }
  ];

  function esc(s) {
    return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }

  function libByIcon(lib, key) {
    if (!lib) return null;
    for (var i = 0; i < lib.length; i++) if (lib[i] && lib[i].ic === key) return lib[i];
    return null;
  }

  function buildOptions(lib) {
    var opts = [];
    for (var i = 0; i < FS_CATS.length; i++) {
      var c = FS_CATS[i], k = c.sel, lb = null;
      if (c.tagKey) {
        lb = libByIcon(lib, c.tagKey);
        k = lb ? String(lb.id) : c.fallbackId;
        if (!k) continue;
      }
      opts.push({
        k: k,
        label: c.label,
        svg: FS_SVGS[c.tagKey || c.icon] || FS_SVGS.all,
        color: (lb && lb.c) || c.color || ''
      });
    }
    return opts;
  }

  function parseZoom(raw) {
    if (!raw) return 1;
    var s = String(raw).trim();
    var v = parseFloat(s);
    if (!v || v <= 0) return 1;
    return s.charAt(s.length - 1) === '%' ? v / 100 : v;
  }

  function bodyZoom(doc) {
    try {
      var win = doc.defaultView || window;
      if (win && win.viewportFit && typeof win.viewportFit.getZoom === 'function')
        return win.viewportFit.getZoom() || 1;
      return doc.body && doc.body.style ? parseZoom(doc.body.style.zoom) : 1;
    } catch (e) { return 1; }
  }

  function ancestorZoom(doc, el) {
    var z = 1;
    try {
      for (var n = el; n && n !== doc.body && n !== doc.documentElement; n = n.parentElement) {
        if (n.style && n.style.zoom) z *= parseZoom(n.style.zoom);
      }
    } catch (e) { }
    return z;
  }

  function placePop(doc, btn, pop) {
    try {
      var win = doc.defaultView || window;
      var bz = bodyZoom(doc);
      var az = ancestorZoom(doc, btn);
      pop.style.zoom = Math.abs(az - 1) > 1e-4 ? String(az) : '';
      var z = bz * az;
      var de = doc.documentElement;
      var vw = (de && de.clientWidth) || win.innerWidth || 1280;
      var vh = (de && de.clientHeight) || win.innerHeight || 720;
      var r = btn.getBoundingClientRect ? btn.getBoundingClientRect() : { left: 16, top: 400, right: 120, bottom: 426 };
      var below = vh - r.bottom - 10;
      var above = r.top - 10;
      var up = below < 220 * z && above > below;
      var maxH = Math.max(120, Math.min(340, Math.floor((up ? above : below) / z)));
      pop.style.maxHeight = maxH + 'px';
      if (up) {
        pop.style.top = 'auto';
        pop.style.bottom = Math.max(8, Math.round((vh - r.top) / z + 6)) + 'px';
      } else {
        pop.style.bottom = 'auto';
        pop.style.top = Math.max(8, Math.round(r.bottom / z + 6)) + 'px';
      }
      var popW = (pop.offsetWidth || 156) * z;
      var left = Math.max(8, Math.min(Math.round(r.left), Math.max(8, vw - popW - 8)));
      pop.style.left = Math.round(left / z) + 'px';
      pop.style.right = 'auto';
    } catch (e) { }
  }

  function closePop(doc) {
    var pop = doc.getElementById('cbFilterPop');
    var wrap = doc.getElementById('cbFilterWrap');
    var btn = wrap && wrap.querySelector('.cb-flt-btn');
    if (pop) pop.hidden = true;
    if (btn) btn.setAttribute('aria-expanded', 'false');
  }

  function renderWidget(doc, wrap, pop, scene, ctx) {
    var sel = ctx.selOf(scene);
    var opts = buildOptions(ctx.getLib());
    var cur = opts[0] || { k: '0', label: '\u5168\u90e8', svg: FS_SVGS.all, color: '' };
    for (var i = 0; i < opts.length; i++) if (opts[i].k === sel) { cur = opts[i]; break; }

    var btn = wrap.querySelector('.cb-flt-btn');
    var isOn = sel !== '0';
    btn.className = 'cb-flt-btn' + (isOn ? ' cb-on' : '');
    btn.title = '\u7b5b\u9009\u67dc\u5b50\uff1a' + cur.label;
    btn.innerHTML = '<span class="cb-flt-ico" style="color:' + (cur.color || 'currentColor') + '">' + cur.svg + '</span>'
      + '<span>' + esc(isOn ? cur.label : '\u7b5b\u9009') + '</span>'
      + '<span class="cb-flt-caret">\u25be</span>';

    if (pop && !pop.hidden) {
      var h = '';
      for (var j = 0; j < opts.length; j++) {
        var o = opts[j], act = o.k === sel;
        h += '<button type="button" class="cb-flt-item' + (act ? ' cb-act' : '') + '" data-interactive data-sel="' + esc(o.k) + '">'
          + '<span class="cb-flt-ico" style="color:' + (o.color || 'currentColor') + '">' + o.svg + '</span>'
          + '<span>' + esc(o.label) + '</span>'
          + (act ? '<span class="cb-flt-chk">\u2713</span>' : '')
          + '</button>';
      }
      pop.innerHTML = h;
      placePop(doc, btn, pop);
    }
  }

  function sync(doc, scene, ctx) {
    try {
      var existing = doc.getElementById('cbFilterWrap');
      var existingPop = doc.getElementById('cbFilterPop');
      var paneMine = scene === 'DroneHub' ? doc.getElementById('paneMine') : null;
      if (!ctx.isOn(scene)) {
        if (existing && existing.parentNode) existing.parentNode.removeChild(existing);
        if (existingPop && existingPop.parentNode) existingPop.parentNode.removeChild(existingPop);
        if (paneMine && paneMine.classList) paneMine.classList.remove('cb-has-flt');
        return;
      }

      var host = null, before = null, useFloat = false;
      if (scene === 'Trade') {
        var leftCol = doc.querySelector('.cols > .col:not(.mid):not(.right)');
        if (leftCol) {
          host = leftCol.querySelector('.bag-toolbar');
          if (host) {
            before = host.firstChild;
          } else {
            host = leftCol.querySelector('.col-head');
            if (!host) { host = leftCol; useFloat = true; }
          }
        }
      } else if (scene === 'DroneHub') {
        if (paneMine) {
          if (paneMine.classList) paneMine.classList.add('cb-has-flt');
          host = paneMine;
        }
      }
      if (!host) {
        if (existing && existing.parentNode) existing.parentNode.removeChild(existing);
        if (existingPop && existingPop.parentNode) existingPop.parentNode.removeChild(existingPop);
        return;
      }

      var wrap = existing;
      var pop = existingPop;
      if (!pop && doc.body) {
        pop = doc.createElement('div');
        pop.id = 'cbFilterPop';
        pop.className = 'cb-flt-pop';
        pop.setAttribute('data-interactive', '');
        pop.hidden = true;
        doc.body.appendChild(pop);
        pop.addEventListener('mousedown', function (e) {
          e.stopPropagation();
        });
        pop.addEventListener('click', function (e) {
          var item = e.target && e.target.closest ? e.target.closest('.cb-flt-item') : null;
          if (!item) return;
          e.stopPropagation();
          closePop(doc);
          ctx.pick(scene, item.getAttribute('data-sel'));
        });
      }
      if (!wrap) {
        wrap = doc.createElement('div');
        wrap.id = 'cbFilterWrap';
        wrap.className = 'cb-flt-wrap';
        wrap.innerHTML = '<button type="button" class="cb-flt-btn" data-interactive aria-expanded="false"></button>';

        var btn = wrap.querySelector('.cb-flt-btn');
        btn.addEventListener('click', function (e) {
          e.stopPropagation();
          var p = doc.getElementById('cbFilterPop');
          if (!p) return;
          var open = p.hidden;
          p.hidden = !open;
          btn.setAttribute('aria-expanded', open ? 'true' : 'false');
          renderWidget(doc, wrap, p, scene, ctx);
        });
        if (!doc.__cbFltOutside) {
          doc.__cbFltOutside = true;
          doc.addEventListener('mousedown', function (e) {
            var w0 = doc.getElementById('cbFilterWrap');
            var p0 = doc.getElementById('cbFilterPop');
            if (!p0 || p0.hidden) return;
            if ((w0 && w0.contains(e.target)) || p0.contains(e.target)) return;
            closePop(doc);
            var el = e.target && e.target.closest ? e.target : (e.target && e.target.parentElement);
            if (!el || !el.closest || !el.closest('.trade')) e.stopPropagation();
          });
          doc.addEventListener('click', function (e) {
            var w0 = doc.getElementById('cbFilterWrap');
            var p0 = doc.getElementById('cbFilterPop');
            if ((w0 && w0.contains(e.target)) || (p0 && p0.contains(e.target))) return;
            closePop(doc);
          });
          doc.addEventListener('keydown', function (e) {
            if (e.key !== 'Escape') return;
            var p0 = doc.getElementById('cbFilterPop');
            if (p0 && !p0.hidden) { closePop(doc); e.stopPropagation(); }
          });
        }
      }

      wrap.className = 'cb-flt-wrap' + (useFloat ? ' cb-flt-float' : '');
      if (wrap.parentNode !== host) {
        if (before && before.parentNode === host) host.insertBefore(wrap, before);
        else host.appendChild(wrap);
      }
      renderWidget(doc, wrap, pop, scene, ctx);
    } catch (e) { }
  }

  window.__CABBASE_FLT__ = { sync: sync };
})();
