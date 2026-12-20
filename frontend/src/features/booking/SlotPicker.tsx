import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { formatDate } from '../calendar/time'
import type { BookingSlot } from './types'
import { addDays, daysBetween, weekdayShort, zoned } from './time'

/** Bir istekte en fazla 14 gün (API sınırı). */
export const PAGE_DAYS = 14

interface Props {
  /** Sorgu anahtarı öneki (tedavi/hekim/bağlantı) — değişince slotlar yeniden yüklenir. */
  queryKey: unknown[]
  fetchSlots: (from: string, days: number) => Promise<BookingSlot[]>
  timeZone: string
  earliestUtc: string
  latestUtc: string
  selected: BookingSlot | null
  onSelect: (s: BookingSlot) => void
  /** "Fark etmez"de atanacak hekimin adı saatin altında gösterilir. */
  dentistName?: (id: string) => string | undefined
  /** Seçilen saat bu arada dolduysa üst bileşen artırır → slotlar yeniden çekilir. */
  refreshKey?: number
}

/**
 * Gün şeridi (14 günlük sayfalar) + seçilen günün boş saatleri. Saatler klinik saat diliminde, sabah/öğleden sonra/akşam
 * gruplarında. Yalnızca müsait saatler gelir (API); boş gün devre dışıdır. İlk boş güne otomatik geçilir.
 */
export function SlotPicker({ queryKey, fetchSlots, timeZone, earliestUtc, latestUtc, selected, onSelect, dentistName, refreshKey = 0 }: Props) {
  const { t, i18n } = useTranslation()
  const lang = i18n.language
  const first = zoned(earliestUtc, timeZone).date
  const last = zoned(latestUtc, timeZone).date
  const [from, setFrom] = useState(first)
  const days = Math.max(1, Math.min(PAGE_DAYS, daysBetween(from, last) + 1))

  const slots = useQuery({
    queryKey: [...queryKey, 'slots', from, days, refreshKey],
    queryFn: () => fetchSlots(from, days),
    staleTime: 30_000,
  })

  const byDay = useMemo(() => {
    const m = new Map<string, BookingSlot[]>()
    for (const s of slots.data ?? []) {
      const d = zoned(s.startUtc, timeZone).date
      m.set(d, [...(m.get(d) ?? []), s])
    }
    return m
  }, [slots.data, timeZone])

  const dayList = Array.from({ length: days }, (_, i) => addDays(from, i))
  // Seçilen gün bu sayfada boşsa (ör. saat doldu) veya hiç seçilmediyse ilk dolu gün gösterilir.
  const [picked, setDay] = useState<string | null>(selected ? zoned(selected.startUtc, timeZone).date : null)
  const day = picked && byDay.has(picked) ? picked : dayList.find((d) => byDay.has(d)) ?? null

  const canPrev = from > first
  const canNext = addDays(from, PAGE_DAYS) <= last
  const page = (n: number) => { setDay(null); setFrom((f) => { const x = addDays(f, n * PAGE_DAYS); return x < first ? first : x }) }

  const groups = (() => {
    const list = day ? byDay.get(day) ?? [] : []
    const g: Record<'morning' | 'afternoon' | 'evening', BookingSlot[]> = { morning: [], afternoon: [], evening: [] }
    for (const s of list) {
      const h = Number(zoned(s.startUtc, timeZone).time.slice(0, 2))
      g[h < 12 ? 'morning' : h < 17 ? 'afternoon' : 'evening'].push(s)
    }
    return g
  })()

  return (
    <div className="bk-slots">
      <div className="bk-days-nav">
        <button type="button" className="btn btn-outline btn-sm" onClick={() => page(-1)} disabled={!canPrev}
          aria-label={t('booking.prevDays')}>‹</button>
        <span className="bk-range">{formatDate(from, lang)} – {formatDate(addDays(from, days - 1), lang)}</span>
        <button type="button" className="btn btn-outline btn-sm" onClick={() => page(1)} disabled={!canNext}
          aria-label={t('booking.nextDays')}>›</button>
      </div>
      <div className="bk-days" role="listbox" aria-label={t('booking.chooseDay')} data-testid="bk-days">
        {dayList.map((d) => {
          const n = byDay.get(d)?.length ?? 0
          const [, m, dd] = d.split('-')
          return (
            <button key={d} type="button" role="option" aria-selected={day === d} disabled={!slots.data || n === 0}
              className="bk-day" onClick={() => setDay(d)} data-date={d}>
              {/* Erişilebilir ad görünen metni içerir (WCAG 2.5.3); tam tarih ve boş saat sayısı ekran okuyucuya ayrıca okunur. */}
              <span className="bk-day-wd">{weekdayShort(d, lang)}</span>
              <span className="bk-day-num">{dd}</span>
              <span className="bk-day-mo">{lang.startsWith('en') ? `/${m}` : `.${m}`}</span>
              <span className="sr-only"> · {formatDate(d, lang)} · {n > 0 ? t('booking.freeCount', { count: n }) : t('booking.noFree')}</span>
            </button>
          )
        })}
      </div>

      {slots.isPending && <p className="muted bk-center" aria-busy="true">{t('booking.loadingSlots')}</p>}
      {slots.error && <p className="alert alert-error">{t('booking.slotsError')}</p>}
      {slots.data && byDay.size === 0 && (
        <p className="bk-empty" data-testid="bk-no-slots">{canNext ? t('booking.noSlotsPage') : t('booking.noSlots')}</p>
      )}
      {day && (
        <div className="bk-times" data-testid="bk-times">
          <h3 className="bk-day-title">{formatDate(day, lang)} · {new Date(`${day}T12:00:00Z`).toLocaleDateString(lang.startsWith('en') ? 'en-GB' : 'tr-TR', { weekday: 'long', timeZone: 'UTC' })}</h3>
          {(['morning', 'afternoon', 'evening'] as const).filter((k) => groups[k].length > 0).map((k) => (
            <fieldset key={k} className="bk-time-group">
              <legend>{t(`booking.${k}`)}</legend>
              <div className="bk-time-grid">
                {groups[k].map((s) => {
                  const on = selected?.startUtc === s.startUtc && selected.dentistId === s.dentistId
                  const who = dentistName?.(s.dentistId)
                  return (
                    <button key={`${s.startUtc}-${s.dentistId}`} type="button" className="bk-time" aria-pressed={on}
                      onClick={() => onSelect(s)} data-testid="bk-time" data-start={s.startUtc}>
                      <span>{zoned(s.startUtc, timeZone).time}</span>
                      {who && <small>{who}</small>}
                    </button>
                  )
                })}
              </div>
            </fieldset>
          ))}
        </div>
      )}
    </div>
  )
}
