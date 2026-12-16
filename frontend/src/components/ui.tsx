import { useEffect, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { ApiError } from '../api/client'
import { useErrorText } from './hooks'

export function ErrorAlert({ error }: { error: unknown }) {
  const text = useErrorText()
  if (!error) return null
  return <div className="alert alert-error" role="alert">{text(error)}</div>
}

/** Alan bazlı doğrulama hatası (ApiError.fields) varsa çevrilmiş metni döner. */
export function FieldError({ error, field }: { error: unknown; field: string }) {
  const { t } = useTranslation()
  if (!(error instanceof ApiError) || !error.fields?.[field]) return null
  return <span className="hint" style={{ color: 'var(--pm-danger)' }}>{t(`errors.${error.fields[field][0]}`)}</span>
}

export function Modal({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  const { t } = useTranslation()
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose()
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [onClose])
  return (
    <div className="modal-backdrop" onMouseDown={(e) => e.target === e.currentTarget && onClose()}>
      <div className="modal" role="dialog" aria-modal="true" aria-label={title}>
        <div className="row" style={{ marginBottom: '1rem' }}>
          <h2 style={{ margin: 0 }}>{title}</h2>
          <span className="spacer" />
          <button className="btn-link" onClick={onClose} aria-label={t('common.close')}>✕</button>
        </div>
        {children}
      </div>
    </div>
  )
}

export function Pagination({ page, pageSize, total, onPage }: { page: number; pageSize: number; total: number; onPage: (p: number) => void }) {
  const { t } = useTranslation()
  const pages = Math.max(1, Math.ceil(total / pageSize))
  if (pages <= 1) return null
  return (
    <div className="row" style={{ marginTop: '1rem' }}>
      <button className="btn btn-outline btn-sm" disabled={page <= 1} onClick={() => onPage(page - 1)}>{t('common.previous')}</button>
      <span className="muted">{t('common.page', { page, total: pages })}</span>
      <button className="btn btn-outline btn-sm" disabled={page >= pages} onClick={() => onPage(page + 1)}>{t('common.next')}</button>
    </div>
  )
}

export function LanguageSwitcher() {
  const { t, i18n } = useTranslation()
  const current = i18n.language?.startsWith('en') ? 'en' : 'tr'
  return (
    <label className="row" style={{ gap: '.35rem' }}>
      <span className="sr-only">{t('common.language')}</span>
      <select className="input" style={{ width: 'auto', padding: '.35rem .5rem' }} value={current}
        onChange={(e) => void i18n.changeLanguage(e.target.value)}>
        <option value="tr">TR · {t('languages.Tr')}</option>
        <option value="en">EN · {t('languages.En')}</option>
      </select>
    </label>
  )
}
