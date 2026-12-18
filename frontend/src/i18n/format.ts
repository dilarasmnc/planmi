/** Sayı/yüzde biçimi tarayıcı dilinden bağımsız, arayüz diline göre (TR: %12,5 · EN: 12.5%). */
const isEn = (lang: string) => lang.startsWith('en')
const locale = (lang: string) => (isEn(lang) ? 'en-GB' : 'tr-TR')

export function formatNumber(n: number, lang: string, maxFractionDigits = 1): string {
  return n.toLocaleString(locale(lang), { maximumFractionDigits: maxFractionDigits })
}

/** Oran (0–1) → yüzde metni. null → "—". Uygulamadaki tüm yüzdeler buradan geçer. */
export function formatPercent(ratio: number | null | undefined, lang: string, maxFractionDigits = 1): string {
  if (ratio === null || ratio === undefined || Number.isNaN(ratio)) return '—'
  const n = formatNumber(ratio * 100, lang, maxFractionDigits)
  return isEn(lang) ? `${n}%` : `%${n}`
}
