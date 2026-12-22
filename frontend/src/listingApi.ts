import { createApi, fetchBaseQuery } from '@reduxjs/toolkit/query/react'

export type ApiItem = {
  id:number; title:string; category:string; condition:string; sharingType:string
  ownerName:string; campus:string; imageUrl:string; isAvailable:boolean
  ownerId:string|null
  isDemo:boolean
}

export const listingApi=createApi({
  reducerPath:'listingApi',
  baseQuery:fetchBaseQuery({baseUrl:'/api'}),
  tagTypes:['Listings','Requests','Moderation'],
  endpoints:builder=>({
    catalogue:builder.query<{items:ApiItem[];total:number},{page:number;search:string;category:string;condition:string;sharingType:string}>({
      query:params=>({url:'/items',params}),
      transformResponse:(items:ApiItem[],meta)=>({
        items,total:Number(meta?.response?.headers.get('X-Total-Count')??items.length),
      }),
      providesTags:['Listings'],
    }),
    exchangeOffers:builder.query<ApiItem[],void>({
      query:()=>'/items/offers',
      keepUnusedDataFor:0,
      providesTags:['Listings'],
    }),
    publishListing:builder.mutation<ApiItem,FormData>({
      query:body=>({url:'/items',method:'POST',body}),
      invalidatesTags:result=>result?['Listings']:[],
    }),
  }),
})

export const {useCatalogueQuery,useLazyExchangeOffersQuery,usePublishListingMutation}=listingApi
