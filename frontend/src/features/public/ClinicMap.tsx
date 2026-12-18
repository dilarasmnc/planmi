import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import { useEffect, useRef } from 'react'

/**
 * OpenStreetMap haritası (Leaflet). İşaretçi resim dosyası yerine çember: paketleyicide ikon yolu sorunu olmaz.
 * Kaydırma tekerleği sayfa kaydırmasını yakalamasın diye kapalı; OSM atıf metni zorunlu ve görünür.
 */
export function ClinicMap({ lat, lng, label }: { lat: number; lng: number; label: string }) {
  const ref = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!ref.current) return
    const map = L.map(ref.current, { scrollWheelZoom: false }).setView([lat, lng], 16)
    L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>',
    }).addTo(map)
    L.circleMarker([lat, lng], { radius: 10, color: '#fff', weight: 3, fillColor: '#5B4FD1', fillOpacity: 1 })
      .addTo(map).bindTooltip(label, { direction: 'top', offset: [0, -10] })
    return () => { map.remove() }
  }, [lat, lng, label])
  return <div ref={ref} className="clinic-map" role="region" aria-label={label} data-testid="clinic-map" />
}
