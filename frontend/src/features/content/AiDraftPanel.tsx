import { useMutation, useQuery } from '@tanstack/react-query'
import { useState, type KeyboardEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { api } from '../../api/client'
import { ErrorAlert } from '../../components/ui'
import { ContentWarnings } from './ContentWarnings'
import type { ContentDraft, ContentTarget } from './types'
import { useContentCheck } from './useContentCheck'
import './content.css'

export type DraftLang = 'tr' | 'en'

const MAX: Record<ContentTarget, number> = {
  Tagline: 160, About: 4000, SeoTitle: 70, SeoDescription: 160, TreatmentDescription: 4000, DentistBio: 4000, Faq: 2000,
}

/** Formun içindeyken Enter dış formu göndermesin. */
const noSubmit = (e: KeyboardEvent<HTMLInputElement>) => { if (e.key === 'Enter') e.preventDefault() }

/**
 * AI içerik asistanı (3.7). Taslak sunucuda ayrı tutulur (AiContentDrafts) ve hiçbir alana kendiliğinden yazılmaz:
 * yönetici taslağı düzenler, "Uygula" yalnızca formdaki alana aktarır; sayfa ancak formun "Kaydet"iyle değişir.
 * AI'a yalnızca klinik ve hekim bilgisi gider; not alanındaki telefon/e-posta vb. sunucuda temizlenir.
 */
export function AiDraftPanel({ target, targetId, label, testId, onApply }: {
  target: ContentTarget; targetId?: string; label: string; testId: string
  onApply: (lang: DraftLang, draft: { question: string | null; text: string }) => void
}) {
  const { t } = useTranslation()
  const info = useQuery({ queryKey: ['content-assistant'], queryFn: () => api<{ enabled: boolean }>('/api/v1/clinic/content/assistant'), staleTime: 10 * 60_000 })
  const [open, setOpen] = useState(false)
  const [lang, setLang] = useState<DraftLang>('tr')
  const [notes, setNotes] = useState('')
  const [draft, setDraft] = useState<ContentDraft | null>(null)
  const [text, setText] = useState('')
  const [question, setQuestion] = useState('')
  const [applied, setApplied] = useState<DraftLang | null>(null)
  const isFaq = target === 'Faq'
  const check = useContentCheck({ q: isFaq ? question : null, text: draft ? text : null }, !!draft)

  const discard = (id: string) => { void api(`/api/v1/clinic/content/drafts/${id}/discard`, { method: 'POST', json: {} }).catch(() => undefined) }
  const generate = useMutation({
    mutationFn: () => api<ContentDraft>('/api/v1/clinic/content/drafts', {
      method: 'POST', json: { target, targetId: targetId ?? null, language: lang === 'en' ? 'En' : 'Tr', notes: notes.trim() || null },
    }),
    onSuccess: (d) => {
      if (draft) discard(draft.id)
      setDraft(d); setText(d.text); setQuestion(d.question ?? '')
    },
  })
  const apply = useMutation({
    mutationFn: (d: ContentDraft) => api(`/api/v1/clinic/content/drafts/${d.id}/apply`, {
      method: 'POST', json: { text: text.trim(), question: isFaq ? question.trim() : null },
    }),
    onSuccess: () => {
      onApply(draft?.language === 'En' ? 'en' : 'tr', { question: isFaq ? question.trim() : null, text: text.trim() })
      setApplied(draft?.language === 'En' ? 'en' : 'tr')
      reset()
    },
  })
  const reset = () => { setOpen(false); setDraft(null); setText(''); setQuestion(''); generate.reset(); apply.reset() }
  const close = () => { if (draft) discard(draft.id); reset() }

  if (info.data && !info.data.enabled) {
    return <p className="hint ai-draft-off" data-testid={`${testId}-off`}>{t('content.assistantOff')}</p>
  }
  if (!open) {
    return (
      <div className="ai-draft-row">
        <button type="button" className="btn btn-outline btn-sm ai-draft-btn" data-testid={`${testId}-open`}
          onClick={() => { setOpen(true); setApplied(null) }} disabled={!info.data}>
          <span aria-hidden="true">✦</span> {t('content.openDraft')}: {label}
        </button>
        {applied && <span className="hint ai-draft-applied" aria-live="polite" data-testid={`${testId}-applied`}>{t('content.appliedHint', { lang: applied.toUpperCase() })}</span>}
      </div>
    )
  }
  const tooLong = text.length > MAX[target]
  return (
    <div className="ai-draft" data-testid={`${testId}-panel`} role="group" aria-label={t('content.panelTitle', { label })}>
      <div className="row ai-draft-head">
        <strong>{t('content.panelTitle', { label })}</strong>
        <span className="spacer" />
        <button type="button" className="btn-link" onClick={close} aria-label={t('common.close')}>✕</button>
      </div>
      <div className="ai-draft-lang" role="radiogroup" aria-label={t('content.language')}>
        {(['tr', 'en'] as const).map((l) => (
          <label key={l} className={`ai-draft-chip${lang === l ? ' on' : ''}`}>
            <input type="radio" name={`${testId}-lang`} value={l} checked={lang === l} onChange={() => setLang(l)} data-testid={`${testId}-lang-${l}`} />
            {t(`content.lang.${l}`)}
          </label>
        ))}
      </div>
      <div className="field">
        <label htmlFor={`${testId}-notes`}>{t(isFaq ? 'content.faqTopic' : 'content.notes')} <span className="hint">{t('content.optional')}</span></label>
        <textarea id={`${testId}-notes`} rows={2} maxLength={500} value={notes} onChange={(e) => setNotes(e.target.value)}
          placeholder={t(isFaq ? 'content.faqTopicPlaceholder' : 'content.notesPlaceholder')} data-testid={`${testId}-notes`}
          aria-describedby={`${testId}-privacy`} />
        <span className="hint" id={`${testId}-privacy`}>{t('content.privacy')}</span>
      </div>
      <div className="row">
        <button type="button" className="btn btn-cta btn-sm" onClick={() => generate.mutate()} disabled={generate.isPending} data-testid={`${testId}-generate`}>
          {generate.isPending ? t('content.generating') : t(draft ? 'content.regenerate' : 'content.generate')}
        </button>
      </div>
      <ErrorAlert error={generate.error} />
      {draft && (
        <div className="ai-draft-result" data-testid={`${testId}-result`}>
          <p className="ai-draft-note">{t('content.draftNote')}</p>
          {isFaq && (
            <div className="field">
              <label htmlFor={`${testId}-q`}>{t('page.question')} <span className="lang-tag">{draft.language.toUpperCase()}</span></label>
              <input id={`${testId}-q`} value={question} maxLength={300} onKeyDown={noSubmit} onChange={(e) => setQuestion(e.target.value)} data-testid={`${testId}-question`} />
            </div>
          )}
          <div className="field">
            <label htmlFor={`${testId}-text`}>
              {isFaq ? t('page.answer') : t('content.draftText')} <span className="lang-tag">{draft.language.toUpperCase()}</span>{' '}
              <span className={`char-count${tooLong ? ' over' : ''}`}>{text.length}/{MAX[target]}</span>
            </label>
            <textarea id={`${testId}-text`} rows={target === 'SeoTitle' || target === 'Tagline' ? 2 : 6} value={text}
              onChange={(e) => setText(e.target.value)} data-testid={`${testId}-text`} />
          </div>
          <ContentWarnings byLang={{ [draft.language === 'En' ? 'en' : 'tr']: [...check('q'), ...check('text')] }} testId={`${testId}-warning`} />
          <ErrorAlert error={apply.error} />
          <div className="row">
            <button type="button" className="btn btn-cta btn-sm" onClick={() => apply.mutate(draft)}
              disabled={apply.isPending || !text.trim() || tooLong || (isFaq && !question.trim())} data-testid={`${testId}-apply`}>
              {t('content.apply', { lang: draft.language.toUpperCase() })}
            </button>
            <button type="button" className="btn btn-outline btn-sm" onClick={close} data-testid={`${testId}-discard`}>{t('content.discard')}</button>
          </div>
        </div>
      )}
    </div>
  )
}
