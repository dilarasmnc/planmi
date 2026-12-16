import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import i18n from '../i18n'
import { api, refreshSession, tokenStore, viewSessionStore } from '../api/client'
import type { AuthResult, UserDto, ViewSessionResult } from '../api/types'

interface AuthState {
  user: UserDto | null
  loading: boolean
  viewSession: ViewSessionResult | null
  login: (email: string, password: string) => Promise<UserDto>
  logout: () => Promise<void>
  startViewSession: (v: ViewSessionResult) => void
  endViewSession: () => void
}

const AuthContext = createContext<AuthState | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<UserDto | null>(null)
  const [loading, setLoading] = useState(true)
  const [viewSession, setViewSession] = useState<ViewSessionResult | null>(() => viewSessionStore.get())

  const loadMe = useCallback(async () => {
    const me = await api<{ user: UserDto }>('/api/v1/auth/me')
    setUser(me.user)
    return me.user
  }, [])

  // Sayfa yenilendiğinde refresh token ile oturumu geri yükle.
  useEffect(() => {
    tokenStore.onExpired(() => {
      tokenStore.clear()
      setUser(null)
    })
    ;(async () => {
      try {
        if (tokenStore.hasRefreshToken() && (await refreshSession())) await loadMe()
      } catch {
        tokenStore.clear()
      } finally {
        setLoading(false)
      }
    })()
  }, [loadMe])

  const login = useCallback(async (email: string, password: string) => {
    const res = await api<AuthResult>('/api/v1/auth/login', { method: 'POST', json: { email, password } })
    tokenStore.setSession(res)
    setUser(res.user)
    if (!localStorage.getItem('planmi.lang')) void i18n.changeLanguage(res.user.preferredLanguage === 'En' ? 'en' : 'tr')
    return res.user
  }, [])

  const logout = useCallback(async () => {
    const rt = tokenStore.getRefreshToken()
    try {
      if (rt) await api('/api/v1/auth/logout', { method: 'POST', json: { refreshToken: rt } })
    } finally {
      tokenStore.clear()
      setViewSession(null)
      setUser(null)
    }
  }, [])

  const startViewSession = useCallback((v: ViewSessionResult) => {
    viewSessionStore.set(v)
    setViewSession(v)
  }, [])

  const endViewSession = useCallback(() => {
    viewSessionStore.clear()
    setViewSession(null)
  }, [])

  const value = useMemo(
    () => ({ user, loading, viewSession, login, logout, startViewSession, endViewSession }),
    [user, loading, viewSession, login, logout, startViewSession, endViewSession],
  )
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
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
