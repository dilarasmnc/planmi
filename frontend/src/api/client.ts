import { accountChange, sessionMark, type SessionEvent } from './tabSync'
import type { AuthResult, ViewSessionResult } from './types'

export const API_BASE = (import.meta.env.VITE_API_BASE_URL as string | undefined)?.replace(/\/$/, '') ?? ''
const REFRESH_KEY = 'planmi.rt'
const VIEW_KEY = 'planmi.view'

/** Backend ProblemDetails yanıtından üretilen hata. `errorCode` i18n anahtarıdır (errors.<code>). */
export class ApiError extends Error {
  status: number
  errorCode: string
  fields?: Record<string, string[]>
  /** ProblemDetails ek alanları (ör. `attemptsLeft`, `retryAfterSeconds`). */
  data: Record<string, unknown>
  constructor(status: number, errorCode: string, fields?: Record<string, string[]>, data: Record<string, unknown> = {}) {
    super(errorCode)
    this.status = status
    this.errorCode = errorCode
    this.fields = fields
    this.data = data
  }
}

// ---- Token saklama ----
// Access token yalnızca bellekte. Refresh token localStorage'da (SPA + farklı API alan adı için pratik çözüm;
// XSS riskine karşı CSP ve kısa access token ömrü kullanılır — README'de açıklandı).
let accessToken: string | null = null
let onSessionExpired: () => void = () => {}
/** Oturum her değiştiğinde artar; önceki oturumda başlamış istekler geç dönünce yeni oturuma dokunamaz. */
let generation = 0

export const sessionGeneration = () => generation

export const tokenStore = {
  setSession(r: AuthResult) {
    accessToken = r.accessToken
    localStorage.setItem(REFRESH_KEY, r.refreshToken)
  },
  clear() {
    accessToken = null
    sessionMark.clear()
    localStorage.removeItem(REFRESH_KEY)
    sessionStorage.removeItem(VIEW_KEY)
  },
  hasRefreshToken: () => !!localStorage.getItem(REFRESH_KEY),
  getRefreshToken: () => localStorage.getItem(REFRESH_KEY),
  onExpired(cb: () => void) {
    onSessionExpired = cb
  },
}

// ---- Süper admin görüntüleme oturumu (sekme bazlı, sessionStorage) ----
export const viewSessionStore = {
  get(): ViewSessionResult | null {
    const raw = sessionStorage.getItem(VIEW_KEY)
    if (!raw) return null
    const v = JSON.parse(raw) as ViewSessionResult
    if (new Date(v.expiresAtUtc).getTime() <= Date.now()) {
      sessionStorage.removeItem(VIEW_KEY)
      return null
    }
    return v
  },
  set: (v: ViewSessionResult) => sessionStorage.setItem(VIEW_KEY, JSON.stringify(v)),
  clear: () => sessionStorage.removeItem(VIEW_KEY),
}

/** Süresi dolan görüntüleme oturumunu kapatır; tam yenileme bellekteki klinik verisini de siler. */
export function expireViewSession() {
  viewSessionStore.clear()
  window.location.assign('/panel')
}

/**
 * Oturum kapanırken ve yeni giriş yapılırken önceki oturumun izlerini siler. Süren token yenilemesi geçersiz sayılır (yanıtı yeni
 * hesabın token'ının yerine geçemez) ve bu sekmede kalan kişisel veriler silinir: randevu formu taslağı (hasta adı, telefon,
 * e-posta), hasta bağlantısı belirteçleri, görüntüleme oturumu. Yeni anahtarlar da `planmi.` ile başlamalıdır. Dil tercihi
 * localStorage'dadır, kalır.
 */
export function forgetPreviousSession() {
  generation++
  refreshing = null
  accessToken = null
  for (const key of Object.keys(sessionStorage)) if (key.startsWith('planmi.')) sessionStorage.removeItem(key)
}

/** Personel oturumunun verisini gösteren sayfalar. Hastanın açtığı sayfalar başka sekmedeki giriş/çıkıştan etkilenmez. */
const showsSessionData = () =>
  /^\/(panel|login)(\/|$)/.test(window.location.pathname) || new URLSearchParams(window.location.search).get('preview') === '1'

/**
 * Oturum başka bir sekmede değişti: ekran hemen gizlenir (kaydedilmemiş form olsa bile), bu sekmedeki veri silinir ve sayfa tam
 * yenilenir. Çıkışta giriş sayfasına, başka hesapta yeni hesabın Özet'ine gidilir. Paylaşılan localStorage'a dokunmaz: orada artık yeni
 * oturum vardır.
 */
export function leaveForOtherTab(event: SessionEvent) {
  if (!showsSessionData()) return
  const { pathname } = window.location
  if (pathname === '/login' && event !== 'signedIn') return
  document.documentElement.style.display = 'none'
  if (event === 'viewChanged') {
    const wasViewing = !!sessionStorage.getItem(VIEW_KEY)
    viewSessionStore.clear()
    // Hesap aynı: yarıda kesilen token yenilemesi yeni token'ı kaybettirir ve oturumu kapatırdı, bitmesi beklenir.
    void Promise.resolve(refreshing).finally(() => (wasViewing ? window.location.replace('/panel') : window.location.reload()))
    return
  }
  forgetPreviousSession()
  if (!pathname.startsWith('/klinik/')) window.location.replace(event === 'signedOut' ? '/login' : '/panel')
  else window.location.reload() // sayfa önizlemesi
}

/** Haberi kaçırmış sekme (uykuda, geri tuşuyla dönülen) için: hesap değiştiyse sayfadan ayrılır ve true döner. */
export function leaveIfAccountChanged(): boolean {
  const change = accountChange()
  if (!change || !showsSessionData()) return false
  leaveForOtherTab(change)
  return true
}

/** Klinik paneli istekleri görüntüleme token'ını, diğerleri platform token'ını kullanır. */
function tokenFor(path: string): string | null {
  const view = viewSessionStore.get()
  if (view && (path.startsWith('/api/v1/clinic') || path.startsWith('/api/v1/auth/me'))) return view.accessToken
  return accessToken
}

let refreshing: Promise<boolean> | null = null

/**
 * Sekmeler arasında sıra: aynı refresh token iki sekmeden birden gönderilirse sunucu bunu çalınma sayıp tüm oturumları kapatır.
 * Token kilidin içinde okunur; sıradaki sekme bir öncekinin yazdığı yeni token'ı kullanır.
 */
const inTabOrder = <T>(work: () => Promise<T>): Promise<T> =>
  navigator.locks ? navigator.locks.request('planmi.refresh', work) as Promise<T> : work()

/** Aynı anda birden çok 401 gelirse tek bir refresh isteği yapılır. */
export function refreshSession(): Promise<boolean> {
  if (!refreshing) {
    const startedIn = generation
    // Hesap bu sırada bu sekmede veya (haberi henüz gelmemiş olabilir) başka sekmede değiştiyse sonuç ortak depoya yazılmaz.
    const stale = () => {
      if (startedIn !== generation) return true
      if (!accountChange()) return false
      leaveIfAccountChanged()
      return true
    }
    const current = inTabOrder(async () => {
      if (stale()) return false
      const rt = tokenStore.getRefreshToken()
      if (!rt) return false
      try {
        const res = await fetch(`${API_BASE}/api/v1/auth/refresh`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ refreshToken: rt }),
        })
        if (stale()) return false
        if (!res.ok) {
          // Yalnızca token gerçekten geçersizse oturum silinir. 429 (hız sınırı) veya sunucu hatasında token korunur;
          // aksi hâlde geçici bir sorun kullanıcıyı oturumdan atar.
          if (res.status === 400 || res.status === 401 || res.status === 403) tokenStore.clear()
          return false
        }
        const data = (await res.json()) as AuthResult
        if (stale()) return false
        tokenStore.setSession(data)
        return true
      } catch {
        return false
      } finally {
        setTimeout(() => { if (refreshing === current) refreshing = null }, 0)
      }
    })
    refreshing = current
  }
  return refreshing
}

export async function toApiError(res: Response): Promise<ApiError> {
  try {
    const body = await res.json()
    return new ApiError(res.status, body.errorCode ?? 'common.unexpected', body.fields, body ?? {})
  } catch {
    return new ApiError(res.status, res.status === 429 ? 'common.tooManyRequests' : 'common.unexpected')
  }
}

/** Giriş, yenileme ve çıkış uçlarında 401 "yenile ve tekrarla" anlamına gelmez; oturum isteyen iki hesap işleminde gelir. */
const refreshable = (path: string) => !path.startsWith('/api/v1/auth/') || /\/auth\/(change-password|logout-all)$/.test(path)

export async function api<T>(path: string, init: RequestInit & { json?: unknown } = {}, retry = true): Promise<T> {
  const headers = new Headers(init.headers)
  if (init.json !== undefined) headers.set('Content-Type', 'application/json')
  const token = tokenFor(path)
  const startedIn = generation
  if (token) headers.set('Authorization', `Bearer ${token}`)

  let res: Response
  try {
    res = await fetch(`${API_BASE}${path}`, {
      ...init,
      headers,
      body: init.json !== undefined ? JSON.stringify(init.json) : init.body,
    })
  } catch {
    throw new ApiError(0, 'common.network')
  }

  if (res.status === 401 && retry && startedIn === generation && refreshable(path)) {
    const view = viewSessionStore.get()
    if (view && token === view.accessToken) {
      expireViewSession()
    } else {
      const refreshed = await refreshSession()
      // Bu arada oturum değiştiyse istek yeni hesabın token'ıyla tekrarlanmaz, yeni oturum da kapatılmaz.
      if (startedIn === generation) {
        if (refreshed) return api<T>(path, init, false)
        onSessionExpired()
      }
    }
  }
  if (!res.ok) throw await toApiError(res)
  if (res.status === 204 || res.status === 202) return undefined as T
  const text = await res.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export const qs = (params: Record<string, string | number | undefined | null>) => {
  const p = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) if (v !== undefined && v !== null && v !== '') p.set(k, String(v))
  const s = p.toString()
  return s ? `?${s}` : ''
}
