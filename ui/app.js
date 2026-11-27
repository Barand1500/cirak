// Çırak penceresi. Sunucu: aynı exe içindeki LocalServer (yalnızca 127.0.0.1).
(function () {
  'use strict';
  var $ = function (s, el) { return (el || document).querySelector(s); };
  var main = $('#main');
  var state = null;
  var view = '';
  var autoTried = false;
  var pending = false;
  var confirmKey = '';
  var diagText = '';

  // ── simgeler (lucide çizgileri)
  var I = {
    check: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"><path d="M20 6 9 17l-5-5"/></svg>',
    file: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><path d="M14 2v6h6M9 13h6M9 17h4"/></svg>',
    chef: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M17 21a1 1 0 0 0 1-1v-5.35c0-.457.316-.844.727-1.041a4 4 0 0 0-2.134-7.589 5 5 0 0 0-9.186 0 4 4 0 0 0-2.134 7.588c.411.198.727.585.727 1.041V20a1 1 0 0 0 1 1Z"/><path d="M6 17h12"/></svg>',
    qr: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="3" width="5" height="5" rx="1"/><rect x="16" y="3" width="5" height="5" rx="1"/><rect x="3" y="16" width="5" height="5" rx="1"/><path d="M21 16h-3a2 2 0 0 0-2 2v3M21 21v.01M12 7v3a2 2 0 0 1-2 2H7M3 12h.01M12 3h.01M12 16v.01M16 12h1M21 12v.01M12 21v-1"/></svg>',
    send: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 12a9 9 0 1 1-3-6.7L21 8"/><path d="M21 3v5h-5"/></svg>',
    load: '<svg class="spin" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round"><path d="M21 12a9 9 0 1 1-6.2-8.6"/></svg>',
    warn: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="m21.7 18-8-14a2 2 0 0 0-3.4 0l-8 14A2 2 0 0 0 4 21h16a2 2 0 0 0 1.7-3Z"/><path d="M12 9v4M12 17h.01"/></svg>',
    link: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M10 13a5 5 0 0 0 7.5.5l3-3a5 5 0 0 0-7-7l-1.7 1.7"/><path d="M14 11a5 5 0 0 0-7.5-.5l-3 3a5 5 0 0 0 7 7l1.7-1.7"/></svg>',
    pause: '<svg viewBox="0 0 24 24" fill="currentColor"><rect x="6" y="5" width="4" height="14" rx="1"/><rect x="14" y="5" width="4" height="14" rx="1"/></svg>',
  };

  function esc(s) {
    return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }
  function ago(iso) {
    if (!iso) return 'henüz yok';
    var now = state && state.now ? new Date(state.now).getTime() : Date.now();
    var s = Math.max(0, Math.round((now - new Date(iso).getTime()) / 1000));
    if (s < 10) return 'az önce';
    if (s < 60) return s + ' sn önce';
    if (s < 3600) return Math.round(s / 60) + ' dk önce';
    if (s < 86400) return Math.round(s / 3600) + ' sa önce';
    return new Date(iso).toLocaleString('tr-TR', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });
  }
  function until(iso) {
    if (!iso) return '';
    var now = state && state.now ? new Date(state.now).getTime() : Date.now();
    var s = Math.round((new Date(iso).getTime() - now) / 1000);
    return s <= 1 ? 'birazdan' : s < 60 ? s + ' sn sonra' : Math.round(s / 60) + ' dk sonra';
  }
  function clock(iso) {
    return new Date(iso).toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' });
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

  function refresh() {
    return call('GET', '/api/state').then(function (s) {
      state = s;
      render();
    }).catch(function () {
      $('#railStatus').textContent = 'Çırak kapalı';
      $('#railSub').textContent = 'Pencereyi kapatıp Çırak\'ı yeniden açın.';
    });
  }

  // ── sol ray
  function rail() {
    var s = state;
    var orb = $('#orb');
    var st, sub, cls;
    if (s.step !== 'ready') {
      cls = 'is-setup';
      st = 'Kuruluma 1 adım';
      if (s.step === 'source') st = view === 'source' && autoTried && !$('.searching') ? "Şefim'i gösterin" : 'Şefim aranıyor';
      if (s.step === 'pair') st = 'Menüye bağlanacak';
      sub = 'Birkaç dakikalık iş';
    } else if (s.problem) {
      cls = 'is-warn';
      st = 'Dikkat gerekiyor';
      sub = s.problem;
    } else {
      cls = 'is-ok' + (s.busy ? ' is-busy' : '');
      st = s.busy ? 'Gönderiliyor…' : 'Çalışıyor';
      sub = 'Son gönderim ' + ago(s.lastPushAt);
    }
    orb.className = 'orb ' + cls;
    $('#orbIcon').innerHTML = s.step !== 'ready' ? I.link : s.problem ? I.warn : I.check;
    $('#railStatus').textContent = st;
    $('#railSub').textContent = sub;
    $('#railFoot').innerHTML = esc(s.restaurant || 'Güzel Teknoloji') + ' · sürüm ' + esc(s.version);
  }

  function steps(now) {
    var names = ["Şefim'i bul", 'Menüne bağla', 'Hazır'];
    return '<ol class="steps">' + names.map(function (n, i) {
      var c = i < now ? 'is-done' : i === now ? 'is-now' : '';
      return '<li class="' + c + '"><b>' + (i < now ? I.check : i + 1) + '</b><span>' + n + '</span></li>';
    }).join('') + '</ol>';
  }

  // ── 1) Şefim'i bul
  function viewSource(searching, error) {
    return '<div class="wrap">' + steps(0) +
      '<h1>Önce <em>Şefim</em>\'i bulalım</h1>' +
      '<p class="lead">Çırak, Şefim\'in veritabanını yalnızca okur. Hiçbir şeyi değiştirmez, adisyonu yavaşlatmaz.</p>' +
      (searching
        ? '<div class="card searching">' + I.load.replace('<svg', '<svg width="26" height="26"') + '<div><h3>C:\\VEGA\\Sefim aranıyor…</h3><p>Şefim her bilgisayarda aynı yere kurulur.</p></div></div>'
        : '<label class="drop" id="drop" tabindex="0">' +
          '<span class="file">' + I.file + '</span>' +
          '<b>connectionstring.txt dosyasını buraya sürükleyin</b>' +
          '<small>Dosya <code>C:\\VEGA\\Sefim</code> klasöründe. Ya da <u>tıklayıp seçin</u>.</small>' +
          '<input type="file" id="pick" accept=".txt,text/plain" hidden />' +
          '</label>' +
          (error ? '<div class="msg warn">' + I.warn + '<span>' + esc(error) + '</span></div>' : '') +
          '<div class="row"><button class="btn" id="again">' + I.send + ' Tekrar ara</button></div>') +
      '</div>';
  }

  // ── 2) Menüye bağla
  function viewPair() {
    var s = state;
    return '<div class="wrap">' + steps(1) +
      '<h1>Şimdi <em>menüne</em> bağlayalım</h1>' +
      '<p class="lead">Yönetim panelinde <b>Ayarlar → Bağlantılar → Vega Şefim</b> bölümünden "Eşleştirme kodu al"a basın.</p>' +
      '<div class="row"><span class="chip">' + I.check + ' Şefim: ' + esc(s.source ? s.source.db : '') + '</span><button class="linkbtn" id="changeSource">değiştir</button></div>' +
      '<form class="card" id="pairForm" style="display:grid;gap:16px">' +
      '<label class="field code"><span>Eşleştirme kodu</span><input id="code" maxlength="9" autocomplete="off" spellcheck="false" placeholder="XXXX-XXXX" required /></label>' +
      '<label class="field"><span>Menü adresi</span><input id="server" value="' + esc(s.server) + '" spellcheck="false" inputmode="url" required /></label>' +
      '<div id="pairErr"></div>' +
      '<div class="row"><span class="grow"></span><button class="btn primary big" id="pairBtn" type="submit">' + I.link + ' Bağla</button></div>' +
      '</form></div>';
  }

  // ── 3) Gösterge
  function viewReady() {
    var s = state;
    var live = !s.problem;
    var head = s.problem
      ? '<h2>Bir sorun var</h2><p>' + esc(s.problem) + '</p>'
      : '<h2>Her şey yolunda</h2><p>Şefim\'de bir şey değişince menünüz en geç 1 dakikada güncellenir. ' +
        (s.nextAt && !s.busy ? 'Sonraki kontrol <span id="nextIn">' + until(s.nextAt) + '</span>.' : '') + '</p>';
    var log = (s.log || []).slice(0, 14).map(function (e) {
      return '<li class="' + esc(e.kind) + '"><i></i><span>' + esc(e.text) + '</span><time title="' + esc(new Date(e.at).toLocaleString('tr-TR')) + '">' + clock(e.at) + '</time></li>';
    }).join('');
    return '<div class="wrap">' +
      '<section class="hero"><div class="grow">' + head + '</div>' +
      '<button class="btn primary big" id="sync"' + (s.busy ? ' disabled' : '') + '>' + (s.busy ? I.load : I.send) + (s.busy ? ' Gönderiliyor' : ' Şimdi gönder') + '</button></section>' +
      '<div class="flow' + (live ? ' is-live' : '') + '">' +
      '<div class="node"><span>' + I.chef + '</span><div><b>Şefim</b><small>' + esc(s.source ? s.source.db : '') + '</small></div></div>' +
      '<div class="wire"><i></i></div>' +
      '<div class="node"><span><img src="/logo.svg" alt="" /></span><div><b>Çırak</b><small>' + esc(s.device) + '</small></div></div>' +
      '<div class="wire"><i></i></div>' +
      '<div class="node"><span>' + I.qr + '</span><div><b>' + esc(s.restaurant || 'QR Menü') + '</b><small>' + esc((s.server || '').replace(/^https?:\/\//, '')) + '</small></div></div>' +
      '</div>' +
      '<div class="stats">' +
      '<div class="stat"><small>Takip edilen ürün</small><b>' + (s.products || 0) + '</b><em>' + (s.filtered ? 'panelde seçilen gruplardan' : 'sistem grupları hariç') + '</em></div>' +
      '<div class="stat"><small>Menü grubu</small><b>' + (s.groups || 0) + '</b><em>Şefim\'de</em></div>' +
      '<div class="stat"><small>Son değişiklik</small><b id="lastChange" style="font-size:18px;padding-top:6px">' + esc(ago(s.lastChangeAt)) + '</b><em>' + esc(s.summary || 'Menü panelinden ayarlanır') + '</em></div>' +
      '</div>' +
      '<p class="section-title">Son olaylar</p>' +
      '<div class="card" style="padding:8px 18px">' + (log ? '<ul class="log">' + log + '</ul>' : '<p style="padding:10px 0">Henüz olay yok.</p>') + '</div>' +
      '<p class="section-title">Ayarlar</p>' +
      '<div class="card settings">' +
      '<div class="set"><div><b>Windows açılınca başlat</b><small>Kapalıysa bilgisayar her açıldığında Çırak\'ı elle açmanız gerekir.</small></div>' +
      '<button class="switch" id="autostart" role="switch" aria-checked="' + (s.autostart ? 'true' : 'false') + '" aria-label="Windows açılınca başlat"></button></div>' +
      '<div class="set"><div><b>Şefim</b><small>' + esc(s.source ? s.source.label + ' · ' + s.source.db : '') + '</small></div><button class="btn ghost" id="changeSource">Değiştir</button></div>' +
      '<div class="set"><div><b>Menü</b><small>' + esc((s.restaurant ? s.restaurant + ' · ' : '') + s.server) + '</small></div>' +
      (confirmKey === 'unlink'
        ? '<button class="btn ghost" data-cancel>Vazgeç</button><button class="btn danger" id="unlinkYes">Bağlantıyı kes</button>'
        : '<button class="btn ghost" id="unlink">Bağlantıyı kes</button>') + '</div>' +
      '<div class="set"><div><b>Teşhis</b><small>Destek için: hangi Şefim tabloları/sütunları bulundu (ürün bilgisi ve şifre içermez).</small></div><button class="btn ghost" id="diag">Teşhis çalıştır</button></div>' +
      (diagText ? '<details class="diag set" open><summary>Teşhis sonucu</summary><pre id="diagOut">' + esc(diagText) + '</pre><div class="row" style="margin-top:10px"><button class="btn ghost" id="copyDiag">Kopyala</button></div></details>' : '') +
      '<div class="set"><div><b>Çırak\'ı kaldır</b><small>Bu bilgisayardan siler. Menünüz olduğu gibi kalır.</small></div>' +
      (confirmKey === 'uninstall'
        ? '<button class="btn ghost" data-cancel>Vazgeç</button><button class="btn danger" id="uninstallYes">Evet, kaldır</button>'
        : '<button class="btn danger" id="uninstall">Kaldır</button>') + '</div>' +
      '</div></div>';
  }

  // Gösterge yalnızca gerçekten bir şey değişince yeniden çizilir; yoksa sadece süre yazıları güncellenir
  // (eskiden her 2 sn'de tüm sayfa çiziliyordu: kaydırma sıfırlanıyor, tıklamalar kaçıyordu).
  var lastKey = '';
  function readyKey(s) {
    return JSON.stringify([s.problem, s.busy, s.products, s.groups, s.filtered, s.summary, s.autostart, s.source, s.restaurant, s.server, s.device, !!s.nextAt,
      (s.log || []).slice(0, 14).map(function (e) { return e.at + e.text; }), confirmKey, diagText]);
  }
  function updateLive() {
    var n = document.getElementById('nextIn');
    if (n && state.nextAt) n.textContent = until(state.nextAt);
    var c = document.getElementById('lastChange');
    if (c) c.textContent = ago(state.lastChangeAt);
  }

  function render() {
    if (!state) return;
    rail();
    var next = state.step;
    // Form doldururken (kod yazarken) ekranı yeniden çizme
    if (next === view && next === 'pair') return;
    if (next === 'source' && !autoTried) {
      autoTried = true;
      view = 'source';
      main.innerHTML = viewSource(true);
      call('POST', '/api/source/auto').then(function (r) {
        if (!r.found) throw new Error(r.message);
        toast('Şefim bulundu!');
        return refresh();
      }).catch(function (e) {
        main.innerHTML = viewSource(false, e.message);
        bindSource();
      });
      return;
    }
    if (next === 'source') {
      if (view !== 'source') {
        view = 'source';
        main.innerHTML = viewSource(false);
        bindSource();
      }
      return;
    }
    if (next === 'pair') {
      view = 'pair';
      main.innerHTML = viewPair();
      bindPair();
      return;
    }
    var key = readyKey(state);
    if (view === 'ready' && key === lastKey) {
      updateLive();
      return;
    }
    lastKey = key;
    var keepScroll = main.scrollTop;
    var keepWindow = window.scrollY;
    var focus = document.activeElement && document.activeElement.id;
    view = 'ready';
    main.innerHTML = viewReady();
    main.scrollTop = keepScroll;
    window.scrollTo(0, keepWindow);
    if (focus && document.getElementById(focus)) document.getElementById(focus).focus();
    bindReady();
  }

  // ── olaylar
  function sendText(text) {
    if (pending) return;
    pending = true;
    main.innerHTML = viewSource(true);
    call('POST', '/api/source/text', { text: text }).then(function (r) {
      toast('Şefim bağlandı: ' + r.database + ' · ' + Number(r.records).toLocaleString('tr-TR') + ' kayıt');
      view = '';
      return refresh();
    }).catch(function (e) {
      view = 'source';
      main.innerHTML = viewSource(false, e.message);
      bindSource();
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
  function bindSource() {
    var drop = $('#drop');
    var pick = $('#pick');
    if (pick) pick.addEventListener('change', function () { readFile(pick.files[0]); });
    if (drop) drop.addEventListener('keydown', function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); pick.click(); } });
    var again = $('#again');
    if (again) again.addEventListener('click', function () { autoTried = false; view = ''; render(); });
  }
  function bindPair() {
    var code = $('#code');
    code.focus();
    code.addEventListener('input', function () {
      var raw = code.value.toUpperCase().replace(/[^A-Z0-9]/g, '').slice(0, 8);
      code.value = raw.length > 4 ? raw.slice(0, 4) + '-' + raw.slice(4) : raw;
    });
    $('#changeSource').addEventListener('click', forgetSource);
    $('#pairForm').addEventListener('submit', function (e) {
      e.preventDefault();
      var btn = $('#pairBtn');
      btn.disabled = true;
      btn.innerHTML = I.load + ' Bağlanıyor';
      $('#pairErr').innerHTML = '';
      call('POST', '/api/pair', { code: code.value, server: $('#server').value }).then(function (r) {
        toast((r.restaurant || 'Menü') + ' ile bağlandı! İlk gönderim yapılıyor…');
        view = '';
        return refresh();
      }).catch(function (err) {
        $('#pairErr').innerHTML = '<div class="msg err">' + I.warn + '<span>' + esc(err.message) + '</span></div>';
        btn.disabled = false;
        btn.innerHTML = I.link + ' Bağla';
      });
    });
  }
  function forgetSource() {
    call('POST', '/api/source/forget').then(function () {
      autoTried = true;
      view = '';
      return refresh();
    });
  }
  function bindReady() {
    var on = function (id, fn) { var el = document.getElementById(id); if (el) el.addEventListener('click', fn); };
    on('sync', function () {
      state.busy = true;
      render();
      call('POST', '/api/sync').then(function (s) { state = s; render(); toast(s.problem ? s.problem : 'Gönderildi.', !!s.problem); }).catch(function (e) { toast(e.message, true); refresh(); });
    });
    on('autostart', function () {
      call('POST', '/api/autostart', { on: !state.autostart }).then(function (s) { state = s; render(); });
    });
    on('changeSource', forgetSource);
    on('unlink', function () { confirmKey = 'unlink'; render(); });
    on('uninstall', function () { confirmKey = 'uninstall'; render(); });
    on('unlinkYes', function () {
      confirmKey = '';
      call('POST', '/api/unlink').then(function () { toast('Bağlantı kesildi. Panelden de bağlantıyı kesmeyi unutmayın.'); view = ''; return refresh(); });
    });
    on('uninstallYes', function () {
      call('POST', '/api/uninstall').then(function () {
        main.innerHTML = '<div class="wrap"><h1>Çırak kaldırıldı</h1><p class="lead">Bu pencereyi kapatabilirsiniz. Menünüz olduğu gibi duruyor.</p></div>';
        clearInterval(timer);
      });
    });
    on('diag', function () {
      var b = $('#diag');
      b.disabled = true;
      b.innerHTML = I.load + ' Çalışıyor';
      call('GET', '/api/diagnose').then(function (d) {
        diagText = JSON.stringify(d, null, 2);
        render();
      }).catch(function (e) { toast(e.message, true); render(); });
    });
    on('copyDiag', function () {
      navigator.clipboard.writeText(diagText).then(function () { toast('Teşhis kopyalandı.'); });
    });
    Array.prototype.forEach.call(document.querySelectorAll('[data-cancel]'), function (b) {
      b.addEventListener('click', function () { confirmKey = ''; render(); });
    });
  }

  // ── pencerenin her yerine sürükle-bırak
  var depth = 0;
  window.addEventListener('dragenter', function (e) { e.preventDefault(); depth++; $('#veil').className = 'veil is-on'; });
  window.addEventListener('dragover', function (e) { e.preventDefault(); });
  window.addEventListener('dragleave', function () { depth = Math.max(0, depth - 1); if (!depth) $('#veil').className = 'veil'; });
  window.addEventListener('drop', function (e) {
    e.preventDefault();
    depth = 0;
    $('#veil').className = 'veil';
    var f = e.dataTransfer && e.dataTransfer.files && e.dataTransfer.files[0];
    if (!f) return;
    if (state && state.step === 'ready') {
      // Çalışırken bırakılırsa Şefim bağlantısını yeniler (ör. şifre değişti)
      readFileRenew(f);
    } else readFile(f);
  });
  function readFileRenew(f) {
    view = 'source';
    readFile(f);
  }

  refresh();
  var timer = setInterval(function () { if (!pending) refresh(); }, 2000);
})();
