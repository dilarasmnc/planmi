import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { api } from '../../api/client'
import { useDateTime } from '../../components/hooks'
import { ErrorAlert } from '../../components/ui'
import { formatNumber } from '../../i18n/format'

interface Summary {
  clinicsTotal: number; clinicsActive: number; clinicsSuspended: number; userCount: number
  /** Son gerçek çalıştırma (kuru çalıştırmalar sayılmaz); hiç çalışmadıysa null. */
  lastKvkkRun: { startedAtUtc: string; trigger: 'Schedule' | 'Manual'; errorCount: number } | null
}

/** Süper adminin özet sayfasındaki platform özeti. Yalnızca `/api/v1/admin/summary` çağrılır; klinik uçları kullanılmaz. */
export function PlatformSummary() {
  const { t, i18n } = useTranslation()
  const fmt = useDateTime()
  const { data, error } = useQuery({ queryKey: ['admin-summary'], queryFn: () => api<Summary>('/api/v1/admin/summary'), refetchInterval: 60_000 })
  if (!data) return error ? <ErrorAlert error={error} /> : <p className="muted">{t('common.loading')}</p>
  const tiles = [
    { key: 'clinicsTotal', value: data.clinicsTotal, to: '/panel/admin/clinics' },
    { key: 'clinicsActive', value: data.clinicsActive, to: '/panel/admin/clinics' },
    { key: 'clinicsSuspended', value: data.clinicsSuspended, to: '/panel/admin/clinics', attention: data.clinicsSuspended > 0 },
    { key: 'users', value: data.userCount, to: '/panel/admin/users' },
  ]
  const run = data.lastKvkkRun
  return (
    <>
      <div className="stat-row">
        {tiles.map((x) => (
          <Link key={x.key} to={x.to} className={`card stat-tile${x.attention ? ' is-attention' : ''}`} data-stat={x.key}>
            <span className="stat-label">{t(`admin.summary.${x.key}`)}</span>
            <span className="stat-value">{formatNumber(x.value, i18n.language)}</span>
          </Link>
        ))}
      </div>
      <section className="card" aria-labelledby="kvkk-run-title" data-testid="summary-kvkk">
        <div className="row">
          <h2 id="kvkk-run-title" className="sched-h2">{t('jobs.kvkk')}</h2>
          <span className="spacer" />
          <Link to="/panel/admin/jobs" className="btn btn-outline btn-sm">{t('admin.summary.openJobs')}</Link>
        </div>
        {run ? (
          <p className="row" style={{ margin: '.5rem 0 0' }}>
            <span>{t('admin.summary.lastRun')}: <strong data-testid="summary-kvkk-when">{fmt(run.startedAtUtc)}</strong> ({t(`jobs.trigger.${run.trigger}`)})</span>
            <span className={`badge ${run.errorCount > 0 ? 'badge-off' : 'badge-ok'}`} data-testid="summary-kvkk-status">
              {run.errorCount > 0 ? t('jobs.errorCount', { count: run.errorCount }) : t('admin.summary.noErrors')}
            </span>
          </p>
        ) : <p className="muted" style={{ margin: '.5rem 0 0' }} data-testid="summary-kvkk-never">{t('admin.summary.neverRun')}</p>}
        <p className="hint" style={{ margin: '.35rem 0 0' }}>{t('admin.summary.dryRunNote')}</p>
      </section>
    </>
  )
}
