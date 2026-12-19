/**
 * Herkese açık sayfadaki dış bağlantılar (saf fonksiyonlar, Vitest: links.test.ts).
 */

/** Telefon numarasını tel: bağlantısına çevirir ("0216 555 00 11" → "tel:02165550011"). */
export const telHref = (phone: string) => `tel:${phone.replace(/[^\d+]/g, '')}`

export type BookingTarget = { kind: 'online'; href: string }

/**
 * "Randevu Al" hedefi (3.5): online randevu akışı `/klinik/{slug}/randevu`. Tedavi kartından gelince `?tedavi={id}` ile
 * tedavi önceden seçili gelir; İngilizce sayfadan `lang=en` taşınır.
 */
export function bookingTarget(clinic: { slug: string }, treatmentId?: string, lang: 'tr' | 'en' = 'tr'): BookingTarget {
  const p = new URLSearchParams()
  if (treatmentId) p.set('tedavi', treatmentId)
  if (lang === 'en') p.set('lang', 'en')
  const q = p.toString()
  return { kind: 'online', href: `/klinik/${encodeURIComponent(clinic.slug)}/randevu${q ? `?${q}` : ''}` }
}

export type Platform = 'ios' | 'android' | 'other'

export function detectPlatform(userAgent: string, maxTouchPoints = 0): Platform {
  if (/android/i.test(userAgent)) return 'android'
  // iPadOS 13+ kendini masaüstü Safari olarak tanıtır; dokunmatik nokta sayısıyla ayırt edilir.
  if (/iphone|ipad|ipod/i.test(userAgent) || (/macintosh/i.test(userAgent) && maxTouchPoints > 1)) return 'ios'
  return 'other'
}

export interface Destination { lat: number | null; lng: number | null; address: string | null; name: string }

/**
 * "Yol tarifi al": cihazın harita uygulamasını açar. Android'de `geo:` (kullanıcı uygulamayı seçer), iOS'ta Apple
 * Haritalar, masaüstünde OpenStreetMap yol tarifi. Koordinat yoksa (klinik konumu göstermiyorsa) adresle arar.
 * Bağlantı yalnızca tıklanınca açılır; sayfa yüklenirken hiçbir harita sunucusuna istek gitmez.
 */
export function directionsUrl(d: Destination, platform: Platform): string | null {
  const hasCoords = d.lat !== null && d.lng !== null
  if (!hasCoords && !d.address) return null
  const coords = hasCoords ? `${d.lat},${d.lng}` : ''
  const q = encodeURIComponent(d.address ?? '')
  switch (platform) {
    case 'android':
      return hasCoords ? `geo:${coords}?q=${coords}(${encodeURIComponent(d.name)})` : `geo:0,0?q=${q}`
    case 'ios':
      return `https://maps.apple.com/?daddr=${hasCoords ? coords : q}&q=${encodeURIComponent(d.name)}`
    default:
      return hasCoords
        ? `https://www.openstreetmap.org/directions?to=${coords}#map=17/${d.lat}/${d.lng}`
        : `https://www.openstreetmap.org/search?query=${q}`
  }
}
