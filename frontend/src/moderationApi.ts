import { listingApi } from './listingApi'

export type Report = {
  id: number
  listingId: number
  reason: string
  status: string
  reviewedBy: string | null
  reviewedAtUtc: string | null
}
export type Metrics = { openReports: number; campusListings: number; studentMembers: number }
export type Account = { id: string; displayName: string; email: string; isSuspended: boolean }
export type AccountAction = { id: number; accountId: string; adminId: string; suspended: boolean; createdAtUtc: string }
export type RequestAction = { id: number; requestId: number; actorId: string; status: string; createdAtUtc: string }
export type Mode = 'reports' | 'audit' | 'dashboard' | 'users'

export const moderationApi=listingApi.injectEndpoints({
  endpoints:builder=>({
    moderationReports:builder.query<Report[],'reports'|'audit'>({
      query:mode=>mode==='audit'?'/reports/audit':'/reports',
      providesTags:['Moderation'],
      keepUnusedDataFor:0,
    }),
    moderationMetrics:builder.query<Metrics,void>({
      query:()=>'/dashboard/admin',
      providesTags:['Moderation'],
      keepUnusedDataFor:0,
    }),
    moderationAccounts:builder.query<Account[],void>({
      query:()=>'/admin/accounts',
      providesTags:['Moderation'],
      keepUnusedDataFor:0,
    }),
    moderationAccountAudit:builder.query<AccountAction[],void>({
      query:()=>'/admin/accounts/audit',
      providesTags:['Moderation'],
      keepUnusedDataFor:0,
    }),
    moderationRequestAudit:builder.query<RequestAction[],void>({
      query:()=>'/reports/audit/requests',
      providesTags:['Moderation'],
      keepUnusedDataFor:0,
    }),
    reviewReport:builder.mutation<Report,{id:number;status:'Hidden'|'Dismissed'}>({
      query:({id,status})=>({url:'/reports/'+id,method:'PATCH',body:{status}}),
      invalidatesTags:result=>result?['Moderation','Listings']:[],
    }),
    changeAccountStatus:builder.mutation<Account,{id:string;suspended:boolean}>({
      query:({id,suspended})=>({url:'/admin/accounts/'+id,method:'PATCH',body:{suspended}}),
      invalidatesTags:result=>result?['Moderation']:[],
    }),
  }),
})

export const {useModerationReportsQuery,useModerationMetricsQuery,useModerationAccountsQuery,
  useModerationAccountAuditQuery,useModerationRequestAuditQuery,useReviewReportMutation,
  useChangeAccountStatusMutation}=moderationApi
