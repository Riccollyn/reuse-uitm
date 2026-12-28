import assert from 'node:assert/strict'
import { chromium } from 'playwright'
import { fileURLToPath } from 'node:url'

const baseURL = process.env.REUSE_TEST_URL ?? 'http://127.0.0.1:5068'
const browser = await chromium.launch({ channel: process.env.REUSE_BROWSER_CHANNEL ?? 'msedge' })
const run = Date.now()
const photo = fileURLToPath(new URL('./public/assets/textbooks.png', import.meta.url))
const password = 'Razor-test-2026'

async function page() {
  const context = await browser.newContext({ baseURL })
  const result = await context.newPage()
  result.setDefaultTimeout(7000)
  return result
}

async function signIn(page, email, credential, admin = false) {
  await page.goto('/account')
  const form = page.locator('form[action="/account/login"]')
  await form.getByLabel('Email or username').fill(email)
  await form.getByLabel('Password', { exact: true }).fill(credential)
  await form.getByRole('button', { name: 'Sign in' }).click()
  await page.waitForURL(admin ? '**/admin' : '**/items')
}

async function student(role) {
  const browserPage = await page()
  const email = `razor-${role}-${run}@example.com`
  await browserPage.goto('/account/register')
  const form = browserPage.locator('form[action="/account/register"]')
  await form.getByLabel('Display name').fill(`Razor ${role} ${run}`)
  await form.getByLabel('Email', { exact: true }).fill(email)
  await form.getByLabel('Password', { exact: true }).fill(password)
  await form.getByLabel('Confirm password').fill(password)
  await form.getByRole('button', { name: 'Create account' }).click()
  await browserPage.getByRole('status').filter({ hasText: 'Account created' }).waitFor()
  await signIn(browserPage, email, password)
  return browserPage
}

async function publish(browserPage, type, label = type) {
  const title = `Razor ${label} ${run}`
  await browserPage.goto('/items/new')
  await browserPage.getByLabel('Title').fill(title)
  await browserPage.getByLabel('Condition').selectOption('Good')
  await browserPage.locator(`label[for="type-${type}"]`).click()
  await browserPage.getByLabel(/Photo/).setInputFiles(photo)
  await browserPage.getByRole('button', { name: 'Save listing' }).click()
  await browserPage.waitForURL('**/items')
  const link = browserPage.getByRole('link', { name: title, exact: true })
  return Number((await link.getAttribute('href')).split('/').at(-1))
}

const card = (browserPage, id) => browserPage.locator(`.record[data-listing="${id}"]`)

// Confirmation dialogs: check that nothing is sent until the person agrees.
async function confirm(browserPage) {
  await browserPage.locator('.swal2-popup .swal2-confirm').click()
}

try {
  const visitor = await page()
  await visitor.goto('/admin')
  await visitor.waitForURL('**/account?**')
  const csrfResponse = await visitor.request.post('/account/login', { form: { Email: 'wrong@example.com', Password: password } })
  assert.equal(csrfResponse.status(), 400)
  assert.equal((await visitor.goto('/items/999999999')).status(), 404)
  await visitor.getByRole('heading', { name: "We can't find that page" }).waitFor()
  await visitor.goto('/items')
  await visitor.getByRole('navigation').getByRole('link', { name: 'Register Account' }).waitFor()
  const owner = await student('owner')
  const requester = await student('requester')
  await requester.goto('/admin')
  await requester.getByRole('heading', { name: 'Access Denied' }).waitFor()

  for (const type of ['Borrow', 'Donate', 'Exchange']) {
    const id = await publish(owner, type)
    if (type === 'Borrow') {
      await owner.goto('/items/' + id + '/edit')
      await owner.getByLabel('Description').fill('Razor edited description')
      await owner.getByRole('button', { name: 'Save listing' }).click()
      await owner.getByText('Listing updated.', { exact: true }).waitFor()
      await owner.getByLabel('Replacement photo').setInputFiles(photo)
      await owner.getByRole('button', { name: 'Replace photo' }).click()
      await owner.getByText('Photo updated.', { exact: true }).waitFor()
    }
    const offered = type === 'Exchange' ? await publish(requester, type, 'Offered item') : null
    await requester.goto('/items/' + id)
    if (offered) await requester.getByLabel('Item to offer').selectOption(String(offered))
    await requester.getByRole('button', { name: 'Request item' }).click()
    await requester.getByRole('status').filter({ hasText: 'Request submitted' }).waitFor()
    await owner.goto('/requests/pending')
    await card(owner, id).getByRole('button', { name: 'Approve', exact: true }).click()
    await card(owner, id).getByLabel('Collection plan').fill('Campus library')
    await card(owner, id).getByLabel('Collection date and time (MYT)').fill(new Date(run + 86400000).toISOString().slice(0, 16))
    if (type === 'Borrow') {
      await card(owner, id).getByLabel('Return date and time (MYT)').fill(new Date(run + 172800000).toISOString().slice(0, 16))
    }
    await card(owner, id).getByRole('button', { name: 'Approve and propose collection' }).click()
    await card(owner, id).getByText('Approved', { exact: true }).waitFor()
    await requester.goto('/requests/mine')
    await card(requester, id).getByRole('button', { name: 'Accept collection plan' }).click()
    await owner.reload()
    await card(owner, id).getByRole('button', { name: 'Confirm handover' }).click()
    await confirm(owner)
    await card(owner, id).getByText('Handover confirmed. Waiting for the other participant.').waitFor()
    await requester.reload()
    await card(requester, id).getByRole('button', { name: 'Confirm handover' }).click()
    await confirm(requester)
    if (type === 'Borrow') {
      await card(requester, id).getByRole('button', { name: 'Submit return' }).click()
      await confirm(requester)
      await card(requester, id).getByText('Returned', { exact: true }).waitFor()
      await owner.reload()
      await card(owner, id).getByRole('button', { name: 'Confirm return' }).click()
      await confirm(owner)
      await card(owner, id).getByText('Completed', { exact: true }).waitFor()
    } else await card(requester, id).getByText('Completed', { exact: true }).waitFor()
    for (const participant of [requester, owner]) {
      await participant.goto('/feedback')
      await card(participant, id).getByTitle('5 stars').click()
      await card(participant, id).getByRole('button', { name: 'Save feedback' }).click()
      await card(participant, id).getByText('Saved rating: 5/5').waitFor()
    }
    await owner.goto('/items/' + id + '/edit')
    await owner.getByRole('button', { name: 'Withdraw listing' }).click()
    await confirm(owner)
    await owner.waitForURL('**/items')
    assert.equal((await owner.request.get('/items/' + id)).status(), 404)
  }
  await requester.goto('/sustainability')
  await requester.getByRole('heading', { name: 'My completed transactions' }).waitFor()
  assert.equal(await requester.locator('canvas[data-chart]').count(), 4)

  const admin = await page()
  await signIn(admin, process.env.REUSE_TEST_ADMIN ?? 'admin', process.env.REUSE_TEST_ADMIN_PASSWORD ?? 'Razor-admin-test-2026', true)
  const listingId = await publish(owner, 'Donate', 'Reported')
  await requester.goto('/items/' + listingId)
  await requester.getByText('Report listing', { exact: true }).click()
  await requester.getByLabel('Reason').fill(`Razor moderation check ${run}`)
  await requester.getByRole('button', { name: 'Submit report' }).click()
  await admin.goto('/admin/reports')
  const report = admin.locator('.record').filter({ hasText: `Razor moderation check ${run}` })
  await report.getByRole('link', { name: 'Review report' }).click()
  await admin.getByRole('heading', { name: 'Report Review' }).waitFor()
  await admin.getByRole('button', { name: 'Hide listing' }).click()
  await confirm(admin)
  await report.getByText('Hidden', { exact: true }).waitFor()
  await admin.goto('/admin/users')
  const account = admin.locator('.record').filter({ hasText: `Razor requester ${run}` })
  await account.getByRole('button', { name: 'Suspend account' }).click()
  await admin.getByRole('button', { name: 'Go back' }).click()
  assert.equal((await requester.request.get('/api/account/me')).status(), 200)
  await account.getByRole('button', { name: 'Suspend account' }).click()
  await confirm(admin)
  await account.getByRole('button', { name: 'Restore account' }).waitFor()
  assert.equal((await requester.request.get('/api/account/me')).status(), 401)
  await account.getByRole('button', { name: 'Restore account' }).click()
  await confirm(admin)
  await account.getByRole('button', { name: 'Suspend account' }).waitFor()
  await admin.goto('/admin/audit')
  await admin.getByRole('row').filter({ hasText: `Razor requester ${run}` }).filter({ hasText: 'Account restored' }).waitFor()
  await admin.getByText(`Razor moderation check ${run}`, { exact: true }).waitFor()
  console.log('Razor browser acceptance passed for account access, publishing, borrowing, donation, exchange, ratings, withdrawal, sustainability, and admin moderation.')
} finally {
  await browser.close()
}
