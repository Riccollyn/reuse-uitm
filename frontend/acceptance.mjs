import assert from 'node:assert/strict'
import { readFile } from 'node:fs/promises'
import { execFileSync } from 'node:child_process'

const base = process.env.REUSE_TEST_URL ?? 'http://127.0.0.1:5068'
const run = crypto.randomUUID()
const photo = new Blob([await readFile(new URL('./public/assets/textbooks.png', import.meta.url))], { type: 'image/png' })

async function call(path, expected, { method = 'GET', data, cookie } = {}) {
  const headers = new Headers()
  if (cookie) headers.set('Cookie', cookie)
  if (data && !(data instanceof FormData)) headers.set('Content-Type', 'application/json')
  const response = await fetch(new URL('/api/' + path, base), {
    method, headers, body: data instanceof FormData ? data : JSON.stringify(data),
  })
  assert.equal(response.status, expected, `${method} ${path} returned ${response.status}`)
  return response
}

async function student(role) {
  const credentials = { email: `${role}-${run}@example.com`, password: 'Scenario-test-2026' }
  await call('account/register', 204, { method: 'POST', data: { ...credentials, displayName: role } })
  const response = await call('account/login', 204, { method: 'POST', data: credentials })
  const cookie = response.headers.get('Set-Cookie').split(';')[0]
  await call('account/me', 200, { cookie })
  return cookie
}

async function publish(cookie, sharingType) {
  const form = new FormData()
  for (const [key, value] of Object.entries({
    title: `${sharingType} ${run}`, category: 'Textbooks', condition: 'Good condition', campus: 'Shah Alam', sharingType,
  })) form.set(key, value)
  form.set('photo', photo, 'listing.png')
  return (await call('items', 201, { method: 'POST', cookie, data: form })).json()
}

const owner = await student('owner')
const requester = await student('requester')
const secondRequester = await student('second-requester')
const borrow = await publish(owner, 'Borrow')
assert.equal((await fetch(new URL(borrow.imageUrl, base))).status, 200)
const results = await call(`items?semantic=true&search=${encodeURIComponent(run)}`, 200)
assert.equal(results.headers.get('X-Search-Mode'), 'keyword')
assert.ok((await results.json()).some(listing => listing.id === borrow.id))
const firstPage = await call('items?page=1', 200)
const total = Number(firstPage.headers.get('X-Total-Count'))
const firstItems = await firstPage.json()
assert.equal(firstItems.length, Math.min(total, 20))
if (total > 20) {
  const secondItems = await (await call('items?page=2', 200)).json()
  assert.equal(secondItems.length, Math.min(total - 20, 20))
  assert.ok(secondItems.every(item => !firstItems.some(first => first.id === item.id)))
}

const contested = await publish(owner, 'Borrow')
const competing = await Promise.all([requester, secondRequester].map(async cookie =>
  (await call('requests', 201, { method: 'POST', cookie, data: { listingId: contested.id } })).json()))
const approvals = await Promise.all(competing.map(async request =>
  (await fetch(new URL('/api/requests/' + request.id, base), {
    method: 'PATCH',
    headers: { Cookie: owner, 'Content-Type': 'application/json' },
    body: JSON.stringify({
      status: 'Approved', collectionPlan: 'Library',
      collectionAt: new Date(Date.now() + 86400000), returnDueAt: new Date(Date.now() + 172800000),
    }),
  })).status))
assert.deepEqual(approvals.sort(), [200, 409])
const contestedHistory = (await (await call('requests', 200, { cookie: owner })).json())
  .filter(request => request.listingId === contested.id)
assert.deepEqual(contestedHistory.map(request => request.status).sort(), ['Approved', 'Pending'])
assert.equal((await (await call('items/' + contested.id, 200)).json()).isAvailable, false)

async function exchangeRequest(target, offered) {
  return (await call('requests', 201, {
    method: 'POST', cookie: requester, data: { listingId: target.id, offeredItemId: offered.id },
  })).json()
}

const approveExchange = request => fetch(new URL('/api/requests/' + request.id, base), {
  method: 'PATCH',
  headers: { Cookie: owner, 'Content-Type': 'application/json' },
  body: JSON.stringify({
    status: 'Approved', collectionPlan: 'Campus library', collectionAt: new Date(Date.now() + 86400000),
  }),
})
const available = async listing => (await (await call('items/' + listing.id, 200)).json()).isAvailable

const offeredOnce = await publish(requester, 'Exchange')
const targets = [await publish(owner, 'Exchange'), await publish(owner, 'Exchange')]
const exchangeRace = await Promise.all(targets.map(target => exchangeRequest(target, offeredOnce)))
const decisions = await Promise.all(exchangeRace.map(async request => (await approveExchange(request)).status))
assert.deepEqual([...decisions].sort(), [200, 409])
assert.equal(await available(offeredOnce), false)
const exchangeHistory = await (await call('requests', 200, { cookie: owner })).json()
for (const [index, request] of exchangeRace.entries()) {
  assert.equal(await available(targets[index]), decisions[index] === 409)
  assert.equal(exchangeHistory.find(row => row.id === request.id).status, decisions[index] === 200 ? 'Approved' : 'Pending')
}
console.log('Competing exchange approvals reserved the shared offer once. The losing target stayed available.')

if (process.env.REUSE_MYSQL_TEST_CLI) {
  assert.equal(base, 'http://127.0.0.1:5068', 'Fault injection is restricted to the local acceptance API')
  assert.ok(process.env.MYSQL_PWD, 'Set the isolated MySQL test credential outside the script')
  const sql = statement => execFileSync(process.env.REUSE_MYSQL_TEST_CLI, [
    '--host=127.0.0.1', '--user=root', '--ssl-mode=REQUIRED',
    '--database=reuse_uitm_acceptance', '--batch', '--skip-column-names', '-e', statement,
  ], { encoding: 'utf8' }).trim()
  const target = await publish(owner, 'Exchange')
  const offer = await publish(requester, 'Exchange')
  const request = await exchangeRequest(target, offer)
  for (const id of [request.id, target.id, offer.id]) assert.ok(Number.isSafeInteger(id) && id > 0)
  const trigger = 'sdd_rollback_' + run.replaceAll('-', '')
  sql(`DELIMITER //
    CREATE TRIGGER ${trigger} BEFORE UPDATE ON SharingRequests FOR EACH ROW
    BEGIN
      IF OLD.Id = ${request.id} AND NEW.Status = 'Approved' THEN
        IF (SELECT COUNT(*) FROM Listings WHERE Id IN (${target.id}, ${offer.id}) AND IsAvailable = 0) <> 2 THEN
          SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'SDD integration: reservation writes were not reached';
        END IF;
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'SDD integration: forced failure after both reservations';
      END IF;
    END//
    DELIMITER ;`)
  try {
    const response = await approveExchange(request)
    assert.equal(response.status, 500)
    assert.match(await response.text(), /SDD integration: forced failure after both reservations/)
    assert.equal(await available(target), true)
    assert.equal(await available(offer), true)
    const history = await (await call('requests', 200, { cookie: owner })).json()
    const unchanged = history.find(row => row.id === request.id)
    assert.equal(unchanged.status, 'Pending')
    assert.equal(unchanged.collectionAtUtc, null)
    assert.equal(sql(`SELECT COUNT(*) FROM RequestAuditEntries WHERE RequestId = ${request.id}`), '0')
  } finally {
    sql(`DROP TRIGGER ${trigger}`)
  }
  assert.equal((await approveExchange(request)).status, 200)
  assert.equal(await available(target), false)
  assert.equal(await available(offer), false)
  assert.equal(sql(`SELECT COUNT(*) FROM RequestAuditEntries WHERE RequestId = ${request.id} AND Status = 'Approved'`), '1')
  console.log('Forced MySQL failure rolled back both reservations, request status, collection plan and audit. Retry committed once.')
}

for (const sharingType of ['Borrow', 'Donate', 'Exchange']) {
  const listing = sharingType === 'Borrow' ? borrow : await publish(owner, sharingType)
  const offered = sharingType === 'Exchange' ? await publish(requester, 'Exchange') : null
  const data = { listingId: listing.id, offeredItemId: offered?.id }
  const request = await (await call('requests', 201, { method: 'POST', cookie: requester, data })).json()
  const path = 'requests/' + request.id
  const change = (status, cookie, expected = 200, fields = {}) =>
    call(path, expected, { method: 'PATCH', cookie, data: { status, ...fields } })
  const collection = {
    collectionPlan: 'Campus library',
    collectionAt: new Date(Date.now() + 86400000),
    returnDueAt: new Date(Date.now() + 172800000),
  }
  await change('Approved', requester, 409, collection)
  await change('Approved', owner, 200, collection)
  await change('Handover', owner, 409)
  await change('Collection Accepted', requester)
  const firstHandover = await (await change('Handover', owner)).json()
  assert.equal(firstHandover.status, 'Collection Accepted')
  assert.ok(firstHandover.ownerHandoverAtUtc)
  await change('Handover', owner, 409)
  const finalHandover = await (await change('Handover', requester)).json()
  assert.ok(finalHandover.requesterHandoverAtUtc)
  assert.equal(finalHandover.status, sharingType === 'Borrow' ? 'Active' : 'Completed')
  if (sharingType === 'Borrow') {
    await change('Completed', owner, 409)
    await change('Returned', requester)
    await change('Completed', owner)
  }
  const updated = await (await call('items/' + listing.id, 200)).json()
  assert.equal(updated.isAvailable, sharingType === 'Borrow')
  if (offered) assert.equal((await (await call('items/' + offered.id, 200)).json()).isAvailable, false)
  for (const cookie of [owner, requester]) {
    await call(path + '/feedback', 200, { method: 'PUT', cookie, data: { rating: 5 } })
    await call(path + '/feedback', 409, { method: 'PUT', cookie, data: { rating: 1 } })
  }
  await call('items/' + listing.id, 204, { method: 'DELETE', cookie: owner })
  await call('items/' + listing.id, 404)
  const history = await (await call('requests', 200, { cookie: owner })).json()
  assert.ok(history.some(entry => entry.id === request.id && entry.status === 'Completed'))
}
const personal = await (await call('dashboard/sustainability/me', 200, { cookie: owner })).json()
assert.equal(personal.itemsReused, 4)
assert.equal(personal.demo.itemsReused, 0)
console.log('Account access, publication, pagination, fallback, concurrent approval, borrowing return, donation, exchange, immutable ratings, withdrawal and sustainability passed.')
