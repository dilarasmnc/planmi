import { useMutation } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { telHref } from '../public/links'
import { useUrlLanguage } from '../public/useUrlLanguage'
import { bookingApi } from './api'
import '../public/public-page.css'
import './booking.css'

interface UnsubscribeResult { clinicName: string; clinicPhone: string | null }

/**
 * Kontrol hatırlatmasındaki "bu hatırlatmaları almak istemiyorum" bağlantısı (/hatirlatma-iptal#t={token}). Tek tık: sayfa açılınca
 * istek bir kez gönderilir; belirteç adres çubuğundan hemen silinir. Tekrar açmak güvenlidir (sunucu aynı sonucu döner).
 * Randevu e-postaları (onay, değişiklik, randevu hatırlatması) bundan etkilenmez.
 */
export default function UnsubscribePage() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const [params] = useSearchParams()
  useUrlLanguage()
  const [token] = useState(() => new URLSearchParams(window.location.hash.slice(1)).get('t') ?? '')
  const unsubscribe = useMutation({
    mutationFn: () => bookingApi<UnsubscribeResult>('/api/v1/public/reminders/unsubscribe', { method: 'POST', token }),
  })
  const sent = useRef(false)
  useEffect(() => {
    if (sent.current || !token) return
    sent.current = true
    navigate({ pathname: '/hatirlatma-iptal', search: params.toString(), hash: '' }, { replace: true })
    unsubscribe.mutate()
  }, [token, navigate, params, unsubscribe])

  const invalid = !token || (unsubscribe.error instanceof ApiError && unsubscribe.error.status === 404)
  return (
    <main className="pp-notfound" data-testid="unsub-page" aria-live="polite">
      <title>{`${t('unsubscribe.title')} · PlanMi`}</title>
      <meta name="robots" content="noindex" />
      <meta name="referrer" content="no-referrer" />
      <span className="pm-logo">PlanMi</span>
      {invalid ? (
        <div data-testid="unsub-invalid">
          <h1>{t('unsubscribe.invalidTitle')}</h1>
          <p className="muted">{t('unsubscribe.invalidText')}</p>
        </div>
      ) : unsubscribe.isError ? (
        <div>
          <h1>{t('booking.loadError')}</h1>
          <p className="muted">{t('booking.loadErrorText')}</p>
          <button type="button" className="btn btn-primary" onClick={() => unsubscribe.mutate()}>{t('unsubscribe.retry')}</button>
        </div>
      ) : unsubscribe.data ? (
        <div data-testid="unsub-done">
          <h1>{t('unsubscribe.doneTitle')}</h1>
          <p>{t('unsubscribe.doneText', { clinic: unsubscribe.data.clinicName })}</p>
          <p className="muted">{t('unsubscribe.stillSent')}</p>
          {unsubscribe.data.clinicPhone && (
            <p className="muted">{t('unsubscribe.changeMind')} <a href={telHref(unsubscribe.data.clinicPhone)}>{unsubscribe.data.clinicPhone}</a></p>
          )}
        </div>
      ) : <p className="pp-loading" aria-busy="true">{t('common.loading')}</p>}
    </main>
  )
}
