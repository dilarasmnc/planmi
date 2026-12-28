import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useMemo, useRef, useState, type DragEvent, type MouseEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { useSearchParams } from 'react-router-dom'
import { api, qs } from '../../api/client'
import type { AppointmentDetail, AppointmentItem, TimeOff, WeeklySchedule } from '../../api/types'
import { useAuth, useClinicAccess } from '../../auth/AuthContext'
import { DentistNotLinked } from '../../components/DentistNotLinked'
import { ErrorAlert, Modal } from '../../components/ui'
import { AppointmentDetailModal } from './AppointmentDetailModal'
import { AppointmentForm, type FormPreset } from './AppointmentForm'
import { isOutsideHoursError, useClinicData, useLocalized, useOwnDentist } from './data'
import { DateInput } from '../../components/DateInput'
import { addDays, DAY_NAMES, dayIndex, formatDate, formatDay, weekdayName, hhmm, mondayOf, parseHhmm, todayIn, utcToZoned, zonedToUtc } from './time'
import './calendar.css'

type View = 'day' | 'week'
type Group = 'dentist' | 'unit'
interface Column { key: string; label: string; sub?: string; date: string; dentistId?: string; unitId?: string }
interface PendingMove { appt: AppointmentItem; start: Date; dentistId: string; unitId?: string }

const PX_PER_MIN = 1.1
const STATUS_ICON: Record<string, string> = { Pending: '?', Completed: '✓', NoShow: '✕', Cancelled: '–' }

/**
 * Klinik takvimi: günlük (sütunlar hekim veya ünite) ve haftalık (seçili hekim/ünitenin 7 günü) görünüm.
 * Sürükle-bırak ile taşıma (dokunmatikte randevu ayrıntısındaki "Taşı"), boş alana tıklayınca yeni randevu.
 * Mesai dışı randevular kesik çerçeve ve etiketle işaretlenir; mesai dışı saatler gri, molalar taralı gösterilir.
 */
export function CalendarPage() {
  const { t, i18n } = useTranslation()
  const loc = useLocalized()
  const qc = useQueryClient()
  const { user } = useAuth()
  const { readOnly, isClinicAdmin } = useClinicAccess()
  const { settings, dentists, units, scheduleByDentist, isLoading, error } = useClinicData()
  const tz = settings?.timeZoneId ?? 'Europe/Istanbul'
  const step = settings?.slotStepMinutes ?? 15
  const { isDentist: isDentistRole, ownDentistId, unlinked } = useOwnDentist()
  const isFrontDesk = isClinicAdmin || user?.role === 'Receptionist'

  const [params, setParams] = useSearchParams()
  const [date, setDate] = useState(() => {
    const p = params.get('date')
    return p && /^\d{4}-\d{2}-\d{2}$/.test(p) ? p : todayIn(tz)
  })
  const [view, setView] = useState<View>('day')
  const [group, setGroup] = useState<Group>('dentist')
  const [resourceId, setResourceId] = useState('')
  const [form, setForm] = useState<FormPreset | null>(null)
  // Özetteki "onay bekliyor" satırı randevuyu doğrudan açar (?appointment={id}).
  const [openId, setOpenId] = useState<string | null>(() => {
    const p = params.get('appointment')
    return p && /^[0-9a-f-]{36}$/i.test(p) ? p : null
  })
  const closeDetail = () => {
    setOpenId(null)
    if (params.has('appointment')) setParams((p) => { p.delete('appointment'); return p }, { replace: true })
  }
  const [pendingMove, setPendingMove] = useState<PendingMove | null>(null)
  const [showCancelled, setShowCancelled] = useState(false)
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => { const h = setInterval(() => setNow(Date.now()), 60_000); return () => clearInterval(h) }, [])

  const activeDentists = dentists.filter((d) => d.isActive && (!ownDentistId || d.id === ownDentistId))
  const activeUnits = units.filter((u) => u.isActive)
  const resources = group === 'dentist'
    ? activeDentists.map((d) => ({ id: d.id, name: d.fullName }))
    : activeUnits.map((u) => ({ id: u.id, name: u.name }))
  const selectedResource = resources.find((r) => r.id === resourceId) ?? resources[0]

  const days = view === 'day' ? [date] : Array.from({ length: 7 }, (_, i) => addDays(mondayOf(date), i))
  const columns: Column[] = view === 'day'
    ? resources.map((r) => ({ key: r.id, label: r.name, date, ...(group === 'dentist' ? { dentistId: r.id } : { unitId: r.id }) }))
    : selectedResource
      ? days.map((d) => ({ key: d, label: weekdayName(d, i18n.language, 'short'), sub: formatDate(d, i18n.language, false),
          date: d, ...(group === 'dentist' ? { dentistId: selectedResource.id } : { unitId: selectedResource.id }) }))
      : []

  const fromIso = zonedToUtc(days[0], 0, tz).toISOString()
  const toIso = zonedToUtc(addDays(days[days.length - 1], 1), 0, tz).toISOString()
  const appointments = useQuery({
    queryKey: ['appointments', fromIso, toIso, view === 'week' ? `${group}:${selectedResource?.id}` : 'all', showCancelled],
    queryFn: () => api<AppointmentItem[]>(`/api/v1/clinic/appointments${qs({
      from: fromIso, to: toIso,
      dentistId: view === 'week' && group === 'dentist' ? selectedResource?.id : undefined,
      unitId: view === 'week' && group === 'unit' ? selectedResource?.id : undefined,
      includeCancelled: showCancelled ? 'true' : undefined,
    })}`),
    enabled: !!settings && (!isDentistRole || !!ownDentistId) && (view === 'day' || !!selectedResource),
  })
  const timeOffs = useQuery({
    queryKey: ['time-offs', fromIso, toIso],
    queryFn: () => api<TimeOff[]>(`/api/v1/clinic/time-offs${qs({ from: fromIso, to: toIso })}`),
    enabled: !!settings,
  })
  const items = useMemo(() => (appointments.data ?? []).map((a) => ({
    a, start: utcToZoned(a.startUtc, tz), end: utcToZoned(a.endUtc, tz),
  })), [appointments.data, tz])

  // Görünür saat aralığı: 08–20, mesai ve randevulara göre genişler.
  const [gridStart, gridEnd] = (() => {
    let lo = 8 * 60, hi = 20 * 60
    for (const c of columns) {
      const sch = c.dentistId ? scheduleByDentist.get(c.dentistId) : undefined
      for (const r of workingFor(sch, c.date).working) { lo = Math.min(lo, r[0]); hi = Math.max(hi, r[1]) }
    }
    for (const x of items) {
      lo = Math.min(lo, x.start.minutes)
      hi = Math.max(hi, x.end.date === x.start.date ? x.end.minutes : 24 * 60)
    }
    return [Math.floor(lo / 60) * 60, Math.min(24 * 60, Math.ceil(hi / 60) * 60)]
  })()
  const height = (gridEnd - gridStart) * PX_PER_MIN

  const move = useMutation({
    mutationFn: ({ m, allow }: { m: PendingMove; allow: boolean }) => api<AppointmentDetail>(`/api/v1/clinic/appointments/${m.appt.id}/move`, {
      method: 'POST',
      json: { version: m.appt.version, start: m.start.toISOString(), dentistId: m.dentistId, unitId: m.unitId, allowOutsideWorkingHours: allow },
    }),
    onSuccess: () => { setPendingMove(null); void qc.invalidateQueries({ queryKey: ['appointments'] }); void qc.invalidateQueries({ queryKey: ['appointment'] }) },
    onError: (e, v) => { if (isOutsideHoursError(e) && !v.allow) setPendingMove(v.m) },
  })

  // Taşıma hatası yalnızca ait olduğu görünümde kalır: gün, görünüm veya kaynak değişince kapanır.
  const resetMove = move.reset
  useEffect(() => { resetMove() }, [date, view, group, resourceId, resetMove])

  const grab = useRef(0) // tutulan noktanın randevu başından uzaklığı (dk)
  const canEdit = (a: AppointmentItem) => !readOnly && (a.status === 'Pending' || a.status === 'Confirmed')
    && (!isDentistRole || a.dentistId === ownDentistId)

  const minuteAt = (e: { clientY: number; currentTarget: HTMLElement }) => {
    const top = e.currentTarget.getBoundingClientRect().top
    return gridStart + (e.clientY - top) / PX_PER_MIN
  }
  const snap = (m: number) => Math.max(0, Math.min(24 * 60 - step, Math.round(m / step) * step))

  const onDrop = (e: DragEvent<HTMLDivElement>, col: Column) => {
    e.preventDefault()
    const item = items.find((x) => x.a.id === e.dataTransfer.getData('text/plain'))
    if (!item) return
    const minutes = snap(minuteAt(e) - grab.current)
    const dentistId = col.dentistId ?? item.a.dentistId
    const unitId = col.unitId ?? (dentistId === item.a.dentistId ? item.a.unitId : undefined)
    if (minutes === item.start.minutes && col.date === item.start.date && dentistId === item.a.dentistId && unitId === item.a.unitId) return
    move.reset()
    move.mutate({ m: { appt: item.a, start: zonedToUtc(col.date, minutes, tz), dentistId, unitId }, allow: false })
  }

  const onColumnClick = (e: MouseEvent<HTMLDivElement>, col: Column) => {
    const target = e.target as HTMLElement
    if (readOnly || target.closest('.cal-off') || (target !== e.currentTarget && !target.classList.contains('cal-bg'))) return
    const minutes = Math.floor(minuteAt(e) / step) * step
    setForm({ date: col.date, minutes, dentistId: col.dentistId ?? ownDentistId ?? undefined, unitId: col.unitId })
  }

  if (isLoading) return <p>{t('common.loading')}</p>
  if (error) return <ErrorAlert error={error} />
  if (unlinked) return <DentistNotLinked title={t('calendar.title')} />

  const today = todayIn(tz)
  const nowMin = utcToZoned(new Date(now).toISOString(), tz).minutes
  const shift = (n: number) => setDate(addDays(date, view === 'day' ? n : 7 * n))

  return (
    <div className="stack">
      <div className="row cal-toolbar">
        <h1 style={{ margin: 0 }}>{t('calendar.title')}</h1>
        <span className="spacer" />
        {!readOnly && <button className="btn btn-cta" onClick={() => setForm({ date: date < today ? today : date, dentistId: ownDentistId ?? undefined })}>+ {t('calendar.newAppointment')}</button>}
      </div>

      <div className="row cal-toolbar">
        <button className="btn btn-outline btn-sm" onClick={() => setDate(today)}>{t('calendar.today')}</button>
        <button className="btn btn-outline btn-sm" onClick={() => shift(-1)} aria-label={t('common.previous')}>‹</button>
        <button className="btn btn-outline btn-sm" onClick={() => shift(1)} aria-label={t('common.next')}>›</button>
        <DateInput className="cal-date" value={date} onChange={setDate} aria-label={t('appointment.date')} />
        <strong>{view === 'day' ? formatDay(date, i18n.language) : `${formatDate(days[0], i18n.language)} – ${formatDate(days[6], i18n.language)}`}</strong>
        <span className="spacer" />
        <div className="seg" role="group" aria-label={t('calendar.view')}>
          <button className={view === 'day' ? 'on' : ''} onClick={() => setView('day')}>{t('calendar.day')}</button>
          <button className={view === 'week' ? 'on' : ''} onClick={() => setView('week')}>{t('calendar.week')}</button>
        </div>
        <div className="seg" role="group" aria-label={t('calendar.groupBy')}>
          <button className={group === 'dentist' ? 'on' : ''} onClick={() => { setGroup('dentist'); setResourceId('') }}>{t('calendar.byDentist')}</button>
          <button className={group === 'unit' ? 'on' : ''} onClick={() => { setGroup('unit'); setResourceId('') }}>{t('calendar.byUnit')}</button>
        </div>
        {view === 'week' && resources.length > 1 && (
          <select value={selectedResource?.id ?? ''} onChange={(e) => setResourceId(e.target.value)} aria-label={group === 'dentist' ? t('appointment.dentist') : t('appointment.unit')}>
            {resources.map((r) => <option key={r.id} value={r.id}>{r.name}</option>)}
          </select>
        )}
      </div>

      {move.error && !isOutsideHoursError(move.error) && (
        <div onClick={() => move.reset()}><ErrorAlert error={move.error} /></div>
      )}
      <ErrorAlert error={appointments.error} />

      {columns.length === 0 ? <p className="muted">{t('calendar.noResources')}</p> : (
        <div className="cal-scroll">
          <div className="cal" style={{ ['--cols' as string]: columns.length }}>
            <div className="cal-head cal-corner" />
            {columns.map((c) => (
              <div key={c.key} className={`cal-head${c.date === today && view === 'week' ? ' is-today' : ''}`}>
                <strong>{c.label}</strong>{c.sub && <span className="hint"> {c.sub}</span>}
              </div>
            ))}

            <div className="cal-times" style={{ height }}>
              {Array.from({ length: (gridEnd - gridStart) / 60 }, (_, i) => (
                <div key={i} className="cal-time" style={{ top: i * 60 * PX_PER_MIN }}>{hhmm(gridStart + i * 60)}</div>
              ))}
            </div>

            {columns.map((c) => {
              const sch = c.dentistId ? scheduleByDentist.get(c.dentistId) : undefined
              const wk = workingFor(sch, c.date)
              const colItems = items.filter((x) => x.start.date === c.date
                && (c.dentistId ? x.a.dentistId === c.dentistId : true) && (c.unitId ? x.a.unitId === c.unitId : true))
              return (
                <div key={c.key} className={`cal-col${c.dentistId ? ' has-hours' : ''}`} style={{ height }}
                  onClick={(e) => onColumnClick(e, c)} onDragOver={(e) => e.preventDefault()} onDrop={(e) => onDrop(e, c)}>
                  {c.dentistId && wk.working.map(([s, e], i) => (
                    <div key={`w${i}`} className="cal-bg cal-open" style={{ top: (s - gridStart) * PX_PER_MIN, height: (e - s) * PX_PER_MIN }} />
                  ))}
                  {c.dentistId && wk.breaks.map(([s, e], i) => (
                    <div key={`b${i}`} className="cal-bg cal-break" title={t('calendar.break')} style={{ top: (s - gridStart) * PX_PER_MIN, height: (e - s) * PX_PER_MIN }} />
                  ))}
                  {offsFor(timeOffs.data, c, tz, gridStart, gridEnd).map(({ off, s, e }) => {
                    const holiday = off.type === 'Holiday' || !off.dentistId
                    const label = t(holiday ? 'calendar.holiday' : 'calendar.leave')
                    return (
                      <div key={`o${off.id}`} className={`cal-bg cal-off ${holiday ? 'off-holiday' : 'off-leave'}`}
                        title={`${label}${off.reason ? ` · ${off.reason}` : ''}`}
                        style={{ top: (s - gridStart) * PX_PER_MIN, height: (e - s) * PX_PER_MIN }}>
                        <span className="cal-off-label">{label}{off.reason && (e - s) * PX_PER_MIN > 40 ? <span className="cal-off-reason"> · {off.reason}</span> : null}</span>
                      </div>
                    )
                  })}
                  {Array.from({ length: (gridEnd - gridStart) / 60 }, (_, i) => (
                    <div key={`l${i}`} className="cal-bg cal-line" style={{ top: i * 60 * PX_PER_MIN }} />
                  ))}
                  {c.date === today && nowMin >= gridStart && nowMin <= gridEnd && (
                    <div className="cal-now" style={{ top: (nowMin - gridStart) * PX_PER_MIN }} aria-hidden />
                  )}
                  {colItems.map(({ a, start, end }) => {
                    const endMin = end.date === start.date ? end.minutes : 24 * 60
                    const h = Math.max(18, (endMin - start.minutes) * PX_PER_MIN - 2)
                    const draggable = canEdit(a)
                    return (
                      <button key={a.id} type="button" data-appointment-id={a.id}
                        className={`appt status-${a.status}${a.isOutsideWorkingHours ? ' is-outside' : ''}${a.isEmergency ? ' is-emergency' : ''}${h < 50 ? ' is-compact' : ''}${h < 28 ? ' is-tiny' : ''}`}
                        style={{ top: (start.minutes - gridStart) * PX_PER_MIN, height: h }}
                        draggable={draggable}
                        onDragStart={(e) => {
                          e.dataTransfer.setData('text/plain', a.id)
                          e.dataTransfer.effectAllowed = 'move'
                          grab.current = (e.clientY - e.currentTarget.getBoundingClientRect().top) / PX_PER_MIN
                        }}
                        onClick={(e) => { e.stopPropagation(); setOpenId(a.id) }}
                        title={`${hhmm(start.minutes)}–${hhmm(endMin)} ${a.patientName} · ${loc(a.treatmentName)} · ${t(`appointment.status.${a.status}`)}${a.isOutsideWorkingHours ? ` · ${t('calendar.outsideHours')}` : ''}`}>
                        {/* Ad önceliklidir: dar sütunda rozet yazıları gizlenip yalnızca simge kalır (calendar.css, data-icon). */}
                        <span className="appt-name">{a.patientName}</span>
                        {a.status !== 'Confirmed' && <span className="appt-status" data-icon={STATUS_ICON[a.status]}><span className="appt-badge-text">{t(`appointment.statusShort.${a.status}`)}</span></span>}
                        {a.isOutsideWorkingHours && <span className="appt-flag" data-icon="⏱"><span className="appt-badge-text">{t('calendar.outsideHoursShort')}</span></span>}
                        {a.isEmergency && <span className="appt-flag appt-flag-emg" data-icon="!"><span className="appt-badge-text">{t('appointment.emergency')}</span></span>}
                        <span className="appt-time">{hhmm(start.minutes)}–{hhmm(endMin)}</span>
                        <span className="appt-sub">{loc(a.treatmentName)}{a.sessionNo ? ` · ${a.sessionNo}/${a.sessionCount}` : ''}
                          {view === 'week' || group === 'unit' ? ` · ${group === 'unit' ? dentists.find((d) => d.id === a.dentistId)?.fullName ?? '' : units.find((u) => u.id === a.unitId)?.name ?? ''}` : ''}</span>
                      </button>
                    )
                  })}
                </div>
              )
            })}
          </div>
        </div>
      )}

      <div className="row cal-legend hint">
        {(['Pending', 'Confirmed', 'Completed', 'NoShow', ...(showCancelled ? ['Cancelled' as const] : [])] as const).map((s) => <span key={s}><i className={`dot status-${s}`} /> {t(`appointment.status.${s}`)}</span>)}
        <span><i className="dot dot-outside" /> {t('calendar.outsideHours')}</span>
        <span><i className="dot dot-break" /> {t('calendar.break')}</span>
        <span><i className="dot dot-leave" /> {t('calendar.leave')}</span>
        <span><i className="dot dot-holiday" /> {t('calendar.holiday')}</span>
        <label className="cal-toggle"><input type="checkbox" checked={showCancelled} onChange={(e) => setShowCancelled(e.target.checked)} /> {t('calendar.showCancelled')}</label>
        {!readOnly && <span className="cal-hint-mouse">{t('calendar.dragHint')}</span>}
        {!readOnly && <span className="cal-hint-touch">{t('calendar.touchHint')}</span>}
      </div>

      {pendingMove && (
        <Modal title={t('calendar.outsideHoursTitle')} onClose={() => { setPendingMove(null); move.reset() }}>
          <p>{t('calendar.outsideHoursQuestion', {
            name: pendingMove.appt.patientName,
            when: `${formatDay(utcToZoned(pendingMove.start.toISOString(), tz).date, i18n.language)} ${hhmm(utcToZoned(pendingMove.start.toISOString(), tz).minutes)}`,
          })}</p>
          <div className="row">
            <span className="spacer" />
            <button className="btn btn-outline" onClick={() => { setPendingMove(null); move.reset() }}>{t('common.cancel')}</button>
            <button className="btn btn-cta" disabled={move.isPending} onClick={() => move.mutate({ m: pendingMove, allow: true })}>{t('appointment.saveOutsideHours')}</button>
          </div>
        </Modal>
      )}

      {form && (
        <AppointmentForm preset={form} ownDentistId={ownDentistId} onClose={() => setForm(null)}
          onSaved={(d) => {
            setForm(null)
            const start = utcToZoned(d.appointment.startUtc, tz)
            setDate(start.date)
            setOpenId(d.appointment.id)
          }} />
      )}
      {openId && !form && (
        <AppointmentDetailModal id={openId} isFrontDesk={isFrontDesk} onClose={closeDetail}
          onBookSession={(p) => setForm(p)} />
      )}
    </div>
  )
}

/** Hekimin o günkü mesai ve mola aralıkları (gece yarısından dakika). */
function workingFor(schedule: WeeklySchedule | undefined, date: string) {
  const day = schedule?.days.find((d) => d.dayOfWeek === DAY_NAMES[dayIndex(date)])
  const conv = (r: { start: string; end: string }) => [parseHhmm(r.start), parseHhmm(r.end)] as [number, number]
  return { working: (day?.working ?? []).map(conv), breaks: (day?.breaks ?? []).map(conv) }
}

/**
 * Sütuna düşen izin/tatil aralıkları (görünür saatlere kırpılmış, dakika). Klinik tatili (hekimsiz) tüm sütunlarda,
 * hekim izni yalnızca o hekimin sütununda görünür (ünite görünümünde hekim izni gösterilmez).
 */
function offsFor(offs: TimeOff[] | undefined, c: Column, tz: string, lo: number, hi: number) {
  return (offs ?? []).flatMap((off) => {
    if (off.dentistId && off.dentistId !== c.dentistId) return []
    const st = utcToZoned(off.startUtc, tz)
    const en = utcToZoned(off.endUtc, tz)
    if (st.date > c.date || en.date < c.date || (en.date === c.date && en.minutes === 0)) return []
    const s = Math.max(lo, st.date < c.date ? 0 : st.minutes)
    const e = Math.min(hi, en.date > c.date ? 24 * 60 : en.minutes)
    return e > s ? [{ off, s, e }] : []
  })
}
