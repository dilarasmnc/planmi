import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import { useEffect, useRef } from 'react'
import type { MapTiles } from './mapConfig'

/**
 * Leaflet haritası. Yalnızca ziyaretçi "Haritayı göster"e bastıktan sonra tembel yüklenir (KVKK: karo sunucusu
 * ziyaretçi IP'sini görür). Karo sağlayıcısı ortam değişkeninden (mapConfig.ts). İşaretçi resim dosyası yerine
 * çember; kaydırma tekerleği sayfa kaydırmasını yakalamasın diye kapalı; sağlayıcı atfı Leaflet köşesinde görünür.
 */
export default function ClinicMap({ lat, lng, label, tiles }: { lat: number; lng: number; label: string; tiles: MapTiles }) {
  const ref = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!ref.current) return
    const map = L.map(ref.current, { scrollWheelZoom: false }).setView([lat, lng], 16)
    map.attributionControl.setPrefix(false)
    L.tileLayer(tiles.url, { maxZoom: 19, attribution: tiles.attribution }).addTo(map)
    L.circleMarker([lat, lng], { radius: 10, color: '#fff', weight: 3, fillColor: '#5B4FD1', fillOpacity: 1 })
      .addTo(map).bindTooltip(label, { direction: 'top', offset: [0, -10] })
    return () => { map.remove() }
  }, [lat, lng, label, tiles])
  return <div ref={ref} className="clinic-map" role="region" aria-label={label} data-testid="clinic-map" />
}
