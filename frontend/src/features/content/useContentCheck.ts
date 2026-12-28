import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { api } from '../../api/client'
import type { ContentCheckResponse, ContentFinding } from './types'

/**
 * Yasak ifade denetimi (sunucudaki tek liste: `Ai/ProhibitedPhrases.cs`). Yazarken 500 ms bekleyip denetler; yalnızca uyarı
 * içindir, hiçbir kaydı engellemez. Hata olursa sessizce uyarı göstermez.
 * Salt okunur oturumda çağrılmaz (`enabled`): sunucu isteği engeller ve denetim kaydına yazar.
 */
export function useContentCheck(texts: Record<string, string | null | undefined>, enabled = true): (field: string) => ContentFinding[] {
  const payload = JSON.stringify(Object.fromEntries(Object.entries(texts).filter(([, v]) => v && v.trim())))
  const [debounced, setDebounced] = useState(payload)
  useEffect(() => {
    const id = window.setTimeout(() => setDebounced(payload), 500)
    return () => window.clearTimeout(id)
  }, [payload])
  const q = useQuery({
    queryKey: ['content-check', debounced],
    queryFn: () => api<ContentCheckResponse>('/api/v1/clinic/content/check', { method: 'POST', json: { texts: JSON.parse(debounced) } }),
    enabled: enabled && debounced !== '{}',
    staleTime: 5 * 60_000,
    retry: false,
    placeholderData: keepPreviousData,
  })
  const current = JSON.parse(payload) as Record<string, string>
  return (field) => (current[field] ? q.data?.findings[field] ?? [] : [])
}
