import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { api, qs } from '../../api/client'
import type { AppointmentSource, ClinicSettings, Dentist, LocalizedText } from '../../api/types'
import { useClinicAccess } from '../../auth/AuthContext'
import { DateInput } from '../../components/DateInput'
import { DentistNotLinked } from '../../components/DentistNotLinked'
import { ErrorAlert } from '../../components/ui'
import { useLocalized, useOwnDentist } from '../calendar/data'
import { addDays, formatDate, formatWeek, mondayOf, todayIn, weekdayName } from '../calendar/time'
import { formatNumber, formatPercent } from '../../i18n/format'
import './reports.css'

interface Totals {
  total: number; pending: number; confirmed: number; completed: number; noShow: number; cancelled: number
  cancellationRate: number | null; noShowRate: number | null; dataRequestCancelled: number
}
interface Day { date: string; active: number; cancelled: number }
interface Occ { id: string; name: string; isActive: boolean; appointments: number; bookedMinutes: number; availableMinutes: number; occupancy: number | null }
interface DentistRow extends Occ { completed: number; noShow: number; cancelled: number }
interface Report {
  from: string; to: string; dentistId: string | null; totals: Totals; daily: Day[]
  dentists: DentistRow[]; units: Occ[]
  treatments: { id: string; name: LocalizedText; count: number }[]
  sources: { source: AppointmentSource; count: number }[]
  survey: {
    enabled: boolean; sent: number; responses: number; averageScore: number | null; responseRate: number | null
    /** [0] = 1 puan … [4] = 5 puan */
    scoreCounts: number[]
    /** İsimsiz: hasta adı/iletişim bilgisi API'de de yok. */
    comments: { weekStart: string; dentistName: string; score: number; comment: string }[]
  }
}

type Preset = 'week' | 'month' | 'last30' | 'custom'

function presetRange(p: Preset, today: string): [string, string] {
  if (p === 'week') { const m = mondayOf(today); return [m, addDays(m, 6)] }
  if (p === 'month') {
    const first = today.slice(0, 8) + '01'
    const [y, mo] = today.split('-').map(Number)
    const last = new Date(Date.UTC(y, mo, 0)).getUTCDate()
    return [first, today.slice(0, 8) + String(last).padStart(2, '0')]
  }
  return [addDays(today, -29), today]
}

export function ReportsPage() {
  const { t, i18n } = useTranslation()
  const { isClinicAdmin } = useClinicAccess()
  const settings = useQuery({ queryKey: ['clinic-settings'], queryFn: () => api<ClinicSettings>('/api/v1/clinic/settings') }).data
  const isAdminView = isClinicAdmin
  const dentists = useQuery({ queryKey: ['dentists'], queryFn: () => api<Dentist[]>('/api/v1/clinic/dentists'), enabled: isAdminView }).data ?? []
  const tz = settings?.timeZoneId ?? 'Europe/Istanbul'
  const [today] = useState(() => todayIn(tz))
  const [preset, setPreset] = useState<Preset>('month')
  const [[from, to], setRange] = useState(() => presetRange('month', today))
  const [dentistId, setDentistId] = useState('')
  const { isDentist, ownDentistId, unlinked, error: ownError } = useOwnDentist()
  const allowed = isClinicAdmin || isDentist
  const valid = from !== '' && to !== '' && from <= to

  const report = useQuery({
    queryKey: ['report', from, to, dentistId],
    queryFn: () => api<Report>(`/api/v1/clinic/reports${qs({ from, to, dentistId: dentistId || undefined })}`),
    enabled: allowed && valid && (!isDentist || !!ownDentistId),
  })

  if (!allowed) return <div className="alert alert-warning">{t('reports.noAccess')}</div>
  if (unlinked) return <DentistNotLinked title={t('reports.titleOwn')} />

  const pick = (p: Preset) => {
    setPreset(p)
    if (p !== 'custom') setRange(presetRange(p, today))
  }
  const d = report.data

  return (
    <div className="stack report-page">
      <div>
        <h1 style={{ marginBottom: '.15rem' }}>{t(isDentist ? 'reports.titleOwn' : 'reports.title')}</h1>
        <p className="muted" style={{ margin: 0 }}>{t('reports.subtitle')}</p>
      </div>

      <div className="card report-filters" role="group" aria-label={t('reports.filters')}>
        <div className="preset-group" role="radiogroup" aria-label={t('reports.period')}>
          {(['week', 'month', 'last30', 'custom'] as const).map((p) => (
            <button key={p} type="button" role="radio" aria-checked={preset === p}
              className={`btn btn-sm ${preset === p ? 'btn-cta' : 'btn-outline'}`} onClick={() => pick(p)}>
              {t(`reports.presets.${p}`)}
            </button>
          ))}
        </div>
        <label className="report-field">
          <span>{t('reports.from')}</span>
          <DateInput value={from} max={to || undefined} onChange={(v) => { setPreset('custom'); setRange([v, to]) }} aria-label={t('reports.from')} />
        </label>
        <label className="report-field">
          <span>{t('reports.to')}</span>
          <DateInput value={to} min={from || undefined} onChange={(v) => { setPreset('custom'); setRange([from, v]) }} aria-label={t('reports.to')} />
        </label>
        {isClinicAdmin && (
          <label className="report-field">
            <span>{t('reports.dentist')}</span>
            <select id="report-dentist" value={dentistId} onChange={(e) => setDentistId(e.target.value)}>
              <option value="">{t('reports.allDentists')}</option>
              {dentists.map((x: Dentist) => <option key={x.id} value={x.id}>{x.fullName}{x.isActive ? '' : ` (${t('common.inactive')})`}</option>)}
            </select>
          </label>
        )}
      </div>

      {!valid && <div className="alert alert-warning">{t('reports.invalidRange')}</div>}
      <ErrorAlert error={report.error ?? ownError} />
      {report.isLoading && <p className="muted">{t('common.loading')}</p>}

      {d && (
        <>
          <p className="hint" style={{ marginBottom: 0 }} data-testid="report-range">
            {formatDate(d.from, i18n.language)} – {formatDate(d.to, i18n.language)}
          </p>
          <StatTiles totals={d.totals} />
          <DailyChart days={d.daily} />
          <OccupancyTable kind="dentists" rows={d.dentists} />
          {d.units.length > 0 && <OccupancyTable kind="units" rows={d.units} />}
          <div className="report-grid">
            <Breakdown title={t('reports.treatments')} id="treatments"
              rows={d.treatments.map((x) => ({ key: x.id, label: x.name, count: x.count }))} />
            <Breakdown title={t('reports.sources')} id="sources"
              rows={d.sources.map((x) => ({ key: x.source, label: t(`appointment.sources.${x.source}`), count: x.count }))} />
          </div>
          <SurveyCard survey={d.survey} />
          <p className="hint">{t('reports.definitions')}</p>
        </>
      )}
    </div>
  )
}

const pct = formatPercent

function StatTiles({ totals }: { totals: Totals }) {
  const { t, i18n } = useTranslation()
  const tiles = [
    { key: 'total', value: String(totals.total) },
    { key: 'completed', value: String(totals.completed) },
    { key: 'cancellationRate', value: pct(totals.cancellationRate, i18n.language), sub: t('reports.ofTotal', { count: totals.cancelled }) },
    { key: 'noShowRate', value: pct(totals.noShowRate, i18n.language), sub: t('reports.ofResolved', { count: totals.noShow }) },
  ]
  return (
    <div className="stat-row">
      {tiles.map((x) => (
        <div key={x.key} className="card stat-tile" data-stat={x.key}>
          <span className="stat-label">{t(`reports.stats.${x.key}`)}</span>
          <span className="stat-value">{x.value}</span>
          {x.sub && <span className="hint stat-sub">{x.sub}</span>}
        </div>
      ))}
      {totals.dataRequestCancelled > 0 && (
        <p className="hint stat-note" data-testid="report-data-request-cancelled">
          {t('reports.dataRequestCancelled', { count: totals.dataRequestCancelled })}
        </p>
      )}
    </div>
  )
}

function niceMax(v: number) {
  if (v <= 4) return 4
  const step = Math.pow(10, Math.floor(Math.log10(v)))
  for (const m of [1, 2, 3, 4, 6, 8, 10]) // eksenin ortası da tam sayı olsun
    if (m * step >= v) return m * step
  return v
}

/** Günlük randevu sayısı: aktif + iptal yığılmış ince çubuklar, üzerine gelince ipucu, tablo görünümü. */
function DailyChart({ days }: { days: Day[] }) {
  const { t, i18n } = useTranslation()
  const [asTable, setAsTable] = useState(false)
  const [hover, setHover] = useState<number | null>(null)
  const max = niceMax(Math.max(0, ...days.map((x) => x.active + x.cancelled)))
  const ticks = [0, max / 2, max]
  const labelEvery = days.length > 16 ? Math.ceil(days.length / 8) : 1
  const h = hover === null ? null : days[hover]

  return (
    <section className="card" aria-labelledby="daily-title">
      <div className="row">
        <h2 id="daily-title" className="sched-h2">{t('reports.daily')}</h2>
        <span className="spacer" />
        <div className="chart-legend" aria-hidden={asTable}>
          <span><i className="sw sw-active" />{t('reports.series.active')}</span>
          <span><i className="sw sw-cancelled" />{t('reports.series.cancelled')}</span>
        </div>
        <button type="button" className="btn btn-outline btn-sm" aria-pressed={asTable} onClick={() => setAsTable((v) => !v)}>
          {t(asTable ? 'reports.showChart' : 'reports.showTable')}
        </button>
      </div>
      {asTable ? (
        <div className="table-wrap">
          <table className="table card-table" data-testid="daily-table">
            <thead><tr><th>{t('reports.date')}</th><th>{t('reports.series.active')}</th><th>{t('reports.series.cancelled')}</th></tr></thead>
            <tbody>
              {days.map((x) => (
                <tr key={x.date}>
                  <td className="card-title">{weekdayName(x.date, i18n.language, 'short')} {formatDate(x.date, i18n.language)}</td>
                  <td className="num" data-label={t('reports.series.active')}>{x.active}</td>
                  <td className="num" data-label={t('reports.series.cancelled')}>{x.cancelled}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : (
        <div className="bar-chart" role="img" aria-label={t('reports.dailyAria', { days: days.length })} onMouseLeave={() => setHover(null)}>
          <div className="bar-axis">{[...ticks].reverse().map((v) => <span key={v}>{v}</span>)}</div>
          <div className="bar-plot">
            <div className="bar-grids">{ticks.map((v) => <div key={v} className="bar-grid" style={{ bottom: `${(v / max) * 100}%` }} />)}</div>
            <div className="bar-cols">
              {days.map((x, i) => (
                <div key={x.date} className={`bar-col${hover === i ? ' is-hover' : ''}`} data-date={x.date}
                  onMouseEnter={() => setHover(i)} onFocus={() => setHover(i)} onBlur={() => setHover(null)} tabIndex={0}
                  aria-label={`${formatDate(x.date, i18n.language)}: ${x.active} ${t('reports.series.active')}, ${x.cancelled} ${t('reports.series.cancelled')}`}>
                  <div className="bar-stack">
                    {x.active > 0 && <div className="bar-seg seg-active" style={{ height: `${(x.active / max) * 100}%` }} />}
                    {x.cancelled > 0 && <div className="bar-seg seg-cancelled" style={{ height: `${(x.cancelled / max) * 100}%` }} />}
                  </div>
                  <span className="bar-label">{i % labelEvery === 0 ? formatDate(x.date, i18n.language, false) : ''}</span>
                </div>
              ))}
            </div>
            {h && hover !== null && (
              <div className="chart-tip" role="status"
                style={{ left: `${((hover + 0.5) / days.length) * 100}%` }}>
                <strong>{weekdayName(h.date, i18n.language, 'short')} {formatDate(h.date, i18n.language)}</strong>
                <span><i className="sw sw-active" />{t('reports.series.active')}: {h.active}</span>
                <span><i className="sw sw-cancelled" />{t('reports.series.cancelled')}: {h.cancelled}</span>
              </div>
            )}
          </div>
        </div>
      )}
    </section>
  )
}

const hours = (min: number, lang: string) => formatNumber(min / 60, lang)

function OccupancyTable({ kind, rows }: { kind: 'dentists' | 'units'; rows: (Occ & Partial<DentistRow>)[] }) {
  const { t, i18n } = useTranslation()
  const isDentist = kind === 'dentists'
  return (
    <section className="card" aria-labelledby={`${kind}-title`}>
      <h2 id={`${kind}-title`} className="sched-h2">{t(`reports.${kind}`)}</h2>
      {rows.length === 0 ? <p className="muted">{t('reports.empty')}</p> : (
        <div className="table-wrap">
          <table className="table card-table occ-table" data-testid={`${kind}-table`}>
            <thead>
              <tr>
                <th>{t(isDentist ? 'reports.dentist' : 'reports.unit')}</th>
                <th className="num">{t('reports.appointments')}</th>
                {isDentist && <><th className="num">{t('appointment.status.Completed')}</th><th className="num">{t('appointment.status.NoShow')}</th><th className="num">{t('appointment.status.Cancelled')}</th></>}
                <th className="num">{t('reports.bookedHours')}</th>
                <th className="occ-col">{t('reports.occupancy')}</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.id} data-row={r.name}>
                  <td className="card-title">{r.name}{!r.isActive && <span className="hint"> ({t('common.inactive')})</span>}</td>
                  <td className="num" data-label={t('reports.appointments')}>{r.appointments}</td>
                  {isDentist && <>
                    <td className="num" data-label={t('appointment.status.Completed')}>{r.completed}</td>
                    <td className="num" data-label={t('appointment.status.NoShow')}>{r.noShow}</td>
                    <td className="num" data-label={t('appointment.status.Cancelled')}>{r.cancelled}</td>
                  </>}
                  <td className="num" data-label={t('reports.bookedHours')}>{hours(r.bookedMinutes, i18n.language)} / {hours(r.availableMinutes, i18n.language)}</td>
                  <td className="occ-col">
                    {r.occupancy === null ? <span className="hint">{t('reports.noHours')}</span> : (
                      <div className="meter" role="meter" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(r.occupancy * 100)}
                        aria-label={`${r.name} ${t('reports.occupancy')}`}>
                        <span className="meter-track"><span className="meter-fill" style={{ width: `${Math.min(100, r.occupancy * 100)}%` }} /></span>
                        <span className="meter-value">{pct(r.occupancy, i18n.language)}</span>
                      </div>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}

function Breakdown({ title, id, rows }: { title: string; id: string; rows: { key: string; label: LocalizedText | string; count: number }[] }) {
  const { t, i18n } = useTranslation()
  const loc = useLocalized()
  const total = rows.reduce((s, r) => s + r.count, 0)
  const max = Math.max(1, ...rows.map((r) => r.count))
  return (
    <section className="card" aria-labelledby={`${id}-title`}>
      <h2 id={`${id}-title`} className="sched-h2">{title}</h2>
      {rows.length === 0 ? <p className="muted">{t('reports.empty')}</p> : (
        <ul className="hbar-list" data-testid={`${id}-list`}>
          {rows.map((r) => (
            <li key={r.key}>
              <span className="hbar-label">{typeof r.label === 'string' ? r.label : loc(r.label)}</span>
              <span className="hbar-track"><span className="hbar-fill" style={{ width: `${(r.count / max) * 100}%` }} /></span>
              <span className="hbar-value">{r.count}<span className="hint"> · {pct(r.count / total, i18n.language, 0)}</span></span>
            </li>
          ))}
        </ul>
      )}
      <p className="hint" style={{ margin: '.5rem 0 0' }}>{t('reports.excludesCancelled')}</p>
    </section>
  )
}

/**
 * İç memnuniyet anketi (4.2): yalnızca panelde. Puan dağılımı tek seri yatay çubuk (değer ve yüzde yazılı); yorumlar en yeniden eskiye.
 * Hasta adı yalnızca klinik personeline görünür (düşük puanda geri dönüş için); hiçbir herkese açık yerde yayınlanmaz.
 */
function SurveyCard({ survey }: { survey: Report['survey'] }) {
  const { t, i18n } = useTranslation()
  const max = Math.max(1, ...survey.scoreCounts)
  return (
    <section className="card survey-card" aria-labelledby="survey-title" data-testid="survey-card">
      <h2 id="survey-title" className="sched-h2">{t('reports.survey.title')}</h2>
      <div className="stat-row">
        <div className="stat-tile"><span className="stat-label">{t('reports.survey.sent')}</span><span className="stat-value" data-testid="survey-sent">{survey.sent}</span></div>
        <div className="stat-tile"><span className="stat-label">{t('reports.survey.responses')}</span>
          <span className="stat-value" data-testid="survey-responses">{survey.responses}</span>
          {survey.responseRate !== null && <span className="hint">{t('reports.survey.rate', { rate: pct(survey.responseRate, i18n.language, 0) })}</span>}</div>
        <div className="stat-tile"><span className="stat-label">{t('reports.survey.average')}</span>
          <span className="stat-value" data-testid="survey-average">{survey.averageScore === null ? '—' : formatNumber(survey.averageScore, i18n.language)}</span>
          <span className="hint">{t('reports.survey.outOf')}</span></div>
      </div>
      {survey.responses === 0 ? <p className="muted" style={{ margin: '.75rem 0 0' }}>{t('reports.survey.noResponses')}</p> : (
        <>
          <h3 className="survey-h3" id="survey-dist">{t('reports.survey.distribution')}</h3>
          <ul className="hbar-list" aria-labelledby="survey-dist" data-testid="survey-distribution">
            {[5, 4, 3, 2, 1].map((score) => {
              const n = survey.scoreCounts[score - 1] ?? 0
              return (
                <li key={score}>
                  <span className="hbar-label">{t('reports.survey.score', { count: score })}</span>
                  <span className="hbar-track"><span className="hbar-fill" style={{ width: `${(n / max) * 100}%` }} /></span>
                  <span className="hbar-value">{n}<span className="hint"> · {pct(n / survey.responses, i18n.language, 0)}</span></span>
                </li>
              )
            })}
          </ul>
          <h3 className="survey-h3">{t('reports.survey.comments')}</h3>
          {survey.comments.length === 0 ? <p className="muted" style={{ margin: 0 }}>{t('reports.survey.noComments')}</p> : (
            <ul className="survey-comments" data-testid="survey-comments">
              {survey.comments.map((c, i) => {
                return (
                  <li key={i}>
                    <span className={`survey-score score-${c.score}`} aria-label={t('reports.survey.score', { count: c.score })}>{c.score}</span>
                    <div>
                      <p className="survey-comment">{c.comment}</p>
                      <span className="hint">{formatWeek(c.weekStart, i18n.language)} · {c.dentistName}</span>
                    </div>
                  </li>
                )
              })}
            </ul>
          )}
        </>
      )}
      <p className="hint" style={{ margin: '.75rem 0 0' }}>{t('reports.survey.privacy')}</p>
    </section>
  )
}
