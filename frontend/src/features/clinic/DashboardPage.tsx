import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { api } from '../../api/client'
import type { DentistSummary } from '../../api/types'
import { useAuth, useClinicAccess } from '../../auth/AuthContext'

export function DashboardPage() {
  const { t } = useTranslation()
  const { user, viewSession } = useAuth()
  const { isClinicAdmin } = useClinicAccess()
  // Tedavi listesi boş olan aktif hekimlere randevu atanamaz → yöneticiye uyarı.
  const { data: dentists } = useQuery({
    queryKey: ['dentists'],
    queryFn: () => api<DentistSummary[]>('/api/v1/clinic/dentists'),
    enabled: isClinicAdmin,
  })
  const withoutTreatments = (dentists ?? []).filter((d) => d.isActive && d.hasNoTreatmentTypes)

  return (
    <div className="stack">
      <h1>{t('auth.welcome', { name: user?.fullName })}</h1>
      {withoutTreatments.length > 0 && (
        <div className="alert alert-warning" role="status">
          <strong>{t('dashboard.noTreatmentsTitle')}</strong>
          <p style={{ margin: '.25rem 0 0' }}>
            {t('dashboard.noTreatmentsBody', { names: withoutTreatments.map((d) => d.fullName).join(', ') })}
          </p>
        </div>
      )}
      <div className="card">
        <p><span className="badge badge-info">{t(`roles.${user?.role}`)}</span>{' '}
          {viewSession?.clinicName ?? user?.clinicName}</p>
        <p className="muted" style={{ marginBottom: 0 }}>{t('dashboard.comingSoon')}</p>
      </div>
    </div>
  )
}
