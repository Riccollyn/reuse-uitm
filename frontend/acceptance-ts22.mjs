import assert from 'node:assert/strict'
import { readFile, writeFile } from 'node:fs/promises'
import { createHash } from 'node:crypto'

const base = process.env.TS22_BASE_URL ?? 'http://127.0.0.1:5068'
const marker = crypto.randomUUID()
const password = 'TS22-test-password'
const invalidMarkup = '<strong>plain text</strong>'
const geminiCanary = process.env.TS22_GEMINI_CANARY

async function check(path, status, { method = 'GET', body, cookie } = {}) {
  const headers = new Headers()
  if (cookie) headers.set('Cookie', cookie)
  if (body && !(body instanceof FormData)) headers.set('Content-Type', 'application/json')
  const response = await fetch(new URL(path, base), {
    method, headers, redirect: 'manual', signal: AbortSignal.timeout(10000),
    body: body instanceof FormData ? body : JSON.stringify(body),
  })
  assert.equal(response.status, status, `${method} ${path}`)
  return response
}

async function student(role) {
  const email = `ts22-${role.toLowerCase().replaceAll(' ', '-')}-${marker}@example.com`
  await check('/api/account/register', 204, { method: 'POST', body: { email, password, displayName: role } })
  const login = await check('/api/account/login', 204, { method: 'POST', body: { email, password } })
  assert.match(login.headers.get('set-cookie'), /httponly/i)
  assert.match(login.headers.get('set-cookie'), /samesite=strict/i)
  if (new URL(base).protocol === 'https:') assert.match(login.headers.get('set-cookie'), /;\s*secure(?:;|$)/i)
  return { email, cookie: login.headers.get('set-cookie').split(';')[0] }
}

const owner = await student('Owner')
const requester = await student('Requester')
const unrelated = await student('Unrelated student')
const listingForm = new FormData()
const listingFields = {
  title: 'TS22 access check ' + marker, description: invalidMarkup,
  category: 'Textbooks', condition: 'Good condition', sharingType: 'Donate', campus: 'Shah Alam',
}
for (const [key, value] of Object.entries(listingFields)) listingForm.set(key, value)
listingForm.set('photo', new Blob([await readFile(new URL('./public/assets/textbooks.png', import.meta.url))], { type: 'image/png' }), 'test.png')
await check('/api/items', 401, { method: 'POST', body: listingForm })
const listing = await (await check('/api/items', 201, { method: 'POST', body: listingForm, cookie: owner.cookie })).json()
const detail = '/items/' + listing.id
const apiDetail = '/api' + detail
const report = await (await check('/api/reports', 201, {
  method: 'POST', cookie: requester.cookie, body: { listingId: listing.id, reason: 'TS22 fixture report' },
})).json()
const transaction = await (await check('/api/requests', 201, {
  method: 'POST', body: { listingId: listing.id }, cookie: requester.cookie,
})).json()
const requestPath = '/api/requests/' + transaction.id

for (const path of ['/api/account/me', '/api/requests', '/api/reports', '/api/admin/accounts', '/api/dashboard/admin']) {
  await check(path, 401)
}
const guest = await check('/admin/audit', 302)
assert.match(guest.headers.get('location'), /\/account\?/)
for (const path of ['/api/reports', '/api/reports/audit', '/api/reports/audit/requests', '/api/admin/accounts', '/api/admin/accounts/audit', '/api/dashboard/admin']) {
  await check(path, 403, { cookie: unrelated.cookie })
}
const denied = await check('/admin/reports/' + report.id, 302, { cookie: unrelated.cookie })
assert.match(denied.headers.get('location'), /\/access-denied\?/)
await check('/api/reports/' + report.id, 403, { method: 'PATCH', body: { status: 'Hidden' }, cookie: unrelated.cookie })

const privateProfile = await (await check('/api/account/me', 200, { cookie: unrelated.cookie })).json()
assert.deepEqual(Object.keys(privateProfile).sort(), ['displayName', 'id', 'isAdmin'])
assert.equal(privateProfile.isAdmin, false)
await check('/api/admin/accounts/' + privateProfile.id, 403, {
  method: 'PATCH', body: { suspended: true }, cookie: unrelated.cookie,
})
const nonOwnerEdit = await check(detail + '/edit', 302, { cookie: unrelated.cookie })
assert.match(nonOwnerEdit.headers.get('location'), /\/access-denied\?/)
await check(apiDetail, 403, { method: 'PUT', body: listingFields, cookie: unrelated.cookie })
await check(apiDetail, 403, { method: 'DELETE', cookie: unrelated.cookie })
await check(apiDetail + '/photo', 403, { method: 'PUT', body: listingForm, cookie: unrelated.cookie })
assert.deepEqual(await (await check('/api/requests', 200, { cookie: unrelated.cookie })).json(), [])
assert.deepEqual(await (await check('/api/requests/notifications', 200, { cookie: unrelated.cookie })).json(), [])
await check(requestPath, 404, { method: 'PATCH', body: { status: 'Cancelled' }, cookie: unrelated.cookie })
await check(requestPath + '/feedback', 404, { method: 'PUT', body: { rating: 5 }, cookie: unrelated.cookie })
await check(detail + '/withdraw', 400, { method: 'POST', body: new FormData(), cookie: owner.cookie })

const ownerRequests = await (await check('/api/requests', 200, { cookie: owner.cookie })).json()
assert.equal(ownerRequests.find(row => row.id === transaction.id).status, 'Pending')
await check('/api/account/me', 200, { cookie: unrelated.cookie })
const publicItem = await (await check(apiDetail, 200)).json()
assert.equal(publicItem.title, listingFields.title)
assert.equal(publicItem.imageUrl, listing.imageUrl)
assert.equal(publicItem.description, invalidMarkup)
assert.equal(publicItem.isAvailable, true)
const publicHtml = await (await check(detail, 200)).text()
assert.ok(publicHtml.includes('&lt;strong&gt;plain text&lt;/strong&gt;'))
assert.ok(!publicHtml.includes(invalidMarkup))
for (const path of ['/items', detail, '/api/items?page=1', apiDetail, '/api/dashboard/sustainability',
  '/items?search=textbooks&semantic=true', '/api/items?search=textbooks&semantic=true']) {
  const response = await check(path, 200)
  const payload = await response.text()
  const responseText = payload + JSON.stringify([...response.headers])
  for (const privateValue of [owner.email, requester.email, unrelated.email, password, geminiCanary].filter(Boolean)) {
    assert.ok(!responseText.includes(privateValue), `Private data appeared in ${path}`)
  }
  assert.doesNotMatch(payload, /passwordHash|embeddingJson|Gemini__ApiKey|ConnectionStrings__MySql/i)
}
if (process.env.STAGING_ADMIN_EMAIL && process.env.STAGING_ADMIN_PASSWORD) {
  const login = await check('/api/account/login', 204, {
    method: 'POST', body: { email: process.env.STAGING_ADMIN_EMAIL, password: process.env.STAGING_ADMIN_PASSWORD },
  })
  const cookie = login.headers.get('set-cookie').split(';')[0]
  assert.equal((await (await check('/api/account/me', 200, { cookie })).json()).isAdmin, true)
  await check('/admin', 200, { cookie })
  const reviewed = await (await check('/api/reports/' + report.id, 200, {
    method: 'PATCH', body: { status: 'Dismissed' }, cookie,
  })).json()
  assert.equal(reviewed.status, 'Dismissed')
  const audit = await (await check('/api/reports/audit', 200, { cookie })).json()
  assert.ok(audit.some((entry) => entry.id === report.id && entry.status === 'Dismissed'))

  await check(requestPath, 200, {
    method: 'PATCH', cookie: owner.cookie, body: {
      status: 'Approved', collectionPlan: 'Meet at the staging library desk',
      collectionAt: new Date(Date.now() + 86400000).toISOString(),
    },
  })
  await check(requestPath, 200, {
    method: 'PATCH', cookie: requester.cookie, body: { status: 'Collection Accepted' },
  })
  const requests = await (await check('/api/requests', 200, { cookie: requester.cookie })).json()
  assert.equal(requests.find((row) => row.id === transaction.id).status, 'Collection Accepted')
  console.log('Staging role workflow PASS: admin report review and audit, student request, owner approval, requester acceptance.')
}

if (process.env.STAGING_PERSISTENCE_RECORD) {
  const photo = await check(listing.imageUrl, 200)
  const photoSha256 = createHash('sha256').update(Buffer.from(await photo.arrayBuffer())).digest('hex')
  await writeFile(process.env.STAGING_PERSISTENCE_RECORD, JSON.stringify({
    apiDetail, title: listing.title, imageUrl: listing.imageUrl, photoSha256,
  }))
}
console.log('TS-22 PASS: guest restrictions, student role checks, listing ownership, participant isolation, antiforgery, unchanged records, public response privacy and Razor text escaping.')
