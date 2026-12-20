/**
 * Web arayüzünün güvenlik başlıkları — tek kaynak. İki yerde kullanılır:
 *  1) `npm run build` → dist/staticwebapp.config.json `globalHeaders` (Azure Static Web Apps canlı ortam),
 *  2) `vite preview` (CI'daki E2E testleri derlenmiş uygulamayı aynı başlıklarla, CSP altında çalıştırır).
 * Geliştirme sunucusunda (`npm run dev`) uygulanmaz: Vite'ın anlık yenilemesi satır içi betik kullanır.
 *
 * İzinli kaynaklar derleme anındaki ortam değişkenlerinden gelir:
 *  - VITE_API_BASE_URL     API kökeni (fetch + LocalDisk'te yüklenen görseller /files)
 *  - VITE_MAP_TILE_URL     harita karo sunucusu (görsel)
 *  - VITE_CSP_IMG_SOURCES  ek görsel kökenleri, boşlukla ayrılmış (ör. Azure Blob: https://hesap.blob.core.windows.net)
 */
export type HeaderEnv = Partial<Record<'VITE_API_BASE_URL' | 'VITE_MAP_TILE_URL' | 'VITE_CSP_IMG_SOURCES', string>>

const origin = (url?: string) => {
  if (!url) return null
  try {
    // Karo adresindeki {s} alt alan adı yer tutucusu → joker (ör. https://*.tile.example).
    const u = new URL(url.replace('{s}.', 'x-sub.').replace(/\{[^}]+\}/g, '0'))
    return u.origin.replace('x-sub.', '*.')
  } catch {
    return null
  }
}

export function contentSecurityPolicy(env: HeaderEnv): string {
  const api = origin(env.VITE_API_BASE_URL)
  const tiles = origin(env.VITE_MAP_TILE_URL)
  const extraImg = (env.VITE_CSP_IMG_SOURCES ?? '').split(/\s+/).filter(Boolean)
  const list = (...xs: (string | null | undefined)[]) => [...new Set(xs.filter((x): x is string => !!x))].join(' ')
  return [
    "default-src 'self'",
    "script-src 'self'",
    "style-src 'self'",
    `img-src ${list("'self'", 'data:', 'blob:', api, tiles, ...extraImg)}`,
    "font-src 'self'",
    `connect-src ${list("'self'", api)}`,
    "object-src 'none'",
    "base-uri 'self'",
    "form-action 'self'",
    "frame-ancestors 'none'",
  ].join('; ')
}

export function securityHeaders(env: HeaderEnv): Record<string, string> {
  return {
    'Content-Security-Policy': contentSecurityPolicy(env),
    'X-Content-Type-Options': 'nosniff',
    'X-Frame-Options': 'DENY',
    'Referrer-Policy': 'strict-origin-when-cross-origin',
    'Permissions-Policy': 'camera=(), microphone=(), geolocation=(), payment=()',
    'Cross-Origin-Opener-Policy': 'same-origin',
    'Strict-Transport-Security': 'max-age=31536000; includeSubDomains',
  }
}
