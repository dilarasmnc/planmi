import { useEffect, useRef } from 'react'
import { useTranslation } from 'react-i18next'
import { useSearchParams } from 'react-router-dom'

/**
 * Herkese açık sayfaların dili: adresteki `?lang=en|tr` kayıtlı tercihten önce gelir (paylaşılan EN bağlantısı EN açılır).
 * Dil düğmesi adresi günceller (TR varsayılan: parametre kaldırılır), diğer parametreler korunur.
 */
export function useUrlLanguage() {
  const [params, setParams] = useSearchParams()
  const { i18n } = useTranslation()
  const urlLang = params.get('lang')

  // Yalnızca adresteki dil DEĞİŞTİĞİNDE uygulanır. Aksi halde düğmeyle dil değişip adres henüz güncellenmemişken
  // araya giren bir render eski `?lang=en`'i yeniden uygular ve TR düğmesi etkisiz kalır (E2E: consent.e2e.js).
  const applied = useRef<string | null>(null)
  useEffect(() => {
    if (urlLang === applied.current) return
    applied.current = urlLang
    if ((urlLang === 'en' || urlLang === 'tr') && !i18n.language.startsWith(urlLang)) void i18n.changeLanguage(urlLang)
  }, [urlLang, i18n])

  const lang: 'tr' | 'en' = i18n.language.startsWith('en') ? 'en' : 'tr'
  const setLang = (lng: 'tr' | 'en') => {
    void i18n.changeLanguage(lng)
    setParams((p) => {
      const next = new URLSearchParams(p)
      if (lng === 'en') next.set('lang', 'en'); else next.delete('lang')
      return next
    }, { replace: true })
  }
  return { lang, setLang }
}
