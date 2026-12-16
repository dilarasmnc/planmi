import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Navigate, useLocation } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'

/** Giriş yapılmamışsa login'e yönlendirir. Not: asıl yetki kontrolü her zaman backend'dedir. */
export function RequireAuth({ children, platformAdmin }: { children: ReactNode; platformAdmin?: boolean }) {
  const { user, loading, viewSession } = useAuth()
  const { t } = useTranslation()
  const location = useLocation()
  if (loading) return <p className="muted" style={{ padding: '2rem' }}>{t('common.loading')}</p>
  if (!user) return <Navigate to="/login" replace state={{ from: location.pathname }} />
  if (platformAdmin && (user.role !== 'SuperAdmin' || viewSession)) return <Navigate to="/panel" replace />
  return <>{children}</>
}
