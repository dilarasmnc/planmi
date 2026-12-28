import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { ApiError, api } from '../../api/client'
import type { LocalizedText } from '../../api/types'
import { useClinicAccess } from '../../auth/AuthContext'
import { LegalText } from '../../components/LegalText'
import { ErrorAlert, Modal } from '../../components/ui'
import { formatInstantDay } from '../calendar/time'
import { Bilingual } from '../clinic/DentistsPage'
import { CONSENT_KINDS, type ConsentKind, type ConsentText, type ConsentOverview } from './types'
import './consent.css'

const KEY = ['consent-texts']

/**
 * KVKK metinleri (/panel/kvkk). Tüm personel okur (hastayı bilgilendirmek için); yalnızca yönetici yeni sürüm yayınlar.
 * Sürümler silinmez/değişmez; hastanın onayladığı sürüm randevu kaydına bağlanır.
 */
export function ConsentTextsPage() {
  const { t, i18n } = useTranslation()
  const { isClinicAdmin, readOnly } = useClinicAccess()
  const canEdit = isClinicAdmin && !readOnly
  const data = useQuery({ queryKey: KEY, queryFn: () => api<ConsentOverview>('/api/v1/clinic/consent-texts') })
  const [kind, setKind] = useState<ConsentKind>('InformationNotice')
  const [editing, setEditing] = useState(false)
  const [viewing, setViewing] = useState<string | null>(null)

  const switchKind = (k: ConsentKind) => {
    if (k === kind) return
    if (editing && !window.confirm(t('consent.discard'))) return
    setEditing(false)
    setKind(k)
  }
  const current = data.data?.current.find((c) => c.kind === kind)
  const history = data.data?.history.filter((h) => h.kind === kind) ?? []

  return (
    <div className="stack consent-page">
      <div>
        <h1 style={{ marginBottom: '.25rem' }}>{t('consent.title')}</h1>
        <p className="muted" style={{ margin: 0 }}>{t('consent.subtitle')}</p>
      </div>
      {isClinicAdmin && (
        <div className="alert alert-info consent-notice" role="note" data-testid="consent-notice">
          <strong>{t('consent.noticeTitle')}</strong> {t('consent.notice')}
        </div>
      )}
      <ErrorAlert error={data.error} />

      <div className="consent-tabs" role="tablist" aria-label={t('consent.title')}>
        {CONSENT_KINDS.map((k) => (
          <button key={k} type="button" role="tab" aria-selected={k === kind} id={`tab-${k}`} aria-controls="consent-panel"
            className={k === kind ? 'active' : undefined} onClick={() => switchKind(k)}>
            {t(`consent.kind.${k}`)}
          </button>
        ))}
      </div>

      <div id="consent-panel" role="tabpanel" aria-labelledby={`tab-${kind}`} className="stack">
        {current && (editing
          ? <Editor key={`${kind}-${current.version}`} current={current} fields={data.data!.fields} onDone={() => setEditing(false)} />
          : <CurrentCard text={current} canEdit={canEdit} onEdit={() => setEditing(true)} />)}

        {history.length > 0 && (
          <section className="card" aria-labelledby="history-title">
            <h2 id="history-title" style={{ marginTop: 0 }}>{t('consent.history')}</h2>
            <p className="hint">{t('consent.historyHint')}</p>
            <table className="table card-table" data-testid="consent-history">
              <thead>
                <tr><th>{t('consent.version')}</th><th>{t('consent.publishedAt')}</th><th>{t('consent.publishedBy')}</th><th>{t('consent.source')}</th><th /></tr>
              </thead>
              <tbody>
                {history.map((h) => (
                  <tr key={h.id} data-version={h.version}>
                    <td data-label={t('consent.version')}>
                      v{h.version} {h.version === current?.version && <span className="badge badge-ok">{t('consent.inForce')}</span>}
                    </td>
                    <td data-label={t('consent.publishedAt')}>{formatInstantDay(h.publishedAtUtc, i18n.language)}</td>
                    <td data-label={t('consent.publishedBy')}>{h.publishedBy ?? t('consent.system')}</td>
                    <td data-label={t('consent.source')}>{t(h.isTemplate ? 'consent.fromTemplate' : 'consent.edited')}</td>
                    <td><button type="button" className="btn btn-outline btn-sm" onClick={() => setViewing(h.id)}>{t('consent.view')}</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        )}
      </div>
      {viewing && <VersionModal id={viewing} onClose={() => setViewing(null)} />}
    </div>
  )
}

function CurrentCard({ text, canEdit, onEdit }: { text: ConsentText; canEdit: boolean; onEdit: () => void }) {
  const { t, i18n } = useTranslation()
  const [lang, setLang] = useState<'tr' | 'en'>(i18n.language.startsWith('en') ? 'en' : 'tr')
  const hasEn = !!text.rendered.en
  return (
    <section className="card" aria-labelledby="current-title" data-testid="consent-current">
      <div className="row" style={{ flexWrap: 'wrap', gap: '.75rem' }}>
        <div style={{ flex: '1 1 260px' }}>
          <h2 id="current-title" style={{ margin: 0 }}>
            {t(`consent.kind.${text.kind}`)} <span className="badge badge-ok" data-testid="current-version">v{text.version}</span>
          </h2>
          <p className="hint" style={{ margin: '.25rem 0 0' }}>
            {t('consent.inForceSince', { date: formatInstantDay(text.publishedAtUtc, i18n.language) })}
            {' · '}{text.isTemplate ? t('consent.fromTemplate') : t('consent.editedBy', { name: text.publishedBy ?? t('consent.system') })}
          </p>
        </div>
        <div className="seg consent-seg" role="group" aria-label={t('common.language')}>
          {(['tr', 'en'] as const).map((l) => (
            <button key={l} type="button" aria-pressed={lang === l} className={lang === l ? 'on' : undefined} onClick={() => setLang(l)}>{l.toUpperCase()}</button>
          ))}
        </div>
        {canEdit && <button type="button" className="btn btn-cta" id="consent-edit" onClick={onEdit}>{t('consent.edit')}</button>}
      </div>
      {lang === 'en' && !hasEn && <p className="alert alert-warning" style={{ marginTop: '1rem' }}>{t('consent.noEnglish')}</p>}
      <div className="consent-body" lang={lang === 'en' && hasEn ? 'en' : 'tr'}>
        <LegalText text={(lang === 'en' ? text.rendered.en : null) ?? text.rendered.tr ?? ''} />
      </div>
    </section>
  )
}

function Editor({ current, fields, onDone }: { current: ConsentText; fields: string[]; onDone: () => void }) {
  const { t } = useTranslation()
  const qc = useQueryClient()
  const [body, setBody] = useState<LocalizedText>({ tr: current.body.tr ?? '', en: current.body.en ?? '' })
  const [confirming, setConfirming] = useState(false)
  const [preview, setPreview] = useState(false)
  const dirty = (body.tr ?? '') !== (current.body.tr ?? '') || (body.en ?? '') !== (current.body.en ?? '')

  const template = useMutation({
    mutationFn: () => api<{ body: LocalizedText }>(`/api/v1/clinic/consent-texts/template/${current.kind}`),
    onSuccess: (r) => setBody({ tr: r.body.tr ?? '', en: r.body.en ?? '' }),
  })
  const publish = useMutation({
    mutationFn: () => api<ConsentText>('/api/v1/clinic/consent-texts', {
      method: 'POST', json: { kind: current.kind, body, basedOnVersion: current.version },
    }),
    onSuccess: () => { void qc.invalidateQueries({ queryKey: KEY }); onDone() },
    onSettled: () => setConfirming(false),
  })
  const err = publish.error instanceof ApiError ? publish.error : null

  return (
    <section className="card" aria-labelledby="editor-title" data-testid="consent-editor">
      <div className="row" style={{ flexWrap: 'wrap', gap: '.5rem' }}>
        <h2 id="editor-title" style={{ margin: 0, flex: '1 1 auto' }}>
          {t('consent.editing', { kind: t(`consent.kind.${current.kind}`), version: current.version + 1 })}
        </h2>
        <button type="button" className="btn btn-outline btn-sm" disabled={template.isPending}
          onClick={() => { if (window.confirm(t('consent.loadTemplateConfirm'))) template.mutate() }}>
          {t('consent.loadTemplate')}
        </button>
        <button type="button" className="btn btn-outline btn-sm" aria-pressed={preview} onClick={() => setPreview((p) => !p)}>
          {t(preview ? 'consent.backToEdit' : 'consent.preview')}
        </button>
      </div>
      <p className="hint">{t('consent.formatHint')}</p>
      <details className="consent-fields">
        <summary>{t('consent.fieldsTitle')}</summary>
        <ul>{fields.map((f) => <li key={f}><code>{`{${f}}`}</code> — {t(`consent.field.${f}`)}</li>)}</ul>
      </details>
      {preview
        ? (
          <div className="grid-2 consent-preview">
            <div><span className="lang-tag">TR</span><LegalText text={body.tr ?? ''} /></div>
            <div lang="en"><span className="lang-tag">EN</span>{body.en ? <LegalText text={body.en} /> : <p className="hint">{t('consent.noEnglish')}</p>}</div>
          </div>
        )
        : <Bilingual id="consent-body" label={t('consent.text')} value={body} onChange={setBody} rows={22} hint={t('consent.enHint')} />}
      {err?.errorCode === 'consentText.unknownField' && (
        <div className="alert alert-error" role="alert" data-testid="unknown-fields">
          {t('errors.consentText.unknownField')} <code>{err.fields?.body?.join(', ')}</code>
        </div>
      )}
      {err?.errorCode !== 'consentText.unknownField' && <ErrorAlert error={publish.error} />}
      <ErrorAlert error={template.error} />
      <div className="row" style={{ justifyContent: 'flex-end', gap: '.5rem', marginTop: '1rem' }}>
        <button type="button" className="btn btn-outline" onClick={() => { if (!dirty || window.confirm(t('consent.discard'))) onDone() }}>
          {t('common.cancel')}
        </button>
        <button type="button" className="btn btn-cta" id="consent-publish" disabled={!dirty || !body.tr?.trim() || publish.isPending}
          onClick={() => setConfirming(true)}>
          {t('consent.publish')}
        </button>
      </div>
      {confirming && (
        <Modal title={t('consent.publishTitle')} onClose={() => setConfirming(false)}>
          <p>{t('consent.publishConfirm', { version: current.version + 1 })}</p>
          <div className="row" style={{ justifyContent: 'flex-end', gap: '.5rem' }}>
            <button type="button" className="btn btn-outline" onClick={() => setConfirming(false)}>{t('common.cancel')}</button>
            <button type="button" className="btn btn-cta" id="consent-publish-confirm" disabled={publish.isPending} onClick={() => publish.mutate()}>
              {t('consent.publish')}
            </button>
          </div>
        </Modal>
      )}
    </section>
  )
}

function VersionModal({ id, onClose }: { id: string; onClose: () => void }) {
  const { t, i18n } = useTranslation()
  const v = useQuery({ queryKey: [...KEY, id], queryFn: () => api<ConsentText>(`/api/v1/clinic/consent-texts/${id}`) })
  const en = i18n.language.startsWith('en')
  return (
    <Modal title={v.data ? `${t(`consent.kind.${v.data.kind}`)} v${v.data.version}` : t('common.loading')} onClose={onClose}>
      <ErrorAlert error={v.error} />
      {v.data && (
        <div data-testid="version-modal">
          <p className="hint">
            {t('consent.inForceSince', { date: formatInstantDay(v.data.publishedAtUtc, i18n.language) })}
            {!v.data.isCurrent && <> · <strong>{t('consent.superseded')}</strong></>}
          </p>
          <div className="consent-body"><LegalText text={(en ? v.data.rendered.en : null) ?? v.data.rendered.tr ?? ''} /></div>
        </div>
      )}
    </Modal>
  )
}
