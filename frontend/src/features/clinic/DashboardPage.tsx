import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { api } from '../../api/client'
import type { DentistSummary } from '../../api/types'
import { useAuth, useClinicAccess } from '../../auth/AuthContext'
import { Link } from 'react-router-dom'
import { useClinicData } from '../calendar/data'
import './settings.css'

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
      {isClinicAdmin && <SetupSteps />}
      <div className="card">
        <p><span className="badge badge-info">{t(`roles.${user?.role}`)}</span>{' '}
          {viewSession?.clinicName ?? user?.clinicName}</p>
        <p className="muted" style={{ marginBottom: 0 }}>{t('dashboard.comingSoon')}</p>
      </div>
    </div>
  )
}

/** Yeni klinik için kurulum adımları; hepsi tamamlanınca gizlenir. */
function SetupSteps() {
  const { t } = useTranslation()
  const { settings, dentists, units, scheduleByDentist, isLoading } = useClinicData()
  if (isLoading || !settings) return null
  const active = dentists.filter((d) => d.isActive)
  const steps = [
    { key: 'settings', to: '/panel/settings', done: !!settings.phone && !!settings.address },
    { key: 'dentists', to: '/panel/dentists', done: active.length > 0 },
    { key: 'units', to: '/panel/units', done: units.some((u) => u.isActive) },
    { key: 'schedule', to: '/panel/schedule', done: active.some((d) => scheduleByDentist.get(d.id)?.days.some((x) => x.working.length > 0)) },
  ]
  if (steps.every((x) => x.done)) return null
  return (
    <section className="card" aria-labelledby="setup-title">
      <h2 id="setup-title" className="sched-h2">{t('setup.title')}</h2>
      <p className="hint" style={{ marginBottom: 0 }}>{t('setup.hint')}</p>
      <ol className="setup-steps">
        {steps.map((x, i) => (
          <li key={x.key} className={x.done ? 'done' : ''} data-step={x.key}>
            <span className="step-no">{x.done ? '✓' : i + 1}</span>
            <span className="step-text">{t(`setup.${x.key}`)}</span>
            {!x.done && <Link className="btn btn-outline btn-sm" to={x.to}>{t('setup.go')}</Link>}
          </li>
        ))}
      </ol>
    </section>
  )
}
