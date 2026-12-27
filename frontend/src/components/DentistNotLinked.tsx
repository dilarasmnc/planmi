import { useTranslation } from 'react-i18next'

/** Hesabı hekim profiline bağlı olmayan hekime hata yerine açıklama. `title`: sayfa başlığı (Özet kendi başlığını gösterir). */
export function DentistNotLinked({ title }: { title?: string }) {
  const { t } = useTranslation()
  const notice = <div className="alert alert-warning" role="status" data-testid="dentist-not-linked">{t('dashboard.dentistNotLinked')}</div>
  return title ? <div className="stack"><h1 style={{ margin: 0 }}>{title}</h1>{notice}</div> : notice
}
