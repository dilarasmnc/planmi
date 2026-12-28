import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { useLocalized } from '../calendar/data'
import { bookingTarget, telHref } from '../public/links'
import { useUrlLanguage } from '../public/useUrlLanguage'
import { bookingApi, bookingBase } from './api'
import { DeadlineNotice } from './DeadlineNotice'
import { SlotPicker } from './SlotPicker'
import { formatSlot, formatZoned } from './time'
import type { BookingOptions, BookingSlot, PatientAppointment } from './types'
import '../public/public-page.css'
import { SkipLink } from '../../components/SkipLink'
import './booking.css'

const TOKEN_KEY = 'planmi.manage.token'
const ANY = 'any'

/**
 * Hastanın randevu yönetimi (e-postadaki bağlantı /randevu#t={token}). Token adres çubuğundan hemen kaldırılır ve yalnızca bu
 * sekmede saklanır (paylaşılan ekran görüntüsü / tarayıcı geçmişi / Referer ile sızmaması için); API'ye başlıkla gider.
 * Görüntüleme her zaman; değişiklik ve iptal kliniğin süresi dolana kadar. Dil: adres `?lang` → yoksa randevu dili.
 */
export default function ManageAppointmentPage() {
  const { token: urlToken } = useParams()
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const { t, i18n } = useTranslation()
  const { lang, setLang } = useUrlLanguage()
  // E-postadaki bağlantı /randevu#t={token} (parça sunucuya gitmez); eski biçim /randevu/{token} de çalışır.
  const [linkToken] = useState(() => new URLSearchParams(window.location.hash.slice(1)).get('t') ?? urlToken ?? null)
  const [token] = useState(() => linkToken ?? sessionStorage.getItem(TOKEN_KEY) ?? '')

  useEffect(() => {
    if (!linkToken) return
    sessionStorage.setItem(TOKEN_KEY, linkToken)
    navigate({ pathname: '/randevu', search: params.toString(), hash: '' }, { replace: true })
  }, [linkToken, navigate, params])

  const q = useQuery({
    queryKey: ['manage', token],
    queryFn: () => bookingApi<PatientAppointment>('/api/v1/public/appointments/manage', { token }),
    enabled: !!token,
    retry: (n, e) => !(e instanceof ApiError && e.status >= 400 && e.status < 500) && n < 2,
  })

  // Adreste dil yoksa randevunun dilinde aç (e-postadaki bağlantı).
  const langApplied = useRef(false)
  useEffect(() => {
    if (langApplied.current || !q.data || params.get('lang')) return
    langApplied.current = true
    const l = q.data.language === 'En' ? 'en' : 'tr'
    if (!i18n.language.startsWith(l)) void i18n.changeLanguage(l)
  }, [q.data, params, i18n])

  if (!token || q.error) return <LinkInvalid notFound={!token || (q.error instanceof ApiError && q.error.status === 404)} />
  if (q.isPending) return <div className="pp-loading" aria-busy="true">{t('common.loading')}</div>
  return <Manage a={q.data} token={token} lang={lang} onLang={setLang} />
}

function LinkInvalid({ notFound }: { notFound: boolean }) {
  const { t } = useTranslation()
  return (
    <main className="pp-notfound" data-testid="mg-invalid">
      <title>{`${t('manage.title')} · PlanMi`}</title>
      <meta name="robots" content="noindex" />
      <meta name="referrer" content="no-referrer" />
      <span className="pm-logo">PlanMi</span>
      <h1>{t(notFound ? 'manage.invalidTitle' : 'booking.loadError')}</h1>
      <p className="muted">{t(notFound ? 'manage.invalidText' : 'booking.loadErrorText')}</p>
    </main>
  )
}

type Mode = 'view' | 'reschedule' | 'cancel'

function Manage({ a, token, lang, onLang }: { a: PatientAppointment; token: string; lang: 'tr' | 'en'; onLang: (l: 'tr' | 'en') => void }) {
  const { t } = useTranslation()
  const loc = useLocalized()
  const qc = useQueryClient()
  const [mode, setMode] = useState<Mode>('view')
  const [done, setDone] = useState<'rescheduled' | 'cancelled' | null>(null)
  const update = (x: PatientAppointment, what: 'rescheduled' | 'cancelled') => {
    qc.setQueryData(['manage', token], x)
    setMode('view'); setDone(what)
    requestAnimationFrame(() => window.scrollTo({ top: 0 }))
  }
  const active = a.status === 'Pending' || a.status === 'Confirmed'
  const backHref = `/klinik/${a.clinicSlug}${lang === 'en' ? '?lang=en' : ''}`

  return (
    <div className="pp bk" lang={lang}>
      <title>{`${t('manage.title')} · ${a.clinicName}`}</title>
      <meta name="robots" content="noindex" />
      <meta name="referrer" content="no-referrer" />
      <SkipLink />
      <header className="pp-header">
        <div className="pp-wrap pp-header-row">
          <Link className="pp-brand" to={backHref}><span>{a.clinicName}</span></Link>
          <span className="spacer" />
          <div className="pp-lang" role="group" aria-label={t('common.language')}>
            {(['tr', 'en'] as const).map((l) => (
              <button key={l} type="button" aria-pressed={lang === l} onClick={() => onLang(l)} lang={l}>{l.toUpperCase()}</button>
            ))}
          </div>
        </div>
      </header>
      <main className="bk-main" id="main-content" tabIndex={-1}>
        <div className="pp-wrap bk-wrap">
          <h1 className="bk-title">{t('manage.title')}</h1>
          {done && <p className="alert alert-success" role="status" data-testid="mg-done">{t(done === 'rescheduled' ? 'manage.rescheduled' : 'manage.cancelled')}</p>}
          <section className="bk-card" data-testid="mg-card">
            <div className="mg-head">
              <h2 style={{ margin: 0 }}>{loc(a.treatment)}</h2>
              <span className={`mg-status mg-${a.status.toLowerCase()}`} data-testid="mg-status">{t(`manage.status.${a.status}`)}</span>
            </div>
            <dl className="bk-facts">
              <dt>{t('booking.when')}</dt><dd data-testid="mg-when">{formatSlot(a.startUtc, a.timeZoneId, lang)}</dd>
              <dt>{t('booking.dentist')}</dt><dd>{a.dentistName}</dd>
              <dt>{t('booking.clinic')}</dt><dd>{a.clinicName}</dd>
              {a.clinicAddress && <><dt>{t('booking.address')}</dt><dd>{a.clinicAddress}</dd></>}
              {a.clinicPhone && <><dt>{t('booking.phone')}</dt><dd><a href={telHref(a.clinicPhone)}>{a.clinicPhone}</a></dd></>}
            </dl>
            {a.status === 'Pending' && <p className="hint">{t('manage.pendingHint')}</p>}
            {active && a.canChange && mode === 'view' && (
              <>
                <p className="hint" data-testid="mg-deadline">{t('manage.deadline', { date: formatZoned(a.changeDeadlineUtc, a.timeZoneId, lang) })}</p>
                <div className="bk-done-actions">
                  <button type="button" className="btn btn-cta" onClick={() => setMode('reschedule')} data-testid="mg-reschedule">{t('manage.reschedule')}</button>
                  <button type="button" className="btn btn-outline mg-danger" onClick={() => setMode('cancel')} data-testid="mg-cancel">{t('manage.cancel')}</button>
                </div>
              </>
            )}
            {active && !a.canChange && (
              <p className="alert alert-warning" data-testid="mg-locked">
                {t('manage.locked')} {a.clinicPhone && <a href={telHref(a.clinicPhone)}>{a.clinicPhone}</a>}
              </p>
            )}
            {a.status === 'Cancelled' && (
              <div className="bk-done-actions">
                <Link className="btn btn-cta" to={bookingTarget({ slug: a.clinicSlug }, undefined, lang).href} data-testid="mg-book-again">{t('manage.bookAgain')}</Link>
              </div>
            )}
          </section>
          {mode === 'reschedule' && <Reschedule a={a} token={token} lang={lang} onDone={(x) => update(x, 'rescheduled')} onClose={() => setMode('view')} />}
          {mode === 'cancel' && <Cancel a={a} token={token} onDone={(x) => update(x, 'cancelled')} onClose={() => setMode('view')} />}
        </div>
      </main>
      <footer className="pp-footer bk-footer">
        <div className="pp-wrap">
          {a.clinicPhone && <p className="pp-emergency">{t('public.emergency')} <a href={telHref(a.clinicPhone)}>{a.clinicPhone}</a></p>}
          <p>© {a.clinicName} · {t('public.poweredBy')} <span className="pm-logo pp-footer-logo">PlanMi</span></p>
        </div>
      </footer>
    </div>
  )
}

function manageError(e: unknown, t: (k: string) => string): string {
  if (!(e instanceof ApiError)) return t('booking.err.generic')
  switch (e.errorCode) {
    case 'booking.slotUnavailable': return t('manage.err.slotTaken')
    case 'booking.tooSoon': case 'booking.tooFar': return t('booking.slotOutOfWindow')
    case 'booking.changeDeadlinePassed': return t('manage.err.deadline')
    case 'booking.notChangeable': return t('manage.err.notChangeable')
    case 'booking.linkInvalid': return t('manage.invalidText')
    case 'common.tooManyRequests': return t('booking.err.rateLimited')
    case 'common.network': return t('booking.err.network')
    default: return t('booking.err.generic')
  }
}

function Reschedule({ a, token, lang, onDone, onClose }: {
  a: PatientAppointment; token: string; lang: 'tr' | 'en'; onDone: (x: PatientAppointment) => void; onClose: () => void
}) {
  const { t } = useTranslation()
  const qc = useQueryClient()
  const [dentist, setDentist] = useState<string>(a.dentistId)
  const [slot, setSlot] = useState<BookingSlot | null>(null)
  const [refreshKey, setRefreshKey] = useState(0)
  // Hekim seçenekleri ve randevu penceresi kliniğin online seçeneklerinden gelir.
  const o = useQuery({ queryKey: ['booking-options', a.clinicSlug], queryFn: () => bookingApi<BookingOptions>(`${bookingBase(a.clinicSlug)}/options`) })
  const treatment = o.data?.treatments.find((x) => x.id === a.treatmentTypeId)
  const dentists = o.data?.dentists.filter((d) => treatment?.dentistIds.includes(d.id)) ?? []
  const name = (id: string) => { const d = o.data?.dentists.find((x) => x.id === id); return d ? [d.title, d.fullName].filter(Boolean).join(' ') : '' }

  const save = useMutation({
    mutationFn: (s: BookingSlot) => bookingApi<PatientAppointment>('/api/v1/public/appointments/manage/reschedule', {
      method: 'POST', token, json: { start: s.startUtc, dentistId: s.dentistId },
    }),
    onSuccess: (x) => { void qc.invalidateQueries({ queryKey: ['manage-slots'] }); onDone(x) },
    onError: (e) => {
      if (e instanceof ApiError && ['booking.slotUnavailable', 'booking.tooSoon', 'booking.tooFar'].includes(e.errorCode)) {
        setSlot(null); setRefreshKey((k) => k + 1)
      }
    },
  })

  return (
    <section className="bk-card" data-testid="mg-reschedule-card" aria-labelledby="mg-rs-h">
      <h2 id="mg-rs-h">{t('manage.rescheduleTitle')}</h2>
      {o.isPending && <p className="muted">{t('common.loading')}</p>}
      {o.error && <p className="alert alert-error">{t('booking.loadErrorText')}</p>}
      {o.data && !treatment && <p className="alert alert-warning">{t('manage.err.treatmentUnavailable')} {a.clinicPhone && <a href={telHref(a.clinicPhone)}>{a.clinicPhone}</a>}</p>}
      {o.data && treatment && (
        <>
          <div className="field">
            <label htmlFor="mg-dentist">{t('booking.dentist')}</label>
            <select id="mg-dentist" value={dentist} onChange={(e) => { setDentist(e.target.value); setSlot(null) }}>
              {dentists.map((d) => <option key={d.id} value={d.id}>{name(d.id)}{d.id === a.dentistId ? ` (${t('manage.current')})` : ''}</option>)}
              <option value={ANY}>{t('booking.anyDentist')}</option>
            </select>
          </div>
          <p className="hint bk-tz">{t('booking.timezoneNote')}</p>
          <SlotPicker queryKey={['manage-slots', token, dentist]} timeZone={a.timeZoneId} earliestUtc={o.data.earliestStartUtc}
            latestUtc={o.data.latestStartUtc} selected={slot} onSelect={setSlot} refreshKey={refreshKey}
            dentistName={dentist === ANY ? (id) => o.data.dentists.find((x) => x.id === id)?.fullName : undefined}
            fetchSlots={(from, days) => bookingApi<BookingSlot[]>(`/api/v1/public/appointments/manage/slots?from=${from}&days=${days}`
              + (dentist === ANY ? '' : `&dentistId=${dentist}`), { token })} />
          {save.error && <p className="alert alert-error" role="alert" data-testid="mg-error">{manageError(save.error, t)}</p>}
          <div className="bk-sticky-actions">
            {slot && <p className="mg-new" data-testid="mg-new-time">{t('manage.newTime')}: <strong>{formatSlot(slot.startUtc, a.timeZoneId, lang)}</strong>{dentist === ANY && ` · ${name(slot.dentistId)}`}</p>}
            {slot && <DeadlineNotice startUtc={slot.startUtc} hours={deadlineHours(a)} phone={a.clinicPhone} />}
            <div className="bk-done-actions">
              <button type="button" className="btn btn-cta" disabled={!slot || save.isPending} onClick={() => slot && save.mutate(slot)} data-testid="mg-reschedule-confirm">
                {t('manage.confirmReschedule')}
              </button>
              <button type="button" className="btn btn-outline" onClick={onClose}>{t('common.cancel')}</button>
            </div>
          </div>
        </>
      )}
    </section>
  )
}

function Cancel({ a, token, onDone, onClose }: { a: PatientAppointment; token: string; onDone: (x: PatientAppointment) => void; onClose: () => void }) {
  const { t } = useTranslation()
  const [reason, setReason] = useState('')
  const save = useMutation({
    mutationFn: () => bookingApi<PatientAppointment>('/api/v1/public/appointments/manage/cancel', {
      method: 'POST', token, json: { reason: reason.trim() || null },
    }),
    onSuccess: onDone,
  })
  return (
    <section className="bk-card" data-testid="mg-cancel-card" aria-labelledby="mg-c-h">
      <h2 id="mg-c-h">{t('manage.cancelTitle')}</h2>
      <p>{t('manage.cancelText')}</p>
      <div className="field">
        <label htmlFor="mg-reason">{t('manage.reason')} <span className="bk-opt">{t('booking.optional')}</span></label>
        <textarea id="mg-reason" rows={2} maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} placeholder={t('manage.reasonPlaceholder')} />
        <span className="hint">{t('manage.reasonHint')}</span>
      </div>
      {save.error && <p className="alert alert-error" role="alert" data-testid="mg-error">{manageError(save.error, t)}</p>}
      <div className="bk-done-actions">
        <button type="button" className="btn mg-danger-solid" disabled={save.isPending} onClick={() => save.mutate()} data-testid="mg-cancel-confirm">{t('manage.confirmCancel')}</button>
        <button type="button" className="btn btn-outline" onClick={onClose}>{t('manage.keep')}</button>
      </div>
      <p className="hint" style={{ marginBottom: 0 }}>{a.clinicPhone && <>{t('manage.callInstead')} <a href={telHref(a.clinicPhone)}>{a.clinicPhone}</a></>}</p>
    </section>
  )
}

/** Klinik değişiklik süresi (saat): yanıtta ayrı alan yok, başlangıç − son değişiklik zamanından türetilir. */
function deadlineHours(a: PatientAppointment): number {
  return Math.round((Date.parse(a.startUtc) - Date.parse(a.changeDeadlineUtc)) / 3_600_000)
}
