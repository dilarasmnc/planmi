import { API_BASE, ApiError, toApiError } from '../../api/client'

/** Yönetim bağlantısı token'ı API'ye adreste değil bu başlıkta gider (sunucu loglarına girmez). */
export const TOKEN_HEADER = 'X-Appointment-Token'

/**
 * Hasta randevu akışının anonim istemcisi. Personel oturumu (Authorization) GÖNDERİLMEZ; 202 yanıtının gövdesi okunur;
 * hata gövdesindeki ek alanlar (`attemptsLeft`, `retryAfterSeconds`) `ApiError.data`'da gelir.
 */
export async function bookingApi<T>(path: string, init: { method?: string; json?: unknown; token?: string } = {}): Promise<T> {
  const headers = new Headers()
  if (init.json !== undefined) headers.set('Content-Type', 'application/json')
  if (init.token) headers.set(TOKEN_HEADER, init.token)
  let res: Response
  try {
    res = await fetch(`${API_BASE}${path}`, {
      method: init.method ?? 'GET', headers, body: init.json !== undefined ? JSON.stringify(init.json) : undefined,
      credentials: 'omit', referrerPolicy: 'no-referrer',
    })
  } catch {
    throw new ApiError(0, 'common.network')
  }
  if (!res.ok) throw await toApiError(res)
  const text = await res.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export const bookingBase = (slug: string) => `/api/v1/public/clinics/${encodeURIComponent(slug)}/booking`
