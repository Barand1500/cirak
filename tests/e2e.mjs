// Uçtan uca: qr-menu backend'in GERÇEK /api/sefim kodu (bellek içi veritabanıyla) + derlenmiş Cirak.Tests.exe.
// Çalıştırma: node tests/e2e.mjs   (önce: dotnet build tests -c Release)
import assert from 'node:assert/strict';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { startMockMenu } from './mock-menu.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const { base, tables, close } = await startMockMenu();

try {
  const { code } = await (await fetch(base + '/api/admin/sefim/pair-code', { method: 'POST' })).json();
  // Sipariş yönü açık + Şefim'e yazılmayı bekleyen iki sipariş (biri yazılacak, biri Şefim'de reddedilecek)
  const link0 = tables.sefimLink[0];
  link0.settings = { ...link0.settings, orders: { enabled: true } };
  const line = { pid: 41, name: 'AYRAN', c1: -1, c2: -1, options: '', price: 45, qty: 2, comment: 'Buzlu' };
  for (const id of [1, 2]) tables.sefimOrder.push({ id, restaurantId: 1, requestId: id, tableNumber: '5', groupSlug: 'salon', sefimTable: id === 1 ? 'S-5' : 'YOK', status: 'pending', payload: { lines: [line], print: true, computerName: '' }, error: null, tries: 0, createdAt: new Date(), sentAt: null, sefimBillId: null });

  const exe = path.join(here, 'bin/Release/net48/Cirak.Tests.exe');
  // Çırak'ı ayrı süreçte çalıştır (sunucu bu süreçte kalır)
  const child = await new Promise((resolve) => {
    const p = spawn(exe, ['e2e', base, code], { stdio: ['ignore', 'pipe', 'pipe'] });
    let text = '';
    p.stdout.on('data', (d) => (text += d));
    p.stderr.on('data', (d) => (text += d));
    p.on('close', (status) => resolve({ status, text }));
  });
  process.stdout.write(child.text);
  assert.equal(child.status, 0, 'Çırak tarafı başarısız');
  assert.ok(child.text.includes('E2E_DONE'));

  // Sunucu tarafında menü gerçekten oluştu mu?
  const names = tables.product.map((p) => p.i18n.tr.name).sort((a, b) => a.localeCompare(b, 'tr'));
  assert.deepEqual(names, ['Ayran', 'Pizza', 'Soğuk Çay', 'Tavuk Döner']);
  assert.equal(tables.product.find((p) => p.i18n.tr.name === 'Ayran').price, 50, 'son fiyat menüde');
  const pizza = tables.product.find((p) => p.i18n.tr.name === 'Pizza');
  assert.deepEqual(pizza.optionGroups.map((g) => g.name), ['Porsiyon', 'Boy', 'Çeşit', 'Soslar']);
  assert.deepEqual(pizza.optionGroups.slice(1, 3).map((g) => g.parentOptionId), pizza.optionGroups[0].options.map((o) => o.id));
  assert.equal(pizza.price, 0);
  assert.deepEqual(tables.group.map((g) => g.i18n.tr.name).sort(), ['Klasik Dürümler', 'Pizzalar', 'İçecekler'].sort());
  const link = tables.sefimLink[0];
  assert.equal(link.device?.length > 0, true, 'cihaz adı kaydedildi');
  assert.equal(link.bridgeNote, 'Çırak bu bilgisayarda kapatıldı.', 'kapanırken panele haber verildi');
  assert.equal(link.bridgeVersion, '1.0.0', 'testler kendi derlemesinin sürümünü bildirir');
  const [sent, refused] = tables.sefimOrder;
  assert.equal(sent.status, 'sent', "sipariş Şefim'e düştü olarak işaretlendi");
  assert.equal(sent.sefimBillId, 233504, 'Şefim adisyon numarası kaydedildi');
  assert.equal(refused.status, 'failed', 'Şefim reddedince elle girilsin diye işaretlenir');
  assert.match(refused.error, /masa/);
  console.log('menü: ' + names.join(', '));
  console.log('Çırak uçtan uca testi geçti');
} finally {
  close();
}
