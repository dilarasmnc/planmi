import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { AiDraftPanel, type DraftLang } from '../content/AiDraftPanel'
import { ContentWarnings } from '../content/ContentWarnings'
import { useContentCheck } from '../content/useContentCheck'
import { api } from '../../api/client'
import type { LocalizedText } from '../../api/types'
import { useClinicAccess } from '../../auth/AuthContext'
import { OrderControls } from '../../components/OrderControls'
import { ErrorAlert, FieldError, Modal } from '../../components/ui'
import { useLocalized } from '../calendar/data'
import { formatInstant } from '../calendar/time'
import { Bilingual } from '../clinic/DentistsPage'
import '../calendar/calendar.css'
import '../clinic/settings.css'
import { SOCIAL_PLATFORMS, type PageData, type SocialPlatform } from './types'
import './page-editor.css'

const KEY = ['clinic-page']
const MAX_IMAGE = 2 * 1024 * 1024
const IMAGE_TYPES = ['image/jpeg', 'image/png', 'image/webp']
const empty = (): LocalizedText => ({ tr: '', en: '' })

/** Tanıtım sayfası düzenleyicisi (/panel/page). Yalnızca klinik yöneticisi düzenler. */
export function PageEditorPage() {
  const { t } = useTranslation()
  const { isClinicAdmin, readOnly } = useClinicAccess()
  const page = useQuery({ queryKey: KEY, queryFn: () => api<PageData>('/api/v1/clinic/page'), enabled: isClinicAdmin })
  if (!isClinicAdmin) return <div className="alert alert-warning">{t('page.noAccess')}</div>
  const canEdit = !readOnly
  const d = page.data

  return (
    <div className="stack page-editor">
      <ErrorAlert error={page.error} />
      {d && (
        <>
          <PublishCard page={d} canEdit={canEdit} />
          <JumpNav />
          <ImagesCard page={d} canEdit={canEdit} />
          <TextsCard page={d} canEdit={canEdit} />
          <SectionsCard page={d} canEdit={canEdit} />
          <GalleryCard page={d} canEdit={canEdit} />
          <FaqCard page={d} canEdit={canEdit} />
          <SocialCard page={d} canEdit={canEdit} />
        </>
      )}
    </div>
  )
}

const JUMPS = [
  ['images', 'edit-images'], ['texts', 'edit-texts'], ['sections', 'edit-sections'],
  ['gallery', 'edit-gallery'], ['faq', 'edit-faq'], ['social', 'edit-social'],
] as const

/** Uzun düzenleyicide bölümlere atlama menüsü: üstte yapışkan, mobilde yatay kaydırılır. */
function JumpNav() {
  const { t } = useTranslation()
  return (
    <nav className="jump-nav" aria-label={t('page.jumpNav')} data-testid="jump-nav">
      {JUMPS.map(([k, id]) => (
        <a key={k} href={`#${id}`} onClick={(e) => {
          // Router ile hash değişikliği yerine doğrudan kaydır; odak başlığa taşınır (klavye/ekran okuyucu).
          const el = document.getElementById(id)
          if (!el) return
          e.preventDefault()
          el.scrollIntoView({ behavior: 'smooth', block: 'start' })
          el.focus({ preventScroll: true })
        }}>{t(`page.jump.${k}`)}</a>
      ))}
    </nav>
  )
}

/** Sayfayı değiştiren isteklerin ortak kancası: yanıt her zaman güncel PageData'dır. */
function usePageMutation<V>(fn: (v: V) => Promise<PageData>) {
  const qc = useQueryClient()
  return useMutation({ mutationFn: fn, onSuccess: (data) => qc.setQueryData(KEY, data) })
}

const put = (path: string, json: unknown) => api<PageData>(`/api/v1/clinic/page${path}`, { method: 'PUT', json })

function PublishCard({ page, canEdit }: { page: PageData; canEdit: boolean }) {
  const { t, i18n } = useTranslation()
  const publish = usePageMutation((v: boolean) => api<PageData>('/api/v1/clinic/page/publish', { method: 'POST', json: { publish: v } }))
  const url = `${window.location.origin}/klinik/${page.slug}`
  return (
    <section className="card publish-card" aria-labelledby="page-title">
      <div className="row" style={{ flexWrap: 'wrap', gap: '.75rem' }}>
        <div style={{ flex: '1 1 260px' }}>
          <h1 id="page-title" style={{ margin: 0 }}>
            {t('page.title')}{' '}
            <span className={`badge ${page.isPublished ? 'badge-ok' : 'badge-info'}`} data-testid="page-status">
              {t(page.isPublished ? 'page.published' : 'page.draft')}
            </span>
          </h1>
          <p className="muted" style={{ margin: '.25rem 0 0' }}>
            {t('page.address')}: <code data-testid="page-url">{url}</code>
          </p>
          {page.isPublished && page.publishedAtUtc && (
            <p className="hint" style={{ margin: '.15rem 0 0' }}>{t('page.publishedAt', { date: formatInstant(page.publishedAtUtc, i18n.language) })}</p>
          )}
        </div>
        <a className="btn btn-outline" id="view-page" target="_blank" rel="opener"
          href={page.isPublished ? `/klinik/${page.slug}` : `/klinik/${page.slug}?preview=1`}
          title={t('page.viewPageHint')}>
          {t(page.isPublished ? 'page.viewPage' : 'page.previewPage')} <span aria-hidden="true">↗</span>
          <span className="sr-only"> ({t('page.viewPageHint')})</span>
        </a>
        {canEdit && (
          <button type="button" className={`btn ${page.isPublished ? 'btn-outline' : 'btn-cta'}`} id="publish-toggle"
            disabled={publish.isPending || (!page.isPublished && page.publishBlockers.length > 0)}
            onClick={() => publish.mutate(!page.isPublished)}>
            {t(page.isPublished ? 'page.unpublish' : 'page.publish')}
          </button>
        )}
      </div>
      <p className="hint" style={{ margin: '.6rem 0 0' }}>{t(page.isPublished ? 'page.liveHint' : 'page.draftHint')}</p>
      {!page.isPublished && page.publishBlockers.length > 0 && (
        <div className="alert alert-warning" role="status" style={{ marginTop: '.75rem' }} data-testid="publish-blockers">
          <strong>{t('page.blockersTitle')}</strong>
          <ul style={{ margin: '.3rem 0 0', paddingLeft: '1.2rem' }}>
            {page.publishBlockers.map((b) => <li key={b}>{t(`errors.${b}`)}</li>)}
          </ul>
        </div>
      )}
      <ErrorAlert error={publish.error} />
    </section>
  )
}

function ImagesCard({ page, canEdit }: { page: PageData; canEdit: boolean }) {
  const { t } = useTranslation()
  return (
    <section className="card" id="edit-images" tabIndex={-1} aria-labelledby="images-title">
      <h2 id="images-title" className="sched-h2">{t('page.images')}</h2>
      <div className="grid-2">
        <ImageSlot kind="logo" url={page.logoUrl} canEdit={canEdit} />
        <ImageSlot kind="cover" url={page.coverUrl} canEdit={canEdit} />
      </div>
    </section>
  )
}

function useImagePick() {
  const { t } = useTranslation()
  const [error, setError] = useState('')
  const check = (file: File | undefined): File | null => {
    setError('')
    if (!file) return null
    if (!IMAGE_TYPES.includes(file.type)) { setError(t('errors.file.invalidType')); return null }
    if (file.size > MAX_IMAGE) { setError(t('errors.file.tooLarge')); return null }
    return file
  }
  return { error, check }
}

function ImageSlot({ kind, url, canEdit }: { kind: 'logo' | 'cover'; url: string | null; canEdit: boolean }) {
  const { t } = useTranslation()
  const pick = useImagePick()
  const upload = usePageMutation((file: File) => {
    const fd = new FormData()
    fd.append('file', file)
    return api<PageData>(`/api/v1/clinic/page/${kind}`, { method: 'POST', body: fd })
  })
  const remove = usePageMutation(() => api<PageData>(`/api/v1/clinic/page/${kind}`, { method: 'DELETE' }))
  return (
    <div className={`image-slot slot-${kind}`} data-slot={kind}>
      <span className="field-label">{t(`page.${kind}`)}</span>
      <div className="image-frame">
        {url ? <img src={url} alt={t(`page.${kind}`)} /> : <span className="hint">{t('page.noImage')}</span>}
      </div>
      {canEdit && (
        <div className="row" style={{ gap: '.5rem', marginTop: '.5rem' }}>
          <label className="btn btn-outline btn-sm file-btn">
            {url ? t('page.change') : t('page.upload')}
            <input type="file" accept={IMAGE_TYPES.join(',')} disabled={upload.isPending}
              onChange={(e) => { const f = pick.check(e.target.files?.[0]); e.target.value = ''; if (f) upload.mutate(f) }} />
          </label>
          {url && <button type="button" className="btn btn-outline btn-sm" onClick={() => remove.mutate()} disabled={remove.isPending}>{t('page.remove')}</button>}
        </div>
      )}
      <p className="hint" style={{ margin: '.3rem 0 0' }}>{t(`page.${kind}Hint`)}</p>
      {pick.error && <p className="hint" style={{ color: 'var(--pm-danger)', margin: 0 }}>{pick.error}</p>}
      <ErrorAlert error={upload.error ?? remove.error} />
    </div>
  )
}

function CharCount({ value, max }: { value: string | null; max: number }) {
  const n = value?.length ?? 0
  return <span className={`char-count${n > max ? ' over' : ''}`}>{n}/{max}</span>
}

function TextsCard({ page, canEdit }: { page: PageData; canEdit: boolean }) {
  const { t } = useTranslation()
  const [f, setF] = useState(() => ({
    tagline: page.tagline, about: page.about, seoTitle: page.seoTitle, seoDescription: page.seoDescription, showMap: page.showMap,
  }))
  const [saved, setSaved] = useState(false)
  const set = <K extends keyof typeof f>(k: K, v: (typeof f)[K]) => { setF((s) => ({ ...s, [k]: v })); setSaved(false) }
  const save = usePageMutation(() => put('', f))
  const submit = (e: FormEvent) => { e.preventDefault(); save.mutate(undefined, { onSuccess: () => setSaved(true) }) }
  // Yasak ifade denetimi elle yazılan metne de uygulanır; yalnızca uyarır (onaylı)
  const w = useContentCheck({
    'tagline.tr': f.tagline.tr, 'tagline.en': f.tagline.en, 'about.tr': f.about.tr, 'about.en': f.about.en,
    'seoTitle.tr': f.seoTitle.tr, 'seoTitle.en': f.seoTitle.en, 'seoDescription.tr': f.seoDescription.tr, 'seoDescription.en': f.seoDescription.en,
  }, canEdit)
  const warn = (k: string) => ({ tr: w(`${k}.tr`), en: w(`${k}.en`) })
  // "Uygula": taslak yalnızca forma aktarılır; sayfa "Kaydet" ile değişir
  const applyTo = (k: 'tagline' | 'about' | 'seoTitle' | 'seoDescription') => (lang: DraftLang, d: { text: string }) =>
    set(k, { ...f[k], [lang]: d.text })
  return (
    <form className="card" id="edit-texts" tabIndex={-1} onSubmit={submit} noValidate aria-labelledby="texts-title">
      <h2 id="texts-title" className="sched-h2">{t('page.texts')}</h2>
      <p className="hint">{t('page.textsHint')}</p>
      <fieldset disabled={!canEdit} className="plain-fieldset">
        <Bilingual id="tagline" label={t('page.tagline')} value={f.tagline} onChange={(v) => set('tagline', v)} />
        <FieldError error={save.error} field="tagline.tr" />
        <ContentWarnings byLang={warn('tagline')} testId="warn-tagline" />
        {canEdit && <AiDraftPanel target="Tagline" label={t('page.tagline')} testId="ai-tagline" onApply={applyTo('tagline')} />}
        <Bilingual id="about" label={t('page.about')} value={f.about} rows={7} onChange={(v) => set('about', v)} hint={t('page.aboutHint')} />
        <FieldError error={save.error} field="about.tr" />
        <ContentWarnings byLang={warn('about')} testId="warn-about" />
        {canEdit && <AiDraftPanel target="About" label={t('page.about')} testId="ai-about" onApply={applyTo('about')} />}
        <h3 className="sub-h">{t('page.seo')}</h3>
        <p className="hint" style={{ marginTop: 0 }}>{t('page.seoHint')}</p>
        <div className="grid-2">
          {(['tr', 'en'] as const).map((lang) => (
            <div key={lang}>
              <div className="field">
                <label htmlFor={`seot-${lang}`}>{t('page.seoTitle')} <span className="lang-tag">{lang.toUpperCase()}</span> <CharCount value={f.seoTitle[lang]} max={70} /></label>
                <input id={`seot-${lang}`} value={f.seoTitle[lang] ?? ''} onChange={(e) => set('seoTitle', { ...f.seoTitle, [lang]: e.target.value })} />
              </div>
              <div className="field">
                <label htmlFor={`seod-${lang}`}>{t('page.seoDescription')} <span className="lang-tag">{lang.toUpperCase()}</span> <CharCount value={f.seoDescription[lang]} max={160} /></label>
                <textarea id={`seod-${lang}`} rows={3} value={f.seoDescription[lang] ?? ''} onChange={(e) => set('seoDescription', { ...f.seoDescription, [lang]: e.target.value })} />
              </div>
            </div>
          ))}
        </div>
        <ContentWarnings byLang={{ tr: [...w('seoTitle.tr'), ...w('seoDescription.tr')], en: [...w('seoTitle.en'), ...w('seoDescription.en')] }} testId="warn-seo" />
        {canEdit && (
          <>
            <AiDraftPanel target="SeoTitle" label={t('page.seoTitle')} testId="ai-seo-title" onApply={applyTo('seoTitle')} />
            <AiDraftPanel target="SeoDescription" label={t('page.seoDescription')} testId="ai-seo-desc" onApply={applyTo('seoDescription')} />
          </>
        )}
        <label className="consent">
          <input type="checkbox" checked={f.showMap && page.hasLocation} disabled={!page.hasLocation} onChange={(e) => set('showMap', e.target.checked)} />
          <span>{t('page.showMap')}{!page.hasLocation && <span className="hint"> — {t('page.noLocation')}</span>}</span>
        </label>
      </fieldset>
      <ErrorAlert error={save.error} />
      {canEdit && (
        <div className="row" style={{ marginTop: '.75rem' }}>
          <span className="spacer" />
          {saved && <span className="hint" role="status">{t('common.saved')}</span>}
          <button className="btn btn-cta" disabled={save.isPending}>{t('common.save')}</button>
        </div>
      )}
    </form>
  )
}

function SectionsCard({ page, canEdit }: { page: PageData; canEdit: boolean }) {
  const { t } = useTranslation()
  const qc = useQueryClient()
  // İyimser güncelleme: kutu/ok hemen tepki verir; hata olursa sunucudaki hâle dönülür.
  const save = useMutation({
    mutationKey: ['page-sections'],
    scope: { id: 'page-sections' }, // art arda değişiklikler sırayla gönderilir
    mutationFn: (sections: PageData['sections']) => put('/sections', { sections }),
    // Arkada bekleyen değişiklik varsa eski yanıt iyimser hâli ezmesin; yalnızca sonuncunun yanıtı uygulanır.
    onSuccess: (data) => { if (qc.isMutating({ mutationKey: ['page-sections'] }) <= 1) qc.setQueryData(KEY, data) },
    onError: () => void qc.invalidateQueries({ queryKey: KEY }),
  })
  // Yerel liste: kutu/ok tıklama anında değişir (kontrollü input geri sıçramaz); sunucudan yeni veri gelince eşitlenir.
  const [list, setList] = useState(page.sections)
  const [synced, setSynced] = useState(page.sections)
  if (synced !== page.sections) { setSynced(page.sections); setList(page.sections) }
  const change = (next: PageData['sections']) => {
    setList(next)
    save.mutate(next)
  }
  const move = (i: number, dir: -1 | 1) => {
    const next = [...list]
    ;[next[i], next[i + dir]] = [next[i + dir], next[i]]
    change(next)
  }
  return (
    <section className="card" id="edit-sections" tabIndex={-1} aria-labelledby="sections-title">
      <h2 id="sections-title" className="sched-h2">{t('page.sections')}</h2>
      <p className="hint">{t('page.sectionsHint')}</p>
      <ul className="section-list">
        {list.map((s, i) => (
          <li key={s.key} data-section={s.key}>
            <OrderControls index={i} count={list.length} name={t(`page.section.${s.key}`)} canEdit={canEdit} disabled={save.isPending} onMove={(dir) => move(i, dir)} />
            <label className="check-label">
              <input type="checkbox" checked={s.isVisible} disabled={!canEdit}
                onChange={(e) => change(list.map((x) => (x.key === s.key ? { ...x, isVisible: e.target.checked } : x)))} />
              <span>{t(`page.section.${s.key}`)}</span>
            </label>
            {!s.isVisible && <span className="badge badge-info">{t('page.hidden')}</span>}
          </li>
        ))}
      </ul>
      <ErrorAlert error={save.error} />
    </section>
  )
}

function GalleryCard({ page, canEdit }: { page: PageData; canEdit: boolean }) {
  const { t } = useTranslation()
  const loc = useLocalized()
  const pick = useImagePick()
  const [file, setFile] = useState<File | null>(null)
  const [caption, setCaption] = useState<LocalizedText>(empty)
  const [editing, setEditing] = useState<PageData['gallery'][number] | null>(null)
  const add = usePageMutation(() => {
    const fd = new FormData()
    fd.append('file', file!)
    fd.append('captionTr', caption.tr ?? '')
    fd.append('captionEn', caption.en ?? '')
    return api<PageData>('/api/v1/clinic/page/gallery', { method: 'POST', body: fd })
  })
  const reorder = usePageMutation((ids: string[]) => put('/gallery/order', { ids }))
  const remove = usePageMutation((id: string) => api<PageData>(`/api/v1/clinic/page/gallery/${id}`, { method: 'DELETE' }))
  const full = page.gallery.length >= 30
  const move = (i: number, dir: -1 | 1) => {
    const ids = page.gallery.map((g) => g.id)
    ;[ids[i], ids[i + dir]] = [ids[i + dir], ids[i]]
    reorder.mutate(ids)
  }

  return (
    <section className="card" id="edit-gallery" tabIndex={-1} aria-labelledby="gallery-title">
      <h2 id="gallery-title" className="sched-h2">{t('page.gallery')} <span className="hint">({page.gallery.length}/30)</span></h2>
      <div className="alert gallery-rule" role="note" data-testid="gallery-rule">
        <strong>{t('page.galleryRuleTitle')}</strong>
        <p style={{ margin: '.25rem 0 0' }}>{t('page.galleryRule')}</p>
      </div>
      {canEdit && !full && (
        <form className="gallery-add" onSubmit={(e) => { e.preventDefault(); add.mutate(undefined, { onSuccess: () => { setFile(null); setCaption(empty()) } }) }}>
          <label className="btn btn-outline btn-sm file-btn">
            {file ? file.name : t('page.chooseImage')}
            <input type="file" accept={IMAGE_TYPES.join(',')} id="gallery-file"
              onChange={(e) => { setFile(pick.check(e.target.files?.[0])); e.target.value = '' }} />
          </label>
          <Bilingual id="gcap" label={t('page.caption')} value={caption} onChange={setCaption} hint={t('page.captionHint')} />
          <button className="btn btn-cta btn-sm" disabled={!file || add.isPending}>{t('page.addImage')}</button>
          {pick.error && <p className="hint" style={{ color: 'var(--pm-danger)', margin: 0 }}>{pick.error}</p>}
        </form>
      )}
      {full && <p className="hint">{t('errors.gallery.limit')}</p>}
      <ErrorAlert error={add.error ?? reorder.error ?? remove.error} />
      {page.gallery.length === 0 ? <p className="muted">{t('page.galleryEmpty')}</p> : (
        <ul className="gallery-grid">
          {page.gallery.map((g, i) => (
            <li key={g.id} data-image={loc(g.caption) || g.id}>
              <img src={g.url} alt={loc(g.caption)} loading="lazy" />
              <div className="gallery-meta">
                <span className="gallery-caption">{loc(g.caption) || <span className="hint">{t('page.noCaption')}</span>}</span>
                <div className="row" style={{ gap: '.35rem' }}>
                  <OrderControls index={i} count={page.gallery.length} name={loc(g.caption) || t('page.image')} canEdit={canEdit}
                    disabled={reorder.isPending} onMove={(dir) => move(i, dir)} />
                  {canEdit && (
                    <>
                      <span className="spacer" />
                      <button type="button" className="btn btn-link btn-sm" onClick={() => setEditing(g)}>{t('common.edit')}</button>
                      <button type="button" className="btn btn-link btn-sm danger-link"
                        onClick={() => { if (window.confirm(t('page.confirmDeleteImage'))) remove.mutate(g.id) }}>{t('page.remove')}</button>
                    </>
                  )}
                </div>
              </div>
            </li>
          ))}
        </ul>
      )}
      {editing && <CaptionModal item={editing} onClose={() => setEditing(null)} />}
    </section>
  )
}

function CaptionModal({ item, onClose }: { item: PageData['gallery'][number]; onClose: () => void }) {
  const { t } = useTranslation()
  const [caption, setCaption] = useState(item.caption)
  const save = usePageMutation(() => put(`/gallery/${item.id}`, { caption }))
  return (
    <Modal title={t('page.editCaption')} onClose={onClose}>
      <form onSubmit={(e) => { e.preventDefault(); save.mutate(undefined, { onSuccess: onClose }) }} noValidate className="wide-form">
        <img src={item.url} alt="" className="caption-preview" />
        <Bilingual id="ecap" label={t('page.caption')} value={caption} onChange={setCaption} hint={t('page.captionHint')} />
        <ErrorAlert error={save.error} />
        <div className="row"><span className="spacer" /><button className="btn btn-cta" disabled={save.isPending}>{t('common.save')}</button></div>
      </form>
    </Modal>
  )
}

function FaqCard({ page, canEdit }: { page: PageData; canEdit: boolean }) {
  const { t } = useTranslation()
  const loc = useLocalized()
  const [editing, setEditing] = useState<PageData['faqs'][number] | 'new' | null>(null)
  const reorder = usePageMutation((ids: string[]) => put('/faqs/order', { ids }))
  const remove = usePageMutation((id: string) => api<PageData>(`/api/v1/clinic/page/faqs/${id}`, { method: 'DELETE' }))
  const move = (i: number, dir: -1 | 1) => {
    const ids = page.faqs.map((x) => x.id)
    ;[ids[i], ids[i + dir]] = [ids[i + dir], ids[i]]
    reorder.mutate(ids)
  }
  return (
    <section className="card" id="edit-faq" tabIndex={-1} aria-labelledby="faq-title">
      <div className="row">
        <h2 id="faq-title" className="sched-h2">{t('page.faq')}</h2>
        <span className="spacer" />
        {canEdit && <button type="button" className="btn btn-outline btn-sm" onClick={() => setEditing('new')}>+ {t('page.addFaq')}</button>}
      </div>
      <ErrorAlert error={reorder.error ?? remove.error} />
      {page.faqs.length === 0 ? <p className="muted">{t('page.faqEmpty')}</p> : (
        <ol className="faq-list">
          {page.faqs.map((q, i) => (
            <li key={q.id} data-faq={loc(q.question)}>
              <OrderControls index={i} count={page.faqs.length} name={loc(q.question)} canEdit={canEdit} disabled={reorder.isPending} onMove={(dir) => move(i, dir)} />
              <div className="faq-body">
                <strong>{loc(q.question)}</strong>
                {!q.isActive && <span className="badge badge-off" style={{ marginLeft: '.4rem' }}>{t('common.inactive')}</span>}
                <p className="hint" style={{ margin: '.15rem 0 0' }}>{loc(q.answer)}</p>
              </div>
              {canEdit && (
                <div className="faq-actions">
                  <button type="button" className="btn btn-link btn-sm" onClick={() => setEditing(q)}>{t('common.edit')}</button>
                  <button type="button" className="btn btn-link btn-sm danger-link"
                    onClick={() => { if (window.confirm(t('page.confirmDeleteFaq'))) remove.mutate(q.id) }}>{t('page.remove')}</button>
                </div>
              )}
            </li>
          ))}
        </ol>
      )}
      {editing && <FaqModal item={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}
    </section>
  )
}

function FaqModal({ item, onClose }: { item: PageData['faqs'][number] | null; onClose: () => void }) {
  const { t } = useTranslation()
  const [f, setF] = useState(() => ({ question: item?.question ?? empty(), answer: item?.answer ?? empty(), isActive: item?.isActive ?? true }))
  const save = usePageMutation(() => item
    ? put(`/faqs/${item.id}`, f)
    : api<PageData>('/api/v1/clinic/page/faqs', { method: 'POST', json: f }))
  const w = useContentCheck({ 'q.tr': f.question.tr, 'q.en': f.question.en, 'a.tr': f.answer.tr, 'a.en': f.answer.en })
  return (
    <Modal title={t(item ? 'page.editFaq' : 'page.addFaq')} onClose={onClose}>
      <form onSubmit={(e) => { e.preventDefault(); save.mutate(undefined, { onSuccess: onClose }) }} noValidate className="wide-form">
        <Bilingual id="fq" label={`${t('page.question')} *`} value={f.question} onChange={(v) => setF((s) => ({ ...s, question: v }))} />
        <Bilingual id="fa" label={`${t('page.answer')} *`} value={f.answer} rows={4} onChange={(v) => setF((s) => ({ ...s, answer: v }))}
          hint={t('page.faqLangHint')} />
        <ContentWarnings byLang={{ tr: [...w('q.tr'), ...w('a.tr')], en: [...w('q.en'), ...w('a.en')] }} testId="warn-faq" />
        <AiDraftPanel target="Faq" label={t('page.faq')} testId="ai-faq"
          onApply={(lang, d) => setF((s) => ({ ...s, question: { ...s.question, [lang]: d.question }, answer: { ...s.answer, [lang]: d.text } }))} />
        <label className="consent">
          <input type="checkbox" checked={f.isActive} onChange={(e) => setF((s) => ({ ...s, isActive: e.target.checked }))} />
          <span>{t('page.faqActive')}</span>
        </label>
        <ErrorAlert error={save.error} />
        <div className="row"><span className="spacer" /><button className="btn btn-cta" disabled={save.isPending}>{t('common.save')}</button></div>
      </form>
    </Modal>
  )
}

function SocialCard({ page, canEdit }: { page: PageData; canEdit: boolean }) {
  const { t } = useTranslation()
  const [links, setLinks] = useState(page.socialLinks)
  const [saved, setSaved] = useState(false)
  const save = usePageMutation(() => put('/social-links', { links }))
  const used = new Set(links.map((l) => l.platform))
  const free = SOCIAL_PLATFORMS.filter((p) => !used.has(p))
  const update = (i: number, patch: Partial<PageData['socialLinks'][number]>) => {
    setLinks((ls) => ls.map((l, j) => (j === i ? { ...l, ...patch } : l)))
    setSaved(false)
  }
  return (
    <form className="card" id="edit-social" tabIndex={-1} aria-labelledby="social-title" noValidate
      onSubmit={(e) => { e.preventDefault(); save.mutate(undefined, { onSuccess: (data) => { setLinks(data.socialLinks); setSaved(true) } }) }}>
      <h2 id="social-title" className="sched-h2">{t('page.social')}</h2>
      <p className="hint">{t('page.socialHint')}</p>
      {links.length === 0 && <p className="muted">{t('page.socialEmpty')}</p>}
      {links.map((l, i) => (
        <div key={i} className="social-row" data-platform={l.platform}>
          <select aria-label={t('page.platform')} value={l.platform} disabled={!canEdit}
            onChange={(e) => update(i, { platform: e.target.value as SocialPlatform })}>
            {SOCIAL_PLATFORMS.filter((p) => p === l.platform || !used.has(p)).map((p) => <option key={p} value={p}>{t(`page.platforms.${p}`)}</option>)}
          </select>
          <input aria-label={t('page.url')} value={l.url} disabled={!canEdit} placeholder={t(`page.urlPlaceholder.${l.platform}`)}
            onChange={(e) => update(i, { url: e.target.value })} />
          {canEdit && <button type="button" className="btn btn-link btn-sm danger-link" onClick={() => { setLinks((ls) => ls.filter((_, j) => j !== i)); setSaved(false) }}>{t('page.remove')}</button>}
          <FieldError error={save.error} field={`links[${i}].url`} />
        </div>
      ))}
      <ErrorAlert error={save.error} />
      {canEdit && (
        <div className="row" style={{ marginTop: '.5rem', gap: '.5rem' }}>
          {free.length > 0 && links.length < 10 && (
            <button type="button" className="btn btn-outline btn-sm" onClick={() => { setLinks((ls) => [...ls, { platform: free[0], url: '' }]); setSaved(false) }}>
              + {t('page.addLink')}
            </button>
          )}
          <span className="spacer" />
          {saved && <span className="hint" role="status">{t('common.saved')}</span>}
          <button className="btn btn-cta" disabled={save.isPending}>{t('common.save')}</button>
        </div>
      )}
    </form>
  )
}
