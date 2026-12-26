import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { RequestButton } from './Requests'
import { listingCategories } from './listingCategories'
import { listingConditions, conditionLabel } from './listingConditions'

type Listing = {
  id: number
  ownerId: string | null
  ownerName: string
  title: string
  description: string
  category: string
  condition: string
  sharingType: string
  campus: string
  imageUrl: string
  isAvailable: boolean
  estimatedValueRm: number | null
}

export function ListingDetails({ onChange }: { onChange: () => void }) {
  const { id } = useParams()
  const navigate = useNavigate()
  const [listing, setListing] = useState<Listing>()
  const [account, setAccount] = useState<string>()
  const [error, setError] = useState('')
  const [editing, setEditing] = useState(false)
  const [busy, setBusy] = useState(false)
  const [reportSent, setReportSent] = useState(false)
  useEffect(() => {
    const controller = new AbortController()
    setListing(undefined)
    setEditing(false)
    setReportSent(false)
    setError('')
    fetch('/api/items/' + id, { signal: controller.signal })
      .then(response => {
        if (!response.ok) throw Error(response.status === 404 ? 'Listing not found.' : 'Could not load the listing.')
        return response.json()
      })
      .then(setListing)
      .catch(cause => { if (!controller.signal.aborted) setError(cause.message) })
    fetch('/api/account/me', { signal: controller.signal })
      .then(async response => { if (response.ok) setAccount((await response.json()).id) })
      .catch(() => {})
    return () => controller.abort()
  }, [id])

  async function change(method: 'PUT' | 'DELETE', body?: FormData) {
    setBusy(true)
    setError('')
    try {
      const response = await fetch('/api/items/' + id, {
        method,
        headers: body ? { 'Content-Type': 'application/json' } : undefined,
        body: body ? JSON.stringify({
          ...Object.fromEntries(body),
          estimatedValueRm: body.get('estimatedValueRm') ? Number(body.get('estimatedValueRm')) : null,
        }) : undefined,
      })
      if (!response.ok) {
        const problem = await response.json().catch(() => null)
        throw Error(problem?.message ?? 'Could not change the listing.')
      }
      onChange()
      if (method === 'DELETE') navigate('/items')
      else { setListing(await response.json()); setEditing(false) }
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Could not change the listing.')
    } finally {
      setBusy(false)
    }
  }

  const ownsListing = !!account && account === listing?.ownerId
  async function upload(data: FormData) {
    setBusy(true)
    setError('')
    try {
      const response = await fetch('/api/items/' + id + '/photo', { method: 'PUT', body: data })
      if (!response.ok) {
        const problem = await response.json().catch(() => null)
        throw Error(problem?.message ?? 'Could not upload the photo.')
      }
      setListing(await response.json())
      onChange()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Could not upload the photo.')
    } finally {
      setBusy(false)
    }
  }

  return <>
    <Link to="/items">Back to Item List</Link>
    {error && <p role="alert">{error}</p>}
    {!listing && !error && <p role="status">Loading listing…</p>}
    {listing && <article className="panel review-card">
      <img src={listing.imageUrl} alt=""/>
      <h1>{listing.title}</h1>
      <p>{listing.description}</p>
      <p>{listing.category} · {listing.condition} · {listing.sharingType}</p>
      <p>{listing.ownerName} · {listing.campus} · {listing.isAvailable ? 'Available' : 'Unavailable'}</p>
      {ownsListing ? <>
        <button disabled={busy} onClick={() => setEditing(!editing)}>{editing ? 'Cancel edit' : 'Edit listing'}</button>{' '}
        <button disabled={busy} className="secondary" onClick={() => {
          if (window.confirm('Withdraw this listing from the catalogue?')) void change('DELETE')
        }}>Withdraw listing</button>
        <form className="form" onSubmit={event => {
          event.preventDefault()
          void upload(new FormData(event.currentTarget))
        }}>
          <label>Listing photo<input type="file" name="photo" accept="image/jpeg,image/png,image/webp" required/></label>
          <button disabled={busy}>Upload photo</button>
        </form>
      </> : <>
        <RequestButton key={listing.id} listingId={listing.id} available={listing.isAvailable} exchange={listing.sharingType === 'Exchange'}/>
        {account && (reportSent ? <p role="status">Report submitted.</p> : <details>
          <summary>Report listing</summary>
          <form className="form" onSubmit={async event => {
            event.preventDefault()
            const reason = new FormData(event.currentTarget).get('reason')
            setBusy(true)
            setError('')
            try {
              const response = await fetch('/api/reports', {
                method: 'POST', headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ listingId: listing.id, reason }),
              })
              if (!response.ok) {
                const problem = await response.json().catch(() => null)
                throw Error(problem?.message ?? 'Could not submit report.')
              }
              setReportSent(true)
            } catch (cause) {
              setError(cause instanceof Error ? cause.message : 'Could not submit report.')
            } finally { setBusy(false) }
          }}>
            <label>Reason<textarea name="reason" required maxLength={500}/></label>
            <button disabled={busy}>Submit report</button>
          </form>
        </details>)}
      </>}
      {ownsListing && editing && <form className="form" onSubmit={event => {
        event.preventDefault()
        void change('PUT', new FormData(event.currentTarget))
      }}>
        <label>Title<input name="title" required maxLength={150} defaultValue={listing.title}/></label>
        <label>Description<textarea name="description" maxLength={2000} defaultValue={listing.description}/></label>
        <label>Category<select name="category" required defaultValue={listingCategories.find(category => category.toLowerCase() === listing.category.toLowerCase()) ?? ''}>
          <option value="" disabled>Choose a category</option>
          {listingCategories.map(category => <option key={category} value={category}>{category}</option>)}
        </select></label>
        <label>Condition<select name="condition" required defaultValue={conditionLabel(listing.condition) ?? ''}>
          <option value="">Select condition</option>
          {listingConditions.map(condition => <option key={condition} value={condition}>{condition}</option>)}
        </select></label>
        <label>Campus<input name="campus" required maxLength={100} defaultValue={listing.campus}/></label>
        <label>Estimated value (RM)<input name="estimatedValueRm" type="number" min="0" max="999999.99" step="0.01" defaultValue={listing.estimatedValueRm ?? ''}/></label>
        <label>Sharing type<select name="sharingType" defaultValue={listing.sharingType}>
          {['Borrow', 'Donate', 'Exchange'].map(type => <option key={type}>{type}</option>)}
        </select></label>
        <button disabled={busy}>Save changes</button>
      </form>}
    </article>}
  </>
}
