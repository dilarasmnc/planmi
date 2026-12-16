import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { LanguageSwitcher } from '../../components/ui'

/** Geçici tanıtım sayfası. Klinik tanıtım sayfaları (/klinik/:slug) 3. aşamada eklenecek. */
export function HomePage() {
  const { t } = useTranslation()
  return (
    <div style={{ minHeight: '100%', display: 'flex', flexDirection: 'column' }}>
      <header className="row" style={{ padding: '1rem 1.5rem' }}>
        <span className="pm-logo">PlanMi</span>
        <span className="spacer" />
        <LanguageSwitcher />
        <Link className="btn btn-outline btn-sm" to="/login">{t('home.staffLogin')}</Link>
      </header>
      <main style={{ flex: 1, display: 'flex', alignItems: 'center', justifyContent: 'center', padding: '2rem 1.5rem' }}>
        <div style={{ maxWidth: 640, textAlign: 'center' }}>
          <h1 style={{ fontSize: '2.1rem' }}>{t('home.title')}</h1>
          <p className="muted" style={{ fontSize: '1.1rem' }}>{t('home.subtitle')}</p>
        </div>
      </main>
    </div>
  )
}
