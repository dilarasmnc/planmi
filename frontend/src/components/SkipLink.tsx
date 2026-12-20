import { useTranslation } from 'react-i18next'

/**
 * "İçeriğe geç" bağlantısı (WCAG 2.4.1): yalnızca klavyeyle odaklanınca görünür, odağı sayfanın ana bölümüne taşır.
 * Adres çubuğuna # eklemez (yönetim sayfasında olduğu gibi adres bilinçli olarak sade tutulur).
 */
export function SkipLink({ targetId = 'main-content' }: { targetId?: string }) {
  const { t } = useTranslation()
  return (
    <a className="skip-link" href={`#${targetId}`} onClick={(e) => {
      const el = document.getElementById(targetId)
      if (!el) return
      e.preventDefault()
      if (!el.hasAttribute('tabindex')) el.setAttribute('tabindex', '-1')
      el.focus()
      el.scrollIntoView()
    }}>{t('common.skipToContent')}</a>
  )
}
