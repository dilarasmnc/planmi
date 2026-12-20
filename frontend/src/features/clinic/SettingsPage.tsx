import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { api } from '../../api/client'
import type { ClinicSettings, Language, OpeningHour } from '../../api/types'
import { useAuth, useClinicAccess } from '../../auth/AuthContext'
import { TimeInput } from '../../components/TimeInput'
import { ErrorAlert, FieldError } from '../../components/ui'
import '../calendar/calendar.css'
import './settings.css'

const SLOT_STEPS = [5, 10, 15, 20, 30, 60]
const WEEK = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday']

/** Klinik bilgileri, randevu ayarları, KVKK saklama süreleri ve açılış saatleri. Yalnızca klinik yöneticisi düzenler. */
export function SettingsPage() {
  const { t } = useTranslation()
  const settings = useQuery({ queryKey: ['clinic-settings'], queryFn: () => api<ClinicSettings>('/api/v1/clinic/settings') })
  const hours = useQuery({ queryKey: ['opening-hours'], queryFn: () => api<OpeningHour[]>('/api/v1/clinic/opening-hours') })
  return (
    <div className="stack">
      <h1 style={{ margin: 0 }}>{t('settings.title')}</h1>
      <ErrorAlert error={settings.error ?? hours.error} />
      {settings.data && <SettingsForm key={settings.data.id} initial={settings.data} />}
      {hours.data && <OpeningHoursForm initial={hours.data} />}
    </div>
  )
}

type Form = Omit<ClinicSettings, 'id' | 'slug' | 'status' | 'latitude' | 'longitude'> & { latitude: string; longitude: string }

function SettingsForm({ initial }: { initial: ClinicSettings }) {
  const { t } = useTranslation()
  const qc = useQueryClient()
  const { viewSession } = useAuth()
  const { isClinicAdmin, readOnly } = useClinicAccess()
  const canEdit = isClinicAdmin && !readOnly
  const canEditTz = canEdit && !!viewSession?.editMode // saat dilimi yalnızca süper admin
  const [f, setF] = useState<Form>(() => ({
    ...initial, latitude: initial.latitude?.toString() ?? '', longitude: initial.longitude?.toString() ?? '',
  }))
  const [saved, setSaved] = useState(false)
  const set = <K extends keyof Form>(k: K, v: Form[K]) => { setF((s) => ({ ...s, [k]: v })); setSaved(false) }
  const num = (s: string) => (s.trim() === '' ? null : Number(s.replace(',', '.')))
  const zones = (Intl as unknown as { supportedValuesOf?: (k: string) => string[] }).supportedValuesOf?.('timeZone') ?? [f.timeZoneId]

  const save = useMutation({
    mutationFn: () => api<ClinicSettings>('/api/v1/clinic/settings', {
      method: 'PUT',
      json: { ...f, latitude: num(f.latitude), longitude: num(f.longitude), timeZoneId: f.timeZoneId },
    }),
    onSuccess: (data) => {
      qc.setQueryData(['clinic-settings'], data)
      // Tanıtım sayfasının yayın engelleri (telefon/adres) ayarlara bağlı.
      void qc.invalidateQueries({ queryKey: ['clinic-page'] })
      setSaved(true)
    },
  })
  const submit = (e: FormEvent) => { e.preventDefault(); save.mutate() }

  return (
    <form className="stack" onSubmit={submit} noValidate>
      <fieldset className="card settings-card" disabled={!canEdit}>
        <h2 className="sched-h2">{t('settings.contact')}</h2>
        <p className="hint">{t('settings.contactHint')}</p>
        <div className="field"><label htmlFor="cn">{t('settings.name')} *</label>
          <input id="cn" value={f.name} maxLength={200} onChange={(e) => set('name', e.target.value)} /><FieldError error={save.error} field="name" /></div>
        <div className="grid-2">
          <div className="field"><label htmlFor="cp">{t('appointment.phone')}</label>
            <input id="cp" type="tel" value={f.phone ?? ''} maxLength={32} placeholder="0212 000 00 00" onChange={(e) => set('phone', e.target.value)} />
            <FieldError error={save.error} field="phone" /></div>
          <div className="field"><label htmlFor="ce">{t('appointment.email')}</label>
            <input id="ce" type="email" value={f.email ?? ''} onChange={(e) => set('email', e.target.value)} /><FieldError error={save.error} field="email" /></div>
        </div>
        <div className="field"><label htmlFor="ca">{t('settings.address')}</label>
          <textarea id="ca" rows={2} maxLength={500} value={f.address ?? ''} onChange={(e) => set('address', e.target.value)} /></div>
        <div className="grid-2">
          <div className="field"><label htmlFor="cd">{t('settings.district')}</label>
            <input id="cd" value={f.district ?? ''} maxLength={100} onChange={(e) => set('district', e.target.value)} /></div>
          <div className="field"><label htmlFor="cc">{t('settings.city')}</label>
            <input id="cc" value={f.city ?? ''} maxLength={100} onChange={(e) => set('city', e.target.value)} /></div>
        </div>
        <details className="settings-details">
          <summary>{t('settings.mapLocation')}</summary>
          <p className="hint">{t('settings.mapHint')}</p>
          <div className="grid-2">
            <div className="field"><label htmlFor="la">{t('settings.latitude')}</label>
              <input id="la" inputMode="decimal" value={f.latitude} placeholder="41.0082" onChange={(e) => set('latitude', e.target.value)} />
              <FieldError error={save.error} field="latitude" /></div>
            <div className="field"><label htmlFor="lo">{t('settings.longitude')}</label>
              <input id="lo" inputMode="decimal" value={f.longitude} placeholder="28.9784" onChange={(e) => set('longitude', e.target.value)} /></div>
          </div>
        </details>
      </fieldset>

      <fieldset className="card settings-card" disabled={!canEdit}>
        <h2 className="sched-h2">{t('settings.booking')}</h2>
        <div className="grid-2">
          <div className="field"><label htmlFor="tz">{t('settings.timeZone')}</label>
            <select id="tz" value={f.timeZoneId} disabled={!canEditTz} onChange={(e) => set('timeZoneId', e.target.value)}>
              {(zones.includes(f.timeZoneId) ? zones : [f.timeZoneId, ...zones]).map((z) => <option key={z} value={z}>{z}</option>)}
            </select>
            <span className="hint">{canEditTz ? t('settings.timeZoneWarn') : t('settings.timeZoneHint')}</span></div>
          <div className="field"><label htmlFor="ss">{t('settings.slotStep')}</label>
            <select id="ss" value={f.slotStepMinutes} onChange={(e) => set('slotStepMinutes', Number(e.target.value))}>
              {SLOT_STEPS.map((s) => <option key={s} value={s}>{s} {t('common.minutesShort')}</option>)}
            </select>
            <span className="hint">{t('settings.slotStepHint')}</span></div>
        </div>
        <div className="grid-2">
          <div className="field"><label htmlFor="dl">{t('settings.defaultLanguage')}</label>
            <select id="dl" value={f.defaultLanguage} onChange={(e) => set('defaultLanguage', e.target.value as Language)}>
              <option value="Tr">Türkçe</option><option value="En">English</option>
            </select></div>
          <div className="field"><label htmlFor="dh">{t('settings.changeDeadline')}</label>
            <div className="input-suffix"><input id="dh" type="number" min={0} max={168} value={f.patientChangeDeadlineHours}
              onChange={(e) => set('patientChangeDeadlineHours', Number(e.target.value))} /><span>{t('settings.hours')}</span></div>
            <span className="hint">{t('settings.changeDeadlineHint')}</span>
            <FieldError error={save.error} field="patientChangeDeadlineHours" /></div>
        </div>
        <div className="grid-2">
          <div className="field"><label htmlFor="ml">{t('settings.minLead')}</label>
            <div className="input-suffix"><input id="ml" type="number" min={0} max={168} value={f.onlineBookingMinLeadHours}
              onChange={(e) => set('onlineBookingMinLeadHours', Number(e.target.value))} /><span>{t('settings.hours')}</span></div>
            <span className="hint">{t('settings.minLeadHint')}</span>
            <FieldError error={save.error} field="onlineBookingMinLeadHours" /></div>
          <div className="field"><label htmlFor="md">{t('settings.maxDays')}</label>
            <div className="input-suffix"><input id="md" type="number" min={1} max={365} value={f.onlineBookingMaxDaysAhead}
              onChange={(e) => set('onlineBookingMaxDaysAhead', Number(e.target.value))} /><span>{t('settings.daysAhead')}</span></div>
            <span className="hint">{t('settings.maxDaysHint')}</span>
            <FieldError error={save.error} field="onlineBookingMaxDaysAhead" /></div>
        </div>
        <label className="check-line"><input type="checkbox" checked={f.onlineBookingAutoConfirm} onChange={(e) => set('onlineBookingAutoConfirm', e.target.checked)} />
          <span>{t('settings.autoConfirm')}<span className="hint"> — {t('settings.autoConfirmHint')}</span></span></label>
        <label className="check-line"><input type="checkbox" checked={f.reminder2hEnabled} onChange={(e) => set('reminder2hEnabled', e.target.checked)} />
          <span>{t('settings.reminder2h')}<span className="hint"> — {t('settings.reminder2hHint')}</span></span></label>
        <label className="check-line"><input type="checkbox" checked={f.checkupReminderEnabled} onChange={(e) => set('checkupReminderEnabled', e.target.checked)} data-testid="settings-checkup" />
          <span>{t('settings.checkupReminder')}<span className="hint"> — {t('settings.checkupReminderHint')}</span></span></label>
      </fieldset>

      <fieldset className="card settings-card" disabled={!canEdit}>
        <h2 className="sched-h2">{t('settings.retention')}</h2>
        <p className="hint">{t('settings.retentionHint')}</p>
        <div className="grid-2">
          <div className="field"><label htmlFor="rp">{t('settings.patientRetention')}</label>
            <div className="input-suffix"><input id="rp" type="number" min={12} max={240} value={f.patientDataRetentionMonths}
              onChange={(e) => set('patientDataRetentionMonths', Number(e.target.value))} /><span>{t('settings.months')}</span></div>
            <span className="hint">{t('settings.patientRetentionHint')}</span>
            <FieldError error={save.error} field="patientDataRetentionMonths" /></div>
          <div className="field"><label htmlFor="rc">{t('settings.complaintRetention')}</label>
            <div className="input-suffix"><input id="rc" type="number" min={30} max={3650} value={f.complaintRetentionDays}
              onChange={(e) => set('complaintRetentionDays', Number(e.target.value))} /><span>{t('settings.days')}</span></div>
            <span className="hint">{t('settings.complaintRetentionHint')}</span>
            <FieldError error={save.error} field="complaintRetentionDays" /></div>
        </div>
      </fieldset>

      <ErrorAlert error={save.error} />
      {saved && <div className="alert alert-success" role="status">{t('settings.saved')}</div>}
      {canEdit && <div className="row"><span className="spacer" /><button className="btn btn-cta" disabled={save.isPending || !f.name.trim()}>{t('settings.saveSettings')}</button></div>}
    </form>
  )
}

type Row = { closed: boolean; open: string; close: string }

function OpeningHoursForm({ initial }: { initial: OpeningHour[] }) {
  const { t } = useTranslation()
  const qc = useQueryClient()
  const { isClinicAdmin, readOnly } = useClinicAccess()
  const canEdit = isClinicAdmin && !readOnly
  const [rows, setRows] = useState<Record<string, Row>>(() => Object.fromEntries(WEEK.map((d) => {
    const h = initial.find((x) => x.dayOfWeek === d)
    return [d, { closed: h ? h.isClosed : true, open: h?.open?.slice(0, 5) ?? '09:00', close: h?.close?.slice(0, 5) ?? '18:00' }]
  })))
  const [saved, setSaved] = useState(false)
  const setRow = (d: string, r: Partial<Row>) => { setRows((s) => ({ ...s, [d]: { ...s[d], ...r } })); setSaved(false) }
  const bad = WEEK.filter((d) => !rows[d].closed && rows[d].open >= rows[d].close)

  const save = useMutation({
    mutationFn: () => api<OpeningHour[]>('/api/v1/clinic/opening-hours', {
      method: 'PUT',
      json: WEEK.map((d) => ({ dayOfWeek: d, isClosed: rows[d].closed, open: rows[d].closed ? null : `${rows[d].open}:00`, close: rows[d].closed ? null : `${rows[d].close}:00` })),
    }),
    onSuccess: (data) => { qc.setQueryData(['opening-hours'], data); setSaved(true) },
  })

  return (
    <section className="card settings-card" data-section="opening-hours">
      <h2 className="sched-h2">{t('settings.openingHours')}</h2>
      <p className="hint">{t('settings.openingHoursHint')}</p>
      <div className="hours-grid">
        {WEEK.map((d) => (
          <div key={d} className={`hours-row${rows[d].closed ? ' is-off' : ''}`} data-day={d}>
            <strong>{t(`schedule.days.${d}`)}</strong>
            <label className="sched-toggle"><input type="checkbox" checked={!rows[d].closed} disabled={!canEdit}
              onChange={(e) => setRow(d, { closed: !e.target.checked })} /> {rows[d].closed ? t('settings.closed') : t('settings.open')}</label>
            {!rows[d].closed && (
              <span className="sched-range">
                <TimeInput value={rows[d].open} disabled={!canEdit} aria-label={`${t(`schedule.days.${d}`)} ${t('schedule.from')}`} onChange={(v) => setRow(d, { open: v })} />
                <span aria-hidden>–</span>
                <TimeInput value={rows[d].close} disabled={!canEdit} aria-label={`${t(`schedule.days.${d}`)} ${t('schedule.to')}`} onChange={(v) => setRow(d, { close: v })} />
              </span>
            )}
          </div>
        ))}
      </div>
      {bad.length > 0 && <p className="sched-problem">{t('schedule.problems.timeRange')}</p>}
      <ErrorAlert error={save.error} />
      {saved && <div className="alert alert-success" role="status" style={{ marginTop: '.75rem' }}>{t('settings.hoursSaved')}</div>}
      {canEdit && <div className="row" style={{ marginTop: '.75rem' }}><span className="spacer" />
        <button className="btn btn-cta" disabled={save.isPending || bad.length > 0} onClick={() => save.mutate()}>{t('settings.saveHours')}</button></div>}
    </section>
  )
}
