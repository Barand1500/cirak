// Taslakların ekran görüntüsü: node design/konseptler/cek.mjs <playwright/index.mjs>
import path from 'node:path';
import fs from 'node:fs';
import { fileURLToPath, pathToFileURL } from 'node:url';
const dir = path.dirname(fileURLToPath(import.meta.url));
const { chromium } = await import(pathToFileURL(process.argv[2]).href);
const b = await chromium.launch({ executablePath: 'C:/Program Files/Google/Chrome/Application/chrome.exe' });
const p = await b.newPage({ viewport: { width: 1060, height: 720 }, deviceScaleFactor: 1.5 });
for (const f of fs.readdirSync(dir).filter((x) => x.endsWith('.html')).sort()) {
  await p.goto(pathToFileURL(path.join(dir, f)).href);
  await p.waitForTimeout(300);
  await p.screenshot({ path: path.join(dir, f.replace('.html', '.png')) });
  console.log(f.replace('.html', '.png'));
}
await b.close();
