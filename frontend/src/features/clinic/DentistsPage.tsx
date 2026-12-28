import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { api } from '../../api/client'
import type { Dentist, LocalizedText, StaffItem, TreatmentType } from '../../api/types'
import { AiDraftPanel } from '../content/AiDraftPanel'
import { ContentWarnings } from '../content/ContentWarnings'
import { useContentCheck } from '../content/useContentCheck'
import { useClinicAccess } from '../../auth/AuthContext'
import { OrderControls } from '../../components/OrderControls'
import { useReorder } from '../../components/useReorder'
import { ErrorAlert, FieldError, Modal } from '../../components/ui'
import { useLocalized } from '../calendar/data'
import '../calendar/calendar.css'
import './settings.css'

interface FormState {
  fullName: string; title: string; experienceYears: string; displayOrder: number
  specialty: LocalizedText; education: LocalizedText; bio: LocalizedText
  treatmentTypeIds: string[]; isBookableOnline: boolean; isVisibleOnPage: boolean; isActive: boolean; userId: string
}

const MAX_PHOTO = 2 * 1024 * 1024
const PHOTO_TYPES = ['image/jpeg', 'image/png', 'image/webp']

/** Hekim profilleri. Tüm personel görür; yalnızca klinik yöneticisi ekler/düzenler. Profil tanıtım sayfasında da kullanılır. */
export function DentistsPage() {
  const { t } = useTranslation()
  const loc = useLocalized()
  const { isClinicAdmin, readOnly } = useClinicAccess()
  const canEdit = isClinicAdmin && !readOnly
  const list = useQuery({ queryKey: ['dentists', 'all'], queryFn: () => api<Dentist[]>('/api/v1/clinic/dentists?includeInactive=true') })
  const treatments = useQuery({ queryKey: ['treatment-types'], queryFn: () => api<TreatmentType[]>('/api/v1/clinic/treatment-types') })
  const [editing, setEditing] = useState<Dentist | 'new' | null>(null)
  const nextOrder = Math.max(-1, ...(list.data ?? []).map((d) => d.displayOrder)) + 1
  const reorder = useReorder<Dentist>('/api/v1/clinic/dentists', ['dentists', 'all'], ['dentists'])
  const all = list.data ?? []

  return (
    <div className="stack">
      <div className="row">
        <h1 style={{ margin: 0 }}>{t('dentists.title')}</h1>
        <span className="spacer" />
        {canEdit && <button className="btn btn-cta" disabled={!list.data} onClick={() => setEditing('new')}>+ {t('dentists.new')}</button>}
      </div>
      {canEdit && <p className="hint" style={{ margin: 0 }}>{t('dentists.hint')}</p>}
      <ErrorAlert error={list.error ?? reorder.error} />
      {list.data && list.data.length === 0 && <div className="card"><p className="muted" style={{ margin: 0 }}>{t('dentists.empty')}</p></div>}
      <div className="person-grid">
        {all.map((d, i) => (
          <article key={d.id} className={`card person${d.isActive ? '' : ' is-inactive'}`}>
            <Avatar name={d.fullName} url={d.photoUrl} />
            <div className="person-body">
              <strong>{d.title ? `${d.title} ` : ''}{d.fullName}</strong>
              {loc(d.specialty) && <span className="hint">{loc(d.specialty)}</span>}
              <div className="person-badges">
                {!d.isActive && <span className="badge badge-off">{t('common.inactive')}</span>}
                {d.isActive && d.hasNoTreatmentTypes && <span className="badge badge-off">{t('dentists.noTreatmentsBadge')}</span>}
                {d.isActive && !d.hasNoTreatmentTypes && <span className="badge badge-info">{t('dentists.treatmentCount', { count: d.treatmentTypeIds.length })}</span>}
                {d.isBookableOnline && <span className="badge badge-ok">{t('dentists.online')}</span>}
                {d.isVisibleOnPage && <span className="badge badge-info">{t('dentists.onPage')}</span>}
                {d.userId && <span className="badge badge-info">{t('dentists.linked')}</span>}
              </div>
              <div className="person-actions">
                {canEdit && <button className="btn btn-outline btn-sm" onClick={() => setEditing(d)}>{t('common.edit')}</button>}
                <span className="spacer" />
                {all.length > 1 && <span className="hint">{t('treatments.order')}</span>}
                {all.length > 1 && <OrderControls index={i} count={all.length} name={d.fullName} canEdit={canEdit} disabled={reorder.isPending}
                  onMove={(dir) => reorder.move(all, i, dir)} />}
              </div>
            </div>
          </article>
        ))}
      </div>
      {editing && (
        <DentistForm item={editing === 'new' ? null : editing} nextOrder={nextOrder}
          treatments={(treatments.data ?? []).filter((x) => x.isActive)} onClose={() => setEditing(null)} />
      )}
    </div>
  )
}

export function Avatar({ name, url, size = 56 }: { name: string; url: string | null; size?: number }) {
  const initials = name.replace(/^(Dt\.|Dr\.|Prof\.|Doç\.)\s*/i, '').split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]).join('').toUpperCase()
  return url
    ? <img className="avatar" src={url} alt="" width={size} height={size} style={{ width: size, height: size }} />
    : <span className="avatar avatar-initials" style={{ width: size, height: size }} aria-hidden>{initials}</span>
}

function DentistForm({ item, nextOrder, treatments, onClose }: {
  item: Dentist | null; nextOrder: number; treatments: TreatmentType[]; onClose: () => void
}) {
  const { t } = useTranslation()
  const loc = useLocalized()
  const qc = useQueryClient()
  const staff = useQuery({ queryKey: ['staff'], queryFn: () => api<StaffItem[]>('/api/v1/clinic/staff') })
  const dentists = useQuery({ queryKey: ['dentists', 'all'], queryFn: () => api<Dentist[]>('/api/v1/clinic/dentists?includeInactive=true') })
  const emptyText: LocalizedText = { tr: '', en: '' }
  const [f, setF] = useState<FormState>(() => item ? {
    fullName: item.fullName, title: item.title ?? '', experienceYears: item.experienceYears?.toString() ?? '',
    displayOrder: item.displayOrder, specialty: item.specialty, education: item.education, bio: item.bio,
    treatmentTypeIds: item.treatmentTypeIds, isBookableOnline: item.isBookableOnline, isVisibleOnPage: item.isVisibleOnPage,
    isActive: item.isActive, userId: item.userId ?? '',
  } : {
    fullName: '', title: 'Dt.', experienceYears: '', displayOrder: nextOrder, specialty: emptyText, education: emptyText, bio: emptyText,
    // Yeni hekimde tüm aktif tedaviler seçili gelir; yönetici istemediklerini kaldırır.
    treatmentTypeIds: treatments.map((x) => x.id), isBookableOnline: true, isVisibleOnPage: true, isActive: true, userId: '',
  })
  const [photo, setPhoto] = useState<File | null>(null)
  // Fotoğraf yüklemesi başarısız olursa hekim yine de oluşmuştur; tekrar kaydet aynı kaydı günceller (çift kayıt yok).
  const [createdId, setCreatedId] = useState<string | null>(null)
  const targetId = item?.id ?? createdId
  const [photoError, setPhotoError] = useState('')
  const [preview, setPreview] = useState<string | null>(item?.photoUrl ?? null)
  const set = <K extends keyof FormState>(k: K, v: FormState[K]) => setF((s) => ({ ...s, [k]: v }))

  // Bağlanabilecek hesaplar: bu klinikte "Diş hekimi" rolündeki, başka profile bağlı olmayan kullanıcılar.
  const linkedElsewhere = new Set((dentists.data ?? []).filter((d) => d.id !== item?.id && d.userId).map((d) => d.userId))
  const accounts = (staff.data ?? []).filter((s) => s.role === 'Dentist' && !linkedElsewhere.has(s.id))

  const w = useContentCheck({ tr: f.bio.tr, en: f.bio.en })
  const save = useMutation({
    mutationFn: async () => {
      const body = {
        fullName: f.fullName, title: f.title || null, experienceYears: f.experienceYears === '' ? null : Number(f.experienceYears),
        displayOrder: f.displayOrder, specialty: f.specialty, education: f.education, bio: f.bio,
        treatmentTypeIds: f.treatmentTypeIds, isBookableOnline: f.isBookableOnline, isVisibleOnPage: f.isVisibleOnPage,
        isActive: f.isActive, userId: f.userId || null,
      }
      const saved = await api<Dentist>(targetId ? `/api/v1/clinic/dentists/${targetId}` : '/api/v1/clinic/dentists', { method: targetId ? 'PUT' : 'POST', json: body })
      if (!targetId) setCreatedId(saved.id)
      if (photo) {
        const fd = new FormData()
        fd.append('file', photo)
        return api<Dentist>(`/api/v1/clinic/dentists/${saved.id}/photo`, { method: 'POST', body: fd })
      }
      return saved
    },
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['dentists'] })
      onClose()
    },
  })
  const submit = (e: FormEvent) => { e.preventDefault(); save.mutate() }

  const pickPhoto = (file: File | undefined) => {
    setPhotoError('')
    if (!file) return
    if (!PHOTO_TYPES.includes(file.type)) return setPhotoError(t('errors.file.invalidType'))
    if (file.size > MAX_PHOTO) return setPhotoError(t('errors.file.tooLarge'))
    setPhoto(file)
    setPreview(URL.createObjectURL(file))
  }
  const toggle = (id: string) => set('treatmentTypeIds', f.treatmentTypeIds.includes(id) ? f.treatmentTypeIds.filter((x) => x !== id) : [...f.treatmentTypeIds, id])

  return (
    <Modal title={item ? t('dentists.edit') : t('dentists.new')} onClose={onClose}>
      <form onSubmit={submit} noValidate className="wide-form">
        <div className="photo-row">
          {preview ? <img className="avatar" src={preview} alt="" style={{ width: 72, height: 72 }} /> : <Avatar name={f.fullName || '?'} url={null} size={72} />}
          <div>
            <label className="btn btn-outline btn-sm file-btn">
              {preview ? t('dentists.changePhoto') : t('dentists.addPhoto')}
              <input type="file" accept={PHOTO_TYPES.join(',')} onChange={(e) => pickPhoto(e.target.files?.[0])} />
            </label>
            <p className="hint" style={{ margin: '.3rem 0 0' }}>{t('dentists.photoHint')}</p>
            {photoError && <p className="hint" style={{ color: 'var(--pm-danger)', margin: 0 }}>{photoError}</p>}
          </div>
        </div>

        <div className="grid-3">
          <div className="field"><label htmlFor="dt">{t('dentists.titleField')}</label>
            <input id="dt" value={f.title} maxLength={50} placeholder="Dt." onChange={(e) => set('title', e.target.value)} /></div>
          <div className="field span-2"><label htmlFor="dn">{t('dentists.fullName')} *</label>
            <input id="dn" value={f.fullName} maxLength={200} onChange={(e) => set('fullName', e.target.value)} required />
            <FieldError error={save.error} field="fullName" /></div>
        </div>
        <div className="grid-2">
          <div className="field"><label htmlFor="ex">{t('dentists.experience')}</label>
            <input id="ex" type="number" min={0} max={70} value={f.experienceYears} onChange={(e) => set('experienceYears', e.target.value)} />
            <FieldError error={save.error} field="experienceYears" /></div>
        </div>

        <Bilingual id="sp" label={t('dentists.specialty')} value={f.specialty} onChange={(v) => set('specialty', v)} placeholder={t('dentists.specialtyPlaceholder')} />
        <Bilingual id="ed" label={t('dentists.education')} value={f.education} onChange={(v) => set('education', v)} rows={2} />
        <Bilingual id="bio" label={t('dentists.bio')} value={f.bio} onChange={(v) => set('bio', v)} rows={4} hint={t('dentists.bioHint')} />
        <ContentWarnings byLang={{ tr: w('tr'), en: w('en') }} testId="warn-bio" />
        {item
          ? <AiDraftPanel target="DentistBio" targetId={item.id} label={t('dentists.bio')} testId="ai-bio"
              onApply={(lang, d) => set('bio', { ...f.bio, [lang]: d.text })} />
          : <p className="hint ai-draft-off">{t('content.saveFirstDentist')}</p>}

        <fieldset className="fieldset">
          <legend>{t('dentists.treatments')}</legend>
          <div className="row" style={{ gap: '.75rem', marginBottom: '.5rem' }}>
            <button type="button" className="btn-link" onClick={() => set('treatmentTypeIds', treatments.map((x) => x.id))}>{t('dentists.selectAll')}</button>
            <button type="button" className="btn-link" onClick={() => set('treatmentTypeIds', [])}>{t('dentists.selectNone')}</button>
          </div>
          <div className="check-grid">
            {treatments.map((x) => (
              <label key={x.id}><input type="checkbox" checked={f.treatmentTypeIds.includes(x.id)} onChange={() => toggle(x.id)} /> {loc(x.name)}</label>
            ))}
          </div>
          {f.treatmentTypeIds.length === 0 && <div className="alert alert-warning" style={{ marginBottom: '.75rem' }}>{t('dentists.noTreatmentsWarning')}</div>}
        </fieldset>

        <fieldset className="fieldset">
          <legend>{t('dentists.visibility')}</legend>
          <label className="check-line"><input type="checkbox" checked={f.isBookableOnline} onChange={(e) => set('isBookableOnline', e.target.checked)} />
            <span>{t('dentists.bookableOnline')}<span className="hint"> — {t('dentists.bookableOnlineHint')}</span></span></label>
          <label className="check-line"><input type="checkbox" checked={f.isVisibleOnPage} onChange={(e) => set('isVisibleOnPage', e.target.checked)} />
            <span>{t('dentists.visibleOnPage')}</span></label>
          <label className="check-line"><input type="checkbox" checked={f.isActive} onChange={(e) => set('isActive', e.target.checked)} />
            <span>{t('common.active')}<span className="hint"> — {t('dentists.activeHint')}</span></span></label>
        </fieldset>

        <div className="field">
          <label htmlFor="acc">{t('dentists.account')}</label>
          <select id="acc" value={f.userId} onChange={(e) => set('userId', e.target.value)}>
            <option value="">{t('dentists.noAccount')}</option>
            {accounts.map((s) => <option key={s.id} value={s.id}>{s.fullName} · {s.email}</option>)}
          </select>
          <span className="hint">{t('dentists.accountHint')}</span>
          <FieldError error={save.error} field="userId" />
        </div>

        <ErrorAlert error={save.error} />
        <div className="row">
          <span className="spacer" />
          <button type="button" className="btn btn-outline" onClick={onClose}>{t('common.cancel')}</button>
          <button className="btn btn-cta" disabled={save.isPending || !f.fullName.trim()}>{t('common.save')}</button>
        </div>
      </form>
    </Modal>
  )
}

/** İki dilli metin alanı (TR zorunlu değil; boş dil tanıtım sayfasında diğer dile düşer). */
export function Bilingual({ id, label, value, onChange, rows, placeholder, hint }: {
  id: string; label: string; value: LocalizedText; onChange: (v: LocalizedText) => void; rows?: number; placeholder?: string; hint?: string
}) {
  const field = (lang: 'tr' | 'en') => {
    const props = { id: `${id}-${lang}`, value: value[lang] ?? '', placeholder: lang === 'tr' ? placeholder : undefined,
      onChange: (e: { target: { value: string } }) => onChange({ ...value, [lang]: e.target.value }) }
    return (
      <div className="field">
        <label htmlFor={props.id}>{label} <span className="lang-tag">{lang.toUpperCase()}</span></label>
        {rows ? <textarea rows={rows} {...props} /> : <input {...props} />}
      </div>
    )
  }
  return (
    <div>
      <div className="grid-2">{field('tr')}{field('en')}</div>
      {hint && <p className="hint" style={{ marginTop: '-.6rem' }}>{hint}</p>}
    </div>
  )
}
