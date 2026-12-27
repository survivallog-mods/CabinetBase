/* CabinetBase 轻量页面脚本（零容器壳、零官方 DOM 搬移）：
 * 1. Trade / DroneHub 官方界面直接挂载运行时标签筛选下拉（与场景配置取交集）；
 * 2. DroneHub 页签渲染桥（消费 __CABBASE_TABS__ 直写 State.bagTabs + renderBagTabs）；
 * 3. Trade / DroneHub 零命中空页签栏守卫（保留背包页签，不藏栏）；
 * 4. 全场景官方页签栏活动项自动滚入视口 + Compressor 背包页签钉首位；
 * 5. 主菜单冲突/扩容提醒横幅（可关闭）。
 */
(function () {
  if (window.__CABBASE__) return;

  var META = { active: true, filterOn: true, filters: { Trade: '0', DroneHub: '0' }, lib: [], notice: null };
  var DISMISSED_NOTICE = null;
  var DRONE_TABS_REV = -1;

  var TAB_BAR_SEL = '#bagTabs,.bag-tabs,.left-tabs,.cabinet-tabs';
  var ACTIVE_TAB_SEL = '.bag-tab.active,.left-tab.active,.cabinet-tab.active';
  var TAB_SCENES = {
    Cooking: 1, Husbandry: 1, RatCage: 1, BrewPanel: 1, DyePanel: 1,
    Compressor: 1, Shredder: 1, GreenhouseBuild: 1, HusbandryUpgrade: 1,
    ToolTable: 1, Trade: 1, DroneHub: 1
  };

  function post(body) {
    try {
      if (window.vuplex && window.vuplex.postMessage)
        window.vuplex.postMessage('__CABBASE__:' + body);
    } catch (e) { }
  }

  function esc(s) {
    return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }

  function ensureStyle(doc) {
    if (!doc || !window.__CABBASE_CSS__ || doc.getElementById('cb_base_style')) return;
    var st = doc.createElement('style');
    st.id = 'cb_base_style';
    st.textContent = window.__CABBASE_CSS__;
    (doc.head || doc.documentElement).appendChild(st);
  }

  function sceneFilterOn(scene) {
    if (!META.active) return false;
    if (META.filterScenes && Object.prototype.hasOwnProperty.call(META.filterScenes, scene))
      return !!META.filterScenes[scene];
    return !!META.filterOn;
  }

  function selOf(scene) {
    var v = META.filters && META.filters[scene];
    return (v == null || v === '') ? '0' : String(v);
  }

  function pickFilter(scene, sel) {
    sel = String(sel || '0');
    if (!META.filters) META.filters = {};
    META.filters[scene] = sel;
    post('cmd:' + JSON.stringify({ op: 'setFilter', key: scene.toLowerCase(), sel: sel }));
    syncAll();
  }

  var FLT_CTX = {
    isOn: sceneFilterOn,
    selOf: selOf,
    getLib: function () { return META.lib || []; },
    pick: pickFilter
  };

  /* ---- 1. 活动页签自动滚入视口（官方页签栏原件直挂） ---- */
  function scrollActiveTabIntoView(bar) {
    try {
      if (!bar || !bar.isConnected) return;
      var act = bar.querySelector(ACTIVE_TAB_SEL);
      if (!act) return;
      var n = act.parentElement;
      while (n && n !== bar.parentElement) {
        if (n.scrollWidth > n.clientWidth + 1) {
          var cr = n.getBoundingClientRect(), tr = act.getBoundingClientRect();
          if (tr.left < cr.left + 1) n.scrollLeft -= (cr.left - tr.left) + 4;
          else if (tr.right > cr.right - 1) n.scrollLeft += (tr.right - cr.right) + 4;
        }
        if (n.scrollHeight > n.clientHeight + 1) {
          var cv = n.getBoundingClientRect(), tv = act.getBoundingClientRect();
          if (tv.top < cv.top + 1) n.scrollTop -= (cv.top - tv.top) + 4;
          else if (tv.bottom > cv.bottom - 1) n.scrollTop += (tv.bottom - cv.bottom) + 4;
        }
        n = n.parentElement;
      }
    } catch (e) { }
  }

  function armScrollFollow(doc) {
    try {
      var bar = doc.querySelector(TAB_BAR_SEL);
      if (!bar || bar.__cbScrollArmed) return;
      bar.__cbScrollArmed = true;
      var V = doc.defaultView || window;
      var raf = 0;
      var mo = new V.MutationObserver(function () {
        if (raf) return;
        raf = V.requestAnimationFrame(function () {
          raf = 0;
          scrollActiveTabIntoView(bar);
        });
      });
      mo.observe(bar, { childList: true, subtree: true, attributes: true, attributeFilter: ['class'] });
      scrollActiveTabIntoView(bar);
    } catch (e) { }
  }

  /* ---- 2. Compressor 背包页签钉首位 ---- */
  function cpPinBagTab(doc) {
    var lt = doc.querySelector('.left-tabs'), box = doc.getElementById('tabs');
    if (!lt || !box || !box.children.length) return;
    if (lt === box || !box.classList.contains('left-tabs-scroll')) return;
    var win = doc.defaultView;
    var bagTitle = win && win.i18nText ? String(win.i18nText.bagTitle || '') : '';
    var first = box.children[0];
    var firstIsBag = bagTitle ? (first.textContent === bagTitle) : true;
    var pinned = null;
    for (var q = 0; q < lt.children.length; q++) {
      var c0 = lt.children[q];
      if (c0 !== box && c0.classList && c0.classList.contains('left-tab')) { pinned = c0; break; }
    }
    if (pinned && !firstIsBag) return;
    if (!firstIsBag) return;
    if (pinned) { try { lt.removeChild(pinned); } catch (e) { } }
    var w = first.offsetWidth;
    first.style.flexShrink = '0';
    lt.insertBefore(first, lt.firstChild);
    if (box.scrollLeft > 0) { try { box.scrollLeft = Math.max(0, box.scrollLeft - w); } catch (e) { } }
  }

  function ensureCpPin(doc) {
    var win = doc && doc.defaultView;
    if (!win) return;
    if (win.__cbCpPin) { try { cpPinBagTab(doc); } catch (e) { } return; }
    if (typeof win.renderTabs !== 'function' || typeof win.updateTabScrollButtons !== 'function') return;
    win.__cbCpPin = true;
    var orig = win.renderTabs;
    win.renderTabs = function () {
      var r = orig.apply(this, arguments);
      try { cpPinBagTab(doc); } catch (e) { }
      try { win.updateTabScrollButtons(); } catch (e) { }
      return r;
    };
    cpPinBagTab(doc);
  }

  /* ---- 3. DroneHub 页签渲染桥 + 零命中空栏守卫 ---- */
  function dhStripGuardApply(doc) {
    try {
      var bar = doc.getElementById('bagTabs'), pin = doc.getElementById('bagTabPinned'), title = doc.getElementById('bagTitleBar');
      if (!bar || !pin) return;
      if (bar.style.display !== 'none') return;
      if (!sceneFilterOn('DroneHub') || selOf('DroneHub') === '0') return;
      var w = doc.defaultView, S = w && w.State;
      if (!S || !w.createTabEl || !S.bagTabs || !S.bagTabs.length) return;
      if (!pin.firstChild) {
        var t0 = S.bagTabs[0];
        pin.appendChild(w.createTabEl(t0, t0.ownerId === S.bagOwnerId));
      }
      bar.style.display = 'flex';
      if (title) title.style.display = 'none';
    } catch (e) { }
  }

  function dhStripGuardAttach(doc) {
    try {
      if (!doc || doc.__cbDhGuard) return;
      var bar = doc.getElementById('bagTabs');
      if (!bar) return;
      doc.__cbDhGuard = true;
      var V = doc.defaultView || window;
      var mo = new V.MutationObserver(function () { dhStripGuardApply(doc); });
      mo.observe(bar, { attributes: true, attributeFilter: ['style'] });
      mo.observe(doc.getElementById('bagTabPinned') || bar, { childList: true });
      dhStripGuardApply(doc);
    } catch (e) { }
  }

  function tickDroneTabs(doc) {
    try {
      var pay = window.__CABBASE_TABS__;
      if (!pay || typeof pay.rev !== 'number' || pay.rev === DRONE_TABS_REV || !Array.isArray(pay.tabs)) return;
      var w = doc && doc.defaultView;
      if (!w || !w.State || typeof w.renderBagTabs !== 'function') return;
      var t = pay.tabs, out = [];
      for (var i = 0; i < t.length; i++)
        if (t[i] && t[i].o != null) out.push({ ownerId: t[i].o, name: t[i].n || '', locked: !!t[i].l });
      w.State.bagTabs = out;
      DRONE_TABS_REV = pay.rev;
      w.renderBagTabs();
      if (w.syncBagTitle) w.syncBagTitle();
      dhStripGuardApply(doc);
    } catch (e) { }
  }

  /* ---- 4. Trade 零命中空页签栏守卫（直接插在官方 .col-head 之前） ---- */
  function syncTradeEmptyTabs(doc) {
    try {
      var col = doc.querySelector('.cols .col');
      if (!col) return;
      var ph = col.querySelector('.bag-tabs[data-cb-ph]');
      var real = null;
      var bars = col.querySelectorAll('.bag-tabs');
      for (var i = 0; i < bars.length; i++) if (!bars[i].getAttribute('data-cb-ph')) { real = bars[i]; break; }
      var need = sceneFilterOn('Trade') && selOf('Trade') !== '0' && !real;
      if (!need) {
        if (ph && ph.parentNode) ph.parentNode.removeChild(ph);
        return;
      }
      if (ph) return;
      var head = col.querySelector('.col-head');
      if (!head) return;
      var name = '\u80cc\u5305';
      try {
        var titleEl = head.querySelector('.col-title');
        if (titleEl && titleEl.textContent) name = titleEl.textContent.trim() || name;
      } catch (e) { }
      ph = doc.createElement('div');
      ph.className = 'bag-tabs';
      ph.setAttribute('data-cb-ph', '1');
      ph.innerHTML = '<div class="bag-tab-pinned"><button type="button" class="bag-tab active" style="cursor:default">'
        + esc(name) + '</button></div>';
      col.insertBefore(ph, head);
    } catch (e) { }
  }

  /* ---- 5. Trade / DroneHub 筛选下拉（委托 cabinetbase.filter.js） ---- */
  function syncFilterButton(doc, scene) {
    if (window.__CABBASE_FLT__) window.__CABBASE_FLT__.sync(doc, scene, FLT_CTX);
  }

  /* ---- 6. 主菜单冲突/扩容提醒横幅 ---- */
  function syncMainMenuNotice(doc) {
    try {
      var cur = doc.getElementById('cb_notice');
      var n = META.notice;
      if (!n || DISMISSED_NOTICE === n.id) {
        if (cur && cur.parentNode) cur.parentNode.removeChild(cur);
        return;
      }
      if (cur && cur.getAttribute('data-nid') === n.id) return;
      if (cur && cur.parentNode) cur.parentNode.removeChild(cur);
      ensureStyle(doc);
      var box = doc.createElement('div');
      box.id = 'cb_notice';
      box.className = n.level === 'red' ? 'cb-n-red' : '';
      box.setAttribute('data-nid', n.id);
      box.setAttribute('data-interactive', '');
      box.innerHTML = '<span class="cb-n-ic"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="m21.73 18-8-14a2 2 0 0 0-3.48 0l-8 14A2 2 0 0 0 4 21h16a2 2 0 0 0 1.73-3"/><path d="M12 9v4"/><path d="M12 17h.01"/></svg></span>'
        + '<div class="cb-n-bd"><div class="cb-n-tt">' + esc(n.title) + '</div><div class="cb-n-tx">' + esc(n.body) + '</div></div>'
        + '<button type="button" class="cb-n-x" data-interactive aria-label="\u5173\u95ed" title="\u5173\u95ed">\u00d7</button>';
      var x = box.querySelector('.cb-n-x');
      if (x) x.addEventListener('click', function (e) {
        e.stopPropagation();
        DISMISSED_NOTICE = n.id;
        if (box.parentNode) box.parentNode.removeChild(box);
      });
      if (doc.body) doc.body.appendChild(box);
    } catch (e) { }
  }

  /* ---- 主循环 ---- */
  function frameSceneOf(f) {
    var id = f.id || '';
    if (TAB_SCENES[id] || id === 'MainUI') return id;
    try {
      var p = f.contentDocument && f.contentDocument.location ? f.contentDocument.location.pathname : '';
      if (p.indexOf('/MainUI/') >= 0) return 'MainUI';
      if (p.indexOf('/TradeUI/') >= 0) return 'Trade';
      if (p.indexOf('/DroneHub/') >= 0) return 'DroneHub';
      if (p.indexOf('/Compressor/') >= 0) return 'Compressor';
    } catch (e) { }
    return null;
  }

  function syncAll() {
    var fs = document.querySelectorAll('#iframe-container iframe');
    for (var i = 0; i < fs.length; i++) {
      var f = fs[i], d = null;
      try { d = f.contentDocument; } catch (e) { }
      if (!d || !d.body) continue;
      var sc = frameSceneOf(f);
      if (!sc) continue;
      if (sc === 'MainUI') { syncMainMenuNotice(d); continue; }
      ensureStyle(d);
      if (META.active) {
        armScrollFollow(d);
        if (sc === 'Compressor') ensureCpPin(d);
        if (sc === 'DroneHub') {
          dhStripGuardAttach(d);
          tickDroneTabs(d);
          dhStripGuardApply(d);
          syncFilterButton(d, 'DroneHub');
        }
        if (sc === 'Trade') {
          syncTradeEmptyTabs(d);
          syncFilterButton(d, 'Trade');
        }
      } else {
        if (sc === 'Trade' || sc === 'DroneHub') syncFilterButton(d, sc);
      }
    }
  }

  window.__CABBASE__ = {
    setMeta: function (m) {
      if (m && typeof m === 'object') META = m;
      syncAll();
    },
    sync: syncAll
  };

  if (document.body && typeof MutationObserver !== 'undefined') {
    var obs = new MutationObserver(function () { syncAll(); });
    obs.observe(document.body, { childList: true, subtree: true });
  }
  setInterval(syncAll, 500);
  syncAll();
  post('ready');
})();
