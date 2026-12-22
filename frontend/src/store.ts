import { configureStore, createSlice } from '@reduxjs/toolkit'
import { dashboardApi } from './dashboardApi'
import { listingApi } from './listingApi'

const uiSlice=createSlice({name:'ui',initialState:{role:'student' as 'student'|'admin'},reducers:{showStudent:s=>{s.role='student'},showAdmin:s=>{s.role='admin'}}})
export const {showStudent,showAdmin}=uiSlice.actions
export const store=configureStore({
  reducer:{ui:uiSlice.reducer,[dashboardApi.reducerPath]:dashboardApi.reducer,[listingApi.reducerPath]:listingApi.reducer},
  middleware:getDefaultMiddleware=>getDefaultMiddleware().concat(dashboardApi.middleware,listingApi.middleware),
})
export type RootState=ReturnType<typeof store.getState>
