// README ekran görüntülerini (docs/screenshots) demo kliniğinden üretir: `node e2e/screenshots.js`
// Önkoşul: demo açık ve yeni sıfırlanmış olmalı (scripts/start-demo.ps1 -Reset); böylece görüntülerde yalnızca kurgusal seed-demo
// verisi bulunur. Randevu oluşturmaz, e-posta göndermez; içerik asistanında ürettiği taslaktan vazgeçer.
// Test değildir: adı .e2e.js ile bitmediği için run.js / CI çalıştırmaz.
const { chromium } = require('playwright')
const fs = require('node:fs')
const path = require('node:path')
// Diğer betiklerden farklı olarak demo ortamına bağlanır (lib.js varsayılanı ayrı E2E ortamıdır).
process.env.E2E_WEB_URL ??= 'http://localhost:5173'
process.env.E2E_API_URL ??= 'http://localhost:5080'
const { WEB, check, call, addDays, todayIstanbul, login, watchErrors, run } = require('./lib')

const OUT = path.resolve(process.env.SCREENSHOTS_DIR ?? path.join(__dirname, '..', 'docs', 'screenshots'))
const SLUG = 'demo'
const CLINIC = 'Papatya Diş Kliniği'
const ADMIN = 'yonetici@demo.planmi.local'
// Development'taki varsayılan demo şifresi (DemoContent.DevPassword); Demo__Password verdiyseniz onu ortamdan verin.
const PASSWORD = process.env.DEMO_PASSWORD ?? 'Demo-Sifre-2026'

/** Güvenlik ağı: sayfada demo/yerel alan adı dışında e-posta adresi varsa görüntü alınmaz. */
async function shoot(page, name) {
  await page.waitForLoadState('networkidle')
  await page.evaluate(() => document.fonts.ready)
  const text = await page.evaluate(() => [document.body.innerText, ...[...document.querySelectorAll('input, textarea')].map((e) => e.value)].join('\n'))
  const foreign = (text.match(/[\w.+-]+@[\w-]+(\.[\w-]+)+/g) ?? []).filter((e) => !/\.(local|test|example)$/i.test(e))
  check(foreign.length === 0, `${name}: demo dışı e-posta adresi yok`)
  await page.screenshot({ path: path.join(OUT, `${name}.png`), animations: 'disabled', caret: 'hide' })
}

/** Takvim görüntüsü için önümüzdeki 7 günün en çok hekimli, eşitlikte en çok randevulu günü. */
async function busiestDay(token) {
  let best = null
  for (let i = 1; i <= 7; i++) {
    const date = addDays(todayIstanbul(), i)
    const items = await call(token, 'GET', `/api/v1/clinic/appointments?from=${date}T00:00:00%2B03:00&to=${addDays(date, 1)}T00:00:00%2B03:00`)
    const active = items.filter((a) => a.status !== 'Cancelled')
    const score = new Set(active.map((a) => a.dentistId)).size * 1000 + active.length
    if (!best || score > best.score) best = { date, score }
  }
  check(best.score > 0, `takvim günü: ${best.date}`)
  return best.date
}

run('README ekran görüntüleri', async () => {
  const clinic = await call(null, 'GET', `/api/v1/public/clinics/${SLUG}`).catch(() => null)
  if (clinic?.name !== CLINIC) throw new Error('Demo kliniği bulunamadı. Önce: powershell -ExecutionPolicy Bypass -File scripts\\start-demo.ps1 -Reset')
  const { accessToken } = await call(null, 'POST', '/api/v1/auth/login', { email: ADMIN, password: PASSWORD })
  const day = await busiestDay(accessToken)
  fs.mkdirSync(OUT, { recursive: true })

  const browser = await chromium.launch()
  const context = (options) => browser.newContext({ locale: 'tr-TR', timezoneId: 'Europe/Istanbul', reducedMotion: 'reduce', ...options })

  // Masaüstü: tanıtım sayfası ve klinik paneli
  const page = await (await context({ viewport: { width: 1280, height: 800 } })).newPage()
  const seen = watchErrors(page)
  await page.goto(`${WEB}/klinik/${SLUG}`)
  await page.waitForSelector('.pp-hero h1')
  await shoot(page, 'tanitim-masaustu')

  await login(page, ADMIN, PASSWORD)
  await page.goto(`${WEB}/panel/calendar?date=${day}`)
  await page.waitForSelector('.cal [class*=status-]')
  await shoot(page, 'panel-takvim')

  await page.goto(`${WEB}/panel/reports`)
  await page.locator('.report-page button', { hasText: 'Son 30 gün' }).click()
  await page.waitForSelector('[data-stat=cancellationRate]')
  await shoot(page, 'panel-raporlar')

  await page.goto(`${WEB}/panel/page`)
  await page.click('[data-testid=ai-about-open]')
  await page.fill('[data-testid=ai-about-notes]', 'Metroya yürüme mesafesi, hafta içi akşam randevusu')
  await page.click('[data-testid=ai-about-generate]')
  await page.waitForSelector('[data-testid=ai-about-result]')
  await page.locator('[data-testid=ai-about-panel]').evaluate((e) => window.scrollTo(0, e.getBoundingClientRect().top + window.scrollY - 330))
  await shoot(page, 'panel-icerik-asistani')
  await page.click('[data-testid=ai-about-discard]')
  await page.waitForSelector('[data-testid=ai-about-panel]', { state: 'detached' })

  // Mobil: tanıtım (EN) ve randevu adımları (TR)
  const mobile = await (await context({ viewport: { width: 390, height: 664 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true })).newPage()
  watchErrors(mobile, seen)
  await mobile.goto(`${WEB}/klinik/${SLUG}?lang=en`)
  await mobile.waitForSelector('.pp-hero h1')
  await shoot(mobile, 'tanitim-mobil-en')

  await mobile.goto(`${WEB}/klinik/${SLUG}/randevu?lang=tr`)
  await mobile.waitForSelector('[data-testid=bk-step-1]')
  await shoot(mobile, 'randevu-1-tedavi-mobil')
  await mobile.locator('[data-testid=bk-treatment]', { hasText: 'Muayene' }).first().click()
  await mobile.click('[data-testid=bk-dentist-any]')
  await mobile.waitForSelector('[data-testid=bk-time]')
  await shoot(mobile, 'randevu-3-saat-mobil')
  // Birkaç gün sonrası: "24 saatten az kaldı" uyarısı çalıştırma saatine göre görünüp kaybolmasın.
  await mobile.locator('[data-testid=bk-days] button:not([disabled])').nth(3).click()
  await mobile.locator('[data-testid=bk-time]').first().click()
  await mobile.waitForSelector('[data-testid=bk-step-4]:visible')
  await shoot(mobile, 'randevu-4-bilgiler-mobil')

  check(seen.errors.length === 0 && seen.responses.length === 0, `konsol/ağ hatası yok ${[...seen.errors, ...seen.responses].join(' | ')}`)
  await browser.close()
  console.log(`Görüntüler: ${OUT}`)
}, { demo: true })
