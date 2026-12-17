import { useTranslation } from 'react-i18next'
import { ApiError } from '../api/client'

/** Hata nesnesini kullanıcının dilinde anlaşılır mesaja çevirir. Teknik ayrıntı gösterilmez. */
export function useErrorText() {
  const { t, i18n } = useTranslation()
  return (err: unknown): string => {
    const code = err instanceof ApiError ? err.errorCode : 'common.unexpected'
    const key = `errors.${code}`
    return i18n.exists(key) ? t(key) : t('errors.common.unexpected')
  }
}

export function useDateTime() {
  const { i18n } = useTranslation()
  return (iso: string | null | undefined) =>
    iso ? new Date(iso).toLocaleString(i18n.language?.startsWith('en') ? 'en-GB' : 'tr-TR', { dateStyle: 'medium', timeStyle: 'short', hourCycle: 'h23' }) : '—'
}
