import i18n from 'i18next'
import LanguageDetector from 'i18next-browser-languagedetector'
import { initReactI18next } from 'react-i18next'
import en from './locales/en/common.json'
import tr from './locales/tr/common.json'

export const SUPPORTED_LANGUAGES = ['tr', 'en'] as const
export type AppLanguage = (typeof SUPPORTED_LANGUAGES)[number]

void i18n
  .use(LanguageDetector)
  .use(initReactI18next)
  .init({
    resources: { tr: { common: tr }, en: { common: en } },
    defaultNS: 'common',
    // Varsayılan Türkçe: kullanıcı dili kendisi seçmedikçe tarayıcı dili değil TR kullanılır.
    fallbackLng: 'tr',
    supportedLngs: SUPPORTED_LANGUAGES,
    nonExplicitSupportedLngs: true,
    interpolation: { escapeValue: false }, // React zaten kaçırır
    detection: { order: ['localStorage'], caches: ['localStorage'], lookupLocalStorage: 'planmi.lang' },
  })

// <html lang> büyük harf dönüşümünü (TR: i→İ) ve ekran okuyucuyu etkiler; açılıştaki dil için de ayarlanır.
const syncHtmlLang = (lng: string) => { document.documentElement.lang = lng?.startsWith('en') ? 'en' : 'tr' }
syncHtmlLang(i18n.language)
i18n.on('languageChanged', syncHtmlLang)

/** Backend'in beklediği dil değeri (Tr | En). */
export const apiLanguage = (): 'Tr' | 'En' => (i18n.language?.startsWith('en') ? 'En' : 'Tr')

export default i18n
