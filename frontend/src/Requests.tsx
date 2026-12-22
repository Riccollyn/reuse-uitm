import { useState } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { Link } from 'react-router-dom'
import { useLazyExchangeOffersQuery } from './listingApi'
import { useRequestProfileQuery, useRequestNotificationsQuery, useRequestsQuery,
  useSubmitRequestMutation, useUpdateRequestMutation, type RequestRow } from './requestApi'

type Mode = 'incoming' | 'outgoing' | 'feedback'

const feedbackSchema=z.object({
  rating:z.number().int().min(1,'Choose a rating from 1 to 5.').max(5),
  comment:z.string().trim().max(500,'Use at most 500 characters.'),
})

function FeedbackForm({busy,onSave}:{busy:boolean;onSave:(fields:z.output<typeof feedbackSchema>)=>void}) {
  const {register,handleSubmit,formState:{errors}}=useForm({
    resolver:zodResolver(feedbackSchema),defaultValues:{rating:0,comment:''},
  })
  return <form noValidate onSubmit={handleSubmit(onSave)}>
    <label>Rating <select {...register('rating',{setValueAs:value=>Number(value)})} aria-label="Rating" required>
      <option value="0">Choose a rating</option>{[1,2,3,4,5].map(rating=><option key={rating}>{rating}</option>)}
    </select></label>
    <label>Comment<textarea {...register('comment')} maxLength={500}/></label>
    {errors.rating && <p role="alert">{errors.rating.message}</p>}
    {errors.comment && <p role="alert">{errors.comment.message}</p>}
    <button disabled={busy}>Save feedback</button>
  </form>
}

function CollectionForm({row,busy,onApprove,onReject}:{
  row:RequestRow;busy:boolean;onApprove:(fields:object)=>void;onReject:()=>void
}) {
  const schema=z.object({
    collectionPlan:z.string().trim().min(1,'Enter the collection location.').max(500),
    collectionAt:z.string().refine(value=>Date.parse(value)>Date.now(),'Choose a future collection date and time.'),
    returnDueAt:z.string().optional(),
  }).superRefine((fields,ctx)=>{
    if(row.sharingType==='Borrow'&&!(Date.parse(fields.returnDueAt??'')>Date.parse(fields.collectionAt)))
      ctx.addIssue({code:'custom',path:['returnDueAt'],message:'Choose a return time after collection.'})
  })
  const {register,handleSubmit,formState:{errors}}=useForm({
    resolver:zodResolver(schema),defaultValues:{collectionPlan:row.collectionPlan??'',collectionAt:'',returnDueAt:''},
  })
  return <form noValidate onSubmit={handleSubmit(fields=>onApprove({
    status:'Approved',collectionPlan:fields.collectionPlan,
    collectionAt:new Date(fields.collectionAt).toISOString(),
    returnDueAt:row.sharingType==='Borrow'&&fields.returnDueAt?new Date(fields.returnDueAt).toISOString():null,
  }))}>
    <label>Collection plan<input {...register('collectionPlan')} required maxLength={500}/></label>
    <label>Collection date and time<input {...register('collectionAt')} type="datetime-local" required/></label>
    {row.sharingType==='Borrow'&&<label>Return date and time<input {...register('returnDueAt')} type="datetime-local" required/></label>}
    {Object.entries(errors).map(([name,error])=><p key={name} role="alert">{error.message}</p>)}
    <button disabled={busy}>{row.status==='Pending'?'Approve':'Set collection date'}</button>{' '}
    {row.status==='Pending'&&<button disabled={busy} type="button" className="secondary" onClick={onReject}>Reject</button>}
  </form>
}

function requestError(cause: unknown, fallback: string) {
  const problem=cause as {status?:number;data?:{message?:string}}|undefined
  return problem?.status===401?'Please sign in first.':problem?.data?.message??fallback
}

export function RequestButton({ listingId, available, exchange = false }: { listingId: number; available: boolean; exchange?: boolean }) {
  const [busy, setBusy] = useState(false)
  const [submitted, setSubmitted] = useState(false)
  const [error, setError] = useState('')
  const [offers, setOffers] = useState<{id:number;title:string}[]>()
  const [offeredItemId, setOfferedItemId] = useState('')
  const [getOffers]=useLazyExchangeOffersQuery()
  const [submitRequest]=useSubmitRequestMutation()
  return <section><button disabled={!available || busy || submitted} onClick={async () => {
    setBusy(true)
    setError('')
    try {
      if (exchange && !offers) {
        const listings = await getOffers().unwrap()
        setOffers(listings.filter(item=>item.id !== listingId))
        return
      }
      if (exchange && !offeredItemId) { setError('Choose an item to offer.'); return }
      await submitRequest({ listingId, offeredItemId: exchange ? Number(offeredItemId) : null }).unwrap()
      setSubmitted(true)
    } catch (cause) {
      setError(requestError(cause,'Could not submit request.'))
    } finally {
      setBusy(false)
    }
  }}>{submitted ? 'Requested' : busy ? 'Sending…' : offers ? 'Send exchange request' : 'Request'}</button>
  {offers && !submitted && <label>Item to offer<select value={offeredItemId} onChange={event=>setOfferedItemId(event.target.value)}>
    <option value="">{offers.length ? 'Choose your exchange listing' : 'You have no available exchange listings'}</option>
    {offers.map(item=><option key={item.id} value={item.id}>{item.title}</option>)}
  </select></label>}
  {error && <p role="alert">{error}</p>}</section>
}

export function RequestPage({ mode }: { mode: Mode }) {
  const profile = useRequestProfileQuery()
  const account = profile.data?.id ?? ''
  const requests = useRequestsQuery(undefined,{skip:!account,pollingInterval:15000})
  const {data:updates=[]}=useRequestNotificationsQuery(undefined,{skip:!account||mode==='feedback',pollingInterval:15000})
  const [changeRequest,{isLoading:busy}]=useUpdateRequestMutation()
  const [actionError,setActionError]=useState('')
  const rows=requests.data??[]
  const queryError=profile.error??requests.error
  const error=actionError||(queryError?requestError(queryError,'Could not load requests.'):'')
  const loading=profile.isLoading||requests.isLoading

  async function update(row: RequestRow, method: 'PATCH' | 'PUT', body: object) {
    setActionError('')
    try { await changeRequest({id:row.id,method,body}).unwrap() }
    catch(cause) { setActionError(requestError(cause,'Could not update request.')) }
  }

  const title = { incoming: 'Pending Requests', outgoing: 'My Requests', feedback: 'Feedback' }[mode]
  const visible = rows.filter(row => mode === 'incoming' ? row.ownerId === account :
    mode === 'outgoing' ? row.requesterId === account : row.status === 'Completed')
  const notices = mode === 'feedback' ? [] : updates.filter(update => update.incoming === (mode === 'incoming'))
  return <><div className="heading"><h1>{title}</h1></div>
    {notices.length > 0 && <section className="panel" aria-label="Recent request updates" aria-live="polite">
      <h2>Recent request updates</h2>
      <ul>{notices.map(update => <li key={update.requestId}>
        <Link to={`/items/${update.listingId}`}>Listing #{update.listingId}</Link>
        {' · '}{update.incoming ? 'New request' : update.status}
      </li>)}</ul>
    </section>}
    {loading && <p role="status">Loading requests…</p>}
    {error && <p role="alert">{error} {!account && <Link to="/account">Open Account</Link>}</p>}
    {!loading && !error && visible.length === 0 && <div className="panel">No requests to show.</div>}
    {visible.map(row => <article key={row.id} className="panel">
      <h3>{row.sharingType} request for listing #{row.listingId}</h3>
      {row.offeredItemId != null && <p><Link to={`/items/${row.offeredItemId}`}>Offered listing #{row.offeredItemId}</Link></p>}
      <p>{row.status}</p>
      {row.collectionPlan && <p>Collection plan: {row.collectionPlan}</p>}
      {row.collectionAtUtc && <p>Collection: {new Date(row.collectionAtUtc.replace(/Z?$/, 'Z')).toLocaleString()}</p>}
      {row.returnDueAtUtc && <p>Return due: {new Date(row.returnDueAtUtc.replace(/Z?$/, 'Z')).toLocaleString()}</p>}
      {row.status === 'Active' && row.returnDueAtUtc && Date.parse(row.returnDueAtUtc.replace(/Z?$/, 'Z')) < Date.now() && <p>Overdue</p>}
      {mode === 'incoming' && (row.status === 'Pending' || (row.status === 'Approved' && !row.collectionAtUtc)) &&
        <CollectionForm row={row} busy={busy} onApprove={fields=>void update(row,'PATCH',fields)}
          onReject={()=>void update(row,'PATCH',{status:'Rejected'})}/>}
      {mode === 'outgoing' && row.status === 'Approved' && row.collectionAtUtc && <button disabled={busy} onClick={() => void update(row, 'PATCH', { status: 'Collection Accepted' })}>Accept collection plan</button>}
      {mode !== 'feedback' && row.status === 'Collection Accepted' &&
        ((mode === 'incoming' ? row.ownerHandoverAtUtc : row.requesterHandoverAtUtc)
          ? <p>Handover confirmed. Waiting for the other participant.</p>
          : <button disabled={busy} onClick={() => void update(row, 'PATCH', { status: 'Handover' })}>Confirm handover</button>)}
      {mode === 'outgoing' && row.sharingType === 'Borrow' && row.status === 'Active' && <button disabled={busy} onClick={() => void update(row, 'PATCH', { status: 'Returned' })}>Submit return</button>}
      {mode === 'incoming' && (row.status === 'Returned' || (row.status === 'Active' && row.sharingType !== 'Borrow' &&
        !row.ownerHandoverAtUtc && !row.requesterHandoverAtUtc)) &&
        <button disabled={busy} onClick={() => void update(row, 'PATCH', { status: 'Completed' })}>{row.status === 'Returned' ? 'Confirm return' : 'Complete'}</button>}
      {mode === 'outgoing' && row.status === 'Pending' && <button disabled={busy} className="secondary" onClick={() => void update(row, 'PATCH', { status: 'Cancelled' })}>Cancel</button>}
      {mode === 'feedback' && ((row.ownerId === account ? row.ownerRating : row.rating) != null
        ? <p role="status">Saved rating: {row.ownerId === account ? row.ownerRating : row.rating}/5</p>
        : <FeedbackForm busy={busy} onSave={fields=>void update(row,'PUT',fields)}/>)}
    </article>)}
  </>
}
