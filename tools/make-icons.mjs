// ui/logo.svg → assets/cirak.ico (16–256 px) + tepsi simgeleri (renkli/gri).
// Çalıştırma: node tools/make-icons.mjs <playwright modül yolu>
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const pw = process.argv[2];
if (!pw) throw new Error('Kullanım: node tools/make-icons.mjs <playwright/index.mjs yolu>');
const { chromium } = await import(pathToFileURL(pw).href);
const svg = fs.readFileSync(path.join(root, 'ui/logo.svg'), 'utf8');
const gray = svg.replace('#F0784C', '#8A93A6').replace('#D64F2B', '#5B6476');

const b = await chromium.launch({ executablePath: 'C:/Program Files/Google/Chrome/Application/chrome.exe' });
const page = await b.newPage();
async function png(src, size) {
  await page.setViewportSize({ width: size, height: size });
  await page.setContent(`<html><body style="margin:0;background:transparent">${src.replace('<svg ', `<svg width="${size}" height="${size}" `)}</body></html>`);
  return page.screenshot({ omitBackground: true, clip: { x: 0, y: 0, width: size, height: size } });
}
const sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
const frames = [];
for (const s of sizes) frames.push({ s, data: await png(svg, s) });
fs.mkdirSync(path.join(root, 'assets'), { recursive: true });
fs.writeFileSync(path.join(root, 'assets/tray-32.png'), await png(svg, 32));
fs.writeFileSync(path.join(root, 'assets/tray-32-off.png'), await png(gray, 32));
fs.writeFileSync(path.join(root, 'assets/logo-256.png'), frames.at(-1).data);
await b.close();

// ICO: PNG sıkıştırılmış kareler (Windows Vista ve sonrası)
const header = Buffer.alloc(6);
header.writeUInt16LE(0, 0);
header.writeUInt16LE(1, 2);
header.writeUInt16LE(frames.length, 4);
const dir = Buffer.alloc(16 * frames.length);
let offset = 6 + dir.length;
frames.forEach((f, i) => {
  const o = i * 16;
  dir.writeUInt8(f.s >= 256 ? 0 : f.s, o);
  dir.writeUInt8(f.s >= 256 ? 0 : f.s, o + 1);
  dir.writeUInt8(0, o + 2);
  dir.writeUInt8(0, o + 3);
  dir.writeUInt16LE(1, o + 4);
  dir.writeUInt16LE(32, o + 6);
  dir.writeUInt32LE(f.data.length, o + 8);
  dir.writeUInt32LE(offset, o + 12);
  offset += f.data.length;
});
fs.writeFileSync(path.join(root, 'assets/cirak.ico'), Buffer.concat([header, dir, ...frames.map((f) => f.data)]));
console.log('simgeler hazır:', sizes.join(', '));
