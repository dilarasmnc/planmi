import { QueryClientProvider } from '@tanstack/react-query'
import { createContext, startTransition, useCallback, useContext, useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { useLocation } from 'react-router-dom'
import i18n from '../i18n'
import {
  api, expireViewSession, forgetPreviousSession, leaveForOtherTab, leaveIfAccountChanged, refreshSession, sessionGeneration, tokenStore, viewSessionStore,
} from '../api/client'
import { createQueryClient } from '../api/queryClient'
import { accountChange, announce, onAnnounce, sessionMark } from '../api/tabSync'
import type { AuthResult, UserDto, ViewSessionResult } from '../api/types'

interface AuthState {
  user: UserDto | null
  loading: boolean
  viewSession: ViewSessionResult | null
  login: (email: string, password: string) => Promise<UserDto>
  logout: () => Promise<void>
  /** Tüm cihazlardaki oturumları kapatır. Sunucu onaylamadan bu oturum da kapanmaz: kullanıcı kapandı sanmamalı. */
  logoutAll: () => Promise<void>
  startViewSession: (v: ViewSessionResult) => void
  endViewSession: () => void
}

const AuthContext = createContext<AuthState | null>(null)

let cacheCount = 0
const newCache = () => ({ key: ++cacheCount, client: createQueryClient() })

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<UserDto | null>(null)
  const [loading, setLoading] = useState(true)
  const [viewSession, setViewSession] = useState<ViewSessionResult | null>(() => viewSessionStore.get())
  const [cache, setCache] = useState(newCache)
  const currentCache = useRef(cache)

  /**
   * Oturum değişince (giriş, çıkış, sona erme, görüntüleme oturumu) önceki hesabın verisi silinir. `clear()` tek başına yetmez: önceki
   * oturumda başlamış bir kayıt sonradan dönüp yanıtını önbelleğe yazabilir. Bu yüzden yeni oturum yeni bir önbellekle başlar; `key`
   * tüm ekranları da yeniden kurar (form durumu, açık pencereler).
   */
  const resetCache = useCallback(() => {
    currentCache.current.client.clear()
    currentCache.current = newCache()
    setCache(currentCache.current)
  }, [])

  const endSession = useCallback(() => {
    tokenStore.clear()
    forgetPreviousSession()
    resetCache()
    setViewSession(null)
    setUser(null)
    announce('signedOut')
  }, [resetCache])

  // Aynı tarayıcının başka sekmesinde oturum değişirse bu sekme önceki hesabın ekranında kalmaz.
  useEffect(() => {
    const check = () => { if (document.visibilityState === 'visible') leaveIfAccountChanged() }
    const stop = onAnnounce(leaveForOtherTab)
    document.addEventListener('visibilitychange', check)
    window.addEventListener('pageshow', check)
    return () => {
      stop()
      document.removeEventListener('visibilitychange', check)
      window.removeEventListener('pageshow', check)
    }
  }, [])
  // Herkese açık sayfa değişiklikte yenilenmez; oradan panele geçilirse ilk çizimden önce denetlenir.
  const { pathname } = useLocation()
  useLayoutEffect(() => { leaveIfAccountChanged() }, [pathname])

  // Sayfa yenilendiğinde refresh token ile oturumu geri yükle.
  useEffect(() => {
    tokenStore.onExpired(endSession)
    ;(async () => {
      const startedIn = sessionGeneration()
      try {
        if (tokenStore.hasRefreshToken() && (await refreshSession())) {
          const me = await api<{ user: UserDto }>('/api/v1/auth/me')
          if (startedIn === sessionGeneration()) setUser(me.user) // bu sırada başka hesapla giriş yapılmış olabilir
        }
      } catch {
        if (startedIn === sessionGeneration() && !accountChange()) tokenStore.clear()
      } finally {
        setLoading(false)
      }
    })()
  }, [endSession])

  // Süre ekran açıkken dolarsa klinik verisi ekranda kalmaz (süresi dolan token artık gönderilmediği için sunucu 401 vermez).
  useEffect(() => {
    if (!viewSession) return
    const timer = setTimeout(expireViewSession, Math.max(0, new Date(viewSession.expiresAtUtc).getTime() - Date.now()))
    return () => clearTimeout(timer)
  }, [viewSession])

  const login = useCallback(async (email: string, password: string) => {
    const res = await api<AuthResult>('/api/v1/auth/login', { method: 'POST', json: { email, password } })
    forgetPreviousSession()
    sessionMark.renew()
    tokenStore.setSession(res)
    announce('signedIn')
    resetCache()
    setViewSession(null)
    setUser(res.user)
    if (!localStorage.getItem('planmi.lang')) void i18n.changeLanguage(res.user.preferredLanguage === 'En' ? 'en' : 'tr')
    return res.user
  }, [resetCache])

  const logout = useCallback(async () => {
    const rt = tokenStore.getRefreshToken()
    try {
      if (rt) await api('/api/v1/auth/logout', { method: 'POST', json: { refreshToken: rt } })
    } finally {
      endSession()
    }
  }, [endSession])

  const logoutAll = useCallback(async () => {
    await api('/api/v1/auth/logout-all', { method: 'POST' })
    endSession()
  }, [endSession])

  // startTransition: çağıranın hemen ardından yaptığı navigate() ile aynı anda çizilir (BrowserRouter da geçişle günceller); eski sayfa
  // yeni yetkiyle yeniden kurulup 403 almaz.
  const startViewSession = useCallback((v: ViewSessionResult) => {
    viewSessionStore.set(v)
    announce('viewChanged')
    startTransition(() => { resetCache(); setViewSession(v) })
  }, [resetCache])

  const endViewSession = useCallback(() => {
    viewSessionStore.clear()
    announce('viewChanged')
    startTransition(() => { resetCache(); setViewSession(null) })
  }, [resetCache])

  const value = useMemo(
    () => ({ user, loading, viewSession, login, logout, logoutAll, startViewSession, endViewSession }),
    [user, loading, viewSession, login, logout, logoutAll, startViewSession, endViewSession],
  )
  return (
    <AuthContext.Provider value={value}>
      <QueryClientProvider key={cache.key} client={cache.client}>{children}</QueryClientProvider>
    </AuthContext.Provider>
  )
}

// eslint-disable-next-line react-refresh/only-export-components
export function useAuth() {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider')
  return ctx
}

/** Klinik panelinde aktif rol: görüntüleme oturumundaki süper admin, klinik yöneticisi gibi görür. */
// eslint-disable-next-line react-refresh/only-export-components
export function useClinicAccess() {
  const { user, viewSession } = useAuth()
  const inClinic = !!viewSession || (!!user && user.role !== 'SuperAdmin')
  const isClinicAdmin = !!viewSession || user?.role === 'ClinicAdmin'
  const readOnly = !!viewSession && !viewSession.editMode
  return { inClinic, isClinicAdmin, readOnly }
}
