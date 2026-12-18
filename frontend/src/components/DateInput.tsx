import { useEffect, useRef, useState, type InputHTMLAttributes } from 'react'
import { useTranslation } from 'react-i18next'
import { addDays, dayIndex, formatDate, pad, parseDateText } from '../features/calendar/time'

/**
 * Tarayıcı dilinden bağımsız tarih alanı: TR "GG.AA.YYYY", EN "DD/MM/YYYY". `<input type="date">` tarayıcı/işletim
 * sistemi diline göre biçim değiştirdiği için metin alanı + açılır ay takvimi kullanılır. Değer her zaman 'yyyy-MM-dd'.
 * Elle yazım: "21.12.2026", "21/12/2026", "21122026". `onChange` yalnızca geçerli (ve min/max içindeki) değerle çağrılır.
 */
export function DateInput({ value, onChange, min, max, className, ...rest }: {
  value: string
  onChange: (value: string) => void
  min?: string
  max?: string
} & Omit<InputHTMLAttributes<HTMLInputElement>, 'value' | 'onChange' | 'type' | 'min' | 'max'>) {
  const { t, i18n } = useTranslation()
  const lang = i18n.language ?? 'tr'
  const show = (v: string) => (v ? formatDate(v, lang) : '')
  const [draft, setDraft] = useState(() => show(value))
  const [shown, setShown] = useState(`${value}|${lang}`)
  const [open, setOpen] = useState(false)
  const wrap = useRef<HTMLDivElement>(null)
  // Dışarıdan gelen değer veya dil değişince taslağı güncelle — render sırasında, efekt olmadan.
  if (`${value}|${lang}` !== shown) {
    setShown(`${value}|${lang}`)
    setDraft(show(value))
  }
  const inRange = (v: string) => (!min || v >= min) && (!max || v <= max)
  const parsed = parseDateText(draft)
  const invalid = draft !== '' && (parsed === null || !inRange(parsed))

  const commit = (v: string) => {
    setDraft(show(v))
    if (v !== value) { setShown(`${v}|${lang}`); onChange(v) }
  }

  useEffect(() => {
    if (!open) return
    const onDown = (e: MouseEvent) => { if (!wrap.current?.contains(e.target as Node)) setOpen(false) }
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') setOpen(false) }
    document.addEventListener('mousedown', onDown)
    document.addEventListener('keydown', onKey)
    return () => { document.removeEventListener('mousedown', onDown); document.removeEventListener('keydown', onKey) }
  }, [open])

  return (
    <div className="date-input" ref={wrap}>
      <input {...rest} type="text" inputMode="numeric" autoComplete="off" maxLength={10}
        placeholder={t('common.datePlaceholder')}
        className={`date-text${invalid ? ' is-invalid' : ''}${className ? ` ${className}` : ''}`}
        aria-invalid={invalid || undefined} value={draft}
        onChange={(e) => {
          const v = e.target.value.replace(/[^0-9./-]/g, '')
          setDraft(v)
          const p = /^\d{1,2}[./-]\d{1,2}[./-]\d{4}$|^\d{8}$/.test(v) ? parseDateText(v) : null
          if (p && inRange(p) && p !== value) { setShown(`${p}|${lang}`); onChange(p) }
        }}
        onBlur={(e) => {
          const p = parseDateText(draft)
          if (p && inRange(p)) commit(p)
          rest.onBlur?.(e)
        }} />
      <button type="button" className="date-btn" aria-label={t('common.openCalendar')} aria-expanded={open}
        disabled={rest.disabled} onClick={() => setOpen((o) => !o)}>
        <svg viewBox="0 0 20 20" width="16" height="16" aria-hidden="true"><path fill="currentColor" d="M6 2a1 1 0 0 1 1 1v1h6V3a1 1 0 1 1 2 0v1h1a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h1V3a1 1 0 0 1 1-1Zm10 7H4v7h12V9Z" /></svg>
      </button>
      {open && <MonthGrid value={parsed && inRange(parsed) ? parsed : value} min={min} max={max} lang={lang}
        onPick={(v) => { commit(v); setOpen(false) }} />}
    </div>
  )
}

function MonthGrid({ value, min, max, lang, onPick }: {
  value: string; min?: string; max?: string; lang: string; onPick: (v: string) => void
}) {
  const { t } = useTranslation()
  const [today] = useState(() => { const d = new Date(); return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}` })
  const [month, setMonth] = useState(() => (value || min || today).slice(0, 7))
  const first = `${month}-01`
  const start = addDays(first, -((dayIndex(first) + 6) % 7)) // pazartesiden başla
  const cells = Array.from({ length: 42 }, (_, i) => addDays(start, i))
  const [y, m] = month.split('-').map(Number)
  const locale = lang.startsWith('en') ? 'en-GB' : 'tr-TR'
  const title = new Date(Date.UTC(y, m - 1, 15)).toLocaleDateString(locale, { month: 'long', year: 'numeric', timeZone: 'UTC' })
  const weekdays = cells.slice(0, 7).map((d) => new Date(d + 'T12:00:00Z').toLocaleDateString(locale, { weekday: 'short', timeZone: 'UTC' }))
  const shift = (n: number) => { const d = new Date(Date.UTC(y, m - 1 + n, 1)); setMonth(`${d.getUTCFullYear()}-${pad(d.getUTCMonth() + 1)}`) }

  return (
    <div className="date-pop" role="dialog" aria-label={title}>
      <div className="date-pop-head">
        <button type="button" className="date-nav" aria-label={t('common.prevMonth')} onClick={() => shift(-1)}>‹</button>
        <strong>{title}</strong>
        <button type="button" className="date-nav" aria-label={t('common.nextMonth')} onClick={() => shift(1)}>›</button>
      </div>
      <div className="date-pop-grid">
        {weekdays.map((w) => <span key={w} className="date-pop-wd">{w}</span>)}
        {cells.map((d) => {
          const out = d.slice(0, 7) !== month
          const disabled = (!!min && d < min) || (!!max && d > max)
          return (
            <button key={d} type="button" disabled={disabled} data-date={d}
              className={`date-pop-day${out ? ' out' : ''}${d === value ? ' sel' : ''}${d === today ? ' today' : ''}`}
              aria-label={formatDate(d, lang)} aria-pressed={d === value}
              onClick={() => onPick(d)}>{Number(d.slice(8))}</button>
          )
        })}
      </div>
      <div className="date-pop-foot">
        <button type="button" className="date-nav" disabled={(!!min && today < min) || (!!max && today > max)}
          onClick={() => onPick(today)}>{t('common.today')}</button>
      </div>
    </div>
  )
}
