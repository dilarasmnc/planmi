import { useTranslation } from 'react-i18next'
import type { ContentFinding } from './types'

/** Sağlık tanıtım kurallarına aykırı olabilecek ifadeler: yalnızca uyarı, kaydı engellemez (onaylı). */
export function ContentWarnings({ byLang, testId }: { byLang: Partial<Record<'tr' | 'en', ContentFinding[]>>; testId?: string }) {
  const { t } = useTranslation()
  const rows = (['tr', 'en'] as const).flatMap((lang) => (byLang[lang] ?? []).map((f) => ({ lang, ...f })))
  if (rows.length === 0) return null
  return (
    <div className="content-warn" aria-live="polite" data-testid={testId ?? 'content-warning'}>
      <strong>{t('content.warnTitle')}</strong>
      <ul>
        {rows.map((r, i) => (
          <li key={i} data-category={r.category}>
            <span className="lang-tag">{r.lang.toUpperCase()}</span> “{r.text}” — {t(`content.cat.${r.category}`)}
          </li>
        ))}
      </ul>
      <span className="hint">{t('content.warnHint')}</span>
    </div>
  )
}
