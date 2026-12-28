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

/**
 * Tarih biçimi tarayıcı dilinden bağımsızdır: TR "GG.AA.YYYY", EN "DD/MM/YYYY" (gün-ay-yıl sırası her iki dilde aynı).
 * Ay/gün adları yalnızca seçili arayüz diliyle (tr-TR / en-GB) üretilir.
 */
export const dateSep = (lang: string) => (lang.startsWith('en') ? '/' : '.')

/** 'yyyy-MM-dd' → "21.12.2026" (TR) / "21/12/2026" (EN). `year: false` → "21.12". */
export function formatDate(date: string, lang: string, year = true): string {
  const [y, m, d] = date.split('-')
  const sep = dateSep(lang)
  return year ? `${d}${sep}${m}${sep}${y}` : `${d}${sep}${m}`
}

/**
 * Hafta etiketi (pazartesi tarihinden). TR: haftanın perşembesinin düştüğü ay ve o aydaki sırası ("Aralık 2026, 3. hafta");
 * EN: "Week of 14 Dec". Anket yorumları gün yerine haftayla gösterilir (isimsizlik).
 */
export function formatWeek(weekStart: string, lang: string): string {
  const [y, m, d] = weekStart.split('-').map(Number)
  if (lang.startsWith('en')) {
    return `Week of ${new Date(Date.UTC(y, m - 1, d, 12)).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', timeZone: 'UTC' })}`
  }
  const thursday = new Date(Date.UTC(y, m - 1, d + 3, 12))
  const month = thursday.toLocaleDateString('tr-TR', { month: 'long', year: 'numeric', timeZone: 'UTC' })
  return `${month}, ${Math.ceil(thursday.getUTCDate() / 7)}. hafta`
}

/** Gün adı: 'long' → "Pazartesi", 'short' → "Pzt". */
export function weekdayName(date: string, lang: string, style: 'long' | 'short' = 'long'): string {
  const [y, m, d] = date.split('-').map(Number)
  return new Date(Date.UTC(y, m - 1, d, 12)).toLocaleDateString(lang.startsWith('en') ? 'en-GB' : 'tr-TR', { weekday: style, timeZone: 'UTC' })
}

/** "Pazartesi 21.12.2026" (style 'long') veya "Pzt 21.12.2026" ('short'). */
export function formatDay(date: string, lang: string, style: 'long' | 'short' = 'long'): string {
  return `${weekdayName(date, lang, style)} ${formatDate(date, lang)}`
}

/** Tarayıcının yerel saatindeki bir anı "21.12.2026 14:30" biçiminde gösterir (24 saat). */
export function formatInstant(iso: string, lang: string): string {
  const t = new Date(iso)
  const date = `${t.getFullYear()}-${pad(t.getMonth() + 1)}-${pad(t.getDate())}`
  return `${formatDate(date, lang)} ${pad(t.getHours())}:${pad(t.getMinutes())}`
}

/** Anın yalnızca günü (saatin önemi olmadığı yerler, ör. KVKK metninin yürürlük tarihi). */
export const formatInstantDay = (iso: string, lang: string): string => formatInstant(iso, lang).split(' ')[0]

/** "21.12.2026", "21/12/2026", "21-12-2026", "21122026", "1.2.2027" → 'yyyy-MM-dd'; geçersizse null. */
export function parseDateText(raw: string): string | null {
  const s = raw.trim()
  let d: number, m: number, y: number
  const sep = s.match(/^(\d{1,2})[./-](\d{1,2})[./-](\d{4})$/)
  if (sep) { d = Number(sep[1]); m = Number(sep[2]); y = Number(sep[3]) }
  else if (/^\d{8}$/.test(s)) { d = Number(s.slice(0, 2)); m = Number(s.slice(2, 4)); y = Number(s.slice(4)) }
  else return null
  if (y < 1900 || y > 2200 || m < 1 || m > 12 || d < 1) return null
  const t = new Date(Date.UTC(y, m - 1, d))
  if (t.getUTCMonth() !== m - 1) return null
  return `${y}-${pad(m)}-${pad(d)}`
}
