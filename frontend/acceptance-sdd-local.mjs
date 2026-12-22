import assert from 'node:assert/strict'
import { execFileSync, spawnSync } from 'node:child_process'
import { closeSync, openSync, statSync } from 'node:fs'
import { performance } from 'node:perf_hooks'
import { join } from 'node:path'

const { REUSE_SDD_SCHEMA: schema, REUSE_SDD_BACKUP_DIR: directory, REUSE_MYSQL_TEST_CLI: mysql, REUSE_MYSQL_DUMP: dump } = process.env
assert.match(schema ?? '', /^reuse_sdd_[a-f0-9]{12}$/)
assert.ok(directory && mysql && dump && process.env.MYSQL_PWD, 'Configure the isolated MySQL test environment.')
const restored = schema + '_restore'
const mysqlArgs = ['--host=127.0.0.1', '--user=root', '--ssl-mode=REQUIRED']
const base = 'http://127.0.0.1:5068'
function sql(statement, database = schema) {
  return execFileSync(mysql, [...mysqlArgs, '--batch', '--skip-column-names', '--database=' + database],
    { encoding: 'utf8', input: statement + ';\n' }).trim()
}
async function get(path, cookie) {
  const response = await fetch(base + path, { headers: cookie ? { Cookie: cookie } : {}, signal: AbortSignal.timeout(10000) })
  assert.equal(response.status, 200, path)
  return response
}
const owner = crypto.randomUUID()
const other = crypto.randomUUID()
const now = 'UTC_TIMESTAMP(6)'
assert.equal(sql('SELECT COUNT(*) FROM Listings'), '0', 'Only a fresh fixture schema is supported.')
assert.equal(sql('SELECT COUNT(*) FROM SharingRequests'), '0')
const listings = Array.from({ length: 200 }, (_, i) => {
  const type = ['Borrow', 'Donate', 'Exchange'][i % 3]
  const title = `Calculator fixture ${String(i + 1).padStart(3, '0')}`
  return `('${owner}','${title}','Academic calculator for acceptance testing','Calculators','Good condition','${type}','Fixture owner','Shah Alam','/assets/calculator.png',1,0,0,${now})`
})
sql(`INSERT INTO Listings
  (OwnerId, Title, Description, Category, \`Condition\`, SharingType, OwnerName, Campus, ImageUrl, IsAvailable, IsWithdrawn, IsDemo, CreatedAtUtc)
  VALUES ${listings.join(',')}`)

const rows = [
  ['Borrow', 'Completed', 0, 10], ['Borrow', 'Completed', 0, null],
  ['Donate', 'Completed', 0, 20], ['Donate', 'Completed', 0, 0],
  ['Exchange', 'Completed', 0, 30], ['Exchange', 'Completed', 0, null],
  ['Borrow', 'Completed', 0, 5],
  ['Borrow', 'Completed', 1, 100], ['Donate', 'Completed', 1, null], ['Exchange', 'Completed', 1, 50],
  ['Borrow', 'Pending', 0, 999], ['Donate', 'Approved', 1, 999],
]
sql(`INSERT INTO SharingRequests
  (ListingId, OfferedItemId, OwnerId, RequesterId, SharingType, Status, IsDemo, EstimatedSavingsRm, UpdatedAtUtc)
  VALUES ${rows.map(([type, status, demo, estimate], i) =>
    `(${i + 1},${type === 'Exchange' ? 100 + i : 'NULL'},'${owner}','${other}','${type}','${status}',${demo},${estimate ?? 'NULL'},${now})`).join(',')}`)

const totals = await (await get('/api/dashboard/sustainability')).json()
assert.deepEqual(totals, {
  borrowings: 3, donations: 2, exchanges: 2, itemsReused: 9, estimatedSavingsRm: 65,
  demo: { borrowings: 1, donations: 1, exchanges: 1, itemsReused: 4, estimatedSavingsRm: 150 },
})
const dashboard = await (await get('/sustainability')).text()
assert.match(dashboard, /Demonstration data/)
assert.match(dashboard, /9 items reused/)
assert.match(dashboard, /4 sample items reused/)
console.log('TS-20 PASS: 10 completed transactions split correctly; 2 incomplete rows and missing estimates were excluded from savings.')

async function load(label, path) {
  // Warm the endpoint before measuring four batches of ten simultaneous requests.
  await get(path)
  const durations = []
  for (let batch = 0; batch < 4; batch++) {
    durations.push(...await Promise.all(Array.from({ length: 10 }, async () => {
      const start = performance.now()
      const response = await get(path)
      assert.equal(response.headers.get('X-Total-Count'), '200')
      assert.equal((await response.json()).length, 20)
      return performance.now() - start
    })))
  }
  const under = durations.filter(ms => ms <= 3000).length
  assert.ok(under >= 38, `${label}: only ${under}/40 met 3000 ms`)
  const p95 = [...durations].sort((a, b) => a - b)[37]
  console.log(`TS-23 ${label} PASS: ${under}/40 within 3 seconds; p95 ${Math.round(p95)} ms, max ${Math.round(Math.max(...durations))} ms.`)
}
await load('catalogue', '/api/items?page=1')
await load('keyword search', '/api/items?page=1&search=calculator')

const tables = ['Accounts', 'Listings', 'SharingRequests', 'ListingReports', 'RequestAuditEntries',
  'AccountModerationEvents', '__EFMigrationsHistory']
const fingerprint = database => tables.map(table => ({
  table, count: sql('SELECT COUNT(*) FROM ' + table, database),
  checksum: sql('CHECKSUM TABLE ' + table, database).split('\t').at(-1),
}))
const original = fingerprint(schema)
const destination = join(directory, schema + '.sql')
execFileSync(dump, [...mysqlArgs, '--single-transaction', '--no-tablespaces', '--set-gtid-purged=OFF',
  '--result-file=' + destination, schema], { stdio: 'pipe' })
const backupAgeMs = Date.now() - statSync(destination).mtimeMs
assert.ok(backupAgeMs >= 0 && backupAgeMs < 24 * 60 * 60 * 1000)
const start = performance.now()
sql(`CREATE DATABASE ${restored} CHARACTER SET utf8mb4`)
const input = openSync(destination, 'r')
try {
  const restore = spawnSync(mysql, [...mysqlArgs, '--database=' + restored], {
    stdio: [input, 'pipe', 'pipe'], encoding: 'utf8',
  })
  assert.equal(restore.status, 0, restore.stderr)
} finally { closeSync(input) }
assert.deepEqual(fingerprint(restored), original)
const elapsed = performance.now() - start
assert.ok(elapsed < 2 * 60 * 60 * 1000)
console.log(`TS-24 restore drill PASS: fresh backup, ${tables.length} matching table counts/checksums, restore and verification ${Math.round(elapsed)} ms.`)
