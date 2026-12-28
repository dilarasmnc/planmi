import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { api } from '../../api/client'
import type { AppointmentItem, Dentist } from '../../api/types'
import { useAuth, useClinicAccess } from '../../auth/AuthContext'
import { DentistNotLinked } from '../../components/DentistNotLinked'
import { ErrorAlert } from '../../components/ui'
import { PlatformSummary } from '../admin/PlatformSummary'
import { useClinicData, useLocalized, useOwnDentist } from '../calendar/data'
import { formatDate, formatDay, hhmm, utcToZoned } from '../calendar/time'
import '../calendar/calendar.css'
import './settings.css'

interface Dashboard {
  today: string; todayCount: number; pendingCount: number; weekCancelledCount: number; todayAppointments: AppointmentItem[]
  /** Yalnızca yöneticiye dolu gelir: 24 saatten uzun süredir onay bekleyenler (en eski önce, en fazla 20). */
  stalePendingCount: number; stalePending: { appointment: AppointmentItem; pendingSinceUtc: string; pendingDays: number }[]
  /** Yalnızca yöneticiye (4.3): bekleyen silme talepleri ve 30 gün içinde saklama süresi dolacak hastalar. */
  openDataRequests: number; retentionUpcoming: number
}

/** Süper adminin (görüntüleme oturumu yokken) kliniği yoktur: klinik uçları 403 döner, bu yüzden hiçbiri çağrılmaz, platform özeti gösterilir. */
export function DashboardPage() {
  const { t } = useTranslation()
  const { user } = useAuth()
  const { inClinic } = useClinicAccess()
  if (inClinic) return <ClinicDashboard />
  return (
    <div className="stack">
      <div>
        <h1 style={{ marginBottom: '.15rem' }}>{t('auth.welcome', { name: user?.fullName })}</h1>
        <p className="muted" style={{ margin: 0 }}>{t(`roles.${user?.role}`)}</p>
      </div>
      <PlatformSummary />
    </div>
  )
}

function ClinicDashboard() {
  const { t, i18n } = useTranslation()
  const { user, viewSession } = useAuth()
  const { isClinicAdmin } = useClinicAccess()
  const { isDentist, ownDentistId, unlinked, error: ownError } = useOwnDentist()
  // Tedavi listesi boş olan aktif hekimlere randevu atanamaz → yöneticiye uyarı.
  const { data: dentists } = useQuery({
    queryKey: ['dentists'],
    queryFn: () => api<Dentist[]>('/api/v1/clinic/dentists'),
  })
  const withoutTreatments = (dentists ?? []).filter((d) => d.isActive && d.hasNoTreatmentTypes)
  const steps = useSetupSteps(isClinicAdmin)
  const setupPending = isClinicAdmin && (steps === null || steps.some((x) => !x.done))
  const dash = useQuery({
    queryKey: ['dashboard'],
    queryFn: () => api<Dashboard>('/api/v1/clinic/dashboard'),
    enabled: !setupPending && (!isDentist || !!ownDentistId),
    refetchInterval: 60_000,
  })

  return (
    <div className="stack">
      <div>
        <h1 style={{ marginBottom: '.15rem' }}>{t('auth.welcome', { name: user?.fullName })}</h1>
        <p className="muted" style={{ margin: 0 }}>
          {dash.data && <>{formatDay(dash.data.today, i18n.language)} · </>}
          {viewSession?.clinicName ?? user?.clinicName} · {t(`roles.${user?.role}`)}
        </p>
      </div>
      {isClinicAdmin && withoutTreatments.length > 0 && (
        <div className="alert alert-warning" role="status">
          <strong>{t('dashboard.noTreatmentsTitle')}</strong>
          <p style={{ margin: '.25rem 0 0' }}>
            {t('dashboard.noTreatmentsBody', { names: withoutTreatments.map((d) => d.fullName).join(', ') })}
          </p>
        </div>
      )}
      {setupPending && steps && <SetupSteps steps={steps} />}
      {unlinked && <DentistNotLinked />}
      <ErrorAlert error={dash.error ?? ownError} />
      {dash.data && dash.data.stalePendingCount > 0 && <StalePending data={dash.data} />}
      {dash.data && (dash.data.openDataRequests > 0 || dash.data.retentionUpcoming > 0) && <PrivacyAttention data={dash.data} />}
      {dash.data && <TodayOverview data={dash.data} own={isDentist} dentists={dentists ?? []} />}
    </div>
  )
}

function TodayOverview({ data, own, dentists }: { data: Dashboard; own: boolean; dentists: Dentist[] }) {
  const { t } = useTranslation()
  const loc = useLocalized()
  const { settings } = useClinicData()
  const tz = settings?.timeZoneId ?? 'Europe/Istanbul'
  const cal = `/panel/calendar?date=${data.today}`
  // Hekim bazında gruplama; sıra hekim listesindeki sırayla aynı.
  const groups = dentists
    .map((d) => ({ dentist: d, items: data.todayAppointments.filter((a) => a.dentistId === d.id) }))
    .filter((g) => g.items.length > 0)
  const tiles = [
    { key: 'today', value: data.todayCount, to: cal },
    { key: 'pending', value: data.pendingCount, to: cal, attention: data.pendingCount > 0 },
    { key: 'weekCancelled', value: data.weekCancelledCount, to: cal },
  ]

  return (
    <>
      <div className="stat-row">
        {tiles.map((x) => (
          <Link key={x.key} to={x.to} className={`card stat-tile${x.attention ? ' is-attention' : ''}`} data-stat={x.key}>
            <span className="stat-label">{t(`dashboard.stats.${x.key}${own ? 'Own' : ''}`)}</span>
            <span className="stat-value">{x.value}</span>
          </Link>
        ))}
      </div>
      <section className="card" aria-labelledby="today-title">
        <div className="row">
          <h2 id="today-title" className="sched-h2">{t(own ? 'dashboard.todayOwn' : 'dashboard.today')}</h2>
          <span className="spacer" />
          <Link to={cal} className="btn btn-outline btn-sm">{t('dashboard.openCalendar')}</Link>
        </div>
        {groups.length === 0 && <p className="muted" style={{ margin: '.5rem 0 0' }}>{t('dashboard.noAppointments')}</p>}
        <div className="today-groups">
          {groups.map((g) => (
            <div key={g.dentist.id} className="today-group" data-dentist={g.dentist.fullName}>
              {!own && <h3 className="today-dentist">{g.dentist.title ? `${g.dentist.title} ` : ''}{g.dentist.fullName}
                <span className="hint"> · {t('dashboard.count', { count: g.items.length })}</span></h3>}
              <ul className="today-list">
                {g.items.map((a) => {
                  const s = utcToZoned(a.startUtc, tz)
                  const e = utcToZoned(a.endUtc, tz)
                  return (
                    <li key={a.id} className={`today-item status-${a.status}`}>
                      <span className="today-time">{hhmm(s.minutes)}–{hhmm(e.minutes)}</span>
                      <span className="today-who"><strong>{a.patientName}</strong><span className="hint">{loc(a.treatmentName)}</span></span>
                      <span className={`badge status-${a.status}`} title={t(`appointment.status.${a.status}`)}>{t(`appointment.statusShort.${a.status}`)}</span>
                    </li>
                  )
                })}
              </ul>
            </div>
          ))}
        </div>
      </section>
    </>
  )
}

/**
 * Hatırlatmalar yalnızca onaylı randevulara gittiği için uzun süre onay bekleyen randevu hastaya hatırlatılmaz:
 * yöneticiye uyarı (4.1). Her satır o günün takviminde randevuyu açar; onay oradan verilir.
 */
function StalePending({ data }: { data: Dashboard }) {
  const { t, i18n } = useTranslation()
  const loc = useLocalized()
  const { settings } = useClinicData()
  const tz = settings?.timeZoneId ?? 'Europe/Istanbul'
  return (
    <section className="alert alert-warning" role="status" aria-labelledby="stale-title" data-testid="stale-pending">
      <strong id="stale-title">{t('dashboard.stalePending.title', { count: data.stalePendingCount })}</strong>
      <p style={{ margin: '.25rem 0 .5rem' }}>{t('dashboard.stalePending.body')}</p>
      <ul className="stale-list">
        {data.stalePending.map(({ appointment: a, pendingDays }) => {
          const s = utcToZoned(a.startUtc, tz)
          return (
            <li key={a.id} data-testid="stale-item">
              <Link to={`/panel/calendar?date=${s.date}&appointment=${a.id}`}>
                <strong>{a.patientName}</strong> · {loc(a.treatmentName)} · {formatDate(s.date, i18n.language)} {hhmm(s.minutes)}
              </Link>
              <span className="hint"> · {t('dashboard.stalePending.waiting', { count: pendingDays })}</span>
            </li>
          )
        })}
      </ul>
      {data.stalePendingCount > data.stalePending.length && (
        <p className="hint" style={{ margin: '.35rem 0 0' }}>{t('dashboard.stalePending.more', { count: data.stalePendingCount - data.stalePending.length })}</p>
      )}
    </section>
  )
}

interface Step { key: string; to: string; done: boolean }

/** Yeni klinik için kurulum adımları (yalnızca yönetici). Veri yüklenene kadar null. */
function useSetupSteps(enabled: boolean): Step[] | null {
  const { settings, dentists, units, scheduleByDentist, isLoading } = useClinicData()
  if (!enabled) return []
  if (isLoading || !settings) return null
  const active = dentists.filter((d) => d.isActive)
  return [
    { key: 'settings', to: '/panel/settings', done: !!settings.phone && !!settings.address },
    { key: 'dentists', to: '/panel/dentists', done: active.length > 0 },
    { key: 'units', to: '/panel/units', done: units.some((u) => u.isActive) },
    { key: 'schedule', to: '/panel/schedule', done: active.some((d) => scheduleByDentist.get(d.id)?.days.some((x) => x.working.length > 0)) },
  ]
}

/** Yeni klinik için kurulum adımları; hepsi tamamlanınca gizlenir, yerine bugünün özeti gelir. */
function SetupSteps({ steps }: { steps: Step[] }) {
  const { t } = useTranslation()
  return (
    <section className="card setup-card" aria-labelledby="setup-title">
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

/** KVKK (4.3, yalnızca yönetici): bekleyen silme talepleri ve saklama süresi 30 gün içinde dolacak hastalar; ayrıntı Veri talepleri sayfasında. */
function PrivacyAttention({ data }: { data: Dashboard }) {
  const { t } = useTranslation()
  return (
    <section className="alert alert-warning" role="status" aria-labelledby="privacy-title" data-testid="dash-privacy">
      <strong id="privacy-title">{t('dashboard.privacy.title')}</strong>
      <ul style={{ margin: '.35rem 0 .5rem', paddingInlineStart: '1.2rem' }}>
        {data.openDataRequests > 0 && <li data-testid="dash-privacy-requests">{t('dashboard.privacy.requests', { count: data.openDataRequests })}</li>}
        {data.retentionUpcoming > 0 && <li data-testid="dash-privacy-retention">{t('dataRequests.retention.title', { count: data.retentionUpcoming })}</li>}
      </ul>
      <Link to="/panel/data-requests">{t('dashboard.privacy.open')}</Link>
    </section>
  )
}
