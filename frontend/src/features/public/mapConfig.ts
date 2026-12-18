/**
 * Harita karo sağlayıcısı (ortam değişkeni, derleme zamanı). Boşsa harita hiç sunulmaz; yalnızca "Yol tarifi al"
 * bağlantısı görünür. OSM'nin kendi karo sunucuları yalnızca geliştirme içindir (ticari/yoğun kullanıma uygun değil);
 * canlıda ticari kullanıma uygun bir sağlayıcı seçilecek (CLAUDE.md → Yapılacaklar).
 *
 *   VITE_MAP_TILE_URL          ör. https://tile.openstreetmap.org/{z}/{x}/{y}.png
 *   VITE_MAP_TILE_ATTRIBUTION  sağlayıcının istediği atıf (HTML; bağlantı içerebilir)
 *   VITE_MAP_PROVIDER_NAME     ziyaretçiye gösterilen sağlayıcı adı (ör. OpenStreetMap)
 */
export interface MapTiles { url: string; attribution: string; provider: string }

export function readMapTiles(env: Record<string, string | undefined>): MapTiles | null {
  const url = env.VITE_MAP_TILE_URL?.trim()
  if (!url || !/^https:\/\//.test(url)) return null
  return {
    url,
    attribution: env.VITE_MAP_TILE_ATTRIBUTION?.trim() || '',
    provider: env.VITE_MAP_PROVIDER_NAME?.trim() || new URL(url.replace(/[{}]/g, '')).hostname,
  }
}

export const mapTiles = readMapTiles(import.meta.env as Record<string, string | undefined>)
