import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { api } from '../../api/client'
import type { TreatmentType, Unit } from '../../api/types'
import { AiDraftPanel } from '../content/AiDraftPanel'
import { ContentWarnings } from '../content/ContentWarnings'
import { useContentCheck } from '../content/useContentCheck'
import { useClinicAccess } from '../../auth/AuthContext'
import { OrderControls } from '../../components/OrderControls'
import { useReorder } from '../../components/useReorder'
import { ErrorAlert, FieldError, Modal } from '../../components/ui'
import { useLocalized } from '../calendar/data'
import '../calendar/calendar.css'

interface FormState {
  nameTr: string; nameEn: string; descTr: string; descEn: string; durationMinutes: number
  isMultiSession: boolean; defaultSessionCount: string; defaultSessionIntervalDays: string
  isEmergencyType: boolean; isOnlineBookable: boolean; price: string; isActive: boolean; displayOrder: number
  allowedUnitIds: string[]; addToAllDentists: boolean
}

const empty: FormState = {
  nameTr: '', nameEn: '', descTr: '', descEn: '', durationMinutes: 30, isMultiSession: false, defaultSessionCount: '',
  defaultSessionIntervalDays: '', isEmergencyType: false, isOnlineBookable: true, price: '', isActive: true, displayOrder: 0,
  allowedUnitIds: [], addToAllDentists: true,
}

/** Tedavi türleri. Tüm personel görür; yalnızca yönetici düzenler. Fiyat yalnızca iç kullanımdır. */
export function TreatmentTypesPage() {
  const { t } = useTranslation()
  const loc = useLocalized()
  const { isClinicAdmin, readOnly } = useClinicAccess()
  const canEdit = isClinicAdmin && !readOnly
  const list = useQuery({ queryKey: ['treatment-types', 'all'], queryFn: () => api<TreatmentType[]>('/api/v1/clinic/treatment-types?includeInactive=true') })
  const units = useQuery({ queryKey: ['units'], queryFn: () => api<Unit[]>('/api/v1/clinic/units') })
  const [editing, setEditing] = useState<TreatmentType | 'new' | null>(null)
  const reorder = useReorder<TreatmentType>('/api/v1/clinic/treatment-types', ['treatment-types', 'all'], ['treatment-types'])
  const all = list.data ?? []
  const nextOrder = Math.max(-1, ...all.map((x) => x.displayOrder)) + 1

  return (
    <div className="stack">
      <div className="row">
        <h1 style={{ margin: 0 }}>{t('treatments.title')}</h1>
        <span className="spacer" />
        {canEdit && <button className="btn btn-cta" disabled={!list.data} onClick={() => setEditing('new')}>+ {t('treatments.new')}</button>}
      </div>
      <ErrorAlert error={list.error ?? reorder.error} />
      <div className="card table-wrap">
        <table className="table">
          <thead><tr>
            <th className="order-col">{t('treatments.order')}</th><th>{t('treatments.name')}</th><th>{t('treatments.duration')}</th><th>{t('treatments.sessions')}</th>
            <th>{t('treatments.flags')}</th><th>{t('common.active')}</th>{canEdit && <th />}
          </tr></thead>
          <tbody>
            {all.map((x, i) => (
              <tr key={x.id} data-treatment={loc(x.name)}>
                <td className="order-col"><OrderControls index={i} count={all.length} name={loc(x.name)} canEdit={canEdit} disabled={reorder.isPending}
                  onMove={(dir) => reorder.move(all, i, dir)} /></td>
                <td>{loc(x.name)}</td>
                <td>{x.durationMinutes} {t('common.minutesShort')}</td>
                <td>{x.isMultiSession ? t('treatments.sessionSummary', { count: x.defaultSessionCount ?? 2, days: x.defaultSessionIntervalDays ?? 7 }) : '—'}</td>
                <td>
                  {x.isEmergencyType && <span className="badge badge-off">{t('treatments.emergency')}</span>}{' '}
                  {x.isOnlineBookable && !x.isEmergencyType && <span className="badge badge-info">{t('treatments.online')}</span>}
                </td>
                <td><span className={`badge ${x.isActive ? 'badge-ok' : 'badge-off'}`}>{x.isActive ? t('common.active') : t('common.inactive')}</span></td>
                {canEdit && <td><button className="btn btn-outline btn-sm" onClick={() => setEditing(x)}>{t('common.edit')}</button></td>}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {editing && <TreatmentForm item={editing === 'new' ? null : editing} nextOrder={nextOrder} units={(units.data ?? []).filter((u) => u.isActive)} onClose={() => setEditing(null)} />}
    </div>
  )
}

function TreatmentForm({ item, nextOrder, units, onClose }: { item: TreatmentType | null; nextOrder: number; units: Unit[]; onClose: () => void }) {
  const { t } = useTranslation()
  const qc = useQueryClient()
  const [f, setF] = useState<FormState>(() => item ? {
    nameTr: item.name.tr ?? '', nameEn: item.name.en ?? '', descTr: item.description.tr ?? '', descEn: item.description.en ?? '',
    durationMinutes: item.durationMinutes, isMultiSession: item.isMultiSession,
    defaultSessionCount: item.defaultSessionCount?.toString() ?? '', defaultSessionIntervalDays: item.defaultSessionIntervalDays?.toString() ?? '',
    isEmergencyType: item.isEmergencyType, isOnlineBookable: item.isOnlineBookable, price: item.price?.toString() ?? '',
    isActive: item.isActive, displayOrder: item.displayOrder, allowedUnitIds: item.allowedUnitIds, addToAllDentists: false,
  } : { ...empty, displayOrder: nextOrder })
  const set = <K extends keyof FormState>(k: K, v: FormState[K]) => setF((s) => ({ ...s, [k]: v }))
  const num = (s: string) => (s.trim() === '' ? null : Number(s))

  const save = useMutation({
    mutationFn: () => api<TreatmentType>(item ? `/api/v1/clinic/treatment-types/${item.id}` : '/api/v1/clinic/treatment-types', {
      method: item ? 'PUT' : 'POST',
      json: {
        name: { tr: f.nameTr, en: f.nameEn || null }, description: { tr: f.descTr || null, en: f.descEn || null },
        durationMinutes: f.durationMinutes, isMultiSession: f.isMultiSession,
        defaultSessionCount: f.isMultiSession ? num(f.defaultSessionCount) : null,
        defaultSessionIntervalDays: f.isMultiSession ? num(f.defaultSessionIntervalDays) : null,
        isEmergencyType: f.isEmergencyType, isOnlineBookable: f.isOnlineBookable && !f.isEmergencyType, price: num(f.price),
        isActive: f.isActive, displayOrder: f.displayOrder, allowedUnitIds: f.allowedUnitIds,
        addToAllDentists: item ? undefined : f.addToAllDentists,
      },
    }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['treatment-types'] })
      void qc.invalidateQueries({ queryKey: ['dentists'] })
      onClose()
    },
  })
  const submit = (e: FormEvent) => { e.preventDefault(); save.mutate() }
  const w = useContentCheck({ tr: f.descTr, en: f.descEn })

  return (
    <Modal title={item ? t('treatments.edit') : t('treatments.new')} onClose={onClose}>
      <form onSubmit={submit} noValidate>
        <div className="grid-2">
          <div className="field"><label htmlFor="ntr">{t('treatments.nameTr')} *</label>
            <input id="ntr" value={f.nameTr} onChange={(e) => set('nameTr', e.target.value)} required /><FieldError error={save.error} field="name" /></div>
          <div className="field"><label htmlFor="nen">{t('treatments.nameEn')}</label>
            <input id="nen" value={f.nameEn} onChange={(e) => set('nameEn', e.target.value)} /></div>
        </div>
        <div className="grid-2">
          <div className="field"><label htmlFor="dtr">{t('treatments.descTr')}</label>
            <textarea id="dtr" rows={2} value={f.descTr} onChange={(e) => set('descTr', e.target.value)} /></div>
          <div className="field"><label htmlFor="den">{t('treatments.descEn')}</label>
            <textarea id="den" rows={2} value={f.descEn} onChange={(e) => set('descEn', e.target.value)} /></div>
        </div>
        <ContentWarnings byLang={{ tr: w('tr'), en: w('en') }} testId="warn-treatment" />
        {item
          ? <AiDraftPanel target="TreatmentDescription" targetId={item.id} label={t('treatments.description')} testId="ai-treatment"
              onApply={(lang, d) => set(lang === 'en' ? 'descEn' : 'descTr', d.text)} />
          : <p className="hint ai-draft-off">{t('content.saveFirst')}</p>}
        <div className="grid-2">
          <div className="field"><label htmlFor="dur">{t('treatments.duration')}</label>
            <input id="dur" type="number" min={5} max={480} step={5} value={f.durationMinutes} onChange={(e) => set('durationMinutes', Number(e.target.value))} />
            <FieldError error={save.error} field="durationMinutes" /></div>
          <div className="field"><label htmlFor="pr">{t('treatments.price')}</label>
            <input id="pr" type="number" min={0} step="0.01" value={f.price} onChange={(e) => set('price', e.target.value)} />
            <span className="hint">{t('treatments.priceHint')}</span></div>
        </div>

        <label className="row" style={{ marginBottom: '.75rem' }}><input type="checkbox" style={{ width: 'auto' }} checked={f.isMultiSession} onChange={(e) => set('isMultiSession', e.target.checked)} /> {t('treatments.multiSession')}</label>
        {f.isMultiSession && (
          <div className="grid-2">
            <div className="field"><label htmlFor="sc">{t('treatments.sessionCount')}</label>
              <input id="sc" type="number" min={2} max={20} value={f.defaultSessionCount} onChange={(e) => set('defaultSessionCount', e.target.value)} /></div>
            <div className="field"><label htmlFor="si">{t('treatments.sessionInterval')}</label>
              <input id="si" type="number" min={1} max={365} value={f.defaultSessionIntervalDays} onChange={(e) => set('defaultSessionIntervalDays', e.target.value)} /></div>
          </div>
        )}
        <div className="row" style={{ marginBottom: '1rem' }}>
          <label><input type="checkbox" checked={f.isEmergencyType} onChange={(e) => set('isEmergencyType', e.target.checked)} /> {t('treatments.emergency')}</label>
          <label><input type="checkbox" checked={f.isOnlineBookable && !f.isEmergencyType} disabled={f.isEmergencyType} onChange={(e) => set('isOnlineBookable', e.target.checked)} /> {t('treatments.online')}</label>
          <label><input type="checkbox" checked={f.isActive} onChange={(e) => set('isActive', e.target.checked)} /> {t('common.active')}</label>
          {f.isEmergencyType && <span className="hint" data-testid="emergency-phone-only">{t('treatments.emergencyPhoneOnly')}</span>}
        </div>

        {units.length > 0 && (
          <fieldset className="fieldset">
            <legend>{t('treatments.units')}</legend>
            <p className="hint" style={{ marginTop: 0 }}>{t('treatments.unitsHint')}</p>
            <div className="row" style={{ marginBottom: '.75rem' }}>
              {units.map((u) => (
                <label key={u.id}><input type="checkbox" checked={f.allowedUnitIds.includes(u.id)}
                  onChange={(e) => set('allowedUnitIds', e.target.checked ? [...f.allowedUnitIds, u.id] : f.allowedUnitIds.filter((x) => x !== u.id))} /> {u.name}</label>
              ))}
            </div>
          </fieldset>
        )}

        {!item && (
          <label className="consent">
            <input type="checkbox" checked={f.addToAllDentists} onChange={(e) => set('addToAllDentists', e.target.checked)} />
            <span>{t('treatments.addToAllDentists')}<br /><span className="hint">{t('treatments.addToAllDentistsHint')}</span></span>
          </label>
        )}

        <ErrorAlert error={save.error} />
        <div className="row">
          <span className="spacer" />
          <button type="button" className="btn btn-outline" onClick={onClose}>{t('common.cancel')}</button>
          <button type="submit" className="btn btn-cta" disabled={!f.nameTr.trim() || save.isPending}>{t('common.save')}</button>
        </div>
      </form>
    </Modal>
  )
}
