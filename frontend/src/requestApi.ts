import { listingApi } from './listingApi'

export type RequestRow = {
  id: number
  listingId: number
  offeredItemId: number | null
  ownerId: string
  requesterId: string
  sharingType: string
  status: string
  collectionPlan: string | null
  collectionAtUtc: string | null
  ownerHandoverAtUtc: string | null
  requesterHandoverAtUtc: string | null
  returnDueAtUtc: string | null
  rating: number | null
  feedback: string | null
  ownerRating: number | null
}
type RequestUpdate = {
  requestId: number
  listingId: number
  status: string
  updatedAtUtc: string
  incoming: boolean
}

export const requestApi = listingApi.injectEndpoints({
  endpoints: builder => ({
    requestProfile: builder.query<{ id: string; displayName: string; isAdmin: boolean }, void>({
      query: () => '/account/me',
      keepUnusedDataFor: 0,
    }),
    requests: builder.query<RequestRow[], void>({
      query: () => '/requests',
      providesTags: ['Requests'],
      keepUnusedDataFor: 0,
    }),
    requestNotifications: builder.query<RequestUpdate[], void>({
      query: () => '/requests/notifications',
      providesTags: ['Requests'],
      keepUnusedDataFor: 0,
    }),
    submitRequest: builder.mutation<RequestRow, { listingId: number; offeredItemId: number | null }>({
      query: body => ({ url: '/requests', method: 'POST', body }),
      invalidatesTags: result => result ? ['Requests'] : [],
    }),
    updateRequest: builder.mutation<RequestRow, { id: number; method: 'PATCH' | 'PUT'; body: object }>({
      query: ({ id, method, body }) => ({
        url: '/requests/' + id + (method === 'PUT' ? '/feedback' : ''), method, body,
      }),
      invalidatesTags: (result, _error, { method }) => result
        ? method === 'PATCH' ? ['Requests', 'Listings'] : ['Requests']
        : [],
    }),
  }),
})

export const {
  useRequestProfileQuery, useLazyRequestProfileQuery, useRequestsQuery,
  useRequestNotificationsQuery, useSubmitRequestMutation, useUpdateRequestMutation,
} = requestApi
