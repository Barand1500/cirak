// Sahte menü sunucusu: qr-menu backend'in GERÇEK /api/sefim kodu + bellek içi veritabanı.
// e2e.mjs ve ui-shots.mjs kullanır.
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { createRequire } from 'node:module';

export async function startMockMenu() {
  const backend = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../qr-menu/backend');
  const req = createRequire(path.join(backend, 'package.json'));
  const { build } = req('esbuild');
  const express = req('express');

  const out = path.join(backend, 'node_modules/.garson-check/cirak-e2e.mjs');
  await build({
    entryPoints: [path.join(backend, 'src/routes/sefim.ts')],
    outfile: out,
    bundle: true,
    platform: 'node',
    format: 'esm',
    packages: 'external',
    logLevel: 'error',
    banner: { js: "import { createRequire } from 'node:module'; const require = createRequire(import.meta.url);" },
    plugins: [
      {
        name: 'memory-db',
        setup(b) {
          b.onResolve({ filter: /\/prisma\.js$/ }, () => ({ path: 'prisma', namespace: 'test' }));
          b.onResolve({ filter: /\/lib\/auth\.js$/ }, () => ({ path: 'auth', namespace: 'test' }));
          b.onLoad({ filter: /.*/, namespace: 'test' }, (a) => ({
            loader: 'js',
            contents:
              a.path === 'prisma'
                ? 'export const prisma = globalThis.__db;'
                : 'export const authRequired=(req,res,next)=>{req.user={userId:1,restaurantId:1};next();};export const getRestaurantId=async req=>req.user?.restaurantId??null;',
          }));
        },
      },
    ],
  });

  // ── bellek içi Prisma (backend/tests/sefim-link.test.mjs ile aynı yaklaşım)
  const tables = { sefimLink: [], sefimMap: [], group: [], product: [], currency: [{ id: 1, code: 'TRY', isActive: true }], restaurant: [{ id: 1, name: 'Test Dürüm' }], sefimOrder: [] };
  let seq = 100;
  const clone = (v) => (v === undefined ? v : JSON.parse(JSON.stringify(v)));
  const matches = (row, where = {}) =>
    Object.entries(where).every(([k, v]) => {
      if (k === 'restaurantId_kind_sefimKey') return row.restaurantId === v.restaurantId && row.kind === v.kind && row.sefimKey === v.sefimKey;
      if (k === 'restaurantId_requestId') return row.restaurantId === v.restaurantId && row.requestId === v.requestId;
      if (v && typeof v === 'object' && 'gt' in v) return row[k] > v.gt;
      if (v && typeof v === 'object' && !(v instanceof Date) && 'lt' in v) return row[k] < v.lt;
      return row[k] === v;
    });
  const pick = (row, select) => (select ? Object.fromEntries(Object.keys(select).map((k) => [k, row[k]])) : row);
  const applyData = (row, data) => {
    for (const [k, v] of Object.entries(data)) {
      if (v && typeof v === 'object' && 'increment' in v) row[k] = (row[k] || 0) + v.increment;
      else if (k === 'group' && v?.connect) row.groupId = v.connect.id;
      else row[k] = v instanceof Date ? v : clone(v);
    }
  };
  function model(name, defaults = () => ({})) {
    const rows = tables[name];
    return {
      findUnique: async ({ where, select, include }) => {
        const r = rows.find((x) => matches(x, where));
        if (!r) return null;
        const res = { ...pick(r, select) };
        if (include?.restaurant) res.restaurant = tables.restaurant[0];
        return res;
      },
      findMany: async ({ where, select, take } = {}) => rows.filter((x) => matches(x, where)).slice(0, take ?? Infinity).map((r) => pick(r, select)),
      findFirst: async ({ where } = {}) => rows.find((x) => matches(x, where)) || null,
      create: async ({ data }) => {
        const row = { ...defaults(), ...clone(data) };
        if (row.id == null && name !== 'sefimLink') row.id = ++seq;
        rows.push(row);
        return row;
      },
      update: async ({ where, data }) => {
        const r = rows.find((x) => matches(x, where));
        applyData(r, data);
        return r;
      },
      updateMany: async ({ where, data }) => {
        const hit = rows.filter((x) => matches(x, where));
        hit.forEach((r) => applyData(r, data));
        return { count: hit.length };
      },
      upsert: async ({ where, create, update }) => {
        const r = rows.find((x) => matches(x, where));
        if (r) return applyData(r, update), r;
        const row = { id: ++seq, ...clone(create) };
        rows.push(row);
        return row;
      },
      aggregate: async ({ where }) => {
        const hit = rows.filter((x) => matches(x, where));
        return { _max: { sortOrder: hit.length ? Math.max(...hit.map((x) => x.sortOrder || 0)) : null } };
      },
    };
  }
  const db = {
    sefimLink: model('sefimLink', () => ({ bridgeNote: null, bridgeVersion: null, settingsVer: 1, tokenHash: null, pairHash: null, snapshot: null, snapshotHash: null, appliedKey: null })),
    sefimMap: model('sefimMap', () => ({ hiddenBySync: false, sefimGroup: null })),
    group: model('group'),
    product: model('product', () => ({ isActive: true, optionGroups: [] })),
    currency: model('currency'),
    sefimOrder: model('sefimOrder'),
  };
  db.$transaction = async (fn) => fn(db);
  globalThis.__db = db;

  const { sefimAdminRouter, sefimBridgeRouter } = await import(pathToFileURL(out).href);
  const app = express();
  app.use(express.json({ limit: '10mb' }));
  app.use('/api/admin/sefim', sefimAdminRouter);
  app.use('/api/sefim', sefimBridgeRouter);
  const server = app.listen(0, '127.0.0.1');
  await new Promise((r) => server.once('listening', r));
  const base = `http://127.0.0.1:${server.address().port}`;

  return { base, tables, close: () => server.close() };
}
