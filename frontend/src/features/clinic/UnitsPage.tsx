import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { api } from '../../api/client'
import type { TreatmentType, Unit } from '../../api/types'
import { useClinicAccess } from '../../auth/AuthContext'
import { OrderControls } from '../../components/OrderControls'
import { useReorder } from '../../components/useReorder'
import { ErrorAlert, FieldError, Modal } from '../../components/ui'
import { useLocalized } from '../calendar/data'
import '../calendar/calendar.css'
import './settings.css'

/**
 * Üniteler (koltuklar). Randevu bir hekim + bir üniteye yazılır; ünite hastaya sorulmaz, uygun olan atanır.
 * Hangi tedavinin hangi ünitede yapılabileceği burada (veya tedavi türü ekranında) seçilir.
 */
export function UnitsPage() {
  const { t } = useTranslation()
  const loc = useLocalized()
  const { isClinicAdmin, readOnly } = useClinicAccess()
  const canEdit = isClinicAdmin && !readOnly
  const units = useQuery({ queryKey: ['units', 'all'], queryFn: () => api<Unit[]>('/api/v1/clinic/units?includeInactive=true') })
  const treatments = useQuery({ queryKey: ['treatment-types'], queryFn: () => api<TreatmentType[]>('/api/v1/clinic/treatment-types') })
  const [editing, setEditing] = useState<Unit | 'new' | null>(null)
  const active = (treatments.data ?? []).filter((x) => x.isActive)
  const activeUnits = (units.data ?? []).filter((u) => u.isActive)
  // Aktif ünitesi kalmamış tedaviler randevuya kapanır → uyarı.
  const orphan = active.filter((x) => !activeUnits.some((u) => u.treatmentTypeIds.includes(x.id)))
  const nextOrder = Math.max(-1, ...(units.data ?? []).map((u) => u.displayOrder)) + 1
  const reorder = useReorder<Unit>('/api/v1/clinic/units', ['units', 'all'], ['units'])
  const all = units.data ?? []

  return (
    <div className="stack">
      <div className="row">
        <h1 style={{ margin: 0 }}>{t('units.title')}</h1>
        <span className="spacer" />
        {canEdit && <button className="btn btn-cta" disabled={!units.data} onClick={() => setEditing('new')}>+ {t('units.new')}</button>}
      </div>
      <p className="hint" style={{ margin: 0 }}>{t('units.hint')}</p>
      <ErrorAlert error={units.error ?? treatments.error} />
      {orphan.length > 0 && (
        <div className="alert alert-warning" role="status">{t('units.orphan', { names: orphan.map((x) => loc(x.name)).join(', ') })}</div>
      )}
      <ErrorAlert error={reorder.error} />
      <div className="card table-wrap">
        <table className="table">
          <thead><tr>
            <th className="order-col">{t('treatments.order')}</th><th>{t('units.name')}</th><th>{t('units.treatments')}</th><th>{t('common.active')}</th>{canEdit && <th />}
          </tr></thead>
          <tbody>
            {all.map((u, i) => {
              const count = active.filter((x) => u.treatmentTypeIds.includes(x.id)).length
              return (
                <tr key={u.id} data-unit={u.name}>
                  <td className="order-col"><OrderControls index={i} count={all.length} name={u.name} canEdit={canEdit} disabled={reorder.isPending}
                    onMove={(dir) => reorder.move(all, i, dir)} /></td>
                  <td><strong>{u.name}</strong></td>
                  <td>{count === active.length ? <span className="badge badge-ok">{t('units.allTreatments')}</span>
                    : count === 0 ? <span className="badge badge-off">{t('units.noTreatments')}</span>
                    : <span title={active.filter((x) => u.treatmentTypeIds.includes(x.id)).map((x) => loc(x.name)).join(', ')}>{t('units.someTreatments', { count, total: active.length })}</span>}</td>
                  <td><span className={`badge ${u.isActive ? 'badge-ok' : 'badge-off'}`}>{u.isActive ? t('common.active') : t('common.inactive')}</span></td>
                  {canEdit && <td><button className="btn btn-outline btn-sm" onClick={() => setEditing(u)}>{t('common.edit')}</button></td>}
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
      {editing && <UnitForm item={editing === 'new' ? null : editing} nextOrder={nextOrder} treatments={active} onClose={() => setEditing(null)} />}
    </div>
  )
}

function UnitForm({ item, nextOrder, treatments, onClose }: { item: Unit | null; nextOrder: number; treatments: TreatmentType[]; onClose: () => void }) {
  const { t } = useTranslation()
  const loc = useLocalized()
  const qc = useQueryClient()
  const [name, setName] = useState(item?.name ?? '')
  const order = item?.displayOrder ?? nextOrder
  const [isActive, setActive] = useState(item?.isActive ?? true)
  // Yeni ünite: tüm tedaviler seçili gelir.
  const [ids, setIds] = useState<string[]>(() => item ? item.treatmentTypeIds : treatments.map((x) => x.id))

  const save = useMutation({
    mutationFn: () => api<Unit>(item ? `/api/v1/clinic/units/${item.id}` : '/api/v1/clinic/units', {
      method: item ? 'PUT' : 'POST',
      // Pasif tedavilerin eşlemesi korunur (ekranda gösterilmez).
      json: { name, isActive, displayOrder: order, treatmentTypeIds: [...ids, ...(item?.treatmentTypeIds ?? []).filter((x) => !treatments.some((tt) => tt.id === x))] },
    }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['units'] })
      void qc.invalidateQueries({ queryKey: ['treatment-types'] })
      onClose()
    },
  })
  const submit = (e: FormEvent) => { e.preventDefault(); save.mutate() }
  const toggle = (id: string) => setIds((s) => (s.includes(id) ? s.filter((x) => x !== id) : [...s, id]))

  return (
    <Modal title={item ? t('units.edit') : t('units.new')} onClose={onClose}>
      <form onSubmit={submit} noValidate>
        <div className="field"><label htmlFor="un">{t('units.name')} *</label>
          <input id="un" value={name} maxLength={100} placeholder={t('units.namePlaceholder')} onChange={(e) => setName(e.target.value)} />
          <FieldError error={save.error} field="name" /></div>
        <fieldset className="fieldset">
          <legend>{t('units.treatmentsLegend')}</legend>
          <p className="hint" style={{ marginTop: 0 }}>{t('units.treatmentsHint')}</p>
          <div className="row" style={{ gap: '.75rem', marginBottom: '.5rem' }}>
            <button type="button" className="btn-link" onClick={() => setIds(treatments.map((x) => x.id))}>{t('dentists.selectAll')}</button>
            <button type="button" className="btn-link" onClick={() => setIds([])}>{t('dentists.selectNone')}</button>
          </div>
          <div className="check-grid">
            {treatments.map((x) => (
              <label key={x.id}><input type="checkbox" checked={ids.includes(x.id)} onChange={() => toggle(x.id)} /> {loc(x.name)}</label>
            ))}
          </div>
          <FieldError error={save.error} field="treatmentTypeIds" />
        </fieldset>
        <label className="check-line"><input type="checkbox" checked={isActive} onChange={(e) => setActive(e.target.checked)} />
          <span>{t('common.active')}<span className="hint"> — {t('units.activeHint')}</span></span></label>
        <ErrorAlert error={save.error} />
        <div className="row">
          <span className="spacer" />
          <button type="button" className="btn btn-outline" onClick={onClose}>{t('common.cancel')}</button>
          <button className="btn btn-cta" disabled={save.isPending || !name.trim()}>{t('common.save')}</button>
        </div>
      </form>
    </Modal>
  )
}
