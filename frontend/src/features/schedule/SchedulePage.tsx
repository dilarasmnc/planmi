import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { api, qs } from '../../api/client'
import type { TimeOff, TimeOffType, WeeklySchedule } from '../../api/types'
import { useAuth, useClinicAccess } from '../../auth/AuthContext'
import { ErrorAlert } from '../../components/ui'
import { useClinicData } from '../calendar/data'
import { addDays, DAY_NAMES, formatDay, hhmm, parseHhmm, todayIn, utcToZoned, zonedToUtc } from '../calendar/time'
import '../calendar/calendar.css'
import './schedule.css'

/** Pazartesiden başlayan gün sırası (API DayOfWeek adları). */
const WEEK = [1, 2, 3, 4, 5, 6, 0].map((i) => DAY_NAMES[i])
type Range = { start: string; end: string } // 'HH:mm'
type Day = { working: Range[]; breaks: Range[] }
type Week = Record<string, Day>

/**
 * Hekim çalışma planı: haftalık mesai ve molalar, hekimin izinleri, klinik tatilleri.
 * Yönetici tüm hekimleri, hekim yalnızca kendini düzenler; sekreter görüntüler. Klinik tatilini yalnızca yönetici girer.
 */
export function SchedulePage() {
  const { t } = useTranslation()
  const { user } = useAuth()
  const { isClinicAdmin, readOnly } = useClinicAccess()
  const { settings, dentists, isLoading, error } = useClinicData()
  const isDentistRole = user?.role === 'Dentist'
  const ownDentistId = isDentistRole ? dentists.find((d) => d.userId === user?.id)?.id ?? null : null
  const visible = dentists.filter((d) => d.isActive && (!isDentistRole || d.id === ownDentistId))
  const [picked, setPicked] = useState('')
  const [dirty, setDirty] = useState(false)
  const dentist = visible.find((d) => d.id === picked) ?? visible[0]
  const tz = settings?.timeZoneId ?? 'Europe/Istanbul'

  const schedule = useQuery({
    queryKey: ['schedule', dentist?.id],
    queryFn: () => api<WeeklySchedule>(`/api/v1/clinic/dentists/${dentist!.id}/schedule`),
    enabled: !!dentist,
  })

  if (isLoading) return <p>{t('common.loading')}</p>
  if (error) return <ErrorAlert error={error} />
  if (isDentistRole && !ownDentistId) return <div className="alert alert-warning">{t('calendar.noDentistProfile')}</div>

  const canEdit = !readOnly && !!dentist && (isClinicAdmin || dentist.id === ownDentistId)
  const pick = (id: string) => {
    if (dirty && !window.confirm(t('schedule.discardChanges'))) return
    setDirty(false)
    setPicked(id)
  }

  return (
    <div className="stack">
      <div className="row cal-toolbar">
        <h1 style={{ margin: 0 }}>{t('schedule.title')}</h1>
        <span className="spacer" />
        {visible.length > 1 && (
          <label className="row sched-picker">
            <span className="hint">{t('appointment.dentist')}</span>
            <select value={dentist?.id ?? ''} onChange={(e) => pick(e.target.value)}>
              {visible.map((d) => <option key={d.id} value={d.id}>{d.fullName}</option>)}
            </select>
          </label>
        )}
      </div>

      {!dentist ? <p className="muted">{t('calendar.noResources')}</p> : (
        <>
          <section className="card">
            <div className="row">
              <h2 className="sched-h2">{t('schedule.weekly')}{visible.length === 1 ? ` · ${dentist.fullName}` : ''}</h2>
            </div>
            <p className="hint">{canEdit ? t('schedule.weeklyHint') : t('schedule.readOnlyHint')}</p>
            <ErrorAlert error={schedule.error} />
            {schedule.data && (
              <WeekEditor key={dentist.id} dentistId={dentist.id} initial={schedule.data}
                canEdit={canEdit} onDirty={setDirty} />
            )}
          </section>

          <TimeOffSection title={t('schedule.leaves')} hint={t('schedule.leavesHint')} dentistId={dentist.id} tz={tz}
            canEdit={canEdit} types={['Leave', 'Other']} />
          <TimeOffSection title={t('schedule.holidays')} hint={t('schedule.holidaysHint')} dentistId={null} tz={tz}
            canEdit={!readOnly && isClinicAdmin} types={['Holiday']} />
        </>
      )}
    </div>
  )
}

// ---------------- Haftalık plan ----------------

const toWeek = (s: WeeklySchedule): Week => Object.fromEntries(WEEK.map((name) => {
  const d = s.days.find((x) => x.dayOfWeek === name)
  const conv = (r: { start: string; end: string }) => ({ start: r.start.slice(0, 5), end: r.end.slice(0, 5) })
  return [name, { working: (d?.working ?? []).map(conv), breaks: (d?.breaks ?? []).map(conv) }]
}))

/** Günün sorunları (istemci tarafı; sunucu da aynı kuralları denetler). */
function dayProblems(d: Day): string[] {
  const out = new Set<string>()
  const check = (rs: Range[]) => {
    const sorted = rs.map((r) => [parseHhmm(r.start), parseHhmm(r.end)]).sort((a, b) => a[0] - b[0])
    sorted.forEach(([s, e], i) => {
      if (Number.isNaN(s) || Number.isNaN(e) || s >= e) out.add('timeRange')
      if (i > 0 && s < sorted[i - 1][1]) out.add('overlap')
    })
  }
  check(d.working)
  check(d.breaks)
  const inside = d.breaks.every((b) => d.working.some((w) => w.start <= b.start && b.end <= w.end))
  if (!inside) out.add('breakOutside')
  return [...out]
}

function WeekEditor({ dentistId, initial, canEdit, onDirty }: {
  dentistId: string; initial: WeeklySchedule; canEdit: boolean; onDirty: (d: boolean) => void
}) {
  const { t } = useTranslation()
  const qc = useQueryClient()
  const [week, setWeek] = useState<Week>(() => toWeek(initial))
  const [saved, setSaved] = useState(false)
  const update = (fn: (w: Week) => Week) => { setWeek(fn); setSaved(false); onDirty(true) }
  const setDay = (name: string, day: Day) => update((w) => ({ ...w, [name]: day }))

  const save = useMutation({
    mutationFn: () => api<WeeklySchedule>(`/api/v1/clinic/dentists/${dentistId}/schedule`, {
      method: 'PUT',
      json: WEEK.map((name) => ({
        dayOfWeek: name,
        working: week[name].working.map((r) => ({ start: `${r.start}:00`, end: `${r.end}:00` })),
        breaks: week[name].breaks.map((r) => ({ start: `${r.start}:00`, end: `${r.end}:00` })),
      })),
    }),
    onSuccess: (data) => {
      onDirty(false)
      setSaved(true)
      qc.setQueryData(['schedule', dentistId], data)
    },
  })

  const problems = Object.fromEntries(WEEK.map((n) => [n, dayProblems(week[n])]))
  const hasProblems = WEEK.some((n) => problems[n].length > 0)
  const copyMonday = () => update((w) => ({
    ...w, ...Object.fromEntries(WEEK.slice(1, 5).map((n) => [n, structuredClone(w.Monday)])),
  }))

  return (
    <div className="stack">
      <div className="sched-week">
        {WEEK.map((name) => {
          const d = week[name]
          const works = d.working.length > 0
          return (
            <div key={name} className={`sched-day${works ? '' : ' is-off'}`} data-day={name}>
              <div className="sched-dayname">
                <strong>{t(`schedule.days.${name}`)}</strong>
                <label className="sched-toggle">
                  <input type="checkbox" checked={works} disabled={!canEdit}
                    onChange={(e) => setDay(name, e.target.checked
                      ? { working: [{ start: '09:00', end: '18:00' }], breaks: [{ start: '12:30', end: '13:30' }] }
                      : { working: [], breaks: [] })} />
                  {works ? t('schedule.working') : t('schedule.notWorking')}
                </label>
              </div>
              {works && (
                <>
                  <RangeList label={t('schedule.hours')} ranges={d.working} canEdit={canEdit} addLabel={t('schedule.addHours')}
                    onChange={(r) => setDay(name, { ...d, working: r })} fallback={{ start: '14:00', end: '18:00' }} />
                  <RangeList label={t('schedule.breaks')} ranges={d.breaks} canEdit={canEdit} addLabel={t('schedule.addBreak')}
                    onChange={(r) => setDay(name, { ...d, breaks: r })} fallback={{ start: '12:30', end: '13:30' }} empty={t('schedule.noBreak')} />
                </>
              )}
              {problems[name].length > 0 && (
                <p className="sched-problem" role="alert">{problems[name].map((p) => t(`schedule.problems.${p}`)).join(' ')}</p>
              )}
            </div>
          )
        })}
      </div>
      <ErrorAlert error={save.error} />
      {saved && <div className="alert alert-success" role="status">{t('schedule.savedHint')}</div>}
      {canEdit && (
        <div className="row">
          <button type="button" className="btn btn-outline btn-sm" onClick={copyMonday}>{t('schedule.copyMonday')}</button>
          <span className="spacer" />
          <button type="button" className="btn btn-outline" onClick={() => { setWeek(toWeek(initial)); onDirty(false); setSaved(false) }}>{t('schedule.reset')}</button>
          <button type="button" className="btn btn-cta" disabled={hasProblems || save.isPending} onClick={() => save.mutate()}>{t('common.save')}</button>
        </div>
      )}
    </div>
  )
}

function RangeList({ label, ranges, canEdit, onChange, addLabel, fallback, empty }: {
  label: string; ranges: Range[]; canEdit: boolean; onChange: (r: Range[]) => void; addLabel: string; fallback: Range; empty?: string
}) {
  const { t } = useTranslation()
  const set = (i: number, patch: Partial<Range>) => onChange(ranges.map((r, j) => (j === i ? { ...r, ...patch } : r)))
  const add = () => {
    const last = ranges[ranges.length - 1]
    if (!last) return onChange([fallback])
    const s = Math.min(parseHhmm(last.end) + 60, 23 * 60)
    onChange([...ranges, { start: hhmm(s), end: hhmm(Math.min(s + 60, 23 * 60 + 59)) }])
  }
  return (
    <div className="sched-ranges">
      <span className="hint">{label}</span>
      {ranges.length === 0 && empty && <span className="hint">{empty}</span>}
      {ranges.map((r, i) => (
        <span key={i} className="sched-range">
          <input type="time" step={300} value={r.start} disabled={!canEdit} aria-label={`${label} ${i + 1} ${t('schedule.from')}`}
            onChange={(e) => set(i, { start: e.target.value })} />
          <span aria-hidden>–</span>
          <input type="time" step={300} value={r.end} disabled={!canEdit} aria-label={`${label} ${i + 1} ${t('schedule.to')}`}
            onChange={(e) => set(i, { end: e.target.value })} />
          {canEdit && <button type="button" className="btn-link sched-x" aria-label={t('schedule.remove')}
            onClick={() => onChange(ranges.filter((_, j) => j !== i))}>×</button>}
        </span>
      ))}
      {canEdit && <button type="button" className="btn-link" onClick={add}>+ {addLabel}</button>}
    </div>
  )
}

// ---------------- İzinler / tatiller ----------------

interface OffForm { type: TimeOffType; allDay: boolean; startDate: string; endDate: string; startTime: string; endTime: string; reason: string }

function TimeOffSection({ title, hint, dentistId, tz, canEdit, types }: {
  title: string; hint: string; dentistId: string | null; tz: string; canEdit: boolean; types: TimeOffType[]
}) {
  const { t, i18n } = useTranslation()
  const qc = useQueryClient()
  const today = todayIn(tz)
  const from = zonedToUtc(today, 0, tz).toISOString()
  const to = zonedToUtc(addDays(today, 365), 0, tz).toISOString()
  const list = useQuery({
    queryKey: ['time-offs', 'upcoming', dentistId ?? 'clinic', from],
    queryFn: () => api<TimeOff[]>(`/api/v1/clinic/time-offs${qs({ from, to, dentistId: dentistId ?? undefined })}`),
  })
  // API hekim filtresinde klinik tatillerini de döndürür; burada yalnızca bu bölümün kayıtları.
  const rows = (list.data ?? []).filter((x) => x.dentistId === dentistId)

  const blank: OffForm = { type: types[0], allDay: true, startDate: today, endDate: today, startTime: '09:00', endTime: '13:00', reason: '' }
  const [form, setForm] = useState<OffForm | null>(null)
  const [result, setResult] = useState<TimeOff | null>(null)
  const invalidate = () => {
    void qc.invalidateQueries({ queryKey: ['time-offs'] })
    void qc.invalidateQueries({ queryKey: ['availability'] })
  }

  const create = useMutation({
    mutationFn: (f: OffForm) => api<TimeOff>('/api/v1/clinic/time-offs', {
      method: 'POST',
      json: {
        dentistId, type: f.type, reason: f.reason.trim() || null,
        start: zonedToUtc(f.startDate, f.allDay ? 0 : parseHhmm(f.startTime), tz).toISOString(),
        end: f.allDay ? zonedToUtc(addDays(f.endDate, 1), 0, tz).toISOString() : zonedToUtc(f.startDate, parseHhmm(f.endTime), tz).toISOString(),
      },
    }),
    onSuccess: (r) => { setForm(null); setResult(r); invalidate() },
  })
  const remove = useMutation({
    mutationFn: (id: string) => api<void>(`/api/v1/clinic/time-offs/${id}`, { method: 'DELETE' }),
    onSuccess: () => { setResult(null); invalidate() },
  })

  const submit = (e: FormEvent) => {
    e.preventDefault()
    if (form) create.mutate(form)
  }
  const invalid = !!form && (form.allDay ? form.endDate < form.startDate : form.endTime <= form.startTime)

  const describe = (x: TimeOff) => {
    const s = utcToZoned(x.startUtc, tz)
    const e = utcToZoned(x.endUtc, tz)
    const fmt = (d: string) => formatDay(d, i18n.language, { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric' })
    if (s.minutes === 0 && e.minutes === 0) {
      const last = addDays(e.date, -1)
      return last === s.date ? `${fmt(s.date)} · ${t('schedule.allDay')}` : `${fmt(s.date)} – ${fmt(last)}`
    }
    return s.date === e.date ? `${fmt(s.date)} · ${hhmm(s.minutes)}–${hhmm(e.minutes)}` : `${fmt(s.date)} ${hhmm(s.minutes)} – ${fmt(e.date)} ${hhmm(e.minutes)}`
  }

  return (
    <section className="card" data-section={dentistId ? 'leaves' : 'holidays'}>
      <div className="row">
        <h2 className="sched-h2">{title}</h2>
        <span className="spacer" />
        {canEdit && !form && <button className="btn btn-outline btn-sm" onClick={() => { setForm(blank); setResult(null); create.reset() }}>+ {t('schedule.addTimeOff')}</button>}
      </div>
      <p className="hint">{hint}</p>

      {result && (result.affectedAppointmentCount ?? 0) > 0 && (
        <div className="alert alert-warning" role="alert">
          {t('schedule.affected', { count: result.affectedAppointmentCount ?? 0 })}{' '}
          <Link to={`/panel/calendar?date=${utcToZoned(result.startUtc, tz).date}`}>{t('schedule.openCalendar')}</Link>
        </div>
      )}

      {form && (
        <form className="card inset sched-form" onSubmit={submit}>
          {types.length > 1 && (
            <div className="field">
              <label>{t('schedule.type')}</label>
              <div className="seg" role="group">
                {types.map((ty) => <button type="button" key={ty} className={form.type === ty ? 'on' : ''} onClick={() => setForm({ ...form, type: ty })}>{t(`schedule.types.${ty}`)}</button>)}
              </div>
            </div>
          )}
          <label className="sched-toggle">
            <input type="checkbox" checked={form.allDay} onChange={(e) => setForm({ ...form, allDay: e.target.checked })} /> {t('schedule.allDay')}
          </label>
          {form.allDay ? (
            <div className="grid-2">
              <div className="field"><label htmlFor={`s-${title}`}>{t('schedule.startDate')}</label>
                <input id={`s-${title}`} type="date" value={form.startDate} min={today}
                  onChange={(e) => setForm({ ...form, startDate: e.target.value, endDate: form.endDate < e.target.value ? e.target.value : form.endDate })} /></div>
              <div className="field"><label htmlFor={`e-${title}`}>{t('schedule.endDate')}</label>
                <input id={`e-${title}`} type="date" value={form.endDate} min={form.startDate} onChange={(e) => setForm({ ...form, endDate: e.target.value })} /></div>
            </div>
          ) : (
            <div className="grid-3">
              <div className="field"><label htmlFor={`d-${title}`}>{t('appointment.date')}</label>
                <input id={`d-${title}`} type="date" value={form.startDate} min={today} onChange={(e) => setForm({ ...form, startDate: e.target.value })} /></div>
              <div className="field"><label htmlFor={`st-${title}`}>{t('schedule.from')}</label>
                <input id={`st-${title}`} type="time" step={300} value={form.startTime} onChange={(e) => setForm({ ...form, startTime: e.target.value })} /></div>
              <div className="field"><label htmlFor={`et-${title}`}>{t('schedule.to')}</label>
                <input id={`et-${title}`} type="time" step={300} value={form.endTime} onChange={(e) => setForm({ ...form, endTime: e.target.value })} /></div>
            </div>
          )}
          <div className="field">
            <label htmlFor={`r-${title}`}>{t('schedule.reason')}</label>
            <input id={`r-${title}`} maxLength={500} value={form.reason} placeholder={t('schedule.reasonPlaceholder')}
              onChange={(e) => setForm({ ...form, reason: e.target.value })} />
            <p className="hint">{t('schedule.reasonHint')}</p>
          </div>
          {invalid && <p className="sched-problem">{t('errors.validation.timeRange')}</p>}
          <ErrorAlert error={create.error} />
          <div className="row">
            <span className="spacer" />
            <button type="button" className="btn btn-outline" onClick={() => setForm(null)}>{t('common.cancel')}</button>
            <button className="btn btn-cta" disabled={invalid || create.isPending}>{t('common.save')}</button>
          </div>
        </form>
      )}

      <ErrorAlert error={list.error ?? remove.error} />
      {rows.length === 0 ? <p className="muted">{t('schedule.noTimeOff')}</p> : (
        <ul className="sched-offs">
          {rows.map((x) => (
            <li key={x.id}>
              <span className={`badge off-badge off-${x.type === 'Holiday' || !x.dentistId ? 'holiday' : 'leave'}`}>{t(`schedule.types.${x.type}`)}</span>
              <span>{describe(x)}</span>
              {x.reason && <span className="hint">· {x.reason}</span>}
              <span className="spacer" />
              {canEdit && <button className="btn-link" disabled={remove.isPending}
                onClick={() => window.confirm(t('schedule.confirmDelete')) && remove.mutate(x.id)}>{t('schedule.remove')}</button>}
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}
