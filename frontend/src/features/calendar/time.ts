/**
 * Klinik saat dilimiyle çalışma yardımcıları. Takvim tarayıcının değil kliniğin saat diliminde gösterilir
 * (personel başka saat diliminden bağlansa da 09:00 kliniğin 09:00'ıdır). Tarihler 'yyyy-MM-dd' metni,
 * saatler gece yarısından itibaren dakika olarak tutulur; API'ye UTC ISO gönderilir.
 */

const formatters = new Map<string, Intl.DateTimeFormat>()
function parts(utcMs: number, tz: string) {
  let f = formatters.get(tz)
  if (!f) {
    f = new Intl.DateTimeFormat('en-US', {
      timeZone: tz, hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit',
      hour: '2-digit', minute: '2-digit', second: '2-digit',
    })
    formatters.set(tz, f)
  }
  const p: Record<string, number> = {}
  for (const x of f.formatToParts(new Date(utcMs))) if (x.type !== 'literal') p[x.type] = Number(x.value)
  return p
}

/** tz'nin verilen andaki UTC farkı (ms). */
function offsetMs(utcMs: number, tz: string): number {
  const p = parts(utcMs, tz)
  const asUtc = Date.UTC(p.year, p.month - 1, p.day, p.hour, p.minute, p.second)
  return asUtc - Math.floor(utcMs / 1000) * 1000
}

/** Klinik yerel gün + dakika → UTC Date. */
export function zonedToUtc(date: string, minutes: number, tz: string): Date {
  const [y, m, d] = date.split('-').map(Number)
  const guess = Date.UTC(y, m - 1, d, 0, minutes)
  const first = guess - offsetMs(guess, tz)
  return new Date(guess - offsetMs(first, tz))
}

/** UTC ISO → klinik yerel gün + dakika. */
export function utcToZoned(iso: string, tz: string): { date: string; minutes: number } {
  const p = parts(new Date(iso).getTime(), tz)
  return { date: `${p.year}-${pad(p.month)}-${pad(p.day)}`, minutes: p.hour * 60 + p.minute }
}

export function todayIn(tz: string): string {
  return utcToZoned(new Date().toISOString(), tz).date
}

export function addDays(date: string, n: number): string {
  const [y, m, d] = date.split('-').map(Number)
  const t = new Date(Date.UTC(y, m - 1, d + n))
  return `${t.getUTCFullYear()}-${pad(t.getUTCMonth() + 1)}-${pad(t.getUTCDate())}`
}

/** 0 = Pazar ... 6 = Cumartesi (.NET DayOfWeek ile aynı sıra). */
export function dayIndex(date: string): number {
  const [y, m, d] = date.split('-').map(Number)
  return new Date(Date.UTC(y, m - 1, d)).getUTCDay()
}

export const DAY_NAMES = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'] as const

export function mondayOf(date: string): string {
  return addDays(date, -((dayIndex(date) + 6) % 7))
}

export const pad = (n: number) => String(n).padStart(2, '0')
export const hhmm = (minutes: number) => `${pad(Math.floor(minutes / 60))}:${pad(minutes % 60)}`
export const parseHhmm = (s: string) => {
  const [h, m] = s.split(':').map(Number)
  return h * 60 + m
}

/** Tarihi kullanıcı dilinde gösterir (gün adıyla). */
export function formatDay(date: string, lang: string, opts: Intl.DateTimeFormatOptions = { weekday: 'long', day: 'numeric', month: 'long' }) {
  const [y, m, d] = date.split('-').map(Number)
  return new Date(Date.UTC(y, m - 1, d, 12)).toLocaleDateString(lang.startsWith('en') ? 'en-GB' : 'tr-TR', { ...opts, timeZone: 'UTC' })
}
