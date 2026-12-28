import { formatDate } from '../calendar/time'

/**
 * Hasta ekranlarında saatler her zaman KLİNİĞİN saat diliminde gösterilir (ziyaretçinin cihaz saat dilimi ne olursa olsun);
 * tarih TR'de GG.AA.YYYY, EN'de DD/MM/YYYY, saat 24 saat (tasarım kuralı).
 */
const partsCache = new Map<string, Intl.DateTimeFormat>()
function fmt(tz: string) {
  let f = partsCache.get(tz)
  if (!f) {
    f = new Intl.DateTimeFormat('en-GB', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
    partsCache.set(tz, f)
  }
  return f
}

/** UTC anını klinik saat dilimindeki gün ('yyyy-MM-dd') ve saate ('HH:mm') çevirir. */
export function zoned(iso: string, tz: string): { date: string; time: string } {
  const p = Object.fromEntries(fmt(tz).formatToParts(new Date(iso)).map((x) => [x.type, x.value]))
  return { date: `${p.year}-${p.month}-${p.day}`, time: `${p.hour}:${p.minute}` }
}

/** 'yyyy-MM-dd' + n gün (takvim günü; saat diliminden bağımsız). */
export function addDays(date: string, n: number): string {
  const d = new Date(`${date}T12:00:00Z`)
  d.setUTCDate(d.getUTCDate() + n)
  return d.toISOString().slice(0, 10)
}

export function daysBetween(a: string, b: string): number {
  return Math.round((Date.parse(`${b}T12:00:00Z`) - Date.parse(`${a}T12:00:00Z`)) / 86_400_000)
}

const isEn = (lang: string) => lang.startsWith('en')

/** Kısa gün adı ("Pzt" / "Mon"). */
export function weekdayShort(date: string, lang: string): string {
  return new Date(`${date}T12:00:00Z`).toLocaleDateString(isEn(lang) ? 'en-GB' : 'tr-TR', { weekday: 'short', timeZone: 'UTC' })
}

/** Kısa ay adı ("Ara" / "Dec"): gün düğmesinde "29 Ara". */
export function monthShort(date: string, lang: string): string {
  return new Date(`${date}T12:00:00Z`).toLocaleDateString(isEn(lang) ? 'en-US' : 'tr-TR', { month: 'short', timeZone: 'UTC' })
}

/** Uzun gün adı ("Pazartesi" / "Monday"). */
export function weekdayLong(date: string, lang: string): string {
  return new Date(`${date}T12:00:00Z`).toLocaleDateString(isEn(lang) ? 'en-GB' : 'tr-TR', { weekday: 'long', timeZone: 'UTC' })
}

/** "Pazartesi, 05.01.2027 · 10:30" (klinik saat dilimi). */
export function formatSlot(iso: string, tz: string, lang: string): string {
  const z = zoned(iso, tz)
  return `${weekdayLong(z.date, lang)}, ${formatDate(z.date, lang)} · ${z.time}`
}

/** "05.01.2027 10:30" (klinik saat dilimi). */
export function formatZoned(iso: string, tz: string, lang: string): string {
  const z = zoned(iso, tz)
  return `${formatDate(z.date, lang)} ${z.time}`
}

/**
 * Seçilen saat, hastanın online değişiklik/iptal süresinin içine mi düşüyor? (başlangıç − süre ≤ şimdi)
 * Sunucudaki kuralla aynı: `now > start − hours` olduğunda değişiklik reddedilir; sınırda uyarı göstermek güvenli taraftır.
 */
export function insideChangeWindow(startUtc: string, deadlineHours: number, nowMs: number = Date.now()): boolean {
  return Date.parse(startUtc) - deadlineHours * 3_600_000 <= nowMs
}
