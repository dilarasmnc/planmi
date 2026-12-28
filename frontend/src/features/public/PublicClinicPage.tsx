import { useQuery } from '@tanstack/react-query'
import { Suspense, lazy, useEffect, useRef, useState, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { ApiError, api } from '../../api/client'
import { useAuth } from '../../auth/AuthContext'
import { useLocalized } from '../calendar/data'
import { bookingTarget, detectPlatform, directionsUrl, telHref } from './links'
import { mapTiles } from './mapConfig'
import { useUrlLanguage } from './useUrlLanguage'
import { SECTION_ANCHORS, type PublicClinicPage as PageData } from './types'
import { SkipLink } from '../../components/SkipLink'
import './public-page.css'

// Leaflet yalnızca ziyaretçi haritayı açmak isterse indirilir.
const ClinicMap = lazy(() => import('./ClinicMap'))

/**
 * Herkese açık klinik sayfası (/klinik/:slug). Yalnızca yayındaki sayfa görünür; `?preview=1` ile giriş yapmış
 * klinik yöneticisi taslağı önizler (arama motorlarına kapalı). `?lang=en` İngilizce açar; boş EN alanı TR'ye düşer.
 */
export default function PublicClinicPage() {
  const { slug = '' } = useParams()
  const [params] = useSearchParams()
  const { t } = useTranslation()
  const { user, viewSession, loading } = useAuth()
  const { lang, setLang } = useUrlLanguage()
  const wantsPreview = params.get('preview') === '1'
  const preview = wantsPreview && (!!user || !!viewSession)

  const page = useQuery({
    queryKey: ['public-clinic', slug, preview],
    queryFn: () => api<PageData>(preview ? '/api/v1/clinic/page/preview' : `/api/v1/public/clinics/${encodeURIComponent(slug)}`),
    enabled: !wantsPreview || !loading,
    retry: (n, e) => !(e instanceof ApiError && e.status >= 400 && e.status < 500) && n < 2,
  })

  if (page.isPending) return <div className="pp-loading" aria-busy="true">{t('common.loading')}</div>
  // Önizleme isteğinde kendi kliniği olmayan oturum (ör. başka klinik) veya taslak sayfa → bulunamadı.
  if (page.error || !page.data || (preview && page.data.slug !== slug.toLowerCase()))
    return <NotFound previewDenied={wantsPreview && !preview} />
  return <ClinicView page={page.data} lang={lang} onLang={setLang} />
}

function NotFound({ previewDenied }: { previewDenied: boolean }) {
  const { t } = useTranslation()
  return (
    <main className="pp-notfound">
      <title>{`${t('public.notFoundTitle')} · PlanMi`}</title>
      <meta name="robots" content="noindex" />
      <span className="pm-logo">PlanMi</span>
      <h1>{t('public.notFoundTitle')}</h1>
      <p className="muted">{t('public.notFoundText')}</p>
      {previewDenied && <p className="muted" data-testid="preview-login">{t('public.previewLogin')}</p>}
      <Link className="btn btn-outline" to={previewDenied ? '/login' : '/'}>{t(previewDenied ? 'home.staffLogin' : 'public.home')}</Link>
    </main>
  )
}

function ClinicView({ page, lang, onLang }: { page: PageData; lang: 'tr' | 'en'; onLang: (l: 'tr' | 'en') => void }) {
  const { t } = useTranslation()
  const loc = useLocalized()
  const has = (k: PageData['sections'][number]) => page.sections.includes(k)
  // Bölüm boşsa menüde ve sayfada gösterilmez.
  const filled = page.sections.filter((k) =>
    k === 'About' ? !!loc(page.about)
      : k === 'Treatments' ? page.treatments.length > 0
        : k === 'Dentists' ? page.dentists.length > 0
          : k === 'Gallery' ? page.gallery.length > 0
            : k === 'Faq' ? page.faqs.length > 0
              : true)
  const place = [page.district, page.city].filter(Boolean).join(', ')
  const kvkkQuery = page.isPreview ? '?preview=1' : lang === 'en' ? '?lang=en' : ''

  return (
    <div className="pp" lang={lang}>
      <Seo page={page} lang={lang} />
      {page.isPreview && (
        <div className="pp-preview" role="status" data-testid="preview-banner">
          <strong>{t('public.preview')}</strong> {t(page.isPublished ? 'public.previewLive' : 'public.previewDraft')}
        </div>
      )}
      <SkipLink targetId="top" />
      <header className="pp-header">
        <div className="pp-wrap pp-header-row">
          <a className="pp-brand" href="#top">
            {page.logoUrl && <img src={page.logoUrl} alt="" className="pp-logo" />}
            <span>{page.name}</span>
          </a>
          <span className="spacer" />
          <div className="pp-lang" role="group" aria-label={t('common.language')}>
            {(['tr', 'en'] as const).map((l) => (
              <button key={l} type="button" aria-pressed={lang === l} onClick={() => onLang(l)} lang={l}>
                {l.toUpperCase()}
              </button>
            ))}
          </div>
          {page.phone && (
            <a className="btn btn-outline pp-call" href={telHref(page.phone)} data-testid="call-cta"
              aria-label={t('public.callAria', { phone: page.phone })}>
              <PhoneIcon /> <span>{t('public.call')}</span>
            </a>
          )}
          <BookButton page={page} className="pp-book-top" testId="book-cta" />
        </div>
        {filled.length > 1 && (
          <nav className="pp-wrap pp-nav" aria-label={t('public.sectionsNav')}>
            {filled.map((k) => <a key={k} href={`#${SECTION_ANCHORS[k]}`}>{t(`page.section.${k}`)}</a>)}
          </nav>
        )}
      </header>

      <main id="top" tabIndex={-1}>
        <section className={`pp-hero${page.coverUrl ? ' has-cover' : ''}`}
          style={page.coverUrl ? { backgroundImage: `url("${encodeURI(page.coverUrl)}")` } : undefined}>
          <div className="pp-wrap pp-hero-inner">
            <h1>{page.name}</h1>
            {loc(page.tagline) && <p className="pp-tagline">{loc(page.tagline)}</p>}
            {place && <p className="pp-place"><PinIcon /> {place}</p>}
          </div>
        </section>

        {filled.map((k) => {
          const id = SECTION_ANCHORS[k]
          const title = t(`page.section.${k}`)
          switch (k) {
            case 'About': return <Section key={k} id={id} title={title}><Paragraphs text={loc(page.about)} /></Section>
            case 'Treatments': return <Section key={k} id={id} title={title}><Treatments page={page} /></Section>
            case 'Dentists': return <Section key={k} id={id} title={title}><Dentists page={page} /></Section>
            case 'Gallery': return <Section key={k} id={id} title={title}><Gallery page={page} /></Section>
            case 'Faq': return (
              <Section key={k} id={id} title={title}>
                <div className="pp-faq">
                  {page.faqs.map((f, i) => (
                    <details key={i}>
                      <summary>{loc(f.question)}</summary>
                      <Paragraphs text={loc(f.answer)} />
                    </details>
                  ))}
                </div>
              </Section>
            )
            case 'OpeningHours': return <Section key={k} id={id} title={title}><OpeningHours page={page} /></Section>
            case 'Contact': return <Section key={k} id={id} title={title}><Contact page={page} showHours={!has('OpeningHours')} /></Section>
          }
        })}
      </main>

      <footer className="pp-footer">
        <div className="pp-wrap">
          {page.phone && <p className="pp-emergency">{t('public.emergency')} <a href={telHref(page.phone)}>{page.phone}</a></p>}
          {/* Kliniğin yürürlükteki (sürümlü) KVKK metinleri; randevu formuna ek olarak her zaman erişilebilir. */}
          <nav className="pp-legal-links" aria-label={t('public.legalNav')}>
            <Link to={`/klinik/${page.slug}/kvkk${kvkkQuery}`} data-testid="footer-kvkk">{t('public.kvkkNotice')}</Link>
            <Link to={`/klinik/${page.slug}/kvkk${kvkkQuery}#acik-riza`} data-testid="footer-consent">{t('public.kvkkConsent')}</Link>
          </nav>
          <p>© {page.name} · {t('public.poweredBy')} <span className="pm-logo pp-footer-logo">PlanMi</span></p>
        </div>
      </footer>
      {/* Mobilde ekranın altında sabit "Randevu Al" (şartname md. 20: sayfanın her yerinde erişilebilir). */}
      <div className="pp-book-bar">
        <BookButton page={page} className="pp-book-bottom" testId="book-cta-mobile" />
      </div>
    </div>
  )
}

/**
 * "Randevu Al" → online randevu akışı (tedavi kartından gelince tedavi önceden seçili). Önizlemede (taslak sayfa) akış
 * ziyaretçiye açık olmadığından düğme görünür ama devre dışı bırakılmaz; akış sayfası bunu açıklar.
 */
function BookButton({ page, treatmentId, className, testId, label }: {
  page: PageData; treatmentId?: string; className: string; testId: string; label?: string
}) {
  const { t, i18n } = useTranslation()
  const target = bookingTarget(page, treatmentId, i18n.language.startsWith('en') ? 'en' : 'tr')
  return (
    <Link className={className} to={target.href} data-testid={testId} data-booking={target.kind}
      {...(treatmentId && { 'data-treatment-id': treatmentId })}>
      {label ?? t('public.book')}
    </Link>
  )
}

function Section({ id, title, children }: { id: string; title: string; children: ReactNode }) {
  return (
    <section id={id} className="pp-section" aria-labelledby={`${id}-h`} data-testid={`section-${id}`}>
      <div className="pp-wrap">
        <h2 id={`${id}-h`}>{title}</h2>
        {children}
      </div>
    </section>
  )
}

function Paragraphs({ text }: { text: string }) {
  return <>{text.split(/\n\s*\n|\n/).filter((p) => p.trim()).map((p, i) => <p key={i}>{p}</p>)}</>
}

function Treatments({ page }: { page: PageData }) {
  const { t } = useTranslation()
  const loc = useLocalized()
  return (
    <ul className="pp-cards pp-treatments">
      {page.treatments.map((tr) => (
        <li key={tr.id} className="pp-card">
          <h3>{loc(tr.name)}</h3>
          {loc(tr.description) && <p>{loc(tr.description)}</p>}
          <p className="pp-meta">
            <span>{t('public.duration', { count: tr.durationMinutes })}</span>
            {tr.isMultiSession && <span className="pp-chip">{t('public.multiSession')}</span>}
          </p>
          {/* Acil veya online kapalı tedavi: online randevu yok, yalnızca klinik telefonu. */}
          {tr.canBookOnline
            ? <BookButton page={page} treatmentId={tr.id} className="pp-book-link" testId="book-treatment" label={t('public.bookTreatment')} />
            : page.phone && <a className="pp-book-link" href={telHref(page.phone)} data-testid="call-treatment"
                aria-label={t('public.callAria', { phone: page.phone })}>{t('public.callClinic')}</a>}
        </li>
      ))}
    </ul>
  )
}

function Dentists({ page }: { page: PageData }) {
  const { t } = useTranslation()
  const loc = useLocalized()
  return (
    <ul className="pp-cards pp-dentists">
      {page.dentists.map((d) => {
        const name = [d.title, d.fullName].filter(Boolean).join(' ')
        return (
          <li key={d.id} className="pp-card pp-dentist">
            {d.photoUrl
              ? <img src={d.photoUrl} alt="" className="pp-avatar" loading="lazy" width={96} height={96} />
              : <span className="pp-avatar pp-initials" aria-hidden="true">{initials(d.fullName)}</span>}
            <div>
              <h3>{name}</h3>
              {loc(d.specialty) && <p className="pp-specialty">{loc(d.specialty)}</p>}
              {(loc(d.education) || d.experienceYears) && (
                <p className="pp-meta">
                  {loc(d.education) && <span>{loc(d.education)}</span>}
                  {!!d.experienceYears && <span>{t('public.experience', { count: d.experienceYears })}</span>}
                </p>
              )}
              {loc(d.bio) && <Paragraphs text={loc(d.bio)} />}
            </div>
          </li>
        )
      })}
    </ul>
  )
}

function Gallery({ page }: { page: PageData }) {
  const { t } = useTranslation()
  const loc = useLocalized()
  const [open, setOpen] = useState<number | null>(null)
  const dialog = useRef<HTMLDialogElement>(null)
  const n = page.gallery.length
  useEffect(() => {
    const d = dialog.current
    if (!d) return
    if (open !== null && !d.open) d.showModal()
    if (open === null && d.open) d.close()
  }, [open])
  const current = open !== null ? page.gallery[open] : null
  return (
    <>
      <ul className="pp-gallery">
        {page.gallery.map((g, i) => (
          <li key={g.url}>
            <button type="button" onClick={() => setOpen(i)} aria-label={t('public.openImage', { caption: loc(g.caption) || i + 1 })}>
              <img src={g.url} alt={loc(g.caption)} loading="lazy" />
            </button>
            {loc(g.caption) && <span className="pp-caption">{loc(g.caption)}</span>}
          </li>
        ))}
      </ul>
      <dialog ref={dialog} className="pp-lightbox" onClose={() => setOpen(null)} aria-label={t('page.section.Gallery')}
        onKeyDown={(e) => {
          if (open === null || n < 2) return
          if (e.key === 'ArrowRight') setOpen((open + 1) % n)
          if (e.key === 'ArrowLeft') setOpen((open - 1 + n) % n)
        }}
        onClick={(e) => { if (e.target === e.currentTarget) setOpen(null) }}>
        {current && (
          <figure>
            <img src={current.url} alt={loc(current.caption)} />
            <figcaption>
              <span>{loc(current.caption)}</span>
              <span className="muted">{(open ?? 0) + 1} / {n}</span>
            </figcaption>
          </figure>
        )}
        <div className="pp-lightbox-bar">
          {n > 1 && <button type="button" className="btn btn-outline btn-sm" onClick={() => setOpen(((open ?? 0) - 1 + n) % n)}>‹ {t('common.previous')}</button>}
          {n > 1 && <button type="button" className="btn btn-outline btn-sm" onClick={() => setOpen(((open ?? 0) + 1) % n)}>{t('common.next')} ›</button>}
          <button type="button" className="btn btn-cta btn-sm" onClick={() => setOpen(null)} autoFocus>{t('common.close')}</button>
        </div>
      </dialog>
    </>
  )
}

/** Klinik saat dilimindeki bugünün İngilizce gün adı (API ile aynı: Monday…). */
function todayIn(timeZone: string) {
  try {
    return new Intl.DateTimeFormat('en-US', { weekday: 'long', timeZone }).format(new Date())
  } catch {
    return new Intl.DateTimeFormat('en-US', { weekday: 'long' }).format(new Date())
  }
}

const hhmm = (v: string | null) => (v ? v.slice(0, 5) : '')

function OpeningHours({ page }: { page: PageData }) {
  const { t } = useTranslation()
  const [today] = useState(() => todayIn(page.timeZoneId))
  return (
    <table className="pp-hours">
      <tbody>
        {page.openingHours.map((h) => (
          <tr key={h.dayOfWeek} className={h.dayOfWeek === today ? 'is-today' : undefined} aria-current={h.dayOfWeek === today ? 'date' : undefined}>
            <th scope="row">
              {t(`schedule.days.${h.dayOfWeek}`)}
              {h.dayOfWeek === today && <span className="pp-chip">{t('common.today')}</span>}
            </th>
            <td>{h.isClosed || !h.open ? <span className="muted">{t('public.closed')}</span> : `${hhmm(h.open)} – ${hhmm(h.close)}`}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

function Contact({ page, showHours }: { page: PageData; showHours: boolean }) {
  const { t } = useTranslation()
  const address = [page.address, [page.district, page.city].filter(Boolean).join(' / ')].filter(Boolean)
  const hasCoords = page.latitude !== null && page.longitude !== null
  const [platform] = useState(() => detectPlatform(navigator.userAgent, navigator.maxTouchPoints))
  const directions = directionsUrl({ lat: page.latitude, lng: page.longitude, address: address.join(', ') || null, name: page.name }, platform)
  const external = directions?.startsWith('https:')
  return (
    <div className={`pp-contact${hasCoords && mapTiles ? ' has-map' : ''}`}>
      <div className="pp-contact-info">
        {address.length > 0 && (
          <div>
            <h3>{t('public.address')}</h3>
            <address>{address.map((l, i) => <span key={i}>{l}<br /></span>)}</address>
          </div>
        )}
        {directions && (
          <a className="btn btn-outline pp-directions" href={directions} data-testid="directions"
            {...(external && { target: '_blank', rel: 'noopener noreferrer' })}>
            <PinIcon /> {t('public.directions')}
            {external && <><span aria-hidden="true"> ↗</span><span className="sr-only"> ({t('public.newTab')})</span></>}
          </a>
        )}
        {page.phone && <div><h3>{t('public.phone')}</h3><a href={telHref(page.phone)}>{page.phone}</a></div>}
        {page.email && <div><h3>{t('public.email')}</h3><a href={`mailto:${page.email}`}>{page.email}</a></div>}
        {page.socialLinks.length > 0 && (
          <div>
            <h3>{t('public.social')}</h3>
            <ul className="pp-social">
              {page.socialLinks.map((s) => (
                <li key={s.platform}><a href={s.url} target="_blank" rel="noopener noreferrer nofollow">{t(`page.platforms.${s.platform}`)}</a></li>
              ))}
            </ul>
          </div>
        )}
        {showHours && <div><h3>{t('page.section.OpeningHours')}</h3><OpeningHours page={page} /></div>}
      </div>
      {hasCoords && mapTiles && <MapOnDemand page={page} />}
    </div>
  )
}

/**
 * Harita varsayılan olarak yüklenmez: karo sunucusu (üçüncü taraf) ziyaretçinin IP adresini görür. Ziyaretçi
 * "Haritayı göster"e basarsa yüklenir; öncesinde ve sonrasında haritanın üçüncü taraf hizmetten geldiği yazılır.
 * Seçim saklanmaz: her ziyarette yeniden sorulur.
 */
function MapOnDemand({ page }: { page: PageData }) {
  const { t } = useTranslation()
  const [shown, setShown] = useState(false)
  const tiles = mapTiles!
  const label = t('public.mapLabel', { name: page.name })
  return (
    <div className="pp-map">
      {shown
        ? <Suspense fallback={<div className="clinic-map pp-map-placeholder" aria-busy="true" />}>
            <ClinicMap lat={page.latitude!} lng={page.longitude!} label={label} tiles={tiles} />
          </Suspense>
        : (
          <div className="clinic-map pp-map-placeholder" data-testid="map-placeholder">
            <MapIcon />
            <button type="button" className="btn btn-outline" onClick={() => setShown(true)} data-testid="show-map">
              {t('public.showMap')}
            </button>
            <p className="pp-map-note">{t('public.mapBefore', { provider: tiles.provider })}</p>
          </div>
        )}
      {shown && <p className="pp-map-note" data-testid="map-notice">{t('public.mapAfter', { provider: tiles.provider })}</p>}
    </div>
  )
}

/** React 19 <title>/<meta>/<link> etiketlerini <head>'e taşır. JSON-LD: puan/yorum içermez (yönetmelik). */
function Seo({ page, lang }: { page: PageData; lang: 'tr' | 'en' }) {
  const loc = useLocalized()
  const origin = window.location.origin
  const base = `${origin}/klinik/${page.slug}`
  const canonical = lang === 'en' ? `${base}?lang=en` : base
  const place = page.district || page.city
  const title = loc(page.seoTitle) || (place ? `${page.name} · ${place}` : page.name)
  const description = (loc(page.seoDescription) || loc(page.tagline) || loc(page.about)).replace(/\s+/g, ' ').slice(0, 160)
  const image = page.coverUrl || page.logoUrl
  const ld = {
    '@context': 'https://schema.org',
    '@type': 'Dentist',
    name: page.name,
    url: base,
    ...(description && { description }),
    ...(page.phone && { telephone: page.phone }),
    ...(page.email && { email: page.email }),
    ...(image && { image }),
    ...(page.logoUrl && { logo: page.logoUrl }),
    ...(page.address && {
      address: {
        '@type': 'PostalAddress', streetAddress: page.address,
        ...(page.district && { addressLocality: page.district }), ...(page.city && { addressRegion: page.city }), addressCountry: 'TR',
      },
    }),
    ...(page.latitude !== null && { geo: { '@type': 'GeoCoordinates', latitude: page.latitude, longitude: page.longitude } }),
    openingHoursSpecification: page.openingHours.filter((h) => !h.isClosed && h.open && h.close).map((h) => ({
      '@type': 'OpeningHoursSpecification', dayOfWeek: h.dayOfWeek, opens: hhmm(h.open), closes: hhmm(h.close),
    })),
    ...(page.socialLinks.length > 0 && { sameAs: page.socialLinks.map((s) => s.url) }),
  }
  return (
    <>
      <title>{title}</title>
      {description && <meta name="description" content={description} />}
      {page.isPreview && <meta name="robots" content="noindex, nofollow" />}
      <link rel="canonical" href={canonical} />
      <link rel="alternate" hrefLang="tr" href={base} />
      <link rel="alternate" hrefLang="en" href={`${base}?lang=en`} />
      <link rel="alternate" hrefLang="x-default" href={base} />
      <meta property="og:type" content="website" />
      <meta property="og:title" content={title} />
      {description && <meta property="og:description" content={description} />}
      <meta property="og:url" content={canonical} />
      <meta property="og:locale" content={lang === 'en' ? 'en_US' : 'tr_TR'} />
      {image && <meta property="og:image" content={image} />}
      <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: JSON.stringify(ld).replace(/</g, '\\u003c') }} />
    </>
  )
}

function initials(name: string) {
  return name.split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]!.toLocaleUpperCase('tr')).join('')
}

const PhoneIcon = () => (
  <svg width="16" height="16" viewBox="0 0 24 24" aria-hidden="true" fill="currentColor">
    <path d="M6.6 10.8a15.1 15.1 0 0 0 6.6 6.6l2.2-2.2a1 1 0 0 1 1-.25 11.4 11.4 0 0 0 3.6.57 1 1 0 0 1 1 1V20a1 1 0 0 1-1 1A17 17 0 0 1 3 4a1 1 0 0 1 1-1h3.5a1 1 0 0 1 1 1c0 1.25.2 2.45.57 3.57a1 1 0 0 1-.25 1z" />
  </svg>
)
const MapIcon = () => (
  <svg width="40" height="40" viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinejoin="round">
    <path d="M9 4 3 6v14l6-2 6 2 6-2V4l-6 2-6-2z" /><path d="M9 4v14M15 6v14" />
  </svg>
)
const PinIcon = () => (
  <svg width="16" height="16" viewBox="0 0 24 24" aria-hidden="true" fill="currentColor">
    <path d="M12 2a7 7 0 0 0-7 7c0 5.25 7 13 7 13s7-7.75 7-13a7 7 0 0 0-7-7zm0 9.5A2.5 2.5 0 1 1 12 6.5a2.5 2.5 0 0 1 0 5z" />
  </svg>
)
