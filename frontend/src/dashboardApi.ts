import { createApi, fetchBaseQuery } from '@reduxjs/toolkit/query/react'

type Totals = {
  borrowings: number
  donations: number
  exchanges: number
  estimatedSavingsRm: number | null
  itemsReused: number
}
type SustainabilityMetrics = Totals & { demo: Totals }

export const dashboardApi = createApi({
  reducerPath: 'dashboardApi',
  baseQuery: fetchBaseQuery({ baseUrl: '/api/dashboard/' }),
  refetchOnMountOrArgChange: true,
  endpoints: builder => ({
    campusSustainability: builder.query<SustainabilityMetrics, void>({
      query: () => 'sustainability',
    }),
    personalSustainability: builder.query<SustainabilityMetrics, void>({
      query: () => 'sustainability/me',
      keepUnusedDataFor: 0,
    }),
  }),
})

export const { useCampusSustainabilityQuery, usePersonalSustainabilityQuery } = dashboardApi
