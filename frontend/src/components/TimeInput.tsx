import { useState, type InputHTMLAttributes } from 'react'
import { useTranslation } from 'react-i18next'

/**
 * Tarayıcı dilinden bağımsız 24 saat (SS:dd) saat alanı. `<input type="time">` tarayıcı/işletim sistemi diline göre
 * AM/PM gösterebildiği için metin alanı kullanılır. "930", "9.30", "9" gibi girişler çıkışta "09:30" / "09:00" olur.
 * `onChange` yalnızca geçerli değerle çağrılır; geçersiz giriş kırmızı çerçeve ve aria-invalid ile işaretlenir.
 */
export function TimeInput({ value, onChange, className, ...rest }: {
  value: string
  onChange: (value: string) => void
} & Omit<InputHTMLAttributes<HTMLInputElement>, 'value' | 'onChange' | 'type'>) {
  const { t } = useTranslation()
  const [draft, setDraft] = useState(value)
  const [shown, setShown] = useState(value)
  // Dışarıdan gelen değer değişince (ör. "geri al") taslağı güncelle — render sırasında, efekt olmadan.
  if (value !== shown) {
    setShown(value)
    setDraft(value)
  }
  const parsed = normalizeTime(draft)
  const invalid = draft !== '' && parsed === null

  return (
    <input {...rest} type="text" inputMode="numeric" autoComplete="off" maxLength={5} placeholder={t('common.timePlaceholder')}
      className={`time-input${invalid ? ' is-invalid' : ''}${className ? ` ${className}` : ''}`}
      aria-invalid={invalid || undefined} value={draft}
      onChange={(e) => {
        const v = e.target.value.replace(/[^0-9:.]/g, '')
        setDraft(v)
        const p = /^\d{1,2}[:.]\d{2}$/.test(v) ? normalizeTime(v) : null
        if (p && p !== value) { setShown(p); onChange(p) }
      }}
      onBlur={(e) => {
        const p = normalizeTime(draft)
        if (p) {
          setDraft(p)
          if (p !== value) { setShown(p); onChange(p) }
        }
        rest.onBlur?.(e)
      }} />
  )
}

/** "9", "930", "0930", "9:30", "9.30" → "09:30"; geçersizse null. */
function normalizeTime(raw: string): string | null {
  const s = raw.trim()
  let h: number, m: number
  const sep = s.match(/^(\d{1,2})[:.](\d{1,2})$/)
  if (sep) { h = Number(sep[1]); m = Number(sep[2]) }
  else if (/^\d{1,2}$/.test(s)) { h = Number(s); m = 0 }
  else if (/^\d{3,4}$/.test(s)) { h = Number(s.slice(0, s.length - 2)); m = Number(s.slice(-2)) }
  else return null
  if (h > 23 || m > 59) return null
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`
}
