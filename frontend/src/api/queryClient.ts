import { QueryClient } from '@tanstack/react-query'
import { ApiError } from './client'

/** Her oturum kendi önbelleğini kullanır (AuthContext); bu yüzden modül düzeyinde ortak bir örnek yoktur. */
export const createQueryClient = () => new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      refetchOnWindowFocus: false,
      // 4xx hatalarında tekrar deneme yapma (yetki/doğrulama hatası tekrar denemeyle düzelmez).
      retry: (count, err) => !(err instanceof ApiError && err.status >= 400 && err.status < 500) && count < 2,
    },
  },
})
