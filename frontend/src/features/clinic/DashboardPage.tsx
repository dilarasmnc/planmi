import { useTranslation } from 'react-i18next'
import { useAuth } from '../../auth/AuthContext'

export function DashboardPage() {
  const { t } = useTranslation()
  const { user, viewSession } = useAuth()
  return (
    <div className="stack">
      <h1>{t('auth.welcome', { name: user?.fullName })}</h1>
      <div className="card">
        <p><span className="badge badge-info">{t(`roles.${user?.role}`)}</span>{' '}
          {viewSession?.clinicName ?? user?.clinicName}</p>
        <p className="muted" style={{ marginBottom: 0 }}>{t('dashboard.comingSoon')}</p>
      </div>
    </div>
  )
}
