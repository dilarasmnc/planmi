import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useMemo, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { api, qs } from '../../api/client'
import type { AppointmentDetail, Language, Patient, Slot } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'
import { DateInput } from '../../components/DateInput'
import { TimeInput } from '../../components/TimeInput'
import { ErrorAlert, FieldError, Modal } from '../../components/ui'
import { LegalText } from '../../components/LegalText'
import type { ConsentOverview } from '../consent/types'
import { isOutsideHoursError, useClinicData, useLocalized } from './data'
import { hhmm, parseHhmm, utcToZoned, zonedToUtc } from './time'

export interface FormPreset {
  date: string
  minutes?: number
  dentistId?: string
  unitId?: string
  treatmentTypeId?: string
  /** Seri seansı için: hasta seriden gelir, tedavi sabittir. */
  series?: { sessionId: string; patientName: string; sessionNo: number }
}

/**
 * Personelin randevu formu. Kurallar backend'dedir; form yalnızca kullanıcıyı yönlendirir:
 * mesai dışı hatasında "Mesai dışı, yine de kaydet" onayı sorar, e-postasız hastada uyarı gösterir,
 * KVKK kutusu işaretlenmeden kaydetmez.
 */
export function AppointmentForm({ preset, ownDentistId, onClose, onSaved }: {
  preset: FormPreset
  ownDentistId?: string | null
  onClose: () => void
  onSaved: (d: AppointmentDetail) => void
}) {
  const { t } = useTranslation()
  const { user } = useAuth()
  const loc = useLocalized()
  const qc = useQueryClient()
  const { settings, dentists, units, treatments } = useClinicData()
  const tz = settings?.timeZoneId ?? 'Europe/Istanbul'

  const [patientMode, setPatientMode] = useState<'existing' | 'new'>('new')
  const [search, setSearch] = useState('')
  const [patient, setPatient] = useState<Patient | null>(null)
  const [newPatient, setNewPatient] = useState({ fullName: '', phone: '', email: '', language: 'Tr' as Language })
  const [treatmentTypeId, setTreatmentTypeId] = useState(preset.treatmentTypeId ?? '')
  const [dentistId, setDentistId] = useState(preset.dentistId ?? ownDentistId ?? '')
  const [unitId, setUnitId] = useState(preset.unitId ?? '')
  const [date, setDate] = useState(preset.date)
  const [time, setTime] = useState(hhmm(preset.minutes ?? 9 * 60))
  const [duration, setDuration] = useState<number | ''>('')
  const [isEmergency, setIsEmergency] = useState(false)
  const [complaint, setComplaint] = useState('')
  const [note, setNote] = useState('')
  const [consent, setConsent] = useState(false)
  const [explicitConsent, setExplicitConsent] = useState(false)
  const [checkupConsent, setCheckupConsent] = useState(false)
  const checkupOffered = !!settings?.checkupReminderEnabled
  const [source, setSource] = useState<'Phone' | 'WalkIn' | 'Staff'>('Phone')

  const activeTreatments = treatments.filter((x) => x.isActive)
  const treatment = treatments.find((x) => x.id === treatmentTypeId)
  const dentistOptions = dentists.filter((d) => d.isActive && (!ownDentistId || d.id === ownDentistId))
  const unitOptions = units.filter((u) => u.isActive && (!treatment || treatment.allowedUnitIds.length === 0 || treatment.allowedUnitIds.includes(u.id)))
  const isSeries = !!preset.series

  const patients = useQuery({
    queryKey: ['patients', search],
    queryFn: () => api<Patient[]>(`/api/v1/clinic/patients${qs({ q: search })}`),
    enabled: patientMode === 'existing' && search.trim().length >= 2,
  })

  // Hızlı seçim: seçili tedavi/hekim/gün için müsait saatler (mesai içi).
  const slots = useQuery({
    queryKey: ['availability', treatmentTypeId, dentistId, date, isEmergency],
    queryFn: () => api<Slot[]>(`/api/v1/clinic/availability${qs({ treatmentTypeId, from: date, dentistId, emergency: String(isEmergency) })}`),
    enabled: !!treatmentTypeId && !!dentistId && !!date,
  })
  const slotTimes = useMemo(
    () => [...new Set((slots.data ?? []).map((s) => utcToZoned(s.startUtc, tz).minutes))].sort((a, b) => a - b),
    [slots.data, tz])

  const save = useMutation({
    mutationFn: (allowOutsideWorkingHours: boolean) => api<AppointmentDetail>('/api/v1/clinic/appointments', {
      method: 'POST',
      json: {
        patientId: !isSeries && patientMode === 'existing' ? patient?.id : undefined,
        patient: !isSeries && patientMode === 'new'
          ? { ...newPatient, phone: newPatient.phone || null, email: newPatient.email || null } : undefined,
        seriesSessionId: preset.series?.sessionId,
        treatmentTypeId, dentistId, unitId: unitId || null,
        start: zonedToUtc(date, parseHhmm(time), tz).toISOString(),
        durationMinutes: duration === '' ? null : duration,
        isEmergency, allowOutsideWorkingHours, source,
        complaintText: (explicitConsent && complaint.trim()) || null, note: note || null, informationNoticeConfirmed: consent, explicitConsent,
        checkupReminderConsent: checkupOffered && checkupConsent,
      },
    }),
    onSuccess: (d) => {
      void qc.invalidateQueries({ queryKey: ['appointments'] })
      void qc.invalidateQueries({ queryKey: ['series'] })
      onSaved(d)
    },
  })

  const submit = (e: FormEvent) => {
    e.preventDefault()
    save.mutate(false)
  }

  const missingEmail = !isSeries && (patientMode === 'new'
    ? !newPatient.email.trim() && !!(newPatient.fullName.trim() || newPatient.phone.trim()) : !!patient && !patient.email)
  const err = save.error
  const canSubmit = consent && !!treatmentTypeId && !!dentistId && (isSeries || (patientMode === 'new' ? !!newPatient.fullName.trim() : !!patient))

  return (
    <Modal title={isSeries ? t('appointment.newSessionTitle', { no: preset.series!.sessionNo }) : t('appointment.newTitle')} onClose={onClose}>
      <form onSubmit={submit} noValidate>
        {isSeries ? (
          <p><strong>{preset.series!.patientName}</strong></p>
        ) : (
          <fieldset className="fieldset">
            <legend>{t('appointment.patient')}</legend>
            <div className="row" role="radiogroup" style={{ marginBottom: '.75rem' }}>
              <label><input type="radio" checked={patientMode === 'new'} onChange={() => setPatientMode('new')} /> {t('appointment.newPatient')}</label>
              <label><input type="radio" checked={patientMode === 'existing'} onChange={() => setPatientMode('existing')} /> {t('appointment.existingPatient')}</label>
            </div>
            {patientMode === 'existing' ? (
              <div className="field">
                <label htmlFor="pq">{t('appointment.searchPatient')}</label>
                <input id="pq" value={search} onChange={(e) => { setSearch(e.target.value); setPatient(null) }} placeholder={t('appointment.searchHint')} />
                {patient ? (
                  <p className="hint">✓ {patient.fullName} · {patient.phone ?? '—'} · {patient.email ?? '—'}</p>
                ) : (
                  <ul className="pick-list">
                    {(patients.data ?? []).map((p) => (
                      <li key={p.id}><button type="button" className="btn-link" onClick={() => setPatient(p)}>
                        {p.fullName} · {p.phone ?? '—'} · {p.email ?? '—'}</button></li>
                    ))}
                    {patients.data?.length === 0 && <li className="hint">{t('appointment.noPatientFound')}</li>}
                  </ul>
                )}
              </div>
            ) : (
              <>
                <div className="field">
                  <label htmlFor="pn">{t('appointment.fullName')}</label>
                  <input id="pn" value={newPatient.fullName} onChange={(e) => setNewPatient({ ...newPatient, fullName: e.target.value })} required />
                  <FieldError error={err} field="patient.fullName" />
                </div>
                <div className="grid-2">
                  <div className="field">
                    <label htmlFor="pp">{t('appointment.phone')}</label>
                    <input id="pp" type="tel" value={newPatient.phone} onChange={(e) => setNewPatient({ ...newPatient, phone: e.target.value })} />
                    <FieldError error={err} field="patient.phone" />
                  </div>
                  <div className="field">
                    <label htmlFor="pe">{t('appointment.email')}</label>
                    <input id="pe" type="email" value={newPatient.email} onChange={(e) => setNewPatient({ ...newPatient, email: e.target.value })} />
                    <FieldError error={err} field="patient.email" />
                  </div>
                </div>
              </>
            )}
            {missingEmail && <div className="alert alert-warning">{t('warnings.patient.noEmail')}</div>}
          </fieldset>
        )}

        <div className="field">
          <label htmlFor="tt">{t('appointment.treatment')}</label>
          <select id="tt" value={treatmentTypeId} disabled={isSeries}
            onChange={(e) => { setTreatmentTypeId(e.target.value); setDuration(''); setUnitId('') }}>
            <option value="">{t('common.select')}</option>
            {activeTreatments.map((x) => <option key={x.id} value={x.id}>{loc(x.name)} ({x.durationMinutes} {t('common.minutesShort')})</option>)}
          </select>
        </div>

        <div>
          <div className="field">
            <label htmlFor="dt">{t('appointment.dentist')}</label>
            <select id="dt" value={dentistId} onChange={(e) => setDentistId(e.target.value)} disabled={!!ownDentistId}>
              <option value="">{t('common.select')}</option>
              {dentistOptions.map((d) => {
                const able = !treatmentTypeId || d.treatmentTypeIds.includes(treatmentTypeId)
                return <option key={d.id} value={d.id} disabled={!able}>
                  {d.fullName}{d.hasNoTreatmentTypes ? ` (${t('appointment.dentistNoTreatments')})` : !able ? ` (${t('appointment.dentistNotEligible')})` : ''}
                </option>
              })}
            </select>
          </div>
        </div>

        <div className="grid-2">
          <div className="field">
            <label htmlFor="dd">{t('appointment.date')}</label>
            <DateInput id="dd" value={date} onChange={setDate} />
          </div>
          <div className="field">
            <label htmlFor="tm">{t('appointment.time')}</label>
            <TimeInput id="tm" value={time} onChange={(v) => setTime(v)} />
          </div>
        </div>
        {slotTimes.length > 0 && (
          <div className="field">
            <span className="hint">{t('appointment.freeTimes')}</span>
            <div className="chips">
              {slotTimes.slice(0, 40).map((m) => (
                <button key={m} type="button" className={`chip${parseHhmm(time) === m ? ' chip-on' : ''}`} onClick={() => setTime(hhmm(m))}>{hhmm(m)}</button>
              ))}
            </div>
          </div>
        )}
        {slots.data && slotTimes.length === 0 && <p className="hint">{t('appointment.noFreeTimes')}</p>}

        <div className="row" style={{ marginBottom: '1rem' }}>
          <label><input type="checkbox" checked={isEmergency} onChange={(e) => setIsEmergency(e.target.checked)} /> {t('appointment.emergency')}</label>
        </div>

        <fieldset className="consent-block" data-testid="staff-consents">
          <legend>{t('appointment.kvkkTitle')}</legend>
          <label className="consent">
            <input type="checkbox" checked={consent} onChange={(e) => setConsent(e.target.checked)} required data-testid="staff-notice" />
            <span>{t('appointment.kvkkConsent')} *<br /><span className="hint">{t('appointment.kvkkConsentHint', { name: user?.fullName })}</span></span>
          </label>
          <ConsentNoticeDetails />
          <label className="consent">
            <input type="checkbox" checked={explicitConsent} onChange={(e) => setExplicitConsent(e.target.checked)} data-testid="staff-explicit" />
            <span>{t('appointment.explicitConsent')}<br /><span className="hint">{t('appointment.explicitConsentHint')}</span></span>
          </label>
          {explicitConsent ? (
            <div className="field" style={{ marginBottom: 0 }}>
              <label htmlFor="cp">{t('appointment.complaint')}</label>
              <textarea id="cp" rows={2} maxLength={2000} value={complaint} onChange={(e) => setComplaint(e.target.value)} />
              <span className="hint">{t('appointment.complaintHint')}</span>
            </div>
          ) : <p className="hint" style={{ margin: 0 }} data-testid="complaint-locked">{t('appointment.complaintNeedsConsent')}</p>}
          {checkupOffered && (
            <label className="consent">
              <input type="checkbox" checked={checkupConsent} onChange={(e) => setCheckupConsent(e.target.checked)} data-testid="staff-checkup" />
              <span>{t('appointment.checkupConsent')}<br /><span className="hint">{t('appointment.checkupConsentHint')}</span></span>
            </label>
          )}
        </fieldset>

        {/* Çoğu randevuda gerekmeyen alanlar kapalı gelir; ünite sütunundan açıldıysa seçili ünite görünsün. */}
        <details className="more-options" open={!!preset.unitId} data-testid="more-options">
          <summary>{t('appointment.moreOptions')}</summary>
          <div className="grid-2">
            <div className="field">
              <label htmlFor="un">{t('appointment.unit')}</label>
              <select id="un" value={unitId} onChange={(e) => setUnitId(e.target.value)}>
                <option value="">{t('appointment.unitAuto')}</option>
                {unitOptions.map((u) => <option key={u.id} value={u.id}>{u.name}</option>)}
              </select>
            </div>
            <div className="field">
              <label htmlFor="du">{t('appointment.duration')}</label>
              <input id="du" type="number" min={5} max={480} step={5} placeholder={treatment ? String(treatment.durationMinutes) : ''}
                value={duration} onChange={(e) => setDuration(e.target.value === '' ? '' : Number(e.target.value))} />
            </div>
            <div className="field">
              <label htmlFor="src">{t('appointment.source')}</label>
              <select id="src" value={source} onChange={(e) => setSource(e.target.value as typeof source)}>
                <option value="Phone">{t('appointment.sources.Phone')}</option>
                <option value="WalkIn">{t('appointment.sources.WalkIn')}</option>
                <option value="Staff">{t('appointment.sources.Staff')}</option>
              </select>
            </div>
            {!isSeries && patientMode === 'new' && (
              <div className="field">
                <label htmlFor="pl">{t('appointment.patientLanguage')}</label>
                <select id="pl" value={newPatient.language} onChange={(e) => setNewPatient({ ...newPatient, language: e.target.value as Language })}>
                  <option value="Tr">Türkçe</option><option value="En">English</option>
                </select>
              </div>
            )}
          </div>
          <div className="field">
            <label htmlFor="nt">{t('appointment.note')}</label>
            <textarea id="nt" rows={2} maxLength={2000} value={note} onChange={(e) => setNote(e.target.value)} />
            <span className="hint">{t('appointment.noteHint')}</span>
          </div>
        </details>

        {isOutsideHoursError(err) ? (
          <div className="alert alert-warning">
            <p style={{ marginTop: 0 }}>{t('errors.appointment.outsideWorkingHours')}</p>
            <button type="button" className="btn btn-cta btn-sm" disabled={save.isPending} onClick={() => save.mutate(true)}>
              {t('appointment.saveOutsideHours')}
            </button>
          </div>
        ) : <ErrorAlert error={err} />}

        <div className="row form-actions">
          <span className="spacer" />
          <button type="button" className="btn btn-outline" onClick={onClose}>{t('common.cancel')}</button>
          <button type="submit" className="btn btn-cta" disabled={!canSubmit || save.isPending}>{t('common.save')}</button>
        </div>
      </form>
    </Modal>
  )
}

/** Hastaya okunacak/iletilecek yürürlükteki aydınlatma metni; yalnızca açılınca yüklenir. */
function ConsentNoticeDetails() {
  const { t, i18n } = useTranslation()
  const [open, setOpen] = useState(false)
  const q = useQuery({
    queryKey: ['consent-texts'],
    queryFn: () => api<ConsentOverview>('/api/v1/clinic/consent-texts'),
    enabled: open,
  })
  const notice = q.data?.current.find((x) => x.kind === 'InformationNotice')
  const en = i18n.language.startsWith('en')
  return (
    <details className="consent-notice-details" onToggle={(e) => setOpen(e.currentTarget.open)} data-testid="form-kvkk-notice">
      <summary>{t('appointment.showNotice')}</summary>
      <ErrorAlert error={q.error} />
      {q.isPending && open && <p className="hint">{t('common.loading')}</p>}
      {notice && (
        <div className="consent-notice-body">
          <p className="hint">{t('appointment.noticeVersion', { version: notice.version })}</p>
          <LegalText text={(en ? notice.rendered.en : null) ?? notice.rendered.tr ?? ''} headingLevel={4} />
        </div>
      )}
    </details>
  )
}
