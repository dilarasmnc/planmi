import { useQuery } from '@tanstack/react-query'
import { useEffect } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useLocation, useParams, useSearchParams } from 'react-router-dom'
import { ApiError, api } from '../../api/client'
import { useAuth } from '../../auth/AuthContext'
import { LegalText } from '../../components/LegalText'
import { formatInstantDay } from '../calendar/time'
import type { ConsentOverview, PublicConsentTexts } from '../consent/types'
import { useUrlLanguage } from './useUrlLanguage'
import { SkipLink } from '../../components/SkipLink'
import './public-page.css'

/**
 * Kliniğin yürürlükteki KVKK metinleri (/klinik/:slug/kvkk): aydınlatma metni ve açık rıza metni (#acik-riza).
 * Yalnızca yayındaki sayfası olan klinik için; `?preview=1` ile giriş yapmış personel taslak sayfada da görür.
 * Boş EN metni TR'ye düşer ve bu belirtilir.
 */
export default function PublicConsentPage() {
  const { slug = '' } = useParams()
  const [params] = useSearchParams()
  const { t, i18n } = useTranslation()
  const { user, viewSession, loading } = useAuth()
  const { lang, setLang } = useUrlLanguage()
  const wantsPreview = params.get('preview') === '1'
  const preview = wantsPreview && (!!user || !!viewSession)

  const q = useQuery({
    queryKey: ['public-consent', slug, preview],
    queryFn: async (): Promise<PublicConsentTexts> => {
      if (!preview) return api<PublicConsentTexts>(`/api/v1/public/clinics/${encodeURIComponent(slug)}/consent-texts`)
      const o = await api<ConsentOverview>('/api/v1/clinic/consent-texts')
      return { slug, name: '', texts: o.current.map((c) => ({ id: c.id, kind: c.kind, version: c.version, publishedAtUtc: c.publishedAtUtc, body: c.rendered })) }
    },
    enabled: !wantsPreview || !loading,
    retry: (n, e) => !(e instanceof ApiError && e.status >= 400 && e.status < 500) && n < 2,
  })
  const { hash } = useLocation()
  // Router hash'e kaydırmaz; metinler yüklenince #acik-riza / #aydinlatma bölümüne git.
  useEffect(() => {
    if (q.data && hash) document.getElementById(decodeURIComponent(hash.slice(1)))?.scrollIntoView()
  }, [q.data, hash])
  const back = `/klinik/${slug}${preview ? '?preview=1' : lang === 'en' ? '?lang=en' : ''}`

  if (q.isPending) return <div className="pp-loading" aria-busy="true">{t('common.loading')}</div>
  if (q.error || !q.data) {
    return (
      <main className="pp-notfound">
        <title>{`${t('public.notFoundTitle')} · PlanMi`}</title>
        <meta name="robots" content="noindex" />
        <span className="pm-logo">PlanMi</span>
        <h1>{t('public.notFoundTitle')}</h1>
        <p className="muted">{t('public.notFoundText')}</p>
        <Link className="btn btn-outline" to="/">{t('public.home')}</Link>
      </main>
    )
  }
  const name = q.data.name
  const notice = q.data.texts.find((x) => x.kind === 'InformationNotice')
  const consent = q.data.texts.find((x) => x.kind === 'ExplicitConsent')

  return (
    <div className="pp pp-legal" lang={lang}>
      <title>{`${t('public.kvkkTitle')}${name ? ` · ${name}` : ''}`}</title>
      <meta name="robots" content="noindex, follow" />
      {preview && <div className="pp-preview" role="status">{t('public.kvkkPreview')}</div>}
      <SkipLink />
      <header className="pp-header">
        <div className="pp-wrap pp-header-row">
          <Link className="pp-brand" to={back} data-testid="kvkk-back">← <span>{name || t('public.backToClinic')}</span></Link>
          <span className="spacer" />
          <div className="pp-lang" role="group" aria-label={t('common.language')}>
            {(['tr', 'en'] as const).map((l) => (
              <button key={l} type="button" aria-pressed={lang === l} onClick={() => setLang(l)} lang={l}>{l.toUpperCase()}</button>
            ))}
          </div>
        </div>
      </header>
      <main className="pp-wrap pp-legal-main" id="main-content" tabIndex={-1}>
        {[notice, consent].filter((x) => !!x).map((x) => {
          const id = x.kind === 'InformationNotice' ? 'aydinlatma' : 'acik-riza'
          const enMissing = lang === 'en' && !x.body.en
          return (
            <section key={x.id} id={id} aria-labelledby={`${id}-h`} className="pp-legal-doc" data-testid={`kvkk-${id}`}>
              <h1 id={`${id}-h`}>{t(`consent.kind.${x.kind}`)}</h1>
              <p className="hint" data-testid={`kvkk-${id}-version`}>
                {t('public.kvkkVersion', { version: x.version, date: formatInstantDay(x.publishedAtUtc, i18n.language) })}
              </p>
              {enMissing && <p className="alert alert-warning">{t('public.kvkkTurkishOnly')}</p>}
              <div lang={enMissing ? 'tr' : lang}>
                <LegalText text={(lang === 'en' ? x.body.en : null) ?? x.body.tr ?? ''} headingLevel={2} />
              </div>
            </section>
          )
        })}
      </main>
      <footer className="pp-footer">
        <div className="pp-wrap">
          <p><Link to={back}>{t('public.backToClinic')}</Link> · {t('public.poweredBy')} <span className="pm-logo pp-footer-logo">PlanMi</span></p>
        </div>
      </footer>
    </div>
  )
}
