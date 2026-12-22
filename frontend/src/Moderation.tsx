import { useState } from 'react'
import { Link } from 'react-router-dom'
import {useModerationReportsQuery,useModerationMetricsQuery,useModerationAccountsQuery,
  useModerationAccountAuditQuery,useModerationRequestAuditQuery,useReviewReportMutation,
  useChangeAccountStatusMutation,type Account,type Mode} from './moderationApi'


export function Moderation({ mode }: { mode: Mode }) {
  const reportQuery=useModerationReportsQuery(mode==='audit'?'audit':'reports',{skip:mode!=='audit'&&mode!=='reports'})
  const metricsQuery=useModerationMetricsQuery(undefined,{skip:mode!=='dashboard'})
  const accountsQuery=useModerationAccountsQuery(undefined,{skip:mode!=='users'})
  const accountAudit=useModerationAccountAuditQuery(undefined,{skip:mode!=='audit'})
  const requestAudit=useModerationRequestAuditQuery(undefined,{skip:mode!=='audit'})
  const [saveAccount,accountMutation]=useChangeAccountStatusMutation()
  const [saveReview,reviewMutation]=useReviewReportMutation()
  const [actionError,setActionError]=useState('')
  const queries=[reportQuery,metricsQuery,accountsQuery,accountAudit,requestAudit]
  const failure=queries.find(query=>query.isError)?.error
  const unauthorized=failure&&'status' in failure&&(failure.status===401||failure.status===403)
  const error=actionError||(failure?(unauthorized?'Administrator sign-in required.':'Could not load moderation data.'):'')
  const loading=queries.some(query=>query.isLoading)
  const busy=accountMutation.isLoading||reviewMutation.isLoading||queries.some(query=>query.isFetching)
  const reports=failure?[]:reportQuery.currentData??[]
  const metrics=failure?undefined:metricsQuery.currentData
  const accounts=failure?[]:accountsQuery.currentData??[]
  const accountActions=failure?[]:accountAudit.currentData??[]
  const requestActions=failure?[]:requestAudit.currentData??[]

  async function changeAccount(account:Account){
    setActionError('')
    try{await saveAccount({id:account.id,suspended:!account.isSuspended}).unwrap()}
    catch{setActionError('Could not change this account status.')}
  }

  async function review(id:number,status:'Hidden'|'Dismissed'){
    setActionError('')
    try{await saveReview({id,status}).unwrap()}
    catch{setActionError('Could not resolve this report. Reload the page and try again.')}
  }

  const title = { reports: 'Reported Listings', audit: 'Audit Log', dashboard: 'Admin Dashboard', users: 'User Management' }[mode]
  return <><div className="heading"><h1>{title}</h1></div>
    {loading && <p role="status">Loading…</p>}
    {error && <p role="alert">{error} <Link to="/account">Account</Link></p>}
    {!loading && !error && mode === 'dashboard' && metrics && <div className="panel">
      <p>Open reports: {metrics.openReports}</p><p>Visible listings: {metrics.campusListings}</p><p>Accounts: {metrics.studentMembers}</p>
    </div>}
    {!loading && mode === 'users' && accounts.map(account => <article className="panel" key={account.id}>
      <h3>{account.displayName}</h3>
      <p>{account.email} · {account.isSuspended ? 'Suspended' : 'Active'}</p>
      <button disabled={busy} onClick={() => void changeAccount(account)}>{account.isSuspended ? 'Restore account' : 'Suspend account'}</button>
    </article>)}
    {!loading && (mode === 'reports' || mode === 'audit') && <>
      {!error && reports.length === 0 && accountActions.length === 0 && requestActions.length === 0 && <p>No records to show.</p>}
      {reports.map(report => <article key={report.id} className="panel">
        <h3>Report #{report.id} · Listing #{report.listingId}</h3>
        <p>{report.reason}</p><p>{report.status}</p>
        {report.reviewedAtUtc && <p>Reviewed {new Date(report.reviewedAtUtc).toLocaleString()} by {report.reviewedBy}</p>}
        {mode === 'reports' && report.status === 'Open' && <>
          <button disabled={busy} onClick={() => void review(report.id, 'Hidden')}>Hide listing</button>{' '}
          <button disabled={busy} className="secondary" onClick={() => void review(report.id, 'Dismissed')}>Dismiss report</button>
        </>}
      </article>)}
      {mode === 'audit' && accountActions.map(action => <article key={action.id} className="panel">
        <h3>{action.suspended ? 'Account suspended' : 'Account restored'}</h3>
        <p>Account {action.accountId} · Administrator {action.adminId}</p>
        <p>{new Date(action.createdAtUtc).toLocaleString()}</p>
      </article>)}
      {mode === 'audit' && requestActions.map(action => <article key={action.id} className="panel">
        <h3>Request #{action.requestId} · {action.status}</h3>
        <p>Actor {action.actorId} · {new Date(action.createdAtUtc.replace(/Z?$/, 'Z')).toLocaleString()}</p>
      </article>)}
    </>}
  </>
}
