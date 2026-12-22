// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { Provider } from 'react-redux'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, expect, test, vi } from 'vitest'
import App from './App'
import { store } from './store'

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

test('registration rejects mismatched passwords before posting the form', async () => {
  const fetchMock = vi.fn(async () => new Response(null, { status: 401 }))
  vi.stubGlobal('fetch', fetchMock)
  render(<Provider store={store}><MemoryRouter initialEntries={['/account']}><App /></MemoryRouter></Provider>)
  fireEvent.click(screen.getByRole('button', { name: /^Register$/ }))
  fireEvent.change(screen.getByLabelText('Display name'), { target: { value: 'Student' } })
  fireEvent.change(screen.getByLabelText('Email', { exact: true }), { target: { value: 'student@example.com' } })
  fireEvent.change(screen.getByLabelText('Password', { exact: true }), { target: { value: 'test-pass' } })
  fireEvent.change(screen.getByLabelText('Confirm password'), { target: { value: 'different' } })
  fireEvent.click(screen.getByRole('button', { name: 'Create account' }))
  expect(await screen.findByText('Passwords do not match.')).toBeTruthy()
  expect(fetchMock.mock.calls.some(([url]: unknown[]) => url === '/api/account/register')).toBe(false)
})
