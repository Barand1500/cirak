// Çırak penceresinin ekran görüntüleri: Şefim'i bul → menüye bağla → gösterge (geniş + dar pencere).
// Çalıştırma: node tests/ui-shots.mjs <playwright/index.mjs yolu>
import path from 'node:path';
import fs from 'node:fs';
import { spawn } from 'node:child_process';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { startMockMenu } from './mock-menu.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const shots = path.join(here, 'shots');
fs.mkdirSync(shots, { recursive: true });
const { chromium } = await import(pathToFileURL(process.argv[2]).href);
const { base, close } = await startMockMenu();
const { code } = await (await fetch(base + '/api/admin/sefim/pair-code', { method: 'POST' })).json();

const child = spawn(path.join(here, 'bin/Release/net48/Cirak.Tests.exe'), ['ui', base, code], { stdio: ['pipe', 'pipe', 'inherit'] });
let buf = '';
const waitFor = (word) =>
  new Promise((resolve) => {
    const check = () => {
      const m = buf.match(new RegExp(word + '\\s*(\\S*)'));
      if (m) {
        buf = buf.slice(buf.indexOf(m[0]) + m[0].length);
        resolve(m[1]);
      } else setTimeout(check, 50);
    };
    check();
  });
child.stdout.on('data', (d) => (buf += d));
const port = await waitFor('PORT');
const url = `http://127.0.0.1:${port}/`;

const b = await chromium.launch({ executablePath: 'C:/Program Files/Google/Chrome/Application/chrome.exe' });
const errs = [];
async function shoot(name, prep) {
  for (const [tag, w, h] of [['wide', 1060, 780], ['narrow', 400, 760]]) {
    const p = await b.newPage({ viewport: { width: w, height: h } });
    p.on('pageerror', (e) => errs.push(name + ': ' + e.message));
    p.on('console', (m) => m.type() === 'error' && errs.push(name + ': ' + m.text()));
    await p.goto(url);
    await p.waitForSelector('#splash', { state: 'detached', timeout: 8000 });
    await prep(p);
    await p.waitForTimeout(700);
    await p.screenshot({ path: path.join(shots, `${name}-${tag}.png`), fullPage: tag === 'narrow' });
    const overflow = await p.evaluate(() => document.documentElement.scrollWidth > innerWidth);
    console.log(name, tag, 'taşma', overflow);
    await p.close();
  }
}
// Açılış animasyonu (ortasında)
{
  const p = await b.newPage({ viewport: { width: 1060, height: 780 } });
  await p.goto(url);
  await p.waitForTimeout(1350);
  await p.screenshot({ path: path.join(shots, '0-acilis.png') });
  await p.close();
}
await shoot('1-sefim', (p) => p.waitForSelector('#drop'));
child.stdin.write('\n');
await waitFor('STEP');
await shoot('2-bagla', async (p) => {
  await p.waitForSelector('#code');
  await p.fill('#code', 'k7pq4xmb');
  await p.dispatchEvent('#code', 'input');
});
child.stdin.write('\n');
await waitFor('STEP');
await shoot('3-gosterge', (p) => p.waitForSelector('.stats'));

// Kurye yolda (Şimdi gönder) + diğer sekmeler
{
  const p = await b.newPage({ viewport: { width: 1060, height: 780 } });
  p.on('pageerror', (e) => errs.push('sekme: ' + e.message));
  await p.goto(url);
  await p.waitForSelector('#splash', { state: 'detached', timeout: 8000 });
  await p.click('#sync');
  await p.waitForTimeout(2300);
  await p.screenshot({ path: path.join(shots, '4-kurye-yolda.png') });
  await p.waitForTimeout(3500);
  for (const t of ['olaylar', 'sefim', 'ayarlar']) {
    await p.click(`.nav [data-go="${t}"]`);
    await p.waitForTimeout(450);
    await p.screenshot({ path: path.join(shots, `5-${t}.png`) });
  }
  await p.close();
}

// Gösterge kendini sürekli yeniden çizmemeli: kaydırma ve öğeler yerinde kalmalı
for (const [tag, w, h, scroller] of [['wide', 1060, 600, 'main'], ['narrow', 400, 700, 'window']]) {
  const p = await b.newPage({ viewport: { width: w, height: h } });
  await p.goto(url);
  await p.waitForSelector('#splash', { state: 'detached', timeout: 8000 });
  await p.waitForSelector('.stats');
  await p.waitForTimeout(2500);
  const before = await p.evaluate((sc) => {
    const el = sc === 'main' ? document.querySelector('main') : document.scrollingElement;
    el.scrollTop = 400;
    document.getElementById('autostart').dataset.mark = 'ayni';
    return el.scrollTop;
  }, scroller);
  await p.waitForTimeout(6500);
  const after = await p.evaluate((sc) => {
    const el = sc === 'main' ? document.querySelector('main') : document.scrollingElement;
    return { top: el.scrollTop, same: document.getElementById('autostart')?.dataset.mark === 'ayni', next: document.getElementById('nextIn')?.textContent };
  }, scroller);
  console.log('kararlılık', tag, 'kaydırma', before, '→', after.top, 'yeniden çizilmedi', after.same, 'sayaç', after.next);
  if (before !== after.top || !after.same) errs.push(`kararlılık ${tag}: sayfa kendini yeniledi`);
  await p.close();
}
child.stdin.write('\n');
await b.close();
close();
console.log('hatalar', JSON.stringify(errs));
