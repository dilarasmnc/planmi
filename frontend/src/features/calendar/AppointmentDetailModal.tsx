import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { api } from '../../api/client'
import type { AppointmentDetail, AppointmentStatus, Series } from '../../api/types'
import { useClinicAccess } from '../../auth/AuthContext'
import { ErrorAlert, Modal } from '../../components/ui'
import { useDateTime } from '../../components/hooks'
import { isOutsideHoursError, useClinicData, useLocalized } from './data'
import type { FormPreset } from './AppointmentForm'
import { formatDay, hhmm, parseHhmm, utcToZoned, zonedToUtc } from './time'

/**
 * Randevu ayrıntısı: durum işlemleri, taşıma (sürükle-bırakın dokunmatik/klavye alternatifi), notlar,
 * değişiklik geçmişi ve çok seanslı seri işlemleri. Yazma düğmeleri rol ve salt okunur oturuma göre gizlenir;
 * asıl yetki kontrolü backend'dedir.
 */
export function AppointmentDetailModal({ id, isFrontDesk, onClose, onBookSession }: {
  id: string
  isFrontDesk: boolean
  onClose: () => void
  onBookSession: (preset: FormPreset) => void
}) {
  const { t, i18n } = useTranslation()
  const loc = useLocalized()
  const fmt = useDateTime()
  const qc = useQueryClient()
  const { readOnly } = useClinicAccess()
  const { settings, dentists, units, treatments } = useClinicData()
  const tz = settings?.timeZoneId ?? 'Europe/Istanbul'
  const [openedAt] = useState(() => Date.now())

  const detail = useQuery({ queryKey: ['appointment', id], queryFn: () => api<AppointmentDetail>(`/api/v1/clinic/appointments/${id}`) })
  const a = detail.data?.appointment
  const series = useQuery({
    queryKey: ['series', a?.seriesId],
    queryFn: () => api<Series>(`/api/v1/clinic/series/${a!.seriesId}`),
    enabled: !!a?.seriesId,
  })

  const refresh = () => {
    void qc.invalidateQueries({ queryKey: ['appointments'] })
    void qc.invalidateQueries({ queryKey: ['appointment', id] })
    void qc.invalidateQueries({ queryKey: ['series'] })
  }

  const [cancelReason, setCancelReason] = useState('')
  const [showCancel, setShowCancel] = useState(false)
  const status = useMutation({
    mutationFn: (s: AppointmentStatus) => api<AppointmentDetail>(`/api/v1/clinic/appointments/${id}/status`, {
      method: 'POST', json: { version: a!.version, status: s, reason: s === 'Cancelled' ? cancelReason || null : null },
    }),
    onSuccess: () => { setShowCancel(false); refresh() },
  })

  const [move, setMove] = useState<{ date: string; time: string; dentistId: string } | null>(null)
  const doMove = useMutation({
    mutationFn: (allow: boolean) => api<AppointmentDetail>(`/api/v1/clinic/appointments/${id}/move`, {
      method: 'POST',
      json: {
        version: a!.version, start: zonedToUtc(move!.date, parseHhmm(move!.time), tz).toISOString(),
        dentistId: move!.dentistId, allowOutsideWorkingHours: allow,
      },
    }),
    onSuccess: () => { setMove(null); refresh() },
  })

  const [note, setNote] = useState('')
  const addNote = useMutation({
    mutationFn: () => api(`/api/v1/clinic/appointments/${id}/notes`, { method: 'POST', json: { body: note } }),
    onSuccess: () => { setNote(''); refresh() },
  })

  const makeSeries = useMutation({
    mutationFn: () => api<Series>('/api/v1/clinic/series', { method: 'POST', json: { fromAppointmentId: id } }),
    onSuccess: refresh,
  })
  const [askSeriesCancel, setAskSeriesCancel] = useState(false)
  const cancelSeries = useMutation({
    mutationFn: (cancelFutureAppointments: boolean) => api<Series>(`/api/v1/clinic/series/${a!.seriesId}/cancel`, {
      method: 'POST', json: { cancelFutureAppointments },
    }),
    onSuccess: () => { setAskSeriesCancel(false); refresh() },
  })

  if (!a) return <Modal title={t('appointment.detailTitle')} onClose={onClose}>{detail.error ? <ErrorAlert error={detail.error} /> : <p>{t('common.loading')}</p>}</Modal>

  const d = detail.data!
  const start = utcToZoned(a.startUtc, tz)
  const end = utcToZoned(a.endUtc, tz)
  const editable = !readOnly && (a.status === 'Pending' || a.status === 'Confirmed')
  const started = new Date(a.startUtc).getTime() <= openedAt
  const treatment = treatments.find((x) => x.id === a.treatmentTypeId)
  const dentistName = dentists.find((x) => x.id === a.dentistId)?.fullName ?? '—'
  const unitName = units.find((x) => x.id === a.unitId)?.name ?? '—'
  const busy = status.isPending || doMove.isPending || addNote.isPending || makeSeries.isPending || cancelSeries.isPending
  const s = series.data

  return (
    <Modal title={`${a.patientName} · ${hhmm(start.minutes)}–${hhmm(end.minutes)}`} onClose={onClose}>
      <div className="stack">
        {d.warnings.map((w) => <div key={w} className="alert alert-warning">{t(`warnings.${w}`)}</div>)}

        <div className="row">
          <span className={`badge status-${a.status}`}>{t(`appointment.status.${a.status}`)}</span>
          {a.isOutsideWorkingHours && <span className="badge badge-outside">{t('calendar.outsideHours')}</span>}
          {a.isEmergency && <span className="badge badge-off">{t('appointment.emergency')}</span>}
          {a.sessionNo && <span className="badge badge-info">{t('calendar.session', { no: a.sessionNo, count: a.sessionCount })}</span>}
        </div>

        <dl className="facts">
          <dt>{t('appointment.date')}</dt><dd>{formatDay(start.date, i18n.language)} {hhmm(start.minutes)}–{hhmm(end.minutes)}</dd>
          <dt>{t('appointment.treatment')}</dt><dd>{loc(a.treatmentName)}</dd>
          <dt>{t('appointment.dentist')}</dt><dd>{dentistName}</dd>
          <dt>{t('appointment.unit')}</dt><dd>{unitName}</dd>
          <dt>{t('appointment.phone')}</dt><dd>{a.patientPhone ?? '—'}</dd>
          <dt>{t('appointment.email')}</dt><dd>{d.patientEmail ?? '—'}</dd>
          <dt>{t('appointment.source')}</dt><dd>{t(`appointment.sources.${a.source}`)}</dd>
          {d.complaintText && <><dt>{t('appointment.complaint')}</dt><dd>{d.complaintText}</dd></>}
          {d.cancelReason && <><dt>{t('appointment.cancelReason')}</dt>
            <dd>{d.cancelReason === 'series.cancelled' ? t('appointment.cancelledWithSeries') : d.cancelReason}</dd></>}
        </dl>

        <ErrorAlert error={status.error ?? addNote.error ?? makeSeries.error ?? cancelSeries.error} />

        {!readOnly && (
          <div className="row">
            {isFrontDesk && a.status === 'Pending' && <button className="btn btn-cta btn-sm" disabled={busy} onClick={() => status.mutate('Confirmed')}>{t('appointment.actions.confirm')}</button>}
            {started && (a.status === 'Confirmed' || a.status === 'NoShow') && <button className="btn btn-outline btn-sm" disabled={busy} onClick={() => status.mutate('Completed')}>{t('appointment.actions.complete')}</button>}
            {started && (a.status === 'Confirmed' || a.status === 'Completed') && <button className="btn btn-outline btn-sm" disabled={busy} onClick={() => status.mutate('NoShow')}>{t('appointment.actions.noShow')}</button>}
            {editable && <button className="btn btn-outline btn-sm" disabled={busy} onClick={() => setMove({ date: start.date, time: hhmm(start.minutes), dentistId: a.dentistId })}>{t('appointment.actions.move')}</button>}
            {isFrontDesk && editable && <button className="btn btn-danger btn-sm" disabled={busy} onClick={() => setShowCancel(true)}>{t('appointment.actions.cancel')}</button>}
          </div>
        )}

        {showCancel && (
          <div className="card inset">
            <div className="field">
              <label htmlFor="cr">{t('appointment.cancelReason')}</label>
              <input id="cr" value={cancelReason} maxLength={500} onChange={(e) => setCancelReason(e.target.value)} />
            </div>
            <div className="row">
              <button className="btn btn-danger btn-sm" disabled={busy} onClick={() => status.mutate('Cancelled')}>{t('appointment.actions.confirmCancel')}</button>
              <button className="btn btn-outline btn-sm" onClick={() => setShowCancel(false)}>{t('common.cancel')}</button>
            </div>
          </div>
        )}

        {move && (
          <div className="card inset">
            <div className="grid-3">
              <div className="field"><label htmlFor="md">{t('appointment.date')}</label>
                <input id="md" type="date" value={move.date} onChange={(e) => setMove({ ...move, date: e.target.value })} /></div>
              <div className="field"><label htmlFor="mt">{t('appointment.time')}</label>
                <input id="mt" type="time" step={(settings?.slotStepMinutes ?? 15) * 60} value={move.time} onChange={(e) => setMove({ ...move, time: e.target.value })} /></div>
              <div className="field"><label htmlFor="mdn">{t('appointment.dentist')}</label>
                <select id="mdn" value={move.dentistId} disabled={!isFrontDesk} onChange={(e) => setMove({ ...move, dentistId: e.target.value })}>
                  {dentists.filter((x) => x.isActive && x.treatmentTypeIds.includes(a.treatmentTypeId)).map((x) => <option key={x.id} value={x.id}>{x.fullName}</option>)}
                </select></div>
            </div>
            {isOutsideHoursError(doMove.error) ? (
              <div className="alert alert-warning">
                <p style={{ marginTop: 0 }}>{t('errors.appointment.outsideWorkingHours')}</p>
                <button className="btn btn-cta btn-sm" disabled={busy} onClick={() => doMove.mutate(true)}>{t('appointment.saveOutsideHours')}</button>
              </div>
            ) : <ErrorAlert error={doMove.error} />}
            <div className="row">
              <button className="btn btn-cta btn-sm" disabled={busy} onClick={() => doMove.mutate(false)}>{t('common.save')}</button>
              <button className="btn btn-outline btn-sm" onClick={() => setMove(null)}>{t('common.cancel')}</button>
            </div>
          </div>
        )}

        {/* Çok seanslı seri */}
        {!a.seriesId && treatment?.isMultiSession && editable && (
          <button className="btn btn-outline btn-sm" disabled={busy} onClick={() => makeSeries.mutate()}>
            {t('series.makeFromAppointment', { count: treatment.defaultSessionCount ?? 2 })}
          </button>
        )}
        {s && (
          <section>
            <h3>{t('series.title')} {s.status === 'Cancelled' && <span className="badge badge-off">{t('series.cancelledBadge')}</span>}
              {s.isCompleted && <span className="badge badge-ok">{t('series.completedBadge')}</span>}</h3>
            <ol className="session-list">
              {s.sessions.map((x) => (
                <li key={x.id}>
                  <span>{t('calendar.session', { no: x.sessionNo, count: s.sessions.length })} · </span>
                  {x.appointmentId
                    ? <span>{fmt(x.appointmentStartUtc)} <span className={`badge status-${x.appointmentStatus}`}>{t(`appointment.status.${x.appointmentStatus}`)}</span></span>
                    : <span className="muted">{t('series.planned', { date: formatDay(x.plannedDate, i18n.language, { day: 'numeric', month: 'long', year: 'numeric' }) })}{' '}
                      {s.status === 'Active' && !readOnly && (
                        <button className="btn-link" onClick={() => onBookSession({
                          date: x.plannedDate, dentistId: s.dentistId, treatmentTypeId: s.treatmentTypeId,
                          series: { sessionId: x.id, patientName: s.patientName, sessionNo: x.sessionNo },
                        })}>{t('series.book')}</button>
                      )}</span>}
                </li>
              ))}
            </ol>
            {s.status === 'Active' && !readOnly && (askSeriesCancel ? (
              <div className="card inset">
                {s.futureAppointmentCount > 0 ? (
                  <>
                    <p style={{ marginTop: 0 }}>{t('series.cancelQuestion', { count: s.futureAppointmentCount })}</p>
                    <div className="row">
                      {isFrontDesk && <button className="btn btn-danger btn-sm" disabled={busy} onClick={() => cancelSeries.mutate(true)}>{t('series.cancelWithAppointments')}</button>}
                      <button className="btn btn-outline btn-sm" disabled={busy} onClick={() => cancelSeries.mutate(false)}>{t('series.cancelKeepAppointments')}</button>
                      <button className="btn-link" onClick={() => setAskSeriesCancel(false)}>{t('common.cancel')}</button>
                    </div>
                  </>
                ) : (
                  <div className="row">
                    <span>{t('series.cancelConfirm')}</span>
                    <button className="btn btn-danger btn-sm" disabled={busy} onClick={() => cancelSeries.mutate(false)}>{t('common.yes')}</button>
                    <button className="btn-link" onClick={() => setAskSeriesCancel(false)}>{t('common.no')}</button>
                  </div>
                )}
              </div>
            ) : <button className="btn-link" onClick={() => setAskSeriesCancel(true)}>{t('series.cancel')}</button>)}
          </section>
        )}

        <section>
          <h3>{t('appointment.notes')}</h3>
          {d.notes.length === 0 && <p className="hint">{t('appointment.noNotes')}</p>}
          <ul className="note-list">
            {d.notes.map((n) => <li key={n.id}><p>{n.body}</p><span className="hint">{n.authorName} · {fmt(n.createdAtUtc)}</span></li>)}
          </ul>
          {!readOnly && (
            <div className="row">
              <input aria-label={t('appointment.addNote')} placeholder={t('appointment.addNote')} value={note} maxLength={2000}
                onChange={(e) => setNote(e.target.value)} className="note-input" style={{ flex: 1, width: "auto" }} />
              <button className="btn btn-outline btn-sm" disabled={!note.trim() || busy} onClick={() => addNote.mutate()}>{t('common.save')}</button>
            </div>
          )}
          <p className="hint">{t('appointment.noteHint')}</p>
        </section>

        <details>
          <summary>{t('appointment.history')}</summary>
          <ul className="note-list">
            {d.history.map((h, i) => (
              <li key={i}>
                <strong>{t(`appointment.change.${h.change}`)}</strong>{' '}
                {h.change === 'StatusChanged' && `${h.fromStatus ? t(`appointment.status.${h.fromStatus}`) : ''} → ${t(`appointment.status.${h.toStatus}`)}`}
                {h.oldStartUtc && h.newStartUtc && ` ${fmt(h.oldStartUtc)} → ${fmt(h.newStartUtc)}`}
                {h.outsideWorkingHoursConfirmed && <span className="badge badge-outside" style={{ marginLeft: '.4rem' }}>{t('calendar.outsideHours')}</span>}
                <br /><span className="hint">{h.changedByName ?? t('appointment.byPatientOrSystem')} · {fmt(h.atUtc)}</span>
              </li>
            ))}
          </ul>
        </details>
      </div>
    </Modal>
  )
}
