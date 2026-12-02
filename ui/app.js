// Runner penceresi — "Rota" tasarımı.
// Sunucu: aynı exe içindeki LocalServer (yalnızca 127.0.0.1). Ekran bir kez kurulur, sonra yalnızca değişen yerler güncellenir
// (kurye animasyonu kesilmez, kaydırma ve tıklamalar kaçmaz).
(function () {
  'use strict';
  var $ = function (s, el) { return (el || document).querySelector(s); };
  var main = $('#main');
  var side = $('#side');
  var state = null;
  var fetchedAt = 0;
  var mode = '';
  var tab = 'durum';
  var autoTried = false;
  var pending = false;
  var confirmKey = '';
  var diagText = '';
  var prev = {};

  // ───────── simgeler ─────────
  var HAT = '<path d="M20 35c-4.5 0-7.5-3.2-7.5-7.2 0-3.9 3.1-7 7-7 .9 0 1.7.1 2.5.4C23.6 17 27.4 14 32 14s8.4 3 10 7.2c.8-.3 1.6-.4 2.5-.4 3.9 0 7 3.1 7 7 0 4-3 7.2-7.5 7.2M21 41h22M21 41v6.5c0 1.4 1.1 2.5 2.5 2.5h17c1.4 0 2.5-1.1 2.5-2.5V41" fill="none" stroke="#fff" stroke-width="4.6" stroke-linecap="round" stroke-linejoin="round"/>';
  var LOGO = '<svg viewBox="0 0 64 64">' + HAT + '</svg>';
  var S = function (d) { return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">' + d + '</svg>'; };
  var I = {
    durum: S('<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>'),
    olaylar: S('<path d="M4 6h16M4 12h16M4 18h10"/>'),
    sefim: S('<ellipse cx="12" cy="6" rx="8" ry="3"/><path d="M4 6v12c0 1.7 3.6 3 8 3s8-1.3 8-3V6M4 12c0 1.7 3.6 3 8 3s8-1.3 8-3"/>'),
    ayarlar: S('<path d="M4 7h10M18 7h2M4 17h4M12 17h8"/><circle cx="16" cy="7" r="2.5"/><circle cx="10" cy="17" r="2.5"/>'),
    send: S('<path d="M21 12a9 9 0 1 1-3-6.7L21 8"/><path d="M21 3v5h-5"/>'),
    out: S('<path d="M14 4h6v6M20 4l-9 9M18 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h5"/>'),
    check: S('<path d="M20 6 9 17l-5-5"/>'),
    warn: S('<path d="m21.7 18-8-14a2 2 0 0 0-3.4 0l-8 14A2 2 0 0 0 4 21h16a2 2 0 0 0 1.7-3Z"/><path d="M12 9v4M12 17h.01"/>'),
    file: S('<path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><path d="M14 2v6h6M9 13h6M9 17h4"/>'),
    link: S('<path d="M10 13a5 5 0 0 0 7.5.5l3-3a5 5 0 0 0-7-7l-1.7 1.7"/><path d="M14 11a5 5 0 0 0-7.5-.5l-3 3a5 5 0 0 0 7 7l1.7-1.7"/>'),
    box: S('<path d="M21 8 12 3 3 8v8l9 5 9-5z"/><path d="m3 8 9 5 9-5M12 13v8"/>'),
    grid: S('<rect x="3" y="3" width="7" height="7" rx="1.5"/><rect x="14" y="3" width="7" height="7" rx="1.5"/><rect x="3" y="14" width="7" height="7" rx="1.5"/><rect x="14" y="14" width="7" height="7" rx="1.5"/>'),
    clock: S('<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>'),
    power: S('<path d="M12 3v9M6.3 6.3a8 8 0 1 0 11.4 0"/>'),
    trash: S('<path d="M4 7h16M10 11v6M14 11v6M6 7l1 13h10l1-13M9 7V4h6v3"/>'),
    unplug: S('<path d="m19 5 3-3M2 22l3-3M6.3 20.3a2.4 2.4 0 0 0 3.4 0L12 18l-6-6-2.3 2.3a2.4 2.4 0 0 0 0 3.4ZM7.5 13.5 10 11M10.5 16.5 13 14M12 6l6 6 2.3-2.3a2.4 2.4 0 0 0 0-3.4l-2.6-2.6a2.4 2.4 0 0 0-3.4 0Z"/>'),
    search: S('<circle cx="11" cy="11" r="7"/><path d="m21 21-4.3-4.3"/>'),
    shield: S('<path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/><path d="m9 12 2 2 4-4"/>'),
    load: '<svg class="spin" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round"><path d="M21 12a9 9 0 1 1-6.2-8.6"/></svg>',
  };
  var STAR = '<svg viewBox="-10 -10 20 20"><path d="M0-10 2.3-2.3 10 0 2.3 2.3 0 10-2.3 2.3-10 0-2.3-2.3Z" fill="currentColor"/></svg>';

  function esc(s) {
    return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }
  function nowMs() {
    return state && state.now ? new Date(state.now).getTime() + (Date.now() - fetchedAt) : Date.now();
  }
  function ago(iso) {
    if (!iso) return 'henüz yok';
    var s = Math.max(0, Math.round((nowMs() - new Date(iso).getTime()) / 1000));
    if (s < 10) return 'az önce';
    if (s < 60) return s + ' sn önce';
    if (s < 3600) return Math.round(s / 60) + ' dk önce';
    if (s < 86400) return Math.round(s / 3600) + ' sa önce';
    return new Date(iso).toLocaleString('tr-TR', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });
  }
  function clock(iso) {
    return new Date(iso).toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' });
  }
  function dayLabel(iso) {
    var d = new Date(iso);
    var t = new Date(nowMs());
    var y = new Date(t.getTime() - 86400000);
    if (d.toDateString() === t.toDateString()) return 'Bugün';
    if (d.toDateString() === y.toDateString()) return 'Dün';
    return d.toLocaleDateString('tr-TR', { day: 'numeric', month: 'long', weekday: 'long' });
  }
  function short(t, n) {
    return t.length > n ? t.slice(0, n - 1) + '…' : t;
  }
  function menuUrl() {
    return (state && state.server ? state.server.replace(/\/+$/, '') : '') + '/menu';
  }

  var toastTimer = 0;
  function toast(text, err) {
    var t = $('#toast');
    t.textContent = text;
    t.className = 'toast is-on' + (err ? ' is-err' : '');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(function () { t.className = 'toast' + (err ? ' is-err' : ''); }, 3800);
  }

  function call(method, path, body) {
    return fetch(path, {
      method: method,
      headers: method === 'GET' ? {} : { 'Content-Type': 'application/json', 'X-Cirak': '1' },
      body: body ? JSON.stringify(body) : undefined,
    }).then(function (r) {
      return r.json().catch(function () { return {}; }).then(function (j) {
        if (!r.ok) throw new Error(j.message || 'İşlem tamamlanamadı.');
        return j;
      });
    });
  }

  // ───────── kurye (elle çizim) ─────────
  // Yerel koordinat: (0,0) yere değen nokta, yüz sağa dönük.
  function courierSvg() {
    return '' +
      '<ellipse cx="0" cy="1" rx="30" ry="4.5" fill="#1d3b34" opacity=".14"/>' +
      '<circle class="puff" cx="-34" cy="-12" r="4" fill="#d6cdbb"/><circle class="puff b" cx="-34" cy="-12" r="3" fill="#d6cdbb"/>' +
      '<g class="speed"><path d="M-50 -30h-16M-46 -22h-22M-52 -14h-12" stroke="#e0643a" stroke-width="2.6" stroke-linecap="round" opacity=".75"/></g>' +
      '<g class="bob">' +
      '<g transform="translate(-33 -50)"><rect width="26" height="24" rx="4.5" fill="#e0643a"/><rect y="0" width="26" height="6" rx="3" fill="#c9532d"/>' +
      '<path d="M8.6 17c-1.7 0-2.8-1.2-2.8-2.7s1.2-2.6 2.6-2.6c.3 0 .6 0 .9.1.6-1.4 1.9-2.3 3.5-2.3s2.9.9 3.5 2.3c.3-.1.6-.1.9-.1 1.4 0 2.6 1.2 2.6 2.6S18.7 17 17 17" fill="none" stroke="#fff" stroke-width="1.7" stroke-linecap="round"/>' +
      '<path d="M9.5 19.2h7" stroke="#fff" stroke-width="1.7" stroke-linecap="round"/></g>' +
      '<path d="M-20 -26 l14 0" stroke="#1d3b34" stroke-width="2" stroke-linecap="round"/>' +
      '<path d="M-32 -11 q2 -16 20 -16 h10 l3 9 h-33z" fill="#2f6b5b"/>' +
      '<path d="M-26 -10 h34 l9 -27" fill="none" stroke="#1d3b34" stroke-width="4.2" stroke-linecap="round" stroke-linejoin="round"/>' +
      '<path d="M14 -30 q12 3 13 18" fill="none" stroke="#2f6b5b" stroke-width="7" stroke-linecap="round"/>' +
      '<path d="M16 -38 l7 -3" stroke="#1d3b34" stroke-width="4" stroke-linecap="round"/>' +
      '<circle cx="26" cy="-24" r="2.6" fill="#ffd27a"/>' +
      '<path d="M-9 -32 l11 6 l3 14" fill="none" stroke="#24313f" stroke-width="6.5" stroke-linecap="round" stroke-linejoin="round"/>' +
      '<path d="M3 -11 h8" stroke="#1b1b1b" stroke-width="4.5" stroke-linecap="round"/>' +
      '<path d="M-14 -31 q0 -20 14 -23 q8 -1 9 6 q1 10 -6 17 z" fill="#1d3b34"/>' +
      '<path d="M-12 -40 q8 -2 18 -1" stroke="#e0643a" stroke-width="2.4" fill="none" stroke-linecap="round"/>' +
      '<path d="M1 -48 q9 4 17 9" fill="none" stroke="#1d3b34" stroke-width="5.5" stroke-linecap="round"/>' +
      '<circle cx="18" cy="-39" r="2.8" fill="#f2c49b"/>' +
      '<circle cx="3" cy="-60" r="8.5" fill="#f2c49b"/>' +
      '<path d="M-7 -60 a10.5 10.5 0 0 1 20.5 -3 l1.5 3.5 h-22z" fill="#e0643a"/>' +
      '<path d="M-7 -60 h22" stroke="#c9532d" stroke-width="2" stroke-linecap="round"/>' +
      '<path d="M7 -62.5 h8.5 l-1 4.5 h-7z" fill="#1d3b34" opacity=".9"/>' +
      '<path d="M-1 -70 q4 -3 9 -1" stroke="#fff" stroke-width="1.6" fill="none" stroke-linecap="round" opacity=".6"/>' +
      '</g>' +
      '<g transform="translate(-21 -9.5)"><g class="wheel"><circle r="9.5" fill="#1d3b34"/><circle r="4.2" fill="#fffaf2"/><path d="M0-7.5v15M-7.5 0h15" stroke="#fffaf2" stroke-width="1.4"/></g></g>' +
      '<g transform="translate(23 -9.5)"><g class="wheel"><circle r="9.5" fill="#1d3b34"/><circle r="4.2" fill="#fffaf2"/><path d="M0-7.5v15M-7.5 0h15" stroke="#fffaf2" stroke-width="1.4"/></g></g>';
  }

  // Şefim'in restoranı (tenteli dükkân)
  function shopSvg() {
    var scallops = '';
    for (var i = 0; i < 8; i++) scallops += 'q-5.5 9-11 0';
    return '' +
      '<ellipse cx="44" cy="82" rx="46" ry="6" fill="#1d3b34" opacity=".1"/>' +
      '<rect x="4" y="24" width="80" height="56" rx="6" fill="#fffaf2" stroke="#1d3b34" stroke-width="2.5"/>' +
      '<path d="M0 22h88v8' + scallops + 'z" fill="#e0643a"/>' +
      '<path d="M11 22v8M33 22v8M55 22v8M77 22v8" stroke="#fffaf2" stroke-width="7" opacity=".55"/>' +
      '<rect x="18" y="2" width="52" height="17" rx="5" fill="#1d3b34"/>' +
      '<text x="44" y="14.5" fill="#fffaf2" font-size="10" font-weight="700" text-anchor="middle" letter-spacing="1.5">ŞEFİM</text>' +
      '<rect x="12" y="44" width="17" height="17" rx="3" fill="#d6e6da" stroke="#1d3b34" stroke-width="2"/>' +
      '<rect x="59" y="44" width="17" height="17" rx="3" fill="#d6e6da" stroke="#1d3b34" stroke-width="2"/>' +
      '<rect x="35" y="48" width="18" height="32" rx="3" fill="#1d3b34"/><circle cx="49" cy="65" r="1.6" fill="#ffd27a"/>';
  }

  function tree(x, y, r) {
    return '<g transform="translate(' + x + ' ' + y + ')"><rect x="-1.6" y="0" width="3.2" height="' + (r * 0.9) + '" rx="1.5" fill="#8a7a62"/><circle r="' + r + '" fill="#b9d3bf"/><circle cx="' + (-r * 0.35) + '" cy="' + (-r * 0.3) + '" r="' + r * 0.55 + '" fill="#cfe2d3"/></g>';
  }

  var ROAD = 'M110 192 C 230 64, 330 64, 450 172 S 680 262, 790 178';
  function mapSvg() {
    var qr = '';
    var cells = [[0, 0], [1, 0], [2, 0], [4, 0], [0, 1], [2, 1], [3, 1], [0, 2], [1, 2], [2, 2], [4, 2], [1, 3], [3, 3], [4, 3], [0, 4], [2, 4], [3, 4]];
    cells.forEach(function (c) { qr += '<rect x="' + (8 + c[0] * 5) + '" y="' + (18 + c[1] * 5) + '" width="4" height="4" rx=".8" fill="#1d3b34"/>'; });
    return '<svg viewBox="0 0 900 290" preserveAspectRatio="xMidYMid meet" aria-hidden="true">' +
      '<defs><pattern id="dots" width="18" height="18" patternUnits="userSpaceOnUse"><circle cx="2" cy="2" r="1.1" fill="#e6ddcc"/></pattern>' +
      '<path id="segA" d="M110 192 C 230 64, 330 64, 450 172"/><path id="segB" d="M450 172 C 570 280, 680 262, 790 178"/></defs>' +
      '<rect width="900" height="290" fill="url(#dots)"/>' +
      '<rect x="30" y="24" width="150" height="54" rx="12" fill="#f1e9da"/><rect x="44" y="36" width="34" height="30" rx="6" fill="#ebe1cf"/><rect x="88" y="36" width="44" height="30" rx="6" fill="#ebe1cf"/>' +
      '<rect x="236" y="212" width="150" height="50" rx="12" fill="#f1e9da"/><rect x="250" y="222" width="54" height="30" rx="6" fill="#ebe1cf"/>' +
      '<rect x="540" y="24" width="160" height="66" rx="14" fill="#f1e9da"/><rect x="554" y="36" width="56" height="42" rx="7" fill="#ebe1cf"/><rect x="620" y="36" width="66" height="42" rx="7" fill="#ebe1cf"/>' +
      '<path d="M330 18 q40 -10 80 6 q30 14 6 34 q-40 20 -80 6 q-30 -16 -6 -46z" fill="#e1ecdf"/>' +
      tree(352, 34, 11) + tree(386, 42, 9) + tree(404, 26, 7) + tree(200, 34, 9) + tree(218, 52, 7) + tree(842, 70, 10) + tree(866, 92, 7) + tree(40, 128, 8) + tree(520, 248, 9) + tree(860, 246, 10) +
      '<g class="cloud"><ellipse cx="80" cy="110" rx="34" ry="10" fill="#fff" opacity=".85"/><ellipse cx="96" cy="104" rx="18" ry="9" fill="#fff" opacity=".85"/></g>' +
      '<g class="cloud b"><ellipse cx="40" cy="60" rx="26" ry="8" fill="#fff" opacity=".8"/><ellipse cx="52" cy="55" rx="14" ry="7" fill="#fff" opacity=".8"/></g>' +
      '<path d="' + ROAD + '" fill="none" stroke="#e3d9c6" stroke-width="40" stroke-linecap="round"/>' +
      '<path class="road-top" d="' + ROAD + '" fill="none" stroke="#45594f" stroke-width="28" stroke-linecap="round"/>' +
      '<path d="' + ROAD + '" fill="none" stroke="#f4e2bf" stroke-width="2.6" stroke-dasharray="13 12" stroke-linecap="round"/>' +
      '<circle class="ping" id="ping" r="6" fill="#e0643a" stroke="#fffaf2" stroke-width="2.5"/>' +
      '<g transform="translate(66 106)">' + shopSvg() + '</g>' +
      '<text x="112" y="236" text-anchor="middle" font-size="15" font-weight="600" fill="#1d3b34">Şefim</text>' +
      '<text id="mSefim" x="112" y="253" text-anchor="middle" font-size="11.5" fill="#6f7f78"></text>' +
      '<ellipse cx="450" cy="200" rx="30" ry="6" fill="#1d3b34" opacity=".12"/>' +
      '<circle class="hub-ring" cx="450" cy="172" r="30" fill="none" stroke="#e0643a" stroke-width="3"/>' +
      '<circle cx="450" cy="172" r="30" fill="#e0643a" stroke="#fffaf2" stroke-width="4"/>' +
      '<g transform="translate(431 153) scale(.6)">' + HAT + '</g>' +
      '<text x="450" y="118" text-anchor="middle" font-size="15" font-weight="600" fill="#1d3b34">Runner</text>' +
      '<text id="mCirak" x="450" y="134" text-anchor="middle" font-size="11.5" fill="#6f7f78"></text>' +
      '<ellipse cx="790" cy="186" rx="26" ry="5" fill="#1d3b34" opacity=".12"/>' +
      '<g transform="translate(770 104)"><rect width="40" height="76" rx="9" fill="#1d3b34"/><rect x="4" y="8" width="32" height="60" rx="5" fill="#fffaf2"/><rect x="16" y="3" width="8" height="2" rx="1" fill="#45594f"/>' + qr +
      '<rect x="8" y="48" width="24" height="4" rx="2" fill="#e0643a"/><rect x="8" y="56" width="16" height="3" rx="1.5" fill="#d6cdbb"/></g>' +
      '<circle class="pop" id="pop" cx="790" cy="140" r="22" fill="none" stroke="#e0643a" stroke-width="3"/>' +
      '<text id="mMenu" x="790" y="78" text-anchor="middle" font-size="15" font-weight="600" fill="#1d3b34">QR Menü</text>' +
      '<text id="mMenu2" x="790" y="94" text-anchor="middle" font-size="11.5" fill="#6f7f78">menünüz</text>' +
      '<g id="courier" class="courier">' + courierSvg() + '</g>' +
      '<g id="bubble" class="bubble" opacity="0"><rect id="bubbleBg" x="0" y="-15" height="30" rx="11" fill="#1d3b34"/>' +
      '<path d="M-5 14 l5 7 l5 -7z" id="bubbleTail" fill="#1d3b34"/>' +
      '<g transform="translate(12 -8) scale(.68)" fill="none" stroke="#ffd27a" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"><path d="M21 8 12 3 3 8v8l9 5 9-5z"/><path d="m3 8 9 5 9-5M12 13v8"/></g>' +
      '<text id="bubbleText" x="34" y="4.5" font-size="12.5" font-weight="600" fill="#fff"></text></g>' +
      '</svg>';
  }

  // ───────── kurye hareketi ─────────
  var C = { seg: 'B', len: 96, busy: false, raf: 0 };
  var reduce = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  function segEl(id) { return document.getElementById(id === 'A' ? 'segA' : 'segB'); }
  function place(seg, len) {
    var p = segEl(seg);
    var g = document.getElementById('courier');
    if (!p || !g) return;
    var L = p.getTotalLength();
    len = Math.max(0, Math.min(L, len));
    var a = p.getPointAtLength(len);
    var b = p.getPointAtLength(Math.min(L, len + 2));
    var c = len + 2 > L ? p.getPointAtLength(Math.max(0, len - 2)) : null;
    var ang = c ? Math.atan2(a.y - c.y, a.x - c.x) : Math.atan2(b.y - a.y, b.x - a.x);
    ang = Math.max(-26, Math.min(26, (ang * 180) / Math.PI));
    g.setAttribute('transform', 'translate(' + a.x.toFixed(1) + ' ' + (a.y + 6).toFixed(1) + ') rotate(' + ang.toFixed(1) + ') scale(.92)');
    var bub = document.getElementById('bubble');
    if (bub) bub.setAttribute('transform', 'translate(' + (a.x - 14).toFixed(1) + ' ' + (a.y - 96).toFixed(1) + ')');
    C.seg = seg;
    C.len = len;
  }
  function ride(seg, from, to, ms) {
    return new Promise(function (done) {
      if (reduce) { place(seg, to); return done(); }
      var g = document.getElementById('courier');
      if (!g) return done();
      g.classList.add('is-riding');
      var t0 = performance.now();
      cancelAnimationFrame(C.raf);
      (function step(t) {
        var k = Math.min(1, (t - t0) / ms);
        var e = k < 0.5 ? 2 * k * k : 1 - Math.pow(-2 * k + 2, 2) / 2;
        place(seg, from + (to - from) * e);
        if (k < 1) C.raf = requestAnimationFrame(step);
        else { g.classList.remove('is-riding'); done(); }
      })(t0);
    });
  }
  function fade(on) {
    var g = document.getElementById('courier');
    if (g) { g.style.transition = 'opacity .35s'; g.style.opacity = on ? '1' : '0'; }
    return new Promise(function (r) { setTimeout(r, reduce ? 0 : 360); });
  }
  function bubble(text) {
    var b = document.getElementById('bubble');
    var t = document.getElementById('bubbleText');
    if (!b || !t) return;
    if (!text) { b.setAttribute('opacity', '0'); return; }
    t.textContent = text.length > 34 ? text.slice(0, 33) + '…' : text;
    var w = 46 + t.getComputedTextLength();
    document.getElementById('bubbleBg').setAttribute('width', w);
    document.getElementById('bubbleTail').setAttribute('transform', 'translate(20 0)');
    b.setAttribute('opacity', '1');
  }
  function park() {
    if (mode === 'setup' && state && state.step === 'source') place('A', 112);
    else place('B', 96);
  }
  function popMenu() {
    var p = document.getElementById('pop');
    if (!p) return;
    p.classList.remove('is-on');
    void p.getBBox();
    p.classList.add('is-on');
  }
  /** Teslimat: Runner'dan menüye götür (tam tur: Şefim'den başla). */
  function trip(full, text) {
    if (C.busy || !document.getElementById('courier')) return Promise.resolve();
    C.busy = true;
    bubble(text || 'Menü güncelleniyor');
    var segB = segEl('B').getTotalLength();
    var go = full
      ? fade(false).then(function () { place('A', 0); return fade(true); }).then(function () { return ride('A', 0, segEl('A').getTotalLength(), 1500); }).then(function () { return ride('B', 0, segB, 1900); })
      : ride('B', C.len, segB, 1900);
    return go.then(function () {
      popMenu();
      return new Promise(function (r) { setTimeout(r, 700); });
    }).then(function () {
      bubble('');
      return fade(false);
    }).then(function () {
      park();
      return fade(true);
    }).then(function () { C.busy = false; });
  }
  /** Değişiklik yoksa: Şefim'den Runner'a küçük bir "baktım" noktası koşar. */
  function ping() {
    var dot = document.getElementById('ping');
    var p = segEl('A');
    if (!dot || !p || reduce) return;
    var L = p.getTotalLength();
    var t0 = performance.now();
    (function step(t) {
      var k = Math.min(1, (t - t0) / 1300);
      var a = p.getPointAtLength(L * k);
      dot.setAttribute('cx', a.x);
      dot.setAttribute('cy', a.y);
      dot.style.opacity = k < 0.1 ? k * 10 : k > 0.85 ? (1 - k) / 0.15 : 1;
      if (k < 1) requestAnimationFrame(step);
    })(t0);
  }

  // ───────── açılış ─────────
  function splash() {
    var el = $('#splash');
    var stars = '';
    for (var i = 0; i < 12; i++) {
      var a = (i / 12) * Math.PI * 2 + Math.random() * 0.3;
      var d = 110 + Math.random() * 70;
      stars += '<span class="star" style="--x:' + Math.cos(a) * d + 'px;--y:' + Math.sin(a) * d + 'px;--s:' + (0.6 + Math.random() * 0.9).toFixed(2) + ';animation-delay:' + (0.55 + Math.random() * 0.25).toFixed(2) + 's">' + STAR + '</span>';
    }
    el.innerHTML = '<div class="road"></div><svg class="rider" viewBox="-80 -80 150 90"><g class="courier is-riding">' + courierSvg() + '</g></svg>' +
      '<div class="center">' + stars + '<div class="badge">' + LOGO + '</div><div class="name">Runner</div><div class="tag">Şefim → QR Menü</div></div>';
    var finish = function () {
      if (el.classList.contains('is-out')) return;
      $('#app').classList.add('is-on');
      el.classList.add('is-out');
      setTimeout(function () { el.remove(); }, 600);
    };
    el.addEventListener('click', finish);
    setTimeout(finish, reduce ? 300 : 2700);
  }

  // ───────── yan menü ─────────
  function sideSetup(step) {
    var names = ["Şefim'i<br>bul", 'Menüne<br>bağla', 'Yola<br>çık'];
    var now = step === 'source' ? 0 : 1;
    side.innerHTML = '<div class="logo">' + LOGO + '</div><ol class="steps">' + names.map(function (n, i) {
      return '<li class="' + (i < now ? 'is-done' : i === now ? 'is-now' : '') + '"><b>' + (i < now ? '✓' : i + 1) + '</b>' + n + '</li>';
    }).join('') + '</ol><span class="ver">v' + esc(state.version) + '</span>';
  }
  function sideReady() {
    var tabs = [['durum', 'Durum'], ['olaylar', 'Olaylar'], ['sefim', 'Şefim'], ['ayarlar', 'Ayarlar']];
    side.innerHTML = '<div class="logo">' + LOGO + '</div><nav class="nav" aria-label="Bölümler">' + tabs.map(function (t) {
      return '<button type="button" data-go="' + t[0] + '"' + (tab === t[0] ? ' aria-current="page"' : '') + '>' + I[t[0]] + t[1] + (t[0] === 'durum' ? '<i class="dot" id="navDot" hidden></i>' : '') + '</button>';
    }).join('') + '</nav><span class="ver">v' + esc(state.version) + '</span>';
  }

  // ───────── kurulum ekranları ─────────
  function mountSetup(step) {
    mode = 'setup';
    sideSetup(step);
    var title = step === 'source' ? 'Önce <em>Şefim</em>\'i bulalım.' : 'Şimdi <em>menüne</em> bağlayalım.';
    var lead = step === 'source'
      ? 'Menü eşitlemesi Şefim verilerini okur. Sipariş aktarımı açıksa Runner QR siparişlerini adisyona yazar.'
      : 'Yönetim panelinde Ayarlar → Bağlantılar → Vega Şefim bölümünden "Eşleştirme kodu al"a basın.';
    main.innerHTML = '<div class="view"><div class="top"><h1>' + title + '</h1></div><p class="lead">' + lead + '</p>' +
      '<div class="map is-off" id="map"><span class="eta">' + (step === 'source' ? 'ADIM 1 / 2' : 'ADIM 2 / 2') + '</span>' + mapSvg() + '</div>' +
      '<div id="stepBody"></div></div>';
    $('#mSefim').textContent = state.source ? state.source.db : 'aranıyor…';
    $('#mCirak').textContent = state.device || '';
    park();
    if (step === 'source') {
      if (!autoTried) {
        autoTried = true;
        sourceBody(true);
        bubble("Şefim'i arıyorum…");
        call('POST', '/api/source/auto').then(function (r) {
          if (!r.found) throw new Error(r.message);
          toast('Şefim bulundu!');
          bubble('');
          return refresh();
        }).catch(function (e) {
          bubble('Dosyayı bana verir misin?');
          sourceBody(false, e.message);
        });
      } else sourceBody(false);
    } else pairBody();
  }
  function sourceBody(searching, error) {
    var b = $('#stepBody');
    if (!b) return;
    b.innerHTML = searching
      ? '<div class="searching">' + I.load + '<div><h3>Şefim Windows\'ta aranıyor…</h3><p>Çalışan uygulama ve kurulum kayıtları ve Başlat menüsü kontrol ediliyor.</p></div></div>'
      : '<label class="drop" id="drop" tabindex="0"><span class="file">' + I.file + '</span><b>connectionstring.txt dosyasını buraya sürükleyin</b>' +
        '<small>Şefim klasöründeki <code>connectionstring.txt</code> dosyasını sürükleyin veya tıklayıp seçin.</small><input type="file" id="pick" accept=".txt,text/plain" hidden /></label>' +
        (error ? '<div class="msg warn" style="margin-top:12px">' + I.warn + '<span>' + esc(error) + '</span></div>' : '') +
        '<div class="row" style="margin-top:12px"><button class="btn" type="button" data-act="search">' + I.search + ' Tekrar ara</button></div>';
    var pick = $('#pick');
    if (pick) pick.addEventListener('change', function () { readFile(pick.files[0]); });
    var drop = $('#drop');
    if (drop) drop.addEventListener('keydown', function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); pick.click(); } });
  }
  function pairBody() {
    bubble('Kodu bekliyorum');
    $('#stepBody').innerHTML = '<div class="row" style="margin-bottom:12px"><span class="chip">' + I.check + ' Şefim: ' + esc(state.source ? state.source.db : '') + '</span><button class="linkbtn" type="button" data-act="forget">değiştir</button></div>' +
      '<form class="form" id="pairForm"><label class="field code"><span>Eşleştirme kodu</span><input id="code" maxlength="9" autocomplete="off" spellcheck="false" placeholder="XXXX-XXXX" required /></label>' +
      '<label class="field"><span>Menü adresi</span><input id="server" value="' + esc(state.server) + '" spellcheck="false" inputmode="url" required /></label><div id="pairErr"></div>' +
      '<div class="row"><span class="grow"></span><button class="btn primary" id="pairBtn" type="submit" style="width:180px">' + I.link + ' Bağla</button></div></form>';
    var code = $('#code');
    code.focus();
    code.addEventListener('input', function () {
      var raw = code.value.toUpperCase().replace(/[^A-Z0-9]/g, '').slice(0, 8);
      code.value = raw.length > 4 ? raw.slice(0, 4) + '-' + raw.slice(4) : raw;
    });
    $('#pairForm').addEventListener('submit', function (e) {
      e.preventDefault();
      var btn = $('#pairBtn');
      btn.disabled = true;
      btn.innerHTML = I.load + ' Bağlanıyor';
      $('#pairErr').innerHTML = '';
      call('POST', '/api/pair', { code: code.value, server: $('#server').value }).then(function (r) {
        toast((r.restaurant || 'Menü') + ' ile bağlandı! Kurye yola çıkıyor…');
        mode = '';
        return refresh().then(function () { setTimeout(function () { trip(true, 'İlk paket yolda'); }, 500); });
      }).catch(function (err) {
        $('#pairErr').innerHTML = '<div class="msg err">' + I.warn + '<span>' + esc(err.message) + '</span></div>';
        btn.disabled = false;
        btn.innerHTML = I.link + ' Bağla';
      });
    });
  }

  // ───────── çalışma ekranı ─────────
  function mountReady() {
    mode = 'ready';
    sideReady();
    main.innerHTML =
      '<section class="view" id="tab-durum">' +
      '<div class="top"><h1 id="dTitle"></h1><span class="pill" id="dPill"><i></i><span></span></span><span class="grow"></span>' +
      '<div class="actions"><a class="btn" id="openMenu" target="_blank" rel="noopener">' + I.out + ' Menüyü aç</a><button class="btn primary" type="button" id="sync" data-act="sync">' + I.send + ' Şimdi gönder</button></div></div>' +
      '<div class="msg warn" id="dProblem" hidden>' + I.warn + '<span></span></div>' +
      '<div class="map" id="map"><span class="eta" id="eta">SONRAKİ TUR <b id="nextIn">--:--</b></span>' + mapSvg() + '</div>' +
      '<div class="cards stats">' +
      '<div class="stat"><span class="ic">' + I.box + '</span><div><small>Takip edilen ürün</small><b id="sProducts">0</b><em id="sProductsEm"></em></div></div>' +
      '<div class="stat"><span class="ic">' + I.grid + '</span><div><small>Menü grubu</small><b id="sGroups">0</b><em>Şefim\'de</em></div></div>' +
      '<div class="stat"><span class="ic">' + I.clock + '</span><div><small>Son değişiklik</small><b id="lastChange">—</b><em id="sSummary"></em></div></div>' +
      '</div>' +
      '<section class="panel"><div class="panel-head"><h2>Son taşınanlar</h2><button class="linkbtn" type="button" data-go="olaylar">Tümü →</button></div><ul class="feed" id="dFeed"></ul></section>' +
      '</section>' +
      '<section class="view" id="tab-olaylar" hidden><div class="top"><h1>Olaylar</h1></div><p class="lead">Runner\'ın yaptığı her şey, en yenisi üstte.</p><section class="panel" id="oList"></section></section>' +
      '<section class="view" id="tab-sefim" hidden><div class="top"><h1>Şefim</h1></div>' +
      '<div class="source-card"><svg class="shop" viewBox="-4 0 96 90">' + shopSvg() + '</svg><div><h2 id="srcDb"></h2><p id="srcLabel"></p></div></div>' +
      '<div class="list">' +
      '<div class="set"><span class="ic">' + I.shield + '</span><div><b>Yalnızca okur</b><small>Şefim\'e hiçbir şey yazılmaz; adisyon kilitlenmez. Şifre bu bilgisayardan çıkmaz.</small></div></div>' +
      '<div class="set"><span class="ic">' + I.file + '</span><div><b>Bağlantı dosyası</b><small>Şefim\'in şifresi değişirse yeni connectionstring.txt dosyasını pencereye sürükleyin.</small></div><div class="btns"><button class="btn" type="button" data-act="forget">Değiştir</button></div></div>' +
      '<div class="set"><span class="ic">' + I.search + '</span><div><b>Teşhis</b><small>Hangi Şefim tabloları ve sütunları bulundu. Ürün bilgisi ve şifre içermez; destek için kopyalayın.</small></div><div class="btns" id="diagBtns"></div></div>' +
      '</div><pre class="diag" id="diagOut" hidden></pre></section>' +
      '<section class="view" id="tab-ayarlar" hidden><div class="top"><h1>Ayarlar</h1></div><div class="list">' +
      '<div class="set"><span class="ic">' + I.power + '</span><div><b>Windows açılınca başlat</b><small>Kapalıysa bilgisayar her açıldığında Runner\'ı elle açmanız gerekir.</small></div><button class="switch" type="button" id="autostart" role="switch" data-act="autostart" aria-label="Windows açılınca başlat"></button></div>' +
      '<div class="set"><span class="ic">' + I.link + '</span><div><b>Menü bağlantısı</b><small id="aMenu"></small></div><div class="btns" id="unlinkBtns"></div></div>' +
      '<div class="set"><span class="ic">' + I.trash + '</span><div><b>Runner\'ı kaldır</b><small>Bu bilgisayardan siler. Menünüz olduğu gibi kalır.</small></div><div class="btns" id="uninstallBtns"></div></div>' +
      '<div class="set"><span class="ic">' + I.box + '</span><div><b>Sürüm</b><small id="aVer"></small></div></div>' +
      '</div></section>';
    park();
    prev = { lastPushAt: state.lastPushAt, lastChangeAt: state.lastChangeAt };
    showTab(tab);
    renderConfirm();
    renderDiag();
    updateReady(true);
  }

  function showTab(t) {
    tab = t;
    ['durum', 'olaylar', 'sefim', 'ayarlar'].forEach(function (id) {
      var el = document.getElementById('tab-' + id);
      if (el) el.hidden = id !== t;
    });
    Array.prototype.forEach.call(document.querySelectorAll('.nav button'), function (b) {
      if (b.getAttribute('data-go') === t) b.setAttribute('aria-current', 'page');
      else b.removeAttribute('aria-current');
    });
    main.scrollTop = 0;
  }

  function kindOf(e) {
    if (/^Menü güncellendi/.test(e.text)) return ['ch', /Değişiklik yok/.test(e.text) ? 'aynı' : 'menü'];
    return [e.kind, { ok: 'tamam', warn: 'uyarı', err: 'hata', info: 'bilgi' }[e.kind] || ''];
  }
  function feedItem(e) {
    var k = kindOf(e);
    return '<li class="' + esc(k[0]) + '"><time title="' + esc(new Date(e.at).toLocaleString('tr-TR')) + '">' + clock(e.at) + '</time><i class="dot"></i><span>' + esc(e.text.replace(/^Menü güncellendi: /, 'Menü güncellendi · ')) + '</span><em>' + esc(k[1]) + '</em></li>';
  }

  var logKey = '';
  function updateReady(first) {
    var s = state;
    var busy = s.busy || C.busy;
    $('#dTitle').innerHTML = s.problem ? 'Yolda bir <em>sorun</em> var.' : busy ? 'Paket <em>yolda</em>…' : 'Her şey <em>yolunda</em>.';
    var pill = $('#dPill');
    pill.className = 'pill' + (s.problem ? ' is-warn' : busy ? ' is-busy' : '');
    pill.lastChild.textContent = s.problem ? 'Dikkat gerekiyor' : busy ? 'Gönderiliyor…' : 'Çalışıyor · ' + ago(s.lastPushAt);
    var prob = $('#dProblem');
    prob.hidden = !s.problem;
    prob.lastChild.textContent = s.problem || '';
    $('#map').classList.toggle('is-warn', !!s.problem);
    $('#map').classList.toggle('is-off', !!s.problem);
    var dot = $('#navDot');
    if (dot) dot.hidden = !s.problem;
    var sync = $('#sync');
    if (!C.busy) sync.disabled = !!s.busy;
    $('#openMenu').href = menuUrl();
    $('#mSefim').textContent = s.source ? s.source.db : '';
    $('#mCirak').textContent = s.device || '';
    $('#mMenu').textContent = short(s.restaurant || 'QR Menü', 18);
    $('#mMenu2').textContent = short((s.server || '').replace(/^https?:\/\//, ''), 24);
    $('#sProducts').textContent = s.products || 0;
    $('#sProductsEm').textContent = s.filtered ? 'panelde seçilen gruplar' : 'sistem grupları hariç';
    $('#sGroups').textContent = s.groups || 0;
    $('#lastChange').textContent = ago(s.lastChangeAt);
    $('#sSummary').textContent = s.summary || 'Seçimler menü panelinden yapılır';
    $('#srcDb').textContent = s.source ? s.source.db : '';
    $('#srcLabel').textContent = s.source ? s.source.label + (s.source.auto ? ' · her seferinde yeniden okunur' : '') : '';
    $('#autostart').setAttribute('aria-checked', s.autostart ? 'true' : 'false');
    $('#aMenu').textContent = (s.restaurant ? s.restaurant + ' · ' : '') + s.server;
    $('#aVer').textContent = 'Runner ' + s.version + ' · günlük: %LOCALAPPDATA%\\Runner\\gunluk.txt';

    var log = s.log || [];
    var key = log.length + '|' + (log[0] ? log[0].at + log[0].text : '');
    if (key !== logKey) {
      logKey = key;
      $('#dFeed').innerHTML = log.length ? log.slice(0, 4).map(feedItem).join('') : '<li class="empty">Henüz olay yok.</li>';
      var html = '';
      var last = '';
      log.forEach(function (e) {
        var d = dayLabel(e.at);
        if (d !== last) { html += (last ? '</ul>' : '') + '<p class="day">' + esc(d) + '</p><ul class="feed">'; last = d; }
        html += feedItem(e);
      });
      $('#oList').innerHTML = html ? html + '</ul>' : '<p class="empty">Henüz olay yok.</p>';
    }

    // Kurye: yeni bir değişiklik taşındıysa teslimat, sadece kontrol edildiyse küçük "baktım" noktası
    if (!first) {
      if (s.lastChangeAt && s.lastChangeAt !== prev.lastChangeAt && s.summary && !/Değişiklik yok/.test(s.summary)) trip(false, s.summary);
      else if (s.lastPushAt && s.lastPushAt !== prev.lastPushAt) ping();
    }
    prev = { lastPushAt: s.lastPushAt, lastChangeAt: s.lastChangeAt };
  }

  function renderConfirm() {
    var u = $('#unlinkBtns');
    if (u) u.innerHTML = confirmKey === 'unlink'
      ? '<button class="btn" type="button" data-act="cancel">Vazgeç</button><button class="btn danger solid" type="button" data-act="unlinkYes">Kes</button>'
      : '<button class="btn danger" type="button" data-act="unlink">' + I.unplug + ' Bağlantıyı kes</button>';
    var x = $('#uninstallBtns');
    if (x) x.innerHTML = confirmKey === 'uninstall'
      ? '<button class="btn" type="button" data-act="cancel">Vazgeç</button><button class="btn danger solid" type="button" data-act="uninstallYes">Evet, kaldır</button>'
      : '<button class="btn danger" type="button" data-act="uninstall">' + I.trash + ' Kaldır</button>';
  }
  function renderDiag(busy) {
    var b = $('#diagBtns');
    if (!b) return;
    b.innerHTML = (busy ? '<button class="btn" type="button" disabled>' + I.load + ' Çalışıyor</button>' : '<button class="btn" type="button" data-act="diag">Teşhis çalıştır</button>') +
      (diagText ? '<button class="btn" type="button" data-act="copyDiag">Kopyala</button>' : '');
    var out = $('#diagOut');
    out.hidden = !diagText;
    out.textContent = diagText;
  }

  // Geri sayım (sunucu saatine göre, her saniye)
  setInterval(function () {
    if (mode !== 'ready' || !state) return;
    var n = $('#nextIn');
    if (!n) return;
    if (!state.nextAt || state.busy) { n.textContent = '--:--'; return; }
    var s = Math.max(0, Math.round((new Date(state.nextAt).getTime() - nowMs()) / 1000));
    n.textContent = String(Math.floor(s / 60)).padStart(2, '0') + ':' + String(s % 60).padStart(2, '0');
    var p = $('#dPill');
    if (p && !state.problem && !state.busy && !C.busy) p.lastChild.textContent = 'Çalışıyor · ' + ago(state.lastPushAt);
  }, 1000);

  function render() {
    if (!state) return;
    if (state.step === 'ready') {
      if (mode !== 'ready') mountReady();
      else updateReady(false);
      return;
    }
    if (mode !== 'setup' || $('#stepBody') == null || (state.step === 'pair' && !$('#pairForm')) || (state.step === 'source' && $('#pairForm'))) mountSetup(state.step);
  }

  function refresh() {
    return call('GET', '/api/state').then(function (s) {
      state = s;
      fetchedAt = Date.now();
      render();
    }).catch(function () {
      if (mode === 'ready') {
        var p = $('#dPill');
        if (p) { p.className = 'pill is-warn'; p.lastChild.textContent = 'Runner kapalı'; }
      }
    });
  }

  // ───────── dosya bırakma ─────────
  function sendText(text) {
    if (pending) return;
    pending = true;
    if (mode === 'setup') sourceBody(true);
    call('POST', '/api/source/text', { text: text }).then(function (r) {
      toast('Şefim bağlandı: ' + r.database + ' · ' + Number(r.records).toLocaleString('tr-TR') + ' kayıt');
      return refresh();
    }).catch(function (e) {
      if (mode === 'setup') sourceBody(false, e.message);
      else toast(e.message, true);
    }).then(function () { pending = false; });
  }
  function readFile(file) {
    if (!file) return;
    if (file.size > 64 * 1024) return toast('Bu dosya connectionstring.txt gibi görünmüyor.', true);
    var r = new FileReader();
    r.onload = function () {
      var bytes = new Uint8Array(r.result);
      var enc = bytes[0] === 0xff && bytes[1] === 0xfe ? 'utf-16le' : bytes[0] === 0xfe && bytes[1] === 0xff ? 'utf-16be' : 'utf-8';
      var text;
      try {
        text = new TextDecoder(enc, { fatal: enc === 'utf-8' }).decode(bytes);
      } catch (e) {
        text = new TextDecoder('windows-1254').decode(bytes);
      }
      sendText(text);
    };
    r.readAsArrayBuffer(file);
  }
  var depth = 0;
  window.addEventListener('dragenter', function (e) { e.preventDefault(); depth++; $('#veil').className = 'veil is-on'; });
  window.addEventListener('dragover', function (e) { e.preventDefault(); });
  window.addEventListener('dragleave', function () { depth = Math.max(0, depth - 1); if (!depth) $('#veil').className = 'veil'; });
  window.addEventListener('drop', function (e) {
    e.preventDefault();
    depth = 0;
    $('#veil').className = 'veil';
    var f = e.dataTransfer && e.dataTransfer.files && e.dataTransfer.files[0];
    if (f) readFile(f);
  });

  // ───────── tıklamalar (tek yerden) ─────────
  document.addEventListener('click', function (e) {
    var go = e.target.closest('[data-go]');
    if (go) { showTab(go.getAttribute('data-go')); return; }
    var a = e.target.closest('[data-act]');
    if (!a) return;
    var act = a.getAttribute('data-act');
    if (act === 'search') { autoTried = false; mode = ''; render(); }
    else if (act === 'forget') {
      call('POST', '/api/source/forget').then(function () { autoTried = true; mode = ''; return refresh(); });
    } else if (act === 'sync') {
      a.disabled = true;
      a.innerHTML = I.load + ' Gönderiliyor';
      var ride0 = trip(true, "Şefim'den alındı");
      call('POST', '/api/sync').then(function (s) {
        state = s;
        fetchedAt = Date.now();
        prev.lastChangeAt = s.lastChangeAt;
        prev.lastPushAt = s.lastPushAt;
        if (s.problem) toast(s.problem, true);
        else bubble(s.summary || 'Gönderildi');
      }).catch(function (err) { toast(err.message, true); }).then(function () {
        return ride0;
      }).then(function () {
        a.disabled = false;
        a.innerHTML = I.send + ' Şimdi gönder';
        render();
      });
    } else if (act === 'autostart') {
      call('POST', '/api/autostart', { on: !state.autostart }).then(function (s) { state = s; fetchedAt = Date.now(); render(); });
    } else if (act === 'unlink' || act === 'uninstall') { confirmKey = act; renderConfirm(); }
    else if (act === 'cancel') { confirmKey = ''; renderConfirm(); }
    else if (act === 'unlinkYes') {
      confirmKey = '';
      call('POST', '/api/unlink').then(function () { toast('Bağlantı kesildi. Panelden de bağlantıyı kesmeyi unutmayın.'); mode = ''; return refresh(); });
    } else if (act === 'uninstallYes') {
      call('POST', '/api/uninstall').then(function () {
        main.innerHTML = '<div class="view"><div class="top"><h1>Runner <em>kaldırıldı</em>.</h1></div><p class="lead">Bu pencereyi kapatabilirsiniz. Menünüz olduğu gibi duruyor.</p></div>';
        clearInterval(timer);
      });
    } else if (act === 'diag') {
      renderDiag(true);
      call('GET', '/api/diagnose').then(function (d) { diagText = JSON.stringify(d, null, 2); }).catch(function (err) { toast(err.message, true); }).then(function () { renderDiag(false); });
    } else if (act === 'copyDiag') {
      navigator.clipboard.writeText(diagText).then(function () { toast('Teşhis kopyalandı.'); });
    }
  });

  splash();
  refresh();
  var timer = setInterval(function () { if (!pending) refresh(); }, 2000);
})();
