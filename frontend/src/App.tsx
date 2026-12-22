import { useEffect, useState } from 'react'
import { useDispatch } from 'react-redux'
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { listingApi, useCatalogueQuery, usePublishListingMutation, type ApiItem } from './listingApi'
import { useCampusSustainabilityQuery, usePersonalSustainabilityQuery } from './dashboardApi'
import { RequestButton, RequestPage } from './Requests'
import { ListingDetails } from './ListingDetails'
import { Moderation } from './Moderation'
import { NavLink, Navigate, Outlet, Route, Routes, useNavigate } from 'react-router-dom'
import { useRequestProfileQuery } from './requestApi'
import { BarChart3, Boxes, ClipboardList, Eye, EyeOff, FilePlus2, Flag, History, LayoutDashboard, Menu, Send, ShieldAlert, Star, UserRound, Users, X } from 'lucide-react'

const studentNav = [['/items','Item List',Boxes],['/items/new','Create Item',FilePlus2],['/requests/pending','Pending Requests',ClipboardList],['/requests/mine','My Requests',Send],['/feedback','Feedback',Star],['/sustainability','Sustainability Dashboard',BarChart3]] as const
const adminNav = [['/admin','Admin Dashboard',LayoutDashboard],['/admin/reports','Reported Listings',Flag],['/admin/users','User Management',Users],['/admin/audit','Audit Log',History]] as const

function Shell() {
  const dispatch=useDispatch()
  const [open,setOpen]=useState(false)
  const profile=useRequestProfileQuery(undefined,{refetchOnMountOrArgChange:true})
  const administrator=profile.data?.isAdmin===true&&!profile.isError
  const home=administrator?'/admin':'/items'
  const adminGate=profile.isFetching
    ? <p role="status">Checking access…</p>
    : administrator ? <Outlet/> :
      profile.error && 'status' in profile.error && profile.error.status===401
        ? <Navigate to="/account" replace/>
        : profile.data && !profile.isError ? <Denied/> : <p role="alert">Could not verify administrator access.</p>

  return <div className="app-shell">
    <header>
      <NavLink to={home} className="brand"><img src="/assets/reuse-logo.png" alt="ReUse@UiTM" width={126} height={42}/></NavLink>
      <div className="header-actions">
        <NavLink className="button" to="/account"><UserRound aria-hidden="true"/> Account</NavLink>
        <button className="mobile-menu" onClick={()=>setOpen(!open)} aria-label="Menu" aria-expanded={open}>{open?<X/>:<Menu/>}</button>
      </div>
    </header>
    <aside className={open?'open':''} onClick={()=>setOpen(false)}>
      {administrator?<NavGroup title="ADMIN PAGES" links={adminNav}/>:<NavGroup title="STUDENT PAGES" links={studentNav}/>}
    </aside>
    <main><Routes>
      <Route path="/account" element={<Account refreshProfile={()=>profile.refetch().unwrap()}/>}/>
      <Route path="/" element={<Navigate to={home} replace/>}/>
      <Route path="/items" element={<ItemList/>}/>
      <Route path="/items/:id" element={<ListingDetails onChange={()=>{dispatch(listingApi.util.invalidateTags(['Listings']))}}/>}/>
      <Route path="/items/new" element={<CreateItem/>}/>
      <Route path="/requests/pending" element={<RequestPage mode="incoming"/>}/>
      <Route path="/requests/mine" element={<RequestPage mode="outgoing"/>}/>
      <Route path="/feedback" element={<RequestPage mode="feedback"/>}/>
      <Route path="/sustainability" element={<Sustainability/>}/>
      <Route path="/admin" element={adminGate}>
        <Route index element={<AdminDashboard/>}/>
        <Route path="reports" element={<Reports/>}/>
        <Route path="reports/:id" element={<Review/>}/>
        <Route path="users" element={<UsersPage/>}/>
        <Route path="audit" element={<Audit/>}/>
        <Route path="access-denied" element={<Denied/>}/>
      </Route>
    </Routes></main>
    <footer>ReUse@UiTM · Share more, waste less · Supporting SDG 12 Responsible Consumption and Production</footer>
  </div>
}
function NavGroup({title,links}:{title:string;links:readonly (readonly [string,string,React.ComponentType<{size?:number}>])[]}){return <nav><h4>{title}</h4>{links.map(([to,label,Icon])=><NavLink key={to} to={to} end={to==='/admin'||to==='/items'}><Icon size={16}/><span>{label}</span></NavLink>)}</nav>}
function Heading({title,subtitle}:{title:string;subtitle:string}){return <div className="heading"><h1>{title}</h1><p>{subtitle}</p></div>}
function ItemList(){
  const [search,setSearch]=useState('')
  const [category,setCategory]=useState('')
  const [condition,setCondition]=useState('')
  const [sharingType,setSharingType]=useState('')
  const [page,setPage]=useState(1)
  const [semantic,setSemantic]=useState<{key:string;items?:ApiItem[];message:string}>()
  const filters={search:search.trim(),category,condition,sharingType,page}
  const key=JSON.stringify(filters)
  const catalogue=useCatalogueQuery(filters)
  const active=semantic?.key===key?semantic:undefined
  const shown=active?.items??catalogue.currentData?.items??[]
  const total=active?.items?.length??catalogue.currentData?.total??0
  const pages=Math.max(1,Math.ceil(total/20))
  useEffect(()=>{if(catalogue.currentData&&page>pages)setPage(pages)},[catalogue.currentData,page,pages])
  function reset(update:(value:string)=>void,value:string){
    update(value)
    setPage(1)
    setSemantic(undefined)
  }
  async function searchSimilar(){
    const searchKey=JSON.stringify({...filters,page:1})
    setPage(1)
    setSemantic({key:searchKey,message:'Searching…'})
    const params=new URLSearchParams({...filters,page:'1',semantic:'true'})
    try {
      const response=await fetch('/api/items?'+params)
      if(!response.ok)throw Error('Search failed')
      const results:ApiItem[]=await response.json()
      const usedAi=response.headers.get('X-Search-Mode')==='semantic'
      setSemantic(current=>current?.key===searchKey?{
        key:searchKey,items:usedAi?results:undefined,
        message:usedAi?'':'AI suggestions unavailable. Showing keyword results.',
      }:current)
    }catch{
      setSemantic(current=>current?.key===searchKey?{
        key:searchKey,message:'AI search unavailable. Showing keyword results.',
      }:current)
    }
  }

  return <>
    <Heading title="Item List" subtitle="Find useful academic essentials, right here on campus."/>
    <section className="hero"><small>BETTER TOGETHER. BETTER FOR THE PLANET.</small><h2>Share, Borrow, Reuse</h2><p>A non-commercial student community supporting SDG 12.</p></section>
    <div className="filters">
      <input aria-label="Search listings" value={search} onChange={event=>reset(setSearch,event.target.value)} placeholder="Search textbooks, calculators..."/>
      <select aria-label="Category" value={category} onChange={event=>reset(setCategory,event.target.value)}>
        <option value="">All categories</option>{['Textbooks','Calculators','Lab Equipment','Academic Attire'].map(value=><option key={value}>{value}</option>)}
      </select>
      <input aria-label="Condition" list="listing-conditions" placeholder="Any condition" value={condition} onChange={event=>reset(setCondition,event.target.value)}/>
      <datalist id="listing-conditions">{['Good condition','Like new condition','Excellent condition'].map(value=><option key={value} value={value}/>)}</datalist>
      <select aria-label="Sharing type" value={sharingType} onChange={event=>reset(setSharingType,event.target.value)}>
        <option value="">All types</option>{['Borrow','Donate','Exchange'].map(value=><option key={value}>{value}</option>)}
      </select>
    </div>
    <button disabled={search.trim().length<3||active?.message==='Searching…'} onClick={()=>void searchSimilar()}>Search similar items</button>
    {active?.message&&<p role="status">{active.message}</p>}
    {catalogue.isFetching&&!catalogue.currentData?<p role="status">Loading listings…</p>:
      catalogue.isError?<p role="alert">Could not load listings. <button onClick={()=>void catalogue.refetch()}>Retry</button></p>:
      <p className="result-count">{total ? `${total} items found` : 'No matching items found'}</p>}
    <div className="item-grid">{shown.map(item=><article className="item-card" key={item.id}>
      <img src={item.imageUrl} alt=""/>
      <div className="card-body">
        <div className="badges"><span>{item.sharingType}</span>{item.isDemo&&<span>Demo listing</span>}
          <span className={item.isAvailable?'available':'unavailable'}>{item.isAvailable?'Available':'Unavailable'}</span></div>
        <h3>{item.title}</h3><p>{item.category} · {item.condition}</p><small>{item.ownerName}</small>
        <div><NavLink className="button secondary" to={`/items/${item.id}`}>View Details</NavLink>
          {!item.isDemo&&<RequestButton listingId={item.id} available={item.isAvailable} exchange={item.sharingType==='Exchange'}/>}</div>
      </div>
    </article>)}</div>
    {!active?.items&&pages>1&&<nav aria-label="Catalogue pages">
      <button disabled={page===1} onClick={()=>setPage(page-1)}>Previous</button>{' '}
      <span>Page {page} of {pages}</span>{' '}
      <button disabled={page===pages} onClick={()=>setPage(page+1)}>Next</button>
    </nav>}
  </>
}
const listingSchema=z.object({
  title:z.string().trim().min(1,'Enter a listing title.').max(150),
  description:z.string().trim().max(2000),
  category:z.enum(['Textbooks','Calculators','Lab Equipment','Academic Attire']),
  condition:z.enum(['Good condition','Like new condition']),
  sharingType:z.enum(['Borrow','Donate','Exchange']),
  photo:z.custom<FileList>(value=>value instanceof FileList&&value.length===1,'Choose a listing photo.')
    .refine(files=>files?.[0]?.size>0&&files[0].size<=5*1024*1024,'Choose a photo up to 5 MB.'),
  estimatedValueRm:z.string().refine(value=>!value||(/^\d+(\.\d{1,2})?$/.test(value)&&Number(value)<=999999.99),'Enter an amount from RM 0 to RM 999,999.99.'),
})

function CreateItem(){
  const navigate=useNavigate()
  const [publish,{isLoading}]=usePublishListingMutation()
  const [error,setError]=useState('')
  const {register,handleSubmit,formState:{errors}}=useForm<z.input<typeof listingSchema>>({
    resolver:zodResolver(listingSchema),
    defaultValues:{title:'',description:'',category:'Textbooks',condition:'Good condition',sharingType:'Borrow',estimatedValueRm:''},
  })

  async function submit({photo,estimatedValueRm,...fields}:z.output<typeof listingSchema>){
    setError('')
    const data=new FormData()
    for(const [key,value] of Object.entries(fields))data.set(key,value)
    data.set('campus','Shah Alam')
    data.set('photo',photo[0])
    if(estimatedValueRm)data.set('estimatedValueRm',estimatedValueRm)
    try{
      await publish(data).unwrap()
      navigate('/items')
    }catch(cause){
      const failure=cause as {status?:number;data?:{message?:string}}
      setError(failure.status===401?'Sign in from Account before saving a listing.':
        failure.data?.message??'Could not publish the listing. Check the details and photo, then try again.')
    }
  }

  return <><Heading title="Create Item" subtitle="Give pre-owned academic items another chapter."/>
    <form className="panel form" noValidate onSubmit={handleSubmit(submit)}>
      <h3>New listing</h3>
      <label>Title<input {...register('title')} maxLength={150} placeholder="e.g. Engineering Mathematics Textbooks"/></label>
      <label>Description<textarea {...register('description')} maxLength={2000}/></label>
      <div className="two">
        <label>Category<select {...register('category')}>{listingSchema.shape.category.options.map(option=><option key={option}>{option}</option>)}</select></label>
        <label>Condition<select {...register('condition')}>{listingSchema.shape.condition.options.map(option=><option key={option}>{option}</option>)}</select></label>
      </div>
      <label>Photo upload (JPEG, PNG, or WebP, up to 5 MB)<input {...register('photo')} type="file" accept="image/jpeg,image/png,image/webp"/></label>
      <label>Sharing type<select {...register('sharingType')}>{listingSchema.shape.sharingType.options.map(option=><option key={option}>{option}</option>)}</select></label>
      <label>Estimated value (RM)<input {...register('estimatedValueRm')} type="number" min="0" max="999999.99" step="0.01"/></label>
      {Object.entries(errors).map(([field,problem])=><p key={field} role="alert">{problem.message}</p>)}
      {error&&<p role="alert">{error}</p>}
      <button disabled={isLoading}>{isLoading?'Saving…':'Save listing'}</button>
    </form>
  </>
}
function Sustainability() {
  const {data:metrics,isError:error}=useCampusSustainabilityQuery()
  const {data:personal}=usePersonalSustainabilityQuery()
  const counts=metrics?[metrics.borrowings,metrics.donations,metrics.exchanges]:[]
  return <><Heading title="Sustainability Dashboard" subtitle="Completed campus sharing transactions."/>
    {error?<p role="alert">Could not load sustainability metrics.</p>:!metrics?<p role="status">Loading metrics…</p>:<>
      <div className="stats">
        <Stat n={String(metrics.borrowings)} t="Completed borrowings"/>
        <Stat n={String(metrics.donations)} t="Donations"/>
        <Stat n={String(metrics.exchanges)} t="Exchanges"/>
        <Stat n={metrics.estimatedSavingsRm===null?'Unavailable':`RM ${metrics.estimatedSavingsRm}`} t="Estimated savings"/>
      </div>
      <div className="panel chart"><h3>Items kept in circulation</h3>
        <p>{metrics.itemsReused} items reused in completed campus transactions.</p>
        <div className="bars" aria-hidden="true">{counts.map((count,index)=><i key={index} style={{height:150*count/Math.max(1,...counts)}}/>)}</div>
        <div className="bar-labels"><span>Borrow</span><span>Donate</span><span>Exchange</span></div>
      </div>
      {metrics.demo.itemsReused>0&&<section className="panel">
        <h3>Demonstration data</h3>
        <p>Borrow {metrics.demo.borrowings} · Donate {metrics.demo.donations} · Exchange {metrics.demo.exchanges}</p>
        <p>{metrics.demo.itemsReused} sample items reused · RM {metrics.demo.estimatedSavingsRm} estimated sample savings</p>
      </section>}
      {personal && <section className="panel">
        <h3>My completed transactions</h3>
        <p>Borrow {personal.borrowings} · Donate {personal.donations} · Exchange {personal.exchanges}</p>
        <p>Estimated savings on my transactions RM {personal.estimatedSavingsRm ?? 0}</p>
      </section>}
    </>}
  </>
}
function Stat({n,t}:{n:string;t:string}){return <div className="panel stat"><Boxes/><strong>{n}</strong><span>{t}</span></div>}
function AdminDashboard(){return <Moderation mode="dashboard"/>}
function Reports(){return <Moderation mode="reports"/>}
function Review(){return <Moderation mode="reports"/>}
function Audit(){return <Moderation mode="audit"/>}
function UsersPage(){return <Moderation mode="users"/>}
function Denied(){return <div className="denied"><ShieldAlert/><h1>Access Denied</h1><p>This area is for authorized administrators. Student accounts cannot access moderation tools.</p><NavLink className="button" to="/items">Return to Item List</NavLink></div>}
const emailSchema=z.email('Enter a valid email address.').max(254)
const accountSchema=z.object({
  email:import.meta.env.DEV?z.union([emailSchema,z.literal('admin')]):emailSchema,
  password:z.string().min(1,'Enter your password.').max(128),
  displayName:z.string().trim().max(100).optional(),
  confirmPassword:z.string().max(128).optional(),
})
const registrationSchema=accountSchema.extend({email:emailSchema}).superRefine((fields, errors)=>{
  if(!fields.displayName)errors.addIssue({code:'custom',path:['displayName'],message:'Enter your display name.'})
  if(fields.password!==fields.confirmPassword)errors.addIssue({code:'custom',path:['confirmPassword'],message:'Passwords do not match.'})
})

function Account({refreshProfile}:{refreshProfile:()=>Promise<{displayName:string;isAdmin:boolean}>}) {
  const navigate=useNavigate()
  const [showPassword,setShowPassword]=useState(false)
  const [showConfirmation,setShowConfirmation]=useState(false)
  const [name,setName]=useState('')
  const [register,setRegister]=useState(false)
  const [message,setMessage]=useState('')
  const [busy,setBusy]=useState(false)
  const {register:bindField,handleSubmit,reset,formState:{errors}}=useForm<z.input<typeof accountSchema>>({
    resolver:zodResolver(register?registrationSchema:accountSchema),
    shouldUnregister:true,
  })
  useEffect(()=>{
    fetch('/api/account/me').then(async response=>{
      if(response.ok) setName((await response.json()).displayName)
    }).catch(()=>setMessage('Could not reach the account API.'))
  },[])

  async function submit(values?:z.output<typeof accountSchema>) {
    setBusy(true)
    setMessage('')
    try {
      const action=name?'logout':register?'register':'login'
      const response=await fetch('/api/account/'+action,{
        method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(values?{
          email:values.email,password:values.password,displayName:values.displayName,
        }:{}),
      })
      if(!response.ok){
        if(response.status===429){setMessage('Too many attempts. Wait a minute and try again.');return}
        const problem=await response.json().catch(()=>null)
        setMessage(problem?.message ?? (response.status===401?'Email or password was incorrect.':response.status===409?'That email is already registered.':'Check your details and try again.'))
        return
      }
      reset()
      if(name){setName('');await refreshProfile().catch(()=>{});navigate('/items',{replace:true});return}
      if(register){setRegister(false);setShowPassword(false);setShowConfirmation(false);setMessage('Account created. You can now sign in.');return}
      const profile=await refreshProfile()
      setShowPassword(false)
      setName(profile.displayName)
      navigate(profile.isAdmin?'/admin':'/items',{replace:true})
    } catch {
      setMessage('Could not complete the account request.')
    } finally {
      setBusy(false)
    }
  }

  return <><Heading title="Account" subtitle="Manage your student sign-in."/>
    <form className="panel form" noValidate onSubmit={name?event=>{event.preventDefault();void submit()}:handleSubmit(submit)}>
      {name?<p>Signed in as {name}</p>:<>
        {register && <label>Display name<input {...bindField('displayName')} required maxLength={100}/></label>}
        <label>{!register&&import.meta.env.DEV?'Email or admin username':'Email'}<input {...bindField('email')} type={!register&&import.meta.env.DEV?'text':'email'} required maxLength={254} autoComplete="username"/></label>
        <label htmlFor="account-password">Password</label>
        <div className="relative">
          <input {...bindField('password')} id="account-password" style={{paddingInlineEnd:'3rem'}} type={showPassword?'text':'password'} required maxLength={128} autoComplete={register?'new-password':'current-password'}/>
          <button type="button" className="secondary absolute right-1 top-1/2 -translate-y-1/2" aria-label={showPassword?'Hide password':'Show password'} onClick={()=>setShowPassword(current=>!current)}>
            {showPassword?<EyeOff size={18} aria-hidden="true"/>:<Eye size={18} aria-hidden="true"/>}
          </button>
        </div>
        {register && <>
          <label htmlFor="account-confirm-password">Confirm password</label>
          <div className="relative">
            <input {...bindField('confirmPassword')} id="account-confirm-password" style={{paddingInlineEnd:'3rem'}} type={showConfirmation?'text':'password'} required maxLength={128} autoComplete="new-password"/>
            <button type="button" className="secondary absolute right-1 top-1/2 -translate-y-1/2" aria-label={showConfirmation?'Hide confirmation password':'Show confirmation password'} onClick={()=>setShowConfirmation(current=>!current)}>
              {showConfirmation?<EyeOff size={18} aria-hidden="true"/>:<Eye size={18} aria-hidden="true"/>}
            </button>
          </div>
        </>}
      </>}
      <button disabled={busy}>{name?'Sign out':register?'Create account':'Sign in'}</button>
      {!name && <button className="secondary" type="button" disabled={busy} onClick={()=>{setRegister(!register);setShowPassword(false);setShowConfirmation(false);setMessage('')}}>{register?'Back to sign in':'Register'}</button>}
      {message && <p role="status">{message}</p>}
      {Object.entries(errors).map(([field,error])=><p key={field} role="alert">{error.message}</p>)}
    </form>
  </>
}

export default function App(){return <Shell/>}
