import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { formatInstant } from '../calendar/time'
import { telHref } from '../public/links'
import { useUrlLanguage } from '../public/useUrlLanguage'
import { bookingApi } from './api'
import '../public/public-page.css'
import './booking.css'

interface DataRequestHead {
  clinicName: string
  clinicPhone: string | null
  language: 'Tr' | 'En'
  status: 'Received' | 'Approved' | 'Rejected' | 'Completed' | null
  requestedAtUtc: string | null
}

const TOKEN_KEY = 'planmi.dataRequest.token'
const URL = '/api/v1/public/data-requests'

/**
 * Kişisel veri silme talebi (e-postalardaki /veri-silme#t={token}; 4.3). Sayfa açılınca yalnızca durum okunur; talep hastanın açık
 * onayı ve "Talebi gönder" ile oluşur (bağlantıya tıklamak tek başına talep açmaz). Belirteç adres çubuğundan silinir, bu sekmede tutulur.
 * Karar klinikte; sonuç e-postayla bildirilir.
 */
export default function DataRequestPage() {
  const { t, i18n } = useTranslation()
  const navigate = useNavigate()
  const qc = useQueryClient()
  const [params] = useSearchParams()
  useUrlLanguage()
  const [linkToken] = useState(() => new URLSearchParams(window.location.hash.slice(1)).get('t'))
  const [token] = useState(() => linkToken ?? sessionStorage.getItem(TOKEN_KEY) ?? '')
  useEffect(() => {
    if (!linkToken) return
    sessionStorage.setItem(TOKEN_KEY, linkToken)
    navigate({ pathname: '/veri-silme', search: params.toString(), hash: '' }, { replace: true })
  }, [linkToken, navigate, params])

  const head = useQuery({
    queryKey: ['data-request', token],
    queryFn: () => bookingApi<DataRequestHead>(URL, { token }),
    enabled: !!token,
    retry: (n, e) => !(e instanceof ApiError && e.status >= 400 && e.status < 500) && n < 2,
  })
  const langApplied = useRef(false)
  useEffect(() => {
    if (langApplied.current || !head.data || params.get('lang')) return
    langApplied.current = true
    const l = head.data.language === 'En' ? 'en' : 'tr'
    if (!i18n.language.startsWith(l)) void i18n.changeLanguage(l)
  }, [head.data, params, i18n])

  const [confirmed, setConfirmed] = useState(false)
  const [confirmError, setConfirmError] = useState(false)
  const create = useMutation({
    mutationFn: () => bookingApi<DataRequestHead>(URL, { method: 'POST', token }),
    onSuccess: (d) => qc.setQueryData(['data-request', token], d),
  })
  const onSubmit = (e: FormEvent) => {
    e.preventDefault()
    if (!confirmed) { setConfirmError(true); document.getElementById('dr-confirm')?.focus(); return }
    create.mutate()
  }

  const err = (create.error ?? head.error) as unknown
  const invalid = !token || (err instanceof ApiError && err.status === 404)
  const d = head.data
  const lang = i18n.language.startsWith('en') ? 'en' : 'tr'

  return (
    <main className="pp-notfound sv-page" data-testid="dr-page" aria-live="polite">
      <title>{`${t('dataRequest.title')} · PlanMi`}</title>
      <meta name="robots" content="noindex" />
      <meta name="referrer" content="no-referrer" />
      <span className="pm-logo">PlanMi</span>
      {invalid ? (
        <div data-testid="dr-invalid">
          <h1>{t('dataRequest.invalidTitle')}</h1>
          <p className="muted">{t('dataRequest.invalidText')}</p>
        </div>
      ) : head.isError || create.isError ? (
        <div>
          <h1>{t('booking.loadError')}</h1>
          <p className="muted">{t('booking.loadErrorText')}</p>
        </div>
      ) : !d ? <p className="pp-loading" aria-busy="true">{t('common.loading')}</p>
        : d.status === 'Received' ? (
          <div className="card sv-card" data-testid="dr-received">
            <h1>{t('dataRequest.receivedTitle')}</h1>
            <p>{t('dataRequest.receivedText', { clinic: d.clinicName, date: d.requestedAtUtc ? formatInstant(d.requestedAtUtc, lang) : '' })}</p>
            <p className="muted">{t('dataRequest.receivedNext')}</p>
            <Contact phone={d.clinicPhone} />
          </div>
        ) : (
          <form className="card sv-card" onSubmit={onSubmit} noValidate data-testid="dr-form">
            <p className="muted">{d.clinicName}</p>
            <h1>{t('dataRequest.heading')}</h1>
            {d.status === 'Rejected' && <p className="alert alert-warning" data-testid="dr-previous-rejected">{t('dataRequest.previousRejected')}</p>}
            <p>{t('dataRequest.intro', { clinic: d.clinicName })}</p>
            <ul className="dr-list">
              <li>{t('dataRequest.what1')}</li>
              <li>{t('dataRequest.what2')}</li>
              <li>{t('dataRequest.what3')}</li>
              <li>{t('dataRequest.what4')}</li>
            </ul>
            <p className="muted">{t('dataRequest.decision')}</p>
            <label className="bk-check">
              <input id="dr-confirm" type="checkbox" checked={confirmed} aria-invalid={confirmError || undefined}
                aria-describedby={confirmError ? 'dr-confirm-error' : undefined}
                onChange={(e) => { setConfirmed(e.target.checked); setConfirmError(false) }} />
              <span>{t('dataRequest.confirm')}</span>
            </label>
            {confirmError && <p id="dr-confirm-error" className="bk-field-error" role="alert">{t('dataRequest.confirmRequired')}</p>}
            <button type="submit" className="btn btn-cta" disabled={create.isPending} data-testid="dr-submit">{t('dataRequest.submit')}</button>
            <Contact phone={d.clinicPhone} />
          </form>
        )}
    </main>
  )
}

function Contact({ phone }: { phone: string | null }) {
  const { t } = useTranslation()
  if (!phone) return null
  return <p className="muted">{t('dataRequest.questions')} <a href={telHref(phone)}>{phone}</a></p>
}
