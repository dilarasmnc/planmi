// TR ve EN çeviri dosyalarında aynı anahtarların bulunduğunu doğrular (CI'da çalışır).
import { readFileSync, readdirSync } from 'node:fs'

const dir = new URL('../src/i18n/locales/', import.meta.url)
const flatten = (o, p = '') => Object.entries(o).flatMap(([k, v]) => (typeof v === 'object' ? flatten(v, `${p}${k}.`) : [`${p}${k}`]))
let ok = true
for (const file of readdirSync(new URL('tr/', dir))) {
  const tr = new Set(flatten(JSON.parse(readFileSync(new URL(`tr/${file}`, dir)))))
  const en = new Set(flatten(JSON.parse(readFileSync(new URL(`en/${file}`, dir)))))
  for (const k of tr) if (!en.has(k)) { console.error(`[en/${file}] eksik: ${k}`); ok = false }
  for (const k of en) if (!tr.has(k)) { console.error(`[tr/${file}] eksik: ${k}`); ok = false }
}
if (!ok) process.exit(1)
console.log('i18n: TR ve EN anahtarları eşleşiyor.')
