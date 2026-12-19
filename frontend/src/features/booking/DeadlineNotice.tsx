import { useTranslation } from 'react-i18next'
import { telHref } from '../public/links'
import { insideChangeWindow } from './time'

/**
 * Seçilen saat hastanın online değişiklik/iptal süresinin içindeyse onaydan önce uyarır
 * (süre klinik ayarından: `PatientChangeDeadlineHours`). Yeni randevu ve taşıma ekranında ortak.
 */
export function DeadlineNotice({ startUtc, hours, phone }: { startUtc: string; hours: number; phone: string | null }) {
  const { t } = useTranslation()
  if (hours <= 0 || !insideChangeWindow(startUtc, hours)) return null
  return (
    <p className="alert alert-warning bk-deadline" role="note" data-testid="bk-deadline-warning">
      {t('booking.deadlineWarning', { count: hours })}
      {phone && <> <a href={telHref(phone)}>{phone}</a></>}
    </p>
  )
}
