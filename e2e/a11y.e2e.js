// Hasta tarafı erişilebilirlik (3.8): axe-core (WCAG 2.1 A/AA) tanıtım sayfası, KVKK sayfası, randevu adımları, yönetim sayfası
// ve hata sayfalarında (anket ve veri silme talebi sayfaları dahil); ciddi/kritik bulgu olmamalı. Ayrıca klavyeyle gezinme: randevu akışı yalnızca klavyeyle tamamlanır,
// her odak durağında odak görünür (outline/box-shadow), atla bağlantısı ana içeriğe götürür, açılır pencereler Esc ile kapanır.
const path = require('node:path')
const { chromium, devices } = require('playwright')
const { WEB, MAILPIT, check, shot, call, upload, createClinicViaApi, watchErrors, run } = require('./lib')

const out = (n) => shot('a11y', n)
const AXE = path.join(path.dirname(require.resolve('axe-core')), 'axe.min.js')
const AXE_SOURCE = require('node:fs').readFileSync(AXE, 'utf8')
const L = (tr, en) => ({ tr, en: en ?? null })
const WEEK = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']
const REPORT_ONLY = process.env.A11Y_REPORT === '1'

/** Sayfayı (veya bir bölgesini) axe ile tarar; ciddi/kritik bulgu varsa ayrıntısıyla başarısız olur. */
const report = (findings) => {
  const byRule = {}
  for (const f of findings) (byRule[`${f.impact} ${f.id}: ${f.help}`] ??= []).push(`${f.page} → ${f.nodes.join(' | ')}`)
  console.log(JSON.stringify(byRule, null, 1))
}

async function scan(page, name, findings) {
  // Betik etiketi değil, DevTools değerlendirmesi: sayfanın CSP'si (script-src 'self') açık kalır, denetim aracı yine çalışır.
  if (!(await page.evaluate(() => !!window.axe))) await page.evaluate(AXE_SOURCE)
  const res = await page.evaluate(() => window.axe.run(document, {
    runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] },
    resultTypes: ['violations'],
  }))
  for (const v of res.violations)
    findings.push({ page: name, id: v.id, impact: v.impact, help: v.help, nodes: v.nodes.slice(0, 4).map((n) => n.target.join(' ') + ' :: ' + (n.failureSummary || '').split('\n').slice(1, 2).join('')) })
  const serious = res.violations.filter((v) => v.impact === 'serious' || v.impact === 'critical')
  if (!REPORT_ONLY)
    check(serious.length === 0, `${name}: ciddi/kritik erişilebilirlik bulgusu yok` + (serious.length ? '\n' + JSON.stringify(serious.map((v) => ({ id: v.id, nodes: v.nodes.map((n) => n.target.join(' ')).slice(0, 5) })), null, 1) : ''))
  else console.log(`  ${name}: ${res.violations.length} bulgu`)
}

async function codeFor(email) {
  for (let i = 0; i < 40; i++) {
    const list = await (await fetch(`${MAILPIT}/api/v1/messages?limit=200`)).json()
    const msg = list.messages.find((m) => m.To.some((x) => x.Address === email) && /doğrulama kodunuz|verification code/i.test(m.Subject))
    if (msg) return (await (await fetch(`${MAILPIT}/api/v1/message/${msg.ID}`)).json()).Text.match(/\b(\d{6})\b/)[1]
    await new Promise((r) => setTimeout(r, 400))
  }
  throw new Error('Doğrulama kodu gelmedi')
}

async function setup() {
  const c = await createClinicViaApi('erisim')
  const t = c.admin
  const s = await call(t, 'GET', '/api/v1/clinic/settings')
  await call(t, 'PUT', '/api/v1/clinic/settings', {
    ...s, phone: '0216 555 00 11', email: 'info@klinik.example', address: 'Moda Cd. No: 12', city: 'İstanbul', district: 'Kadıköy',
    latitude: 40.98, longitude: 29.03, onlineBookingMinLeadHours: 2,
  })
  await call(t, 'PUT', '/api/v1/clinic/page', {
    tagline: L('Aile diş kliniği', 'Family dental clinic'), about: L('Kliniğimiz Moda’da hizmet veriyor.', 'Our clinic is in Moda.'),
    seoTitle: L(''), seoDescription: L(''), showMap: true,
  })
  await upload(t, '/api/v1/clinic/page/logo', 'logo.png')
  await upload(t, '/api/v1/clinic/page/cover', 'cover.jpg')
  await upload(t, '/api/v1/clinic/page/gallery', 'gallery-1.jpg', { captionTr: 'Bekleme alanı', captionEn: 'Waiting area' })
  await upload(t, '/api/v1/clinic/page/gallery', 'gallery-2.jpg', { captionTr: 'Tedavi ünitesi', captionEn: 'Treatment unit' })
  await call(t, 'POST', '/api/v1/clinic/page/faqs', { question: L('Otopark var mı?', 'Is there parking?'), answer: L('Yakında otopark var.', 'There is parking nearby.'), isActive: true })
  await call(t, 'POST', '/api/v1/clinic/page/publish', { publish: true })
  for (const [i, name] of ['Elif Kaya', 'Can Demir'].entries()) {
    const d = await call(t, 'POST', '/api/v1/clinic/dentists', {
      userId: null, fullName: name, title: 'Dt.', specialty: L('Endodonti', 'Endodontics'), isBookableOnline: true, isVisibleOnPage: true,
      displayOrder: i, isActive: true, treatmentTypeIds: null,
    })
    await call(t, 'PUT', `/api/v1/clinic/dentists/${d.id}/schedule`,
      WEEK.map((dayOfWeek) => ({ dayOfWeek, working: [{ start: '09:00:00', end: '18:00:00' }], breaks: [] })))
  }
  return c
}

/** Klavyeyle bir sonraki odak; odaklanan öğenin görünür odak göstergesi var mı (outline veya box-shadow). */
async function focusInfo(page) {
  return page.evaluate(() => {
    const el = document.activeElement
    if (!el || el === document.body) return null
    const cs = getComputedStyle(el)
    const visible = (cs.outlineStyle !== 'none' && parseFloat(cs.outlineWidth) > 0) || (cs.boxShadow && cs.boxShadow !== 'none')
    const label = (el.getAttribute('aria-label') || el.textContent || el.getAttribute('name') || el.id || el.tagName).trim().slice(0, 40)
    return { tag: el.tagName.toLowerCase(), label, visible, testid: el.getAttribute('data-testid'), id: el.id, date: el.getAttribute('data-date'),
      disabled: el.disabled === true }
  })
}

/** Odak `pred`i sağlayan öğeye gelene kadar Tab'a basar (en fazla `max`); yol boyunca odak görünürlüğünü toplar. */
async function tabTo(page, pred, invisible, max = 80) {
  for (let i = 0; i < max; i++) {
    await page.keyboard.press('Tab')
    const f = await focusInfo(page)
    if (f && !f.visible) invisible.add(`${f.tag} "${f.label}"`)
    if (f && pred(f)) return f
  }
  throw new Error('Klavyeyle ulaşılamadı')
}

run('Erişilebilirlik (hasta tarafı)', async () => {
  const c = await setup()
  const browser = await chromium.launch()
  const findings = []

  // ------------------------------------------------------------ axe: masaüstü TR + mobil EN
  for (const { tag, lang, opts } of [
    { tag: 'masaustu-tr', lang: 'tr', opts: { viewport: { width: 1280, height: 900 } } },
    { tag: 'mobil-en', lang: 'en', opts: { ...devices['iPhone 13'] } },
  ]) {
    const ctx = await browser.newContext(opts)
    const page = await ctx.newPage()
    const seen = watchErrors(page)
    const q = lang === 'en' ? '?lang=en' : ''
    await page.goto(`${WEB}/klinik/${c.slug}${q}`)
    await page.waitForSelector('.pp-hero h1')
    await scan(page, `${tag} tanıtım sayfası`, findings)
    await page.locator('.pp-gallery button').first().click()
    await page.waitForSelector('dialog[open]')
    await scan(page, `${tag} galeri büyütme`, findings)
    await page.keyboard.press('Escape')
    await page.goto(`${WEB}/klinik/${c.slug}/kvkk${q}`)
    await page.waitForSelector('.legal-text')
    await scan(page, `${tag} KVKK sayfası`, findings)

    await page.goto(`${WEB}/klinik/${c.slug}/randevu${q}`)
    await page.waitForSelector('[data-testid=bk-step-1]')
    await scan(page, `${tag} randevu 1 (işlem)`, findings)
    await page.click('[data-testid=bk-assist-toggle]')
    await page.check('[data-testid=bk-assist-explicit]')
    await page.waitForSelector('[data-testid=bk-assist-complaint]')
    await scan(page, `${tag} randevu 1 (şikâyet paneli)`, findings)
    await page.uncheck('[data-testid=bk-assist-explicit]')
    await page.locator('[data-testid=bk-treatment]').first().click()
    await page.waitForSelector('[data-testid=bk-step-2]')
    await scan(page, `${tag} randevu 2 (hekim)`, findings)
    await page.click('[data-testid=bk-dentist-any]')
    await page.waitForSelector('[data-testid=bk-time]')
    await scan(page, `${tag} randevu 3 (saat)`, findings)
    await page.locator('[data-testid=bk-days] button:not([disabled])').nth(3).click()
    await page.locator('[data-testid=bk-time]').nth(1).click()
    await page.waitForSelector('[data-testid=bk-step-4]:visible')
    await page.click('[data-testid=bk-send-code]') // boş form: hata mesajları
    await page.waitForTimeout(300)
    await scan(page, `${tag} randevu 4 (bilgiler + hatalar)`, findings)
    const email = `erisim-${tag}-${Date.now()}@example.com`
    await page.fill('#bk-name', 'Ayşe Işık')
    await page.fill('#bk-phone', '0532 111 22 33')
    await page.fill('#bk-email', email)
    await page.check('[data-testid=bk-notice]')
    await page.locator('[data-testid=bk-read-notice] summary').click()
    await page.click('[data-testid=bk-send-code]')
    await page.waitForSelector('[data-testid=bk-code-step]')
    await scan(page, `${tag} randevu 4 (kod)`, findings)
    await page.fill('#bk-code', await codeFor(email))
    await page.click('[data-testid=bk-confirm]')
    await page.waitForSelector('[data-testid=bk-done]')
    await scan(page, `${tag} randevu sonucu`, findings)
    await page.click('[data-testid=bk-manage]')
    await page.waitForSelector('[data-testid=mg-card]')
    await scan(page, `${tag} randevu yönetimi`, findings)
    await page.click('[data-testid=mg-reschedule]')
    await page.waitForSelector('[data-testid=mg-reschedule-card] [data-testid=bk-time]')
    await scan(page, `${tag} yönetim: saat değiştir`, findings)
    await page.reload()
    await page.waitForSelector('[data-testid=mg-card]')
    await page.click('[data-testid=mg-cancel]')
    await page.waitForSelector('[data-testid=mg-cancel-card]')
    await scan(page, `${tag} yönetim: iptal`, findings)
    await page.goto(`${WEB}/randevu/gecersiz${q}`)
    await page.waitForLoadState('networkidle')
    await scan(page, `${tag} geçersiz bağlantı`, findings)
    await page.goto(`${WEB}/klinik/olmayan-klinik${q}`)
    await page.waitForLoadState('networkidle')
    await scan(page, `${tag} bulunamadı`, findings)
    await page.goto(`${WEB}/hatirlatma-iptal${q}#t=gecersiz`)
    await page.waitForSelector('[data-testid=unsub-invalid]')
    await scan(page, `${tag} hatırlatma vazgeçme: geçersiz`, findings)
    await page.route('**/api/v1/public/reminders/unsubscribe', (r) => r.fulfill({ json: { clinicName: 'Gülümseme Diş Kliniği', clinicPhone: '0216 555 00 11' } }))
    await page.goto('about:blank')
    await page.goto(`${WEB}/hatirlatma-iptal${q}#t=ornek`)
    await page.waitForSelector('[data-testid=unsub-done]')
    await scan(page, `${tag} hatırlatma vazgeçme: tamam`, findings)
    await page.unroute('**/api/v1/public/reminders/unsubscribe')
    await page.route('**/api/v1/public/surveys', (r) => r.request().method() === 'GET'
      ? r.fulfill({ json: { clinicName: 'Gülümseme Diş Kliniği', dentistName: 'Dt. Elif Kaya', appointmentStartUtc: '2027-01-11T07:30:00Z', timeZoneId: 'Europe/Istanbul', language: 'Tr' } })
      : r.fulfill({ json: { clinicName: 'Gülümseme Diş Kliniği' } }))
    await page.goto('about:blank')
    await page.goto(`${WEB}/anket${q}#t=ornek`)
    await page.waitForSelector('[data-testid=sv-form]')
    await page.click('[data-testid=sv-submit]') // puan hatası görünürken de taranır
    await page.waitForSelector('#sv-score-err')
    await scan(page, `${tag} anket: form`, findings)
    await page.click('[data-testid=sv-score-5]')
    await page.click('[data-testid=sv-submit]')
    await page.waitForSelector('[data-testid=sv-done]')
    await scan(page, `${tag} anket: tamam`, findings)
    await page.unroute('**/api/v1/public/surveys')
    // Veri silme talebi sayfası (4.3): onay hatası görünürken ve "alındı" durumunda
    let drCreated = false
    await page.route('**/api/v1/public/data-requests', (r) => {
      if (r.request().method() === 'POST') drCreated = true
      return r.fulfill({ json: { clinicName: 'Gülümseme Diş Kliniği', clinicPhone: '0216 555 00 11', language: 'Tr',
        status: drCreated ? 'Received' : null, requestedAtUtc: drCreated ? '2026-12-22T09:00:00Z' : null } })
    })
    await page.goto('about:blank')
    await page.goto(`${WEB}/veri-silme${q}#t=ornek`)
    await page.waitForSelector('[data-testid=dr-form]')
    await page.click('[data-testid=dr-submit]')
    await page.waitForSelector('#dr-confirm-error')
    await scan(page, `${tag} veri silme talebi: form`, findings)
    await page.check('#dr-confirm')
    await page.click('[data-testid=dr-submit]')
    await page.waitForSelector('[data-testid=dr-received]')
    await scan(page, `${tag} veri silme talebi: alındı`, findings)
    await page.unroute('**/api/v1/public/data-requests')
    check(seen.errors.length === 0, `${tag}: konsol hatası yok ${JSON.stringify(seen.errors)}`)
    await ctx.close()
  }

  // ------------------------------------------------------------ klavye: atla bağlantısı + randevu akışı yalnızca klavyeyle
  {
    const page = await browser.newPage({ viewport: { width: 1280, height: 900 }, deviceScaleFactor: 2 })
    const seen = watchErrors(page)
    const invisible = new Set()
    const steps = []
    const focusAfter = async (label) => {
      // Odak taşıma render sonrası yapılır: kısa süre beklenir, sonra ölçülür (hâlâ body ise null kalır ve denetim düşer).
      await page.waitForFunction(() => document.activeElement && document.activeElement !== document.body, null, { timeout: 2000 }).catch(() => {})
      steps.push(`${label}: ${JSON.stringify(await focusInfo(page))}`)
    }
    await page.goto(`${WEB}/klinik/${c.slug}`)
    await page.waitForSelector('.pp-hero h1')
    await page.keyboard.press('Tab')
    const skip = await focusInfo(page)
    check(skip && skip.label === 'İçeriğe geç' && skip.visible, 'ilk Tab: görünür "İçeriğe geç" bağlantısı')
    check(await page.locator('.skip-link').evaluate((e) => e.getBoundingClientRect().top >= 0), 'atla bağlantısı odakta ekranda')
    await page.screenshot({ path: out('klavye-1-atla-baglantisi') })
    await page.keyboard.press('Enter')
    check(await page.evaluate(() => document.activeElement?.tagName === 'MAIN'), 'atla bağlantısı odağı ana içeriğe taşıdı')
    check(new URL(page.url()).hash === '', 'atla bağlantısı adrese # eklemedi')

    await page.reload()
    await page.waitForSelector('.pp-hero h1')
    await tabTo(page, (f) => f.testid === 'book-cta', invisible)
    await page.keyboard.press('Enter')
    await page.waitForSelector('[data-testid=bk-step-1]')
    await tabTo(page, (f) => f.testid === 'bk-treatment', invisible)
    await page.screenshot({ path: out('klavye-2-tedavi-odakta') })
    await page.keyboard.press('Enter')
    await page.waitForSelector('[data-testid=bk-step-2]')
    await focusAfter('adım 2')
    await tabTo(page, (f) => f.testid === 'bk-dentist-any', invisible)
    await page.keyboard.press('Enter')
    await page.waitForSelector('[data-testid=bk-time]')
    await focusAfter('adım 3')
    // Değişiklik süresinin dışında kalsın: 4. müsait güne kadar ilerle.
    let enabledDays = 0
    await tabTo(page, (f) => !!f.date && !f.disabled && ++enabledDays === 4, invisible)
    await page.keyboard.press('Enter')
    await tabTo(page, (f) => f.testid === 'bk-time', invisible)
    await page.screenshot({ path: out('klavye-3-saat-odakta') })
    await page.keyboard.press('Enter')
    await page.waitForSelector('[data-testid=bk-step-4]:visible')
    await focusAfter('adım 4')
    const email = `klavye-${Date.now()}@example.com`
    await tabTo(page, (f) => f.id === 'bk-name', invisible)
    await page.keyboard.type('Klavye Kullanıcısı')
    await tabTo(page, (f) => f.id === 'bk-phone', invisible)
    await page.keyboard.type('0532 111 22 33')
    await tabTo(page, (f) => f.id === 'bk-email', invisible)
    await page.keyboard.type(email)
    await tabTo(page, (f) => f.testid === 'bk-notice', invisible)
    await page.keyboard.press('Space')
    check(await page.isChecked('[data-testid=bk-notice]'), 'aydınlatma onayı boşluk tuşuyla işaretlendi')
    await tabTo(page, (f) => f.testid === 'bk-send-code', invisible)
    await page.keyboard.press('Enter')
    await page.waitForSelector('[data-testid=bk-code-step]')
    await focusAfter('kod adımı')
    await tabTo(page, (f) => f.id === 'bk-code', invisible)
    await page.keyboard.type(await codeFor(email))
    await tabTo(page, (f) => f.testid === 'bk-confirm', invisible)
    await page.keyboard.press('Enter')
    await page.waitForSelector('[data-testid=bk-done]')
    await focusAfter('sonuç')
    check(true, 'randevu yalnızca klavyeyle tamamlandı')
    check(steps.every((x) => !x.endsWith(': null')), 'adım geçişlerinde odak kaybolmuyor (yeni adımın başlığına taşınıyor)\n   ' + steps.join('\n   '))
    check(invisible.size === 0, 'her odak durağında görünür odak göstergesi var ' + JSON.stringify([...invisible]))
    check(seen.errors.length === 0, 'klavye akışı: konsol hatası yok')
    await page.close()
  }

  if (REPORT_ONLY) report(findings)
  await browser.close()
})
