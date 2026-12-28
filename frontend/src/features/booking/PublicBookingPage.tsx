import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useMemo, useRef, useState, type FormEvent, type ReactNode } from 'react'
import type { TFunction } from 'i18next'
import { useTranslation } from 'react-i18next'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { useLocalized } from '../calendar/data'
import { telHref } from '../public/links'
import { useUrlLanguage } from '../public/useUrlLanguage'
import { bookingApi, bookingBase } from './api'
import { ComplaintAssist, EmergencyAlert, SuggestionNote, type AssistState } from './ComplaintAssist'
import { ConsentText } from './ConsentText'
import { DeadlineNotice } from './DeadlineNotice'
import { SlotPicker } from './SlotPicker'
import { formatSlot } from './time'
import type { BookingOptions, BookingSlot, ComplaintCheck, CreateResult } from './types'
import '../public/public-page.css'
import { SkipLink } from '../../components/SkipLink'
import './booking.css'

type Step = 1 | 2 | 3 | 4
const ANY = 'any'

/**
 * Hasta online randevu akışı (/klinik/:slug/randevu, mobil öncelikli): 1 tedavi → 2 hekim veya "fark etmez" →
 * 3 tarih/saat → 4 bilgiler + KVKK + e-posta kodu → sonuç. `?tedavi={id}` ile tedavi önceden seçili gelir (hekim adımından
 * başlar). Saatler klinik saat diliminde. Adım 1'de isteğe bağlı şikâyet (açık rızayla): sunucuda acil belirti kontrolü
 * (her zaman) + ayrı onayla AI tedavi önerisi (3.6). Açık rıza ve şikâyet adım 4'teki KVKK bloğuyla aynı durumu paylaşır.
 */
export default function PublicBookingPage() {
  const { slug = '' } = useParams()
  const [params] = useSearchParams()
  const { t } = useTranslation()
  const { lang, setLang } = useUrlLanguage()
  const options = useQuery({
    queryKey: ['booking-options', slug],
    queryFn: () => bookingApi<BookingOptions>(`${bookingBase(slug)}/options`),
    retry: (n, e) => !(e instanceof ApiError && e.status >= 400 && e.status < 500) && n < 2,
  })

  if (options.isPending) return <div className="pp-loading" aria-busy="true">{t('common.loading')}</div>
  if (options.error || !options.data) return <Unavailable notFound={options.error instanceof ApiError && options.error.status === 404} />
  return <Flow key={slug} o={options.data} lang={lang} onLang={setLang} preselect={params.get('tedavi')} />
}

function Unavailable({ notFound }: { notFound: boolean }) {
  const { t } = useTranslation()
  return (
    <main className="pp-notfound">
      <title>{`${t('booking.title')} · PlanMi`}</title>
      <meta name="robots" content="noindex" />
      <span className="pm-logo">PlanMi</span>
      <h1>{t(notFound ? 'public.notFoundTitle' : 'booking.loadError')}</h1>
      <p className="muted">{t(notFound ? 'booking.notFoundText' : 'booking.loadErrorText')}</p>
      <Link className="btn btn-outline" to="/">{t('public.home')}</Link>
    </main>
  )
}

interface PatientForm { fullName: string; phone: string; email: string; website: string }

function Flow({ o, lang, onLang, preselect }: { o: BookingOptions; lang: 'tr' | 'en'; onLang: (l: 'tr' | 'en') => void; preselect: string | null }) {
  const { t } = useTranslation()
  const loc = useLocalized()
  const qc = useQueryClient()
  const preselected = o.treatments.find((x) => x.id === preselect) ?? null
  const [step, setStep] = useState<Step>(preselected ? 2 : 1)
  const [treatmentId, setTreatmentId] = useState<string | null>(preselected?.id ?? null)
  const [dentist, setDentist] = useState<string>(ANY)
  const [slot, setSlot] = useState<BookingSlot | null>(null)
  const [slotNotice, setSlotNotice] = useState<'taken' | 'window' | null>(null)
  const [refreshKey, setRefreshKey] = useState(0)
  const [result, setResult] = useState<CreateResult | null>(null)
  const [reached4, setReached4] = useState(false)
  // Adım 1 ve 4 ortak: açık rıza + şikâyet. AI aktarımı yalnızca gerçekten öneri istendiyse (onayla) kaydedilir.
  const [assist, setAssist] = useState<AssistState>({ explicit: false, complaint: '', aiConsent: false })
  const [aiUsed, setAiUsed] = useState(false)
  const [check, setCheck] = useState<{ text: string; ai: boolean; r: ComplaintCheck } | null>(null)
  const [assistError, setAssistError] = useState<string | null>(null)
  const [assistConsentChanged, setAssistConsentChanged] = useState(false)

  const treatment = o.treatments.find((x) => x.id === treatmentId) ?? null
  const dentists = useMemo(() => o.dentists.filter((d) => treatment?.dentistIds.includes(d.id)), [o.dentists, treatment])
  const dentistName = (id: string) => { const d = o.dentists.find((x) => x.id === id); return d ? [d.title, d.fullName].filter(Boolean).join(' ') : '' }
  const backHref = `/klinik/${o.slug}${lang === 'en' ? '?lang=en' : ''}`
  const unknownPreselect = !!preselect && !preselected

  // Adım değişince odak yeni adımın başlığına taşınır (klavye/ekran okuyucu kullanıcısı sayfanın başına düşmez).
  const go = (s: Step) => {
    setStep(s)
    requestAnimationFrame(() => {
      window.scrollTo({ top: 0 })
      document.getElementById(`bk-step-${s}-h`)?.focus({ preventScroll: true })
    })
  }

  // Seçilen saat bu arada dolduysa / pencere dışına çıktıysa: saat adımına dön, slotları yenile. Bilgiler ve kod korunur.
  const onSlotLost = (kind: 'taken' | 'window') => {
    setSlotNotice(kind)
    setRefreshKey((k) => k + 1)
    go(3)
  }
  // Yeni KVKK sürümü: seçenekleri (metin kimlikleri) yenile; onay kutuları adım 4'te sıfırlanır.
  const onConsentChanged = () => void qc.invalidateQueries({ queryKey: ['booking-options', o.slug] })

  const complaintText = assist.explicit ? assist.complaint.trim() : ''
  const checked = !!check && check.text === complaintText && check.ai === assist.aiConsent
  const checkComplaint = useMutation({
    mutationFn: () => bookingApi<ComplaintCheck>(`${bookingBase(o.slug)}/complaint-check`, {
      method: 'POST',
      json: {
        complaintText, explicitConsent: assist.explicit, aiTransfer: assist.aiConsent,
        explicitConsentTextId: o.consentTexts.explicitConsentTextId, website: null,
      },
    }),
    onMutate: () => setAssistError(null),
    onSuccess: (r) => {
      setCheck({ text: complaintText, ai: assist.aiConsent, r })
      if (assist.aiConsent && r.aiStatus !== 'NotRequested') setAiUsed(true)
    },
    onError: (e) => {
      if (e instanceof ApiError && e.errorCode === 'consent.textChanged') {
        setAssist((a) => ({ ...a, explicit: false, aiConsent: false })); setAssistConsentChanged(true); onConsentChanged()
      } else setAssistError(t(e instanceof ApiError && e.errorCode === 'common.tooManyRequests' ? 'booking.err.rateLimited'
        : e instanceof ApiError && e.errorCode === 'common.network' ? 'booking.err.network' : 'booking.err.generic'))
    },
  })
  const runCheck = () => {
    if (!complaintText) { setAssistError(t('booking.v.complaint')); return }
    checkComplaint.mutate()
  }
  const chooseTreatment = async (id: string) => {
    // Şikâyet yazılıp henüz kontrol edilmediyse önce acil kontrolü (AI onayı olmasa da). Acilse uyarı görünür ve adımda kalınır;
    // hasta uyarıyı gördükten sonra aynı tedaviyi yeniden seçerek devam edebilir.
    if (complaintText && !checked) {
      try {
        const r = await checkComplaint.mutateAsync()
        if (r.emergency) return
      } catch { /* kontrol yapılamadıysa akış durmaz; acil telefon notu her zaman görünür */ }
    }
    setTreatmentId(id); setDentist(ANY); setSlot(null); go(2)
  }
  const suggested = check?.r.suggestedTreatmentTypeId ? o.treatments.find((x) => x.id === check.r.suggestedTreatmentTypeId) ?? null : null

  return (
    <div className="pp bk" lang={lang}>
      <title>{`${t('booking.title')} · ${o.name}`}</title>
      <meta name="robots" content="noindex" />
      <SkipLink />
      <header className="pp-header">
        <div className="pp-wrap pp-header-row">
          <Link className="pp-brand" to={backHref} data-testid="bk-back-page"><span>{o.name}</span></Link>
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
          {result ? <Done o={o} r={result} lang={lang} /> : (
            <>
              <h1 className="bk-title">{t('booking.title')}</h1>
              <Progress step={step} onStep={(s) => s < step && go(s)} />
              {step === 1 && (
                <StepCard title={t('booking.step1')} testId="bk-step-1">
                  {unknownPreselect && <p className="alert alert-warning" data-testid="bk-unknown-treatment">{t('booking.treatmentNotOnline')} {o.phone && <a href={telHref(o.phone)}>{o.phone}</a>}</p>}
                  {o.treatments.length > 0 && (
                    <ComplaintAssist slug={o.slug} s={assist} checking={checkComplaint.isPending} error={assistError}
                      consentChanged={assistConsentChanged}
                      onChange={(a) => { setAssist(a); setAssistConsentChanged(false) }} onCheck={runCheck} />
                  )}
                  {checked && check.r.emergency && <EmergencyAlert phone={o.phone} />}
                  {checked && complaintText && <SuggestionNote check={check.r} suggestedName={suggested ? loc(suggested.name) : null}
                    onUse={() => suggested && chooseTreatment(suggested.id)} />}
                  {o.treatments.length === 0 ? (
                    <p className="bk-empty">{t('booking.noTreatments')} {o.phone && <a href={telHref(o.phone)}>{o.phone}</a>}</p>
                  ) : (
                    <>
                    <h3 className="bk-sub" id="bk-choose-h">{t('booking.chooseTreatment')}</h3>
                    <div className="bk-options" role="radiogroup" aria-labelledby="bk-choose-h">
                      {o.treatments.map((x) => (
                        <OptionCard key={x.id} on={treatmentId === x.id} testId="bk-treatment" suggested={checked && suggested?.id === x.id}
                          onClick={() => void chooseTreatment(x.id)}>
                          <strong>{loc(x.name)}</strong>
                          {loc(x.description) && <span className="bk-desc">{loc(x.description)}</span>}
                          <span className="bk-meta">{t('booking.duration', { min: x.durationMinutes })}{x.isMultiSession && ` · ${t('public.multiSession')}`}</span>
                        </OptionCard>
                      ))}
                    </div>
                    </>
                  )}
                  <Emergency phone={o.phone} />
                </StepCard>
              )}
              {step === 2 && treatment && (
                <StepCard title={t('booking.step2')} testId="bk-step-2">
                  <Chosen label={t('booking.treatment')} value={loc(treatment.name)} onChange={() => go(1)} testId="bk-chosen-treatment" />
                  <div className="bk-options" role="radiogroup" aria-label={t('booking.step2')}>
                    <OptionCard on={dentist === ANY} testId="bk-dentist-any" onClick={() => { setDentist(ANY); setSlot(null); go(3) }}>
                      <strong>{t('booking.anyDentist')}</strong>
                      <span className="bk-desc">{t('booking.anyDentistHint')}</span>
                    </OptionCard>
                    {dentists.map((d) => (
                      <OptionCard key={d.id} on={dentist === d.id} testId="bk-dentist" onClick={() => { setDentist(d.id); setSlot(null); go(3) }}>
                        <span className="bk-person">
                          {d.photoUrl ? <img src={d.photoUrl} alt="" className="bk-avatar" /> : <span className="bk-avatar bk-initials" aria-hidden>{initials(d.fullName)}</span>}
                          <span><strong>{dentistName(d.id)}</strong>{loc(d.specialty) && <span className="bk-desc">{loc(d.specialty)}</span>}</span>
                        </span>
                      </OptionCard>
                    ))}
                  </div>
                </StepCard>
              )}
              {step === 3 && treatment && (
                <StepCard title={t('booking.step3')} testId="bk-step-3">
                  <Chosen label={t('booking.treatment')} value={loc(treatment.name)} onChange={() => go(1)} />
                  <Chosen label={t('booking.dentist')} value={dentist === ANY ? t('booking.anyDentist') : dentistName(dentist)} onChange={() => go(2)} />
                  {slotNotice && (
                    <p className="alert alert-warning" role="alert" data-testid="bk-slot-taken">{t(slotNotice === 'taken' ? 'booking.slotTaken' : 'booking.slotOutOfWindow')}</p>
                  )}
                  <p className="hint bk-tz">{t('booking.timezoneNote')}</p>
                  <SlotPicker queryKey={['booking', o.slug, treatment.id, dentist]} timeZone={o.timeZoneId}
                    earliestUtc={o.earliestStartUtc} latestUtc={o.latestStartUtc} selected={slot} refreshKey={refreshKey}
                    fetchSlots={(from, days) => bookingApi<BookingSlot[]>(`${bookingBase(o.slug)}/slots?treatmentTypeId=${treatment.id}`
                      + `${dentist === ANY ? '' : `&dentistId=${dentist}`}&from=${from}&days=${days}`)}
                    dentistName={dentist === ANY ? (id) => o.dentists.find((x) => x.id === id)?.fullName : undefined}
                    onSelect={(s) => { setSlot(s); setSlotNotice(null); setReached4(true); go(4) }} />
                </StepCard>
              )}
              {/* Adım 4 bir kez açıldıktan sonra geri gidilse de bağlı kalır: bilgiler, onaylar ve gönderilen kod korunur. */}
              {reached4 && treatment && slot && (
                <StepCard title={t('booking.step4')} testId="bk-step-4" hidden={step !== 4}>
                  <div className="bk-summary" data-testid="bk-summary">
                    <Chosen label={t('booking.treatment')} value={loc(treatment.name)} onChange={() => go(1)} />
                    <Chosen label={t('booking.dentist')} value={dentistName(slot.dentistId)} onChange={() => go(2)} />
                    <Chosen label={t('booking.when')} value={formatSlot(slot.startUtc, o.timeZoneId, lang)} onChange={() => go(3)} testId="bk-chosen-time" />
                  </div>
                  <DeadlineNotice startUtc={slot.startUtc} hours={o.changeDeadlineHours} phone={o.phone} />
                  <Details o={o} slot={slot} treatmentId={treatment.id} lang={lang} assist={assist} aiUsed={aiUsed}
                    onAssist={(a) => setAssist(a)} onDone={setResult} onSlotLost={onSlotLost} onConsentChanged={onConsentChanged} />
                </StepCard>
              )}
            </>
          )}
        </div>
      </main>
      <footer className="pp-footer bk-footer">
        <div className="pp-wrap">
          {o.phone && <p className="pp-emergency">{t('public.emergency')} <a href={telHref(o.phone)}>{o.phone}</a></p>}
          <p>© {o.name} · {t('public.poweredBy')} <span className="pm-logo pp-footer-logo">PlanMi</span></p>
        </div>
      </footer>
    </div>
  )
}

function Progress({ step, onStep }: { step: Step; onStep: (s: Step) => void }) {
  const { t } = useTranslation()
  const names = [t('booking.step1Short'), t('booking.step2Short'), t('booking.step3Short'), t('booking.step4Short')]
  return (
    <ol className="bk-progress" aria-label={t('booking.progress', { step, total: 4 })} data-testid="bk-progress">
      {names.map((n, i) => {
        const s = (i + 1) as Step
        const state = s < step ? 'done' : s === step ? 'current' : 'todo'
        return (
          <li key={s} className={`bk-progress-${state}`} aria-current={state === 'current' ? 'step' : undefined}>
            {state === 'done'
              ? <button type="button" onClick={() => onStep(s)}><span className="bk-dot">✓</span><span className="bk-pname">{n}</span></button>
              : <span><span className="bk-dot">{s}</span><span className="bk-pname">{n}</span></span>}
          </li>
        )
      })}
    </ol>
  )
}

function StepCard({ title, testId, hidden, children }: { title: string; testId: string; hidden?: boolean; children: ReactNode }) {
  return <section className="bk-card" data-testid={testId} aria-labelledby={`${testId}-h`} hidden={hidden}><h2 id={`${testId}-h`} tabIndex={-1}>{title}</h2>{children}</section>
}

function OptionCard({ on, onClick, testId, suggested, children }: { on: boolean; onClick: () => void; testId: string; suggested?: boolean; children: ReactNode }) {
  const { t } = useTranslation()
  return (
    <button type="button" role="radio" aria-checked={on} className={`bk-option${suggested ? ' bk-option-suggested' : ''}`} onClick={onClick}
      data-testid={testId} data-suggested={suggested || undefined}>
      {suggested && <span className="bk-badge">{t('booking.suggestedBadge')}</span>}
      {children}<span className="bk-chevron" aria-hidden>›</span>
    </button>
  )
}

function Chosen({ label, value, onChange, testId }: { label: string; value: string; onChange: () => void; testId?: string }) {
  const { t } = useTranslation()
  return (
    <div className="bk-chosen" data-testid={testId}>
      <span className="bk-chosen-label">{label}</span>
      <span className="bk-chosen-value">{value}</span>
      <button type="button" className="btn-link" onClick={onChange} aria-label={`${t('booking.change')}: ${label}`}>{t('booking.change')}</button>
    </div>
  )
}

function Emergency({ phone }: { phone: string | null }) {
  const { t } = useTranslation()
  if (!phone) return null
  return <p className="bk-emergency" data-testid="bk-emergency">{t('booking.emergency')} <a href={telHref(phone)}>{phone}</a></p>
}

// ------------------------------------------------------------------ adım 4: bilgiler, KVKK, e-posta kodu

const EMAIL_RE = /^[^\s@]+@[^\s@]+\.[^\s@]+$/
const phoneOk = (p: string) => p.replace(/\D/g, '').length >= 10

function Details({ o, slot, treatmentId, lang, assist, aiUsed, onAssist, onDone, onSlotLost, onConsentChanged }: {
  o: BookingOptions; slot: BookingSlot; treatmentId: string; lang: 'tr' | 'en'
  assist: AssistState; aiUsed: boolean; onAssist: (a: AssistState) => void
  onDone: (r: CreateResult) => void; onSlotLost: (k: 'taken' | 'window') => void; onConsentChanged: () => void
}) {
  const { t } = useTranslation()
  const [f, setF] = useState<PatientForm>(() => loadDraft())
  const [notice, setNotice] = useState(false)
  const [checkup, setCheckup] = useState(false)
  const { explicit, complaint } = assist
  const setExplicit = (v: boolean) => onAssist({ ...assist, explicit: v, aiConsent: v && assist.aiConsent })
  const setComplaint = (v: string) => onAssist({ ...assist, complaint: v })
  const [touched, setTouched] = useState(false)
  const [sentTo, setSentTo] = useState<string | null>(null)
  const [code, setCode] = useState('')
  const [cooldown, setCooldown] = useState(0)
  const [codeError, setCodeError] = useState<ApiError | null>(null)
  const [consentChanged, setConsentChanged] = useState(false)
  const codeInput = useRef<HTMLInputElement>(null)
  // "Kod gönder" düğmesi kod adımı açılınca kaybolur: odak sayfa başına düşmesin diye kod alanına taşınır (render sonrası, yarışsız).
  useEffect(() => { if (sentTo) codeInput.current?.focus() }, [sentTo])

  // Hasta bilgileri yalnızca bu sekmede (sessionStorage) korunur: saat dolup geri dönülünce yeniden yazmak gerekmez.
  useEffect(() => { sessionStorage.setItem(DRAFT_KEY, JSON.stringify({ ...f, website: '' })) }, [f])
  useEffect(() => {
    if (cooldown <= 0) return
    const id = setTimeout(() => setCooldown((c) => c - 1), 1000)
    return () => clearTimeout(id)
  }, [cooldown])

  const set = (k: keyof PatientForm, v: string) => {
    setF((s) => ({ ...s, [k]: v }))
    if (k === 'email' && sentTo && v.trim().toLowerCase() !== sentTo) { setSentTo(null); setCode(''); setCodeError(null) }
  }
  const errors = {
    fullName: f.fullName.trim().length < 2 ? 'booking.v.name' : null,
    phone: !phoneOk(f.phone) ? 'booking.v.phone' : null,
    email: !EMAIL_RE.test(f.email.trim()) ? 'booking.v.email' : null,
    notice: !notice ? 'booking.v.notice' : null,
  }
  const valid = !Object.values(errors).some(Boolean)

  const send = useMutation({
    mutationFn: () => bookingApi<{ resendAfterSeconds: number; expiresInSeconds: number }>(`${bookingBase(o.slug)}/verification-codes`, {
      method: 'POST', json: { email: f.email.trim(), language: lang === 'en' ? 'En' : 'Tr', website: f.website || null },
    }),
    onSuccess: (r) => {
      setSentTo(f.email.trim().toLowerCase()); setCode(''); setCodeError(null); setCooldown(r?.resendAfterSeconds ?? 60)
    },
    onError: (e) => {
      if (e instanceof ApiError && e.errorCode === 'otp.resendTooSoon') {
        setSentTo(f.email.trim().toLowerCase()); setCooldown(Number(e.data.retryAfterSeconds) || 60)
      }
    },
  })

  const create = useMutation({
    mutationFn: () => bookingApi<CreateResult>(`${bookingBase(o.slug)}/appointments`, {
      method: 'POST',
      json: {
        treatmentTypeId: treatmentId, dentistId: slot.dentistId, start: slot.startUtc, code: code.trim(),
        complaintText: explicit && complaint.trim() ? complaint.trim() : null, website: f.website || null,
        patient: { fullName: f.fullName.trim(), phone: f.phone.trim(), email: f.email.trim(), language: lang === 'en' ? 'En' : 'Tr' },
        consents: {
          informationNoticeTextId: o.consentTexts.informationNoticeTextId, informationNoticeAcknowledged: notice,
          explicitConsentTextId: o.consentTexts.explicitConsentTextId, explicitConsent: explicit, aiTransfer: aiUsed && explicit,
          checkupReminder: o.checkupReminderOffered && checkup,
        },
      },
    }),
    onSuccess: (r) => { sessionStorage.removeItem(DRAFT_KEY); onDone(r) },
    onError: (e) => {
      if (!(e instanceof ApiError)) return
      if (e.errorCode === 'booking.slotUnavailable') onSlotLost('taken')
      else if (e.errorCode === 'booking.tooSoon' || e.errorCode === 'booking.tooFar') onSlotLost('window')
      else if (e.errorCode === 'consent.textChanged') {
        // Hasta yeni metni görmeden kayıt yok: onaylar sıfırlanır, metin yeniden okunur.
        setNotice(false); setExplicit(false); setConsentChanged(true); onConsentChanged()
      } else if (e.errorCode.startsWith('otp.')) {
        setCodeError(e)
        if (e.errorCode !== 'otp.invalid') setCode('')
      }
    },
  })

  const submitInfo = (e: FormEvent) => {
    e.preventDefault()
    setTouched(true)
    if (!valid) return
    send.mutate()
  }
  const submitCode = (e: FormEvent) => {
    e.preventDefault()
    if (code.trim().length !== 6) { setCodeError(new ApiError(400, 'booking.v.code')); return }
    create.mutate()
  }
  const fieldErr = (k: keyof typeof errors) => touched && errors[k]
    ? <span className="bk-field-error" id={`bk-${k}-err`}>{t(errors[k]!)}</span> : null

  return (
    <div className="bk-details">
      <form onSubmit={submitInfo} noValidate>
        <h3 className="bk-sub">{t('booking.yourDetails')}</h3>
        <div className="field">
          <label htmlFor="bk-name">{t('booking.fullName')}</label>
          <input id="bk-name" autoComplete="name" value={f.fullName} maxLength={200} onChange={(e) => set('fullName', e.target.value)}
            aria-invalid={!!(touched && errors.fullName)} aria-describedby="bk-fullName-err" />
          {fieldErr('fullName')}
        </div>
        <div className="field">
          <label htmlFor="bk-phone">{t('booking.phone')}</label>
          <input id="bk-phone" type="tel" inputMode="tel" autoComplete="tel" value={f.phone} maxLength={32} placeholder="05xx xxx xx xx"
            onChange={(e) => set('phone', e.target.value)} aria-invalid={!!(touched && errors.phone)} aria-describedby="bk-phone-err" />
          {fieldErr('phone')}
        </div>
        <div className="field">
          <label htmlFor="bk-email">{t('booking.email')}</label>
          <input id="bk-email" type="email" inputMode="email" autoComplete="email" value={f.email} maxLength={320}
            onChange={(e) => set('email', e.target.value)} aria-invalid={!!(touched && errors.email)} aria-describedby="bk-email-err bk-email-hint" />
          <span className="hint" id="bk-email-hint">{t('booking.emailHint')}</span>
          {fieldErr('email')}
        </div>
        {/* Gizli alan: insanlar görmez/doldurmaz; dolu gelirse sunucu e-posta göndermez (bot koruması). */}
        <div className="bk-hp" aria-hidden="true">
          <label htmlFor="bk-website">Website</label>
          <input id="bk-website" tabIndex={-1} autoComplete="off" value={f.website} onChange={(e) => set('website', e.target.value)} />
        </div>

        <ConsentBlock slug={o.slug} lang={lang} notice={notice} explicit={explicit} complaint={complaint} changed={consentChanged}
          noticeError={touched && !!errors.notice} aiSent={aiUsed && explicit}
          onNotice={(v) => { setNotice(v); setConsentChanged(false) }} onExplicit={setExplicit} onComplaint={setComplaint}
          checkupOffered={o.checkupReminderOffered} checkup={checkup} onCheckup={setCheckup} />

        {send.error && !(send.error instanceof ApiError && send.error.errorCode === 'otp.resendTooSoon') && (
          <p className="alert alert-error" role="alert" data-testid="bk-send-error">{sendErrorText(send.error, t)}</p>
        )}
        {!sentTo && (
          <button type="submit" className="btn btn-cta bk-primary" disabled={send.isPending} data-testid="bk-send-code">
            {send.isPending ? t('booking.sending') : t('booking.sendCode')}
          </button>
        )}
      </form>

      {sentTo && (
        <form className="bk-code" onSubmit={submitCode} noValidate data-testid="bk-code-step">
          <h3 className="bk-sub">{t('booking.codeTitle')}</h3>
          <p>{t('booking.codeSent', { email: f.email.trim() })}</p>
          <div className="field">
            <label htmlFor="bk-code">{t('booking.code')}</label>
            <input id="bk-code" ref={codeInput} className="bk-code-input" inputMode="numeric" autoComplete="one-time-code" pattern="[0-9]*"
              maxLength={6} value={code} onChange={(e) => { setCode(e.target.value.replace(/\D/g, '').slice(0, 6)); setCodeError(null) }}
              aria-invalid={!!codeError} aria-describedby="bk-code-err" />
          </div>
          {codeError && <p className="alert alert-error" role="alert" id="bk-code-err" data-testid="bk-code-error">{codeErrorText(codeError, t)}</p>}
          {create.error && !(create.error instanceof ApiError && (create.error.errorCode.startsWith('otp.') || create.error.errorCode === 'consent.textChanged'))
            && <CreateError e={create.error} phone={o.phone} />}
          <button type="submit" className="btn btn-cta bk-primary" disabled={create.isPending || !notice} data-testid="bk-confirm">
            {create.isPending ? t('booking.confirming') : t('booking.confirm')}
          </button>
          <div className="bk-code-actions">
            <button type="button" className="btn-link" disabled={cooldown > 0 || send.isPending} onClick={() => send.mutate()} data-testid="bk-resend">
              {cooldown > 0 ? t('booking.resendIn', { s: cooldown }) : t('booking.resend')}
            </button>
            <button type="button" className="btn-link" onClick={() => { setSentTo(null); setCode(''); setCodeError(null); requestAnimationFrame(() => document.getElementById('bk-email')?.focus()) }}>
              {t('booking.changeEmail')}
            </button>
          </div>
          <p className="hint">{t('booking.codeHelp')}</p>
        </form>
      )}
    </div>
  )
}

const DRAFT_KEY = 'planmi.booking.patient'
function loadDraft(): PatientForm {
  try {
    const d = JSON.parse(sessionStorage.getItem(DRAFT_KEY) ?? 'null') as Partial<PatientForm> | null
    return { fullName: d?.fullName ?? '', phone: d?.phone ?? '', email: d?.email ?? '', website: '' }
  } catch { return { fullName: '', phone: '', email: '', website: '' } }
}

type T = TFunction

function sendErrorText(e: unknown, t: T): string {
  if (!(e instanceof ApiError)) return t('booking.err.generic')
  switch (e.errorCode) {
    case 'otp.tooManyCodes': return t('booking.err.tooManyCodes', { min: Math.max(1, Math.ceil(Number(e.data.retryAfterSeconds ?? 3600) / 60)) })
    case 'email.sendFailed': return t('booking.err.sendFailed')
    case 'validation.email': return t('booking.v.email')
    case 'common.tooManyRequests': return t('booking.err.rateLimited')
    case 'common.network': return t('booking.err.network')
    default: return t('booking.err.generic')
  }
}

function codeErrorText(e: ApiError, t: T): string {
  switch (e.errorCode) {
    case 'otp.invalid': {
      const left = Number(e.data.attemptsLeft)
      return Number.isFinite(left) ? t('booking.err.codeInvalidLeft', { count: left }) : t('booking.err.codeInvalid')
    }
    case 'otp.expired': return t('booking.err.codeExpired')
    case 'otp.tooManyAttempts': return t('booking.err.codeLocked')
    case 'booking.v.code': return t('booking.v.code')
    default: return t('booking.err.codeInvalid')
  }
}

function CreateError({ e, phone }: { e: unknown; phone: string | null }) {
  const { t } = useTranslation()
  if (!(e instanceof ApiError)) return <p className="alert alert-error" role="alert">{t('booking.err.generic')}</p>
  if (e.errorCode === 'booking.limitReached') {
    return (
      <div className="alert alert-warning" role="alert" data-testid="bk-limit">
        <p style={{ margin: 0 }}><strong>{t('booking.err.limitTitle')}</strong></p>
        <p style={{ margin: '.35rem 0 0' }}>{t('booking.err.limitText')} {phone && <a href={telHref(phone)}>{phone}</a>}</p>
      </div>
    )
  }
  const key = e.errorCode === 'booking.rejected' ? 'booking.err.rejected'
    : e.errorCode === 'common.tooManyRequests' ? 'booking.err.rateLimited'
      : e.errorCode === 'common.network' ? 'booking.err.network'
        : e.errorCode === 'consent.noticeRequired' ? 'booking.v.notice' : 'booking.err.generic'
  return <p className="alert alert-error" role="alert" data-testid="bk-create-error">{t(key)}</p>
}

/** Aydınlatma (zorunlu, "okudum, bilgilendirildim") + açık rıza (isteğe bağlı; yoksa şikâyet alanı kapalı). */
function ConsentBlock({ slug, lang, notice, explicit, complaint, changed, noticeError, aiSent, onNotice, onExplicit, onComplaint,
  checkupOffered, checkup, onCheckup }: {
  slug: string; lang: 'tr' | 'en'; notice: boolean; explicit: boolean; complaint: string; changed: boolean; noticeError: boolean; aiSent: boolean
  onNotice: (v: boolean) => void; onExplicit: (v: boolean) => void; onComplaint: (v: string) => void
  checkupOffered: boolean; checkup: boolean; onCheckup: (v: boolean) => void
}) {
  const { t } = useTranslation()
  const kvkkHref = `/klinik/${slug}/kvkk${lang === 'en' ? '?lang=en' : ''}`
  return (
    <fieldset className="bk-consent" data-testid="bk-consent">
      <legend>{t('booking.kvkkTitle')}</legend>
      {changed && <p className="alert alert-warning" role="alert" data-testid="bk-consent-changed">{t('booking.err.consentChanged')}</p>}
      <label className="bk-check">
        <input type="checkbox" checked={notice} onChange={(e) => onNotice(e.target.checked)} data-testid="bk-notice"
          aria-invalid={noticeError} aria-describedby="bk-notice-err" />
        <span>{t('booking.noticeAck')} <span className="bk-req">{t('booking.required')}</span></span>
      </label>
      <ConsentText slug={slug} kind="InformationNotice" label={t('booking.readNotice')} testId="bk-read-notice" changed={changed} />
      {noticeError && <span className="bk-field-error" id="bk-notice-err">{t('booking.v.notice')}</span>}
      <label className="bk-check">
        <input type="checkbox" checked={explicit} onChange={(e) => onExplicit(e.target.checked)} data-testid="bk-explicit" />
        <span>{t('booking.explicitConsent')} <span className="bk-opt">{t('booking.optional')}</span></span>
      </label>
      <ConsentText slug={slug} kind="ExplicitConsent" label={t('booking.readConsent')} testId="bk-read-consent" changed={changed} />
      {explicit ? (
        <div className="field bk-complaint">
          <label htmlFor="bk-complaint">{t('booking.complaint')} <span className="bk-opt">{t('booking.optional')}</span></label>
          <textarea id="bk-complaint" rows={3} maxLength={2000} value={complaint} onChange={(e) => onComplaint(e.target.value)}
            placeholder={t('booking.complaintPlaceholder')} data-testid="bk-complaint" />
          <span className="hint">{t('booking.complaintHint')}</span>
          {aiSent && <span className="hint" data-testid="bk-ai-sent">{t('booking.aiSentNote')}</span>}
        </div>
      ) : <p className="hint bk-locked" data-testid="bk-complaint-locked">{t('booking.complaintLocked')}</p>}
      {/* Kontrol hatırlatması: ticari ileti sayılabilir → önceden onay; isteğe bağlı, varsayılan işaretsiz (4.1). */}
      {checkupOffered && (
        <label className="bk-check">
          <input type="checkbox" checked={checkup} onChange={(e) => onCheckup(e.target.checked)} data-testid="bk-checkup" />
          <span>{t('booking.checkupReminder')} <span className="bk-opt">{t('booking.optional')}</span><br />
            <span className="hint">{t('booking.checkupReminderHint')}</span></span>
        </label>
      )}
      <p className="hint">{t('booking.kvkkMore')} <Link to={kvkkHref} target="_blank" rel="noopener">{t('booking.kvkkPage')}</Link></p>
    </fieldset>
  )
}

// ------------------------------------------------------------------ sonuç

function Done({ o, r, lang }: { o: BookingOptions; r: CreateResult; lang: 'tr' | 'en' }) {
  const { t } = useTranslation()
  const loc = useLocalized()
  const a = r.appointment
  const pending = a.status === 'Pending'
  const heading = useRef<HTMLHeadingElement>(null)
  useEffect(() => { window.scrollTo({ top: 0 }); heading.current?.focus({ preventScroll: true }) }, [])
  return (
    <section className="bk-card bk-done" data-testid="bk-done" aria-labelledby="bk-done-h">
      <div className={`bk-done-icon ${pending ? 'pending' : ''}`} aria-hidden>{pending ? '⏳' : '✓'}</div>
      <h1 id="bk-done-h" ref={heading} tabIndex={-1}>{t(pending ? 'booking.donePendingTitle' : 'booking.doneTitle')}</h1>
      <p className="bk-done-lead">{t(pending ? 'booking.donePendingText' : 'booking.doneText')}</p>
      {r.emergencySigns && <EmergencyAlert phone={o.phone} testId="bk-done-emergency" booked />}
      <dl className="bk-facts">
        <dt>{t('booking.clinic')}</dt><dd>{a.clinicName}</dd>
        <dt>{t('booking.treatment')}</dt><dd>{loc(a.treatment)}</dd>
        <dt>{t('booking.dentist')}</dt><dd>{a.dentistName}</dd>
        <dt>{t('booking.when')}</dt><dd data-testid="bk-done-when">{formatSlot(a.startUtc, a.timeZoneId, lang)}</dd>
        {a.clinicAddress && <><dt>{t('booking.address')}</dt><dd>{a.clinicAddress}</dd></>}
      </dl>
      <p className="hint">{t('booking.doneEmail')}</p>
      <div className="bk-done-actions">
        <Link className="btn btn-cta" to={`/randevu${lang === 'en' ? '?lang=en' : ''}#t=${encodeURIComponent(r.manageToken)}`} data-testid="bk-manage">{t('booking.manage')}</Link>
        <Link className="btn btn-outline" to={`/klinik/${o.slug}${lang === 'en' ? '?lang=en' : ''}`}>{t('booking.backToPage')}</Link>
      </div>
    </section>
  )
}

function initials(name: string) {
  return name.split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]?.toLocaleUpperCase('tr-TR')).join('')
}
