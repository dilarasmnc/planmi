import { useMutation, useQuery } from '@tanstack/react-query'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { useUrlLanguage } from '../public/useUrlLanguage'
import { bookingApi } from './api'
import { formatZoned } from './time'
import '../public/public-page.css'
import './booking.css'

interface SurveyHead { clinicName: string; dentistName: string; appointmentStartUtc: string; timeZoneId: string; language: 'Tr' | 'En' }

const TOKEN_KEY = 'planmi.survey.token'
const MAX_COMMENT = 500
const SCORES = [1, 2, 3, 4, 5] as const

/**
 * İç memnuniyet anketi (e-postadaki /anket#t={token}; 4.2). 1–5 genel memnuniyet (zorunlu) + isteğe bağlı kısa yorum ("sağlık bilgisi
 * yazmayın" uyarısıyla). Bağlantı tek kullanımlık ve 7 gün geçerli. Belirteç adres çubuğundan hemen silinir, yalnızca bu sekmede
 * saklanır ve API'ye başlıkla gider. Yanıtlar yalnızca klinik içinde görülür, yayınlanmaz.
 */
export default function SurveyPage() {
  const { t, i18n } = useTranslation()
  const navigate = useNavigate()
  const [params] = useSearchParams()
  useUrlLanguage()
  const [linkToken] = useState(() => new URLSearchParams(window.location.hash.slice(1)).get('t'))
  const [token] = useState(() => linkToken ?? sessionStorage.getItem(TOKEN_KEY) ?? '')
  useEffect(() => {
    if (!linkToken) return
    sessionStorage.setItem(TOKEN_KEY, linkToken)
    navigate({ pathname: '/anket', search: params.toString(), hash: '' }, { replace: true })
  }, [linkToken, navigate, params])

  const head = useQuery({
    queryKey: ['survey', token],
    queryFn: () => bookingApi<SurveyHead>('/api/v1/public/surveys', { token }),
    enabled: !!token,
    retry: (n, e) => !(e instanceof ApiError && e.status >= 400 && e.status < 500) && n < 2,
  })
  // Adreste dil yoksa hastanın dilinde aç.
  const langApplied = useRef(false)
  useEffect(() => {
    if (langApplied.current || !head.data || params.get('lang')) return
    langApplied.current = true
    const l = head.data.language === 'En' ? 'en' : 'tr'
    if (!i18n.language.startsWith(l)) void i18n.changeLanguage(l)
  }, [head.data, params, i18n])

  const [score, setScore] = useState<number | null>(null)
  const [comment, setComment] = useState('')
  const [scoreError, setScoreError] = useState(false)
  const submit = useMutation({
    mutationFn: () => bookingApi<{ clinicName: string }>('/api/v1/public/surveys', {
      method: 'POST', token, json: { score, comment: comment.trim() || null },
    }),
    onSuccess: () => sessionStorage.removeItem(TOKEN_KEY),
  })
  const onSubmit = (e: FormEvent) => {
    e.preventDefault()
    if (score === null) { setScoreError(true); document.getElementById('sv-score-1')?.focus(); return }
    submit.mutate()
  }

  const err = (submit.error ?? head.error) as unknown
  const code = err instanceof ApiError ? err.errorCode : null
  const state = !token || code === 'link.invalid' ? 'invalid'
    : code === 'survey.expired' ? 'expired'
      : code === 'survey.alreadyAnswered' ? 'answered'
        : submit.isSuccess ? 'done' : head.isError ? 'error' : head.data ? 'form' : 'loading'

  return (
    <main className="pp-notfound sv-page" data-testid="survey-page" aria-live="polite">
      <title>{`${t('survey.title')} · PlanMi`}</title>
      <meta name="robots" content="noindex" />
      <meta name="referrer" content="no-referrer" />
      <span className="pm-logo">PlanMi</span>
      {state === 'loading' && <p className="pp-loading" aria-busy="true">{t('common.loading')}</p>}
      {state === 'invalid' && <Message testId="sv-invalid" title={t('survey.invalidTitle')} text={t('survey.invalidText')} />}
      {state === 'expired' && <Message testId="sv-expired" title={t('survey.expiredTitle')} text={t('survey.expiredText')} />}
      {state === 'answered' && <Message testId="sv-answered" title={t('survey.answeredTitle')} text={t('survey.answeredText')} />}
      {state === 'error' && <Message testId="sv-error" title={t('booking.loadError')} text={t('booking.loadErrorText')} />}
      {state === 'done' && <Message testId="sv-done" title={t('survey.doneTitle')} text={t('survey.doneText', { clinic: head.data?.clinicName })} />}
      {state === 'form' && head.data && (
        <form className="sv-card card" onSubmit={onSubmit} noValidate data-testid="sv-form">
          <h1>{t('survey.heading', { clinic: head.data.clinicName })}</h1>
          <p className="muted">{t('survey.about', {
            date: formatZoned(head.data.appointmentStartUtc, head.data.timeZoneId, i18n.language), dentist: head.data.dentistName,
          })}</p>
          <fieldset className="sv-scores" aria-describedby={scoreError ? 'sv-score-err' : undefined}>
            <legend>{t('survey.question')} <span className="bk-req">{t('booking.required')}</span></legend>
            <div className="sv-options">
              {SCORES.map((n) => (
                <label key={n} className={`sv-option${score === n ? ' is-selected' : ''}`}>
                  <input type="radio" name="score" id={`sv-score-${n}`} value={n} checked={score === n}
                    onChange={() => { setScore(n); setScoreError(false) }} data-testid={`sv-score-${n}`} />
                  <span className="sv-num">{n}</span>
                  <span className="sv-label">{t(`survey.scale.${n}`)}</span>
                </label>
              ))}
            </div>
            {scoreError && <span className="bk-field-error" id="sv-score-err" role="alert">{t('survey.scoreRequired')}</span>}
          </fieldset>
          <div className="field">
            <label htmlFor="sv-comment">{t('survey.comment')} <span className="bk-opt">{t('booking.optional')}</span></label>
            <p className="alert alert-warning sv-health" id="sv-health" data-testid="sv-health-warning">{t('survey.noHealthInfo')}</p>
            <p className="hint sv-anon" id="sv-anon" data-testid="sv-anonymous">{t('survey.anonymous')}</p>
            <textarea id="sv-comment" rows={4} maxLength={MAX_COMMENT} value={comment} onChange={(e) => setComment(e.target.value)}
              aria-describedby="sv-health sv-anon sv-count" data-testid="sv-comment" />
            <span className="hint" id="sv-count">{t('survey.chars', { count: comment.length, max: MAX_COMMENT })}</span>
          </div>
          {submit.isError && !code?.startsWith('survey.') && <p className="alert alert-error" role="alert">{t('booking.err.generic')}</p>}
          <button className="btn btn-cta sv-submit" disabled={submit.isPending} data-testid="sv-submit">{t('survey.submit')}</button>
          <p className="hint">{t('survey.privacy', { clinic: head.data.clinicName })}</p>
        </form>
      )}
    </main>
  )
}

function Message({ testId, title, text }: { testId: string; title: string; text: string }) {
  return (
    <div data-testid={testId}>
      <h1>{title}</h1>
      <p className="muted">{text}</p>
    </div>
  )
}
