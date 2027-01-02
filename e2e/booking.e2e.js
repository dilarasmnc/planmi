// Hasta online randevu akışı (3.5): tanıtım sayfasından "Randevu Al" → işlem → hekim / "fark etmez" → tarih-saat → bilgiler +
// KVKK + e-posta kodu → sonuç → yönetim bağlantısı (saat değiştir, iptal). Mobil + masaüstü, TR + EN, her adımın ekran görüntüsü.
// Hata durumları: eksik bilgi / aydınlatma onayı, yanlış kod (kalan hak), seçilen saat bu arada doldu (kod korunur),
// yeni KVKK sürümü (onaylar sıfırlanır), süresi dolan kod ve hasta başına randevu sınırı (sunucu yanıtı taklit edilerek),
// tedavi kartından gelince tedavi önceden seçili, açık rıza olmadan şikâyet alanı kapalı.
const { chromium, devices } = require('playwright')
const { WEB, MAILPIT, check, shot, call, createClinicViaApi, login, watchErrors, run } = require('./lib')

const out = (n) => shot('booking', n)
const L = (tr, en = null) => ({ tr, en })
const WEEK = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']

async function setup() {
  const c = await createClinicViaApi('randevu')
  const t = c.admin
  const s = await call(t, 'GET', '/api/v1/clinic/settings')
  await call(t, 'PUT', '/api/v1/clinic/settings', {
    ...s, phone: '0216 555 00 11', email: 'info@gulumseme.example', address: 'Moda Cd. No: 12', city: 'İstanbul', district: 'Kadıköy',
    onlineBookingMinLeadHours: 2, onlineBookingMaxDaysAhead: 60,
  })
  await call(t, 'PUT', '/api/v1/clinic/page', {
    tagline: L('Aile diş kliniği', 'Family dental clinic'), about: L('Kliniğimiz 2010’dan beri Moda’da.', 'Our clinic has served Moda since 2010.'),
    seoTitle: L(''), seoDescription: L(''), showMap: false,
  })
  await call(t, 'POST', '/api/v1/clinic/page/publish', { publish: true })
  const dentists = []
  for (const [i, [name, spec]] of [['Elif Kaya', L('Ortodonti', 'Orthodontics')], ['Can Demir', L('Endodonti', 'Endodontics')]].entries()) {
    const d = await call(t, 'POST', '/api/v1/clinic/dentists', {
      userId: null, fullName: name, title: 'Dt.', specialty: spec, isBookableOnline: true, isVisibleOnPage: true, displayOrder: i, isActive: true, treatmentTypeIds: null,
    })
    // Her gün 09:00–18:00 (testin hangi gün çalıştığından bağımsız boş saat olsun).
    await call(t, 'PUT', `/api/v1/clinic/dentists/${d.id}/schedule`,
      WEEK.map((dayOfWeek) => ({ dayOfWeek, working: [{ start: '09:00:00', end: '18:00:00' }], breaks: [{ start: '12:30:00', end: '13:30:00' }] })))
    dentists.push(d.id)
  }
  const types = await call(t, 'GET', '/api/v1/clinic/treatment-types')
  const exam = types.find((x) => x.name.tr === 'Muayene')
  return { ...c, dentists, exam }
}

/** Mailpit'ten adrese giden son doğrulama kodunu okur (konu satırında kod yok; yalnızca gövdede). */
async function codeFor(email, after = 0) {
  for (let i = 0; i < 40; i++) {
    const list = await (await fetch(`${MAILPIT}/api/v1/messages?limit=200`)).json()
    const msgs = list.messages.filter((m) => m.To.some((x) => x.Address === email) && /doğrulama kodunuz|verification code/i.test(m.Subject))
    if (msgs.length > after) {
      const msg = msgs[0]
      check(!/\d{6}/.test(msg.Subject), `kod e-posta konu satırında yok ("${msg.Subject}")`)
      const full = await (await fetch(`${MAILPIT}/api/v1/message/${msg.ID}`)).json()
      return { code: full.Text.match(/\b(\d{6})\b/)[1], count: msgs.length }
    }
    await new Promise((r) => setTimeout(r, 400))
  }
  throw new Error('Doğrulama kodu gelmedi: ' + email)
}

const tx = (lang, tr, en) => (lang === 'en' ? en : tr)
const noOverflow = (p) => p.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)

/** Tek bir tam akış: ekran görüntüleri `booking-{tag}-N-adim.png`. Dönüş: yönetim sayfasındaki sayfa. */
/** Her senaryoda ayrı hasta adı: personel takviminde hangi randevunun hangi senaryodan geldiği bulunur. */
const PATIENT = { 'mobil-tr': 'Ayşe Işık', 'mobil-en': 'Jane Smith', 'masaustu-tr': 'Zeynep Öztürk', 'masaustu-en': 'John Brown' }

async function fullFlow(browser, c, { tag, lang, mobile }) {
  const ctx = await browser.newContext(mobile ? { ...devices['iPhone 13'], locale: 'en-US' } : { viewport: { width: 1280, height: 860 }, deviceScaleFactor: 2, locale: 'en-US' })
  const page = await ctx.newPage()
  const seen = watchErrors(page)
  await page.goto(`${WEB}/klinik/${c.slug}${lang === 'en' ? '?lang=en' : ''}`)
  await page.waitForSelector('.pp-hero h1')
  await page.click(mobile ? '[data-testid=book-cta-mobile]' : '[data-testid=book-cta]')

  // 1) İşlem
  await page.waitForSelector('[data-testid=bk-step-1]')
  check(new URL(page.url()).pathname === `/klinik/${c.slug}/randevu`, `${tag}: "Randevu Al" akışı açtı`)
  check(await page.locator('[data-testid=bk-emergency]').isVisible(), `${tag}: acil durum için telefon notu`)
  check(!(await page.content()).match(/price|fiyat|₺/i), `${tag}: fiyat yok`)
  const step1 = await page.locator('[data-testid=bk-step-1]').innerText()
  check(step1.includes(tx(lang, 'Hangi tedavi için', 'Which treatment')) && !/işlem|randevu tür|appointment type/i.test(step1), `${tag}: hasta tarafında tek terim "Tedavi / Treatment"`)
  check(!(await page.locator('[data-testid=bk-assist-explicit]').isVisible()), `${tag}: şikâyet paneli kapalı geliyor`)
  await page.click('[data-testid=bk-assist-toggle]')
  check(await page.locator('[data-testid=bk-assist-locked]').isVisible() && await page.locator('[data-testid=bk-ai-consent]').count() === 0
    && await page.locator('[data-testid=bk-assist-complaint]').count() === 0, `${tag}: açık rıza yokken şikâyet ve AI onayı kapalı`)
  // Rıza istenmeden önce aydınlatma ve açık rıza metinleri 1. adımda okunabilir (kutudan ÖNCE)
  check(await page.evaluate(() => {
    const n = document.querySelector('[data-testid=bk-assist-read-notice]'), b = document.querySelector('[data-testid=bk-assist-explicit]')
    return !!n && !!b && !!(n.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING)
  }), `${tag}: 1. adımda aydınlatma metni bağlantısı rıza kutusundan önce`)
  await page.locator('[data-testid=bk-assist-read-notice] summary').click()
  await page.waitForSelector('[data-testid=bk-assist-read-notice] .legal-text')
  check((await page.locator('[data-testid=bk-assist-read-notice] .legal-text').textContent()).length > 200, `${tag}: 1. adımda aydınlatma metni açılıyor`)
  await page.locator('[data-testid=bk-assist-read-notice] summary').click()
  await page.click('[data-testid=bk-assist-toggle]')
  check(await noOverflow(page), `${tag}: yatay taşma yok (adım 1)`)
  await page.screenshot({ path: out(`${tag}-1-islem`), fullPage: !mobile })
  await page.locator('[data-testid=bk-treatment]', { hasText: tx(lang, 'Muayene', 'Examination') }).click()

  // 2) Hekim
  await page.waitForSelector('[data-testid=bk-step-2]')
  check(await page.locator('[data-testid=bk-dentist]').count() === 2, `${tag}: iki hekim + "fark etmez"`)
  await page.screenshot({ path: out(`${tag}-2-hekim`), fullPage: !mobile })
  await page.click('[data-testid=bk-dentist-any]')

  // 3) Tarih/saat
  await page.waitForSelector('[data-testid=bk-time]')
  check(await noOverflow(page), `${tag}: yatay taşma yok (adım 3)`)
  const times = await page.locator('[data-testid=bk-time] > span').allTextContents()
  check(times.every((x) => /^\d{2}:\d{2}$/.test(x)), `${tag}: saatler 24 saat SS:dd`)
  const tzNote = await page.locator('.bk-tz').textContent()
  check(tzNote === tx(lang, 'Saatler klinik saatine göredir.', "Times are shown in the clinic's local time.") && !/Europe|Istanbul/.test(tzNote),
    `${tag}: saat dilimi notunda teknik ad yok`)
  const days = await page.locator('.bk-day-date').allTextContents()
  check(days.length > 5 && days.every((d) => (lang === 'en' ? /^\d{1,2} [A-Z][a-z]{2}$/ : /^\d{1,2} (Oca|Şub|Mar|Nis|May|Haz|Tem|Ağu|Eyl|Eki|Kas|Ara)$/).test(d)), `${tag}: gün düğmesi "29 Ara" biçiminde (${days[0]})`)
  check(await page.locator('.bk-time small').evaluateAll((e) => e.length > 0 && e.every((x) => x.scrollWidth <= x.clientWidth + 1)), `${tag}: saatin altındaki hekim adı kesilmiyor`)
  // Birkaç gün sonrası: değişiklik süresi (24 saat) dolmamış olsun.
  await page.locator('[data-testid=bk-days] button:not([disabled])').nth(3).click()
  await page.screenshot({ path: out(`${tag}-3-saat`), fullPage: !mobile })
  await page.locator('[data-testid=bk-time]').nth(2).click()

  // 4) Bilgiler + KVKK
  await page.waitForSelector('[data-testid=bk-step-4]:visible')
  check(await page.locator('[data-testid=bk-complaint-locked]').isVisible() && await page.locator('#bk-complaint').count() === 0,
    `${tag}: açık rıza olmadan şikâyet alanı kapalı`)
  check(await page.locator('[data-testid=bk-checkup]').count() === 0, `${tag}: kontrol hatırlatması klinikte kapalıyken onay kutusu sunulmuyor`)
  check(await page.locator('[data-testid=bk-deadline-warning]').count() === 0, `${tag}: süre dışındaki saatte iptal süresi uyarısı yok`)
  await page.screenshot({ path: out(`${tag}-4-bilgiler`), fullPage: !mobile })
  const email = `hasta-${tag}-${Date.now()}@example.com`
  await page.fill('#bk-name', PATIENT[tag])
  await page.fill('#bk-phone', '0532 111 22 33')
  await page.fill('#bk-email', email)
  await page.check('[data-testid=bk-notice]')
  await page.check('[data-testid=bk-explicit]')
  await page.fill('#bk-complaint', tx(lang, 'Sol alt dişimde soğuğa hassasiyet var', 'My lower left tooth is sensitive to cold'))
  await page.locator('[data-testid=bk-read-notice] summary').click()
  await page.waitForSelector('[data-testid=bk-read-notice] .legal-text')
  await page.screenshot({ path: out(`${tag}-4b-kvkk`), fullPage: !mobile })
  await page.locator('[data-testid=bk-read-notice] summary').click()
  await page.click('[data-testid=bk-send-code]')

  // 4c) Kod
  await page.waitForSelector('[data-testid=bk-code-step]')
  check((await page.locator('[data-testid=bk-resend]').textContent()).match(/\d+/), `${tag}: yeniden gönderim için geri sayım`)
  const { code } = await codeFor(email)
  check(await page.getAttribute('#bk-code', 'autocomplete') === 'one-time-code' && await page.getAttribute('#bk-code', 'inputmode') === 'numeric',
    `${tag}: kod alanı one-time-code + sayısal klavye`)
  await page.fill('#bk-code', code)
  await page.locator('[data-testid=bk-code-step]').scrollIntoViewIfNeeded()
  await page.screenshot({ path: out(`${tag}-5-kod`), fullPage: !mobile })
  await page.click('[data-testid=bk-confirm]')

  // Sonuç
  await page.waitForSelector('[data-testid=bk-done]')
  check(await noOverflow(page), `${tag}: yatay taşma yok (sonuç)`)
  await page.screenshot({ path: out(`${tag}-6-sonuc`), fullPage: !mobile })
  check(seen.errors.length === 0, `${tag}: konsol hatası yok ${JSON.stringify(seen.errors)}`)
  return { ctx, page, email }
}

const DISCLAIMER = {
  tr: 'Bu bir tanı değildir, yalnızca uygun randevu türünü seçmenize yardımcı olur. Kesin değerlendirmeyi hekiminiz yapar.',
  en: 'This is not a diagnosis; it only helps you choose a suitable appointment type. Your dentist makes the final assessment.',
}
const AI_CONSENT = {
  tr: 'Şikâyetimin, uygun randevu türünü önermek amacıyla yurt dışındaki bir yapay zekâ hizmetine gönderilmesine onay veriyorum.',
  en: 'I consent to my complaint being sent to an artificial intelligence service abroad to suggest a suitable appointment type.',
}

/** 3.6: adım 1'de şikâyet + AI önerisi (sahte sağlayıcı), acil uyarısı (AI onayı olmadan da), AI kesintisinde elle seçim. */
async function aiScenarios(browser, c, { tag, lang, mobile }) {
  const ctx = await browser.newContext(mobile ? { ...devices['iPhone 13'], locale: 'en-US' } : { viewport: { width: 1280, height: 860 }, deviceScaleFactor: 2, locale: 'en-US' })
  const page = await ctx.newPage()
  const seen = watchErrors(page)
  const sent = []
  page.on('request', (r) => { if (r.url().includes('/complaint-check')) sent.push(JSON.parse(r.postData())) })
  const open = async () => {
    await page.goto(`${WEB}/klinik/${c.slug}/randevu${lang === 'en' ? '?lang=en' : ''}`)
    await page.waitForSelector('[data-testid=bk-step-1]')
  }
  const shot = (n) => page.screenshot({ path: out(`${tag}-ai-${n}`), fullPage: !mobile })

  // 1) Öneri: açık rıza → şikâyet → AI onayı (varsayılan işaretsiz) → öner
  await open()
  await page.click('[data-testid=bk-assist-toggle]')
  await page.check('[data-testid=bk-assist-explicit]')
  check(!(await page.isChecked('[data-testid=bk-ai-consent]')), `${tag}: AI onay kutusu varsayılan işaretsiz`)
  check((await page.locator('label:has([data-testid=bk-ai-consent])').textContent()).includes(AI_CONSENT[lang]), `${tag}: AI onay metni birebir`)
  check((await page.locator('[data-testid=bk-ai-disclaimer]').textContent()) === DISCLAIMER[lang], `${tag}: uyarı metni birebir ve görünür`)
  await page.fill('[data-testid=bk-assist-complaint]', tx(lang, 'Dolgum düştü, soğuk suya hassasiyet var. Tel: 0532 111 22 33',
    'My filling fell out and the tooth is sensitive to cold. Phone: 0532 111 22 33'))
  await page.check('[data-testid=bk-ai-consent]')
  await shot('1-sikayet')
  await page.click('[data-testid=bk-assist-submit]')
  await page.waitForSelector('[data-testid=bk-suggestion]')
  check((await page.locator('.bk-suggestion-name').textContent()) === tx(lang, 'Dolgu', 'Filling'), `${tag}: öneri kliniğin listesinden (Dolgu)`)
  check((await page.locator('[data-testid=bk-suggestion] .bk-disclaimer').textContent()) === DISCLAIMER[lang], `${tag}: öneride uyarı metni`)
  check((await page.locator('[data-testid=bk-treatment][data-suggested]').textContent()).includes(tx(lang, 'Dolgu', 'Filling')), `${tag}: önerilen kart vurgulu`)
  check(await page.locator('[data-testid=bk-treatment]').count() > 1, `${tag}: elle seçim için tüm tedaviler listede`)
  check(await page.locator('[data-testid=bk-emergency-alert]').count() === 0, `${tag}: rutin şikâyette acil uyarısı yok`)
  check(sent.at(-1).aiTransfer === true && sent.at(-1).explicitConsent === true, `${tag}: istek AI onayıyla gitti`)
  if (mobile) await page.locator('[data-testid=bk-suggestion]').scrollIntoViewIfNeeded()
  await shot('2-oneri')
  await page.click('[data-testid=bk-use-suggestion]')
  await page.waitForSelector('[data-testid=bk-step-2]')
  check((await page.locator('[data-testid=bk-chosen-treatment]').textContent()).includes(tx(lang, 'Dolgu', 'Filling')), `${tag}: öneriyle devam → Dolgu seçili`)
  // Adım 4: açık rıza ve şikâyet taşınır, AI gönderimi belirtilir
  await page.click('[data-testid=bk-dentist-any]')
  await page.locator('[data-testid=bk-days] button:not([disabled])').nth(3).click()
  await page.locator('[data-testid=bk-time]').first().click()
  await page.waitForSelector('[data-testid=bk-step-4]:visible')
  check(await page.isChecked('[data-testid=bk-explicit]') && (await page.inputValue('#bk-complaint')).startsWith(tx(lang, 'Dolgum düştü', 'My filling')),
    `${tag}: adım 4'te açık rıza ve şikâyet korunuyor`)
  check(await page.locator('[data-testid=bk-ai-sent]').isVisible(), `${tag}: adım 4'te AI gönderimi bildiriliyor`)

  // 2) Acil: AI onayı YOK, "Devam et" → sunucuda acil kontrolü, telefon
  await open()
  await page.click('[data-testid=bk-assist-toggle]')
  await page.check('[data-testid=bk-assist-explicit]')
  await page.fill('[data-testid=bk-assist-complaint]', tx(lang, 'Dün düştüm, ön dişim kırıldı ve diş etim kanıyor', 'I fell yesterday, my front tooth broke and my gum is bleeding'))
  await page.click('[data-testid=bk-assist-submit]')
  await page.waitForSelector('[data-testid=bk-emergency-alert]')
  check(sent.at(-1).aiTransfer === false, `${tag}: AI onayı yokken istek aiTransfer=false`)
  check(await page.locator('[data-testid=bk-emergency-call]').getAttribute('href') === 'tel:02165550011', `${tag}: acil uyarısında klinik telefonu`)
  check((await page.locator('[data-testid=bk-ai-status]').getAttribute('data-status')) === 'NotRequested', `${tag}: AI onayı yok → öneri istenmedi`)
  check(await page.locator('[data-testid=bk-suggestion]').count() === 0, `${tag}: AI onayı yokken öneri yok`)
  if (mobile) await page.locator('[data-testid=bk-emergency-alert]').scrollIntoViewIfNeeded()
  await shot('3-acil-onaysiz')

  // 2b) Fırçalarken diş eti kanaması acil değil (onaylı); "ateşim yok" gibi olumsuzluk da tetiklemez
  await open()
  await page.click('[data-testid=bk-assist-toggle]')
  await page.check('[data-testid=bk-assist-explicit]')
  await page.fill('[data-testid=bk-assist-complaint]', tx(lang, 'Fırçalarken diş etim kanıyor, ateşim yok', 'My gums bleed when I brush, no fever'))
  await page.click('[data-testid=bk-assist-submit]')
  await page.waitForSelector('[data-testid=bk-ai-status]')
  check(await page.locator('[data-testid=bk-emergency-alert]').count() === 0, `${tag}: fırçalarken kanama + "ateşim yok" acil uyarısı göstermiyor`)

  // 3) AI kesintisi (sunucu "Unavailable" döner): elle seçim + acil uyarısı korunur
  await open()
  await page.route('**/booking/complaint-check', (r) => r.fulfill({ status: 200, contentType: 'application/json',
    body: JSON.stringify({ emergency: true, aiStatus: 'Unavailable', suggestedTreatmentTypeId: null }) }))
  await page.click('[data-testid=bk-assist-toggle]')
  await page.check('[data-testid=bk-assist-explicit]')
  await page.fill('[data-testid=bk-assist-complaint]', tx(lang, 'Yanağım çok şişti', 'My cheek is very swollen'))
  await page.check('[data-testid=bk-ai-consent]')
  await page.click('[data-testid=bk-assist-submit]')
  await page.waitForSelector('[data-testid=bk-ai-status][data-status=Unavailable]')
  check(await page.locator('[data-testid=bk-emergency-alert]').isVisible(), `${tag}: AI hatasında da acil uyarısı`)
  check(await page.locator('[data-testid=bk-treatment]').count() > 1, `${tag}: AI hatasında elle seçim listesi açık`)
  if (mobile) await page.locator('[data-testid=bk-emergency-alert]').scrollIntoViewIfNeeded()
  await shot('4-servis-hatasi')
  await page.unroute('**/booking/complaint-check')

  check(seen.errors.length === 0, `${tag}: AI senaryolarında konsol hatası yok ${JSON.stringify(seen.errors)}`)
  await ctx.close()
}

/** Butona basmadan doğrudan tedavi seçilirse de acil kontrolü çalışır; acil şikâyetle tamamlanan randevunun sonucunda uyarı. */
async function emergencyBooking(browser, c) {
  const ctx = await browser.newContext({ ...devices['iPhone 13'], locale: 'tr-TR' })
  const page = await ctx.newPage()
  await page.goto(`${WEB}/klinik/${c.slug}/randevu`)
  await page.waitForSelector('[data-testid=bk-step-1]')
  await page.click('[data-testid=bk-assist-toggle]')
  await page.check('[data-testid=bk-assist-explicit]')
  await page.fill('[data-testid=bk-assist-complaint]', 'Dayanılmaz ağrı var, ağrıdan uyuyamıyorum')
  const exam = page.locator('[data-testid=bk-treatment]', { hasText: 'Muayene' })
  await exam.click()
  await page.waitForSelector('[data-testid=bk-emergency-alert]')
  check(await page.locator('[data-testid=bk-step-1]').isVisible(), 'kontrol edilmemiş acil şikâyette tedavi seçimi önce uyarı gösterir')
  await exam.click()   // uyarıyı gördükten sonra yine de normal randevu
  await page.waitForSelector('[data-testid=bk-step-2]')
  await page.click('[data-testid=bk-dentist-any]')
  await page.locator('[data-testid=bk-days] button:not([disabled])').nth(5).click()
  await page.locator('[data-testid=bk-time]').nth(3).click()
  await page.waitForSelector('[data-testid=bk-step-4]:visible')
  const email = `acil-${Date.now()}@example.com`
  await page.fill('#bk-name', 'Zeynep Acar')
  await page.fill('#bk-phone', '0532 999 88 77')
  await page.fill('#bk-email', email)
  await page.check('[data-testid=bk-notice]')
  await page.click('[data-testid=bk-send-code]')
  await page.waitForSelector('[data-testid=bk-code-step]')
  await page.fill('#bk-code', (await codeFor(email)).code)
  await page.click('[data-testid=bk-confirm]')
  await page.waitForSelector('[data-testid=bk-done]')
  check(await page.locator('[data-testid=bk-done-emergency]').isVisible(), 'acil belirtili şikâyetle oluşan randevunun sonucunda uyarı + telefon')
  await page.screenshot({ path: out('mobil-tr-ai-5-sonuc-acil'), fullPage: true })
  await ctx.close()
}

async function panelSeesPatientChanges(browser, c, journeys) {
  const from = new Date().toISOString().slice(0, 10)
  const to = new Date(Date.now() + 40 * 864e5).toISOString().slice(0, 10)
  const all = await call(c.admin, 'GET', `/api/v1/clinic/appointments?from=${from}&to=${to}&includeCancelled=true`)
  const page = await browser.newPage({ viewport: { width: 1280, height: 900 }, deviceScaleFactor: 2 })
  const seen = watchErrors(page)
  await login(page, c.email, c.password)
  for (const j of journeys) {
    const a = all.find((x) => x.patientName === j.name)
    check(a && a.status === 'Cancelled' && a.source === 'Online', `${j.tag}: panel API'sinde hastanın iptal ettiği online randevu`)
    const day = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Istanbul' }).format(new Date(a.startUtc))
    await page.goto(`${WEB}/panel/calendar?date=${day}`)
    await page.waitForSelector('.cal-scroll')
    await page.waitForLoadState('networkidle')
    const block = page.locator(`[data-appointment-id="${a.id}"]`)
    check(await block.count() === 0, `${j.tag}: iptal edilen randevu takvimin varsayılan görünümünde yok`)
    await page.check('.cal-toggle input')
    await block.waitFor()
    check((await block.getAttribute('class')).includes('status-Cancelled') && (await block.getAttribute('title')).includes(j.name),
      `${j.tag}: "İptalleri göster" ile iptal olarak görünüyor`)
    await block.scrollIntoViewIfNeeded()
    // Aynı saatteki diğer senaryoların randevuları blokla üst üste gelebilir; doğrudan bu bloğu açıyoruz.
    await block.evaluate((b) => b.click())
    await page.waitForSelector('.modal')
    const modal = page.locator('.modal')
    const facts = modal.locator('dl.facts')
    const reason = j.noReason ? '' : `: ${j.lang === 'en' ? 'I am out of town' : 'Şehir dışındayım'}`
    await facts.locator('dd', { hasText: 'Hasta iptal etti' }).waitFor()
    check(await facts.locator('dd', { hasText: 'Hasta iptal etti' }).textContent() === `Hasta iptal etti${reason}`
      && !(await modal.textContent()).includes('patient.cancelled'), `${j.tag}: iptal gerekçesi okunur metin ("Hasta iptal etti${reason}")`)
    await page.selectOption('.topbar select', 'en')
    await facts.locator('dd', { hasText: 'Cancelled by the patient' }).waitFor()
    check(true, `${j.tag}: iptal gerekçesi İngilizce`)
    await page.selectOption('.topbar select', 'tr')
    await modal.locator('details summary').click()
    const history = await modal.locator('details').textContent()
    check(history.includes('Taşındı') && history.includes('→ İptal') && history.includes('Hasta / sistem'),
      `${j.tag}: geçmişte hastanın taşıması ve iptali`)
    if (j.tag === 'mobil-tr') await page.screenshot({ path: out('panel-iptal-yansidi') })
    await page.keyboard.press('Escape')
    await page.waitForSelector('.modal', { state: 'detached' })
  }
  check(seen.errors.length === 0, 'panel: konsol hatası yok ' + JSON.stringify(seen.errors))
  await page.close()
}

run('Hasta online randevu akışı', async () => {
  const c = await setup()
  const browser = await chromium.launch()

  // ---------------------------------------------------------------- tam akış: mobil/masaüstü × TR/EN
  const combos = [
    { tag: 'mobil-tr', lang: 'tr', mobile: true }, { tag: 'mobil-en', lang: 'en', mobile: true },
    { tag: 'masaustu-tr', lang: 'tr', mobile: false }, { tag: 'masaustu-en', lang: 'en', mobile: false },
  ]
  const journeys = []
  for (const combo of combos) {
    const { ctx, page, email } = await fullFlow(browser, c, combo)
    const { tag, lang, mobile } = combo
    check(await page.locator('#bk-done-h').textContent() === tx(lang, 'Randevunuz oluşturuldu', 'Your appointment is booked'), `${tag}: otomatik onayda "oluşturuldu"`)
    // Onay e-postası hastanın dilinde gitti
    const list = await (await fetch(`${MAILPIT}/api/v1/messages?limit=200`)).json()
    const booked = list.messages.find((m) => m.To.some((x) => x.Address === email) && !/kod|code/i.test(m.Subject))
    check(booked && booked.Subject.startsWith(tx(lang, 'Randevunuz onaylandı', 'Your appointment is confirmed')), `${tag}: onay e-postası hastanın dilinde`)
    // 4.1: görünen gönderici klinik adıyla ("{Klinik} · PlanMi"), yanıt adresi kliniğin e-postası; e-postadaki bağlantı kendi belirteciyle çalışır.
    const full = await (await fetch(`${MAILPIT}/api/v1/message/${booked.ID}`)).json()
    check(/^Gülümseme Diş Kliniği · \S/.test(full.From.Name), `${tag}: gönderen adı klinik adıyla ("${full.From.Name}")`)
    check(full.ReplyTo?.[0]?.Address === 'info@gulumseme.example', `${tag}: Reply-To kliniğin e-postası`)
    const html = full.HTML.replace(/&#(\d+);/g, (_, n) => String.fromCodePoint(Number(n))) // ü → &#252;
    const [clinicAt, bodyAt, brandAt] = ['>Gülümseme Diş Kliniği</div>', '<p>', '>PlanMi</div>'].map((x) => html.indexOf(x))
    check(clinicAt >= 0 && clinicAt < bodyAt && brandAt > bodyAt, `${tag}: e-postada üstte klinik adı, altta PlanMi`)
    if (mobile) {
      const link = full.Text.match(/(https?:\/\/\S+\/randevu\S*#t=[^\s]+)/)?.[1]
      check(!!link && !link.includes('/randevu/'), `${tag}: e-postada yönetim bağlantısı (#t=)`)
      const mail = await ctx.newPage()
      await mail.goto(link)
      await mail.waitForSelector('[data-testid=mg-card]')
      check(new URL(mail.url()).hash === '' && new URL(mail.url()).pathname === '/randevu', `${tag}: e-postadaki bağlantı açıldı, belirteç adresten silindi`)
      await mail.close()
    }

    // Yönetim: token adres çubuğundan kaldırılır
    await page.click('[data-testid=bk-manage]')
    await page.waitForSelector('[data-testid=mg-card]')
    check(new URL(page.url()).pathname === '/randevu', `${tag}: yönetim bağlantısının token'ı adres çubuğundan kaldırıldı`)
    check(await page.locator('[data-testid=mg-status]').textContent() === tx(lang, 'Onaylandı', 'Confirmed'), `${tag}: durum onaylı`)
    await page.screenshot({ path: out(`${tag}-7-yonetim`), fullPage: !mobile })

    if (tag !== 'masaustu-tr') {
      // Saat değiştir
      const before = await page.locator('[data-testid=mg-when]').textContent()
      await page.click('[data-testid=mg-reschedule]')
      await page.waitForSelector('[data-testid=mg-reschedule-card] [data-testid=bk-time]')
      check(!/Europe|Istanbul/.test(await page.locator('[data-testid=mg-reschedule-card] .bk-tz').textContent()), `${tag}: taşımada saat dilimi teknik adı yok`)
      // İlk müsait günün ilk saati her zaman 24 saatlik değişiklik süresinin içindedir → onaydan önce uyarı
      await page.locator('[data-testid=mg-reschedule-card] [data-testid=bk-days] button:not([disabled])').first().click()
      await page.locator('[data-testid=mg-reschedule-card] [data-testid=bk-time]').first().click()
      await page.waitForSelector('[data-testid=mg-reschedule-card] [data-testid=bk-deadline-warning]')
      check((await page.locator('[data-testid=bk-deadline-warning]').textContent()).includes(
        tx(lang, '24 saatten az kaldığı için online iptal veya değişiklik yapamayacaksınız', 'less than 24 hours away')), `${tag}: taşımada iptal süresi uyarısı`)
      if (mobile) await page.locator('[data-testid=bk-deadline-warning]').scrollIntoViewIfNeeded()
      await page.screenshot({ path: out(`${tag}-8a-tasima-sure-uyarisi`), fullPage: !mobile })
      await page.locator('[data-testid=mg-reschedule-card] [data-testid=bk-days] button:not([disabled])').nth(4).click()
      await page.locator('[data-testid=mg-reschedule-card] [data-testid=bk-time]').nth(5).click()
      await page.waitForSelector('[data-testid=mg-new-time]')
      check(await page.locator('[data-testid=bk-deadline-warning]').count() === 0, `${tag}: süre dışındaki yeni saatte uyarı kalktı`)
      await page.screenshot({ path: out(`${tag}-8-saat-degistir`), fullPage: !mobile })
      await page.click('[data-testid=mg-reschedule-confirm]')
      await page.waitForSelector('[data-testid=mg-done]')
      check(await page.locator('[data-testid=mg-when]').textContent() !== before, `${tag}: saat değişti`)
      // İptal
      await page.click('[data-testid=mg-cancel]')
      await page.waitForSelector('[data-testid=mg-cancel-card]')
      const noReason = tag === 'masaustu-en'
      if (!noReason) await page.fill('#mg-reason', tx(lang, 'Şehir dışındayım', 'I am out of town'))
      await page.screenshot({ path: out(`${tag}-9-iptal`), fullPage: !mobile })
      await page.click('[data-testid=mg-cancel-confirm]')
      await page.waitForSelector('[data-testid=mg-status].mg-cancelled')
      check(await page.locator('[data-testid=mg-status]').textContent() === tx(lang, 'İptal edildi', 'Cancelled'), `${tag}: iptal edildi`)
      check(await page.locator('[data-testid=mg-reschedule]').count() === 0, `${tag}: iptalden sonra değişiklik düğmesi yok`)
      const again = page.locator('[data-testid=mg-book-again]')
      check(await again.textContent() === tx(lang, 'Yeni randevu al', 'Book a new appointment')
        && await again.getAttribute('href') === `/klinik/${c.slug}/randevu${lang === 'en' ? '?lang=en' : ''}`, `${tag}: iptalden sonra "Yeni randevu al"`)
      await page.screenshot({ path: out(`${tag}-10-iptal-edildi`), fullPage: !mobile })
      // Sayfa yenilenince (token yalnızca bu sekmede) randevu yine görünür
      await page.reload()
      await page.waitForSelector('[data-testid=mg-card]')
      check(true, `${tag}: yenilemede yönetim sayfası açık kaldı`)
      journeys.push({ tag, lang, name: PATIENT[tag], noReason: tag === 'masaustu-en' })
    }
    await ctx.close()
  }

  // ---------------------------------------------------------------- 3.6 şikâyet + AI önerisi
  for (const combo of [{ tag: 'mobil-tr', lang: 'tr', mobile: true }, { tag: 'mobil-en', lang: 'en', mobile: true },
    { tag: 'masaustu-tr', lang: 'tr', mobile: false }, { tag: 'masaustu-en', lang: 'en', mobile: false }]) {
    await aiScenarios(browser, c, combo)
  }
  await emergencyBooking(browser, c)

  // ---------------------------------------------------------------- hata durumları (mobil TR)
  const ctx = await browser.newContext({ ...devices['iPhone 13'], locale: 'tr-TR' })
  const page = await ctx.newPage()
  const seen = watchErrors(page)

  // Tedavi kartından gelince tedavi önceden seçili (hekim adımından başlar)
  await page.goto(`${WEB}/klinik/${c.slug}`)
  await page.waitForSelector('.pp-hero h1')
  const examLink = page.locator(`[data-testid=book-treatment][data-treatment-id="${c.exam.id}"]`)
  await examLink.click()
  await page.waitForSelector('[data-testid=bk-step-2]')
  check((await page.locator('[data-testid=bk-chosen-treatment]').textContent()).includes('Muayene'), 'tedavi kartından: Muayene önceden seçili, hekim adımı açık')

  // Belirli hekim + saat seç; eksik bilgi ve aydınlatma onayı uyarıları
  await page.locator('[data-testid=bk-dentist]').first().click()
  await page.waitForSelector('[data-testid=bk-time]')
  const chosen = page.locator('[data-testid=bk-time]').nth(4)
  const chosenStart = await chosen.getAttribute('data-start')
  await chosen.click()
  await page.click('[data-testid=bk-send-code]')
  check(await page.locator('.bk-field-error').count() === 4, 'boş formda ad, telefon, e-posta ve aydınlatma onayı uyarısı')
  // İlk günün saatleri 24 saatlik değişiklik süresinin içinde: onaydan önce uyarı (klinik ayarındaki süreyle)
  const warn = page.locator('[data-testid=bk-deadline-warning]')
  check(await warn.isVisible() && (await warn.textContent()).includes('Bu randevuya 24 saatten az kaldığı için online iptal veya değişiklik yapamayacaksınız. Gerekirse kliniği arayın.'),
    'yakın saatte iptal/değişiklik süresi uyarısı')
  check(await warn.locator('a[href^="tel:"]').count() === 1, 'uyarıda klinik telefonu')
  await page.evaluate(() => window.scrollTo(0, 0))
  await page.screenshot({ path: out('hata-1-eksik-bilgi'), fullPage: true })

  const email = `hata-${Date.now()}@example.com`
  await page.fill('#bk-name', 'Mehmet Yılmaz')
  await page.fill('#bk-phone', '0533 222 33 44')
  await page.fill('#bk-email', email)
  await page.check('[data-testid=bk-notice]')
  await page.click('[data-testid=bk-send-code]')
  await page.waitForSelector('[data-testid=bk-code-step]')
  const { code } = await codeFor(email)

  // Yanlış kod → kalan deneme
  await page.fill('#bk-code', code === '000000' ? '111111' : '000000')
  await page.click('[data-testid=bk-confirm]')
  await page.waitForSelector('[data-testid=bk-code-error]')
  check((await page.locator('[data-testid=bk-code-error]').textContent()).includes('4 deneme hakkınız kaldı'), 'yanlış kod: "4 deneme hakkınız kaldı"')
  await page.locator('[data-testid=bk-code-step]').scrollIntoViewIfNeeded()
  await page.screenshot({ path: out('hata-2-yanlis-kod') })

  // Seçilen saat bu arada doldu (personel aynı hekime aynı saati telefonla verdi) → saat adımı, kod korunur
  await call(c.admin, 'POST', '/api/v1/clinic/appointments', {
    patient: { fullName: 'Telefon Hasta', phone: '05320000000' }, treatmentTypeId: c.exam.id, dentistId: c.dentists[0],
    start: chosenStart.endsWith('Z') ? chosenStart : chosenStart + 'Z', source: 'Phone', informationNoticeConfirmed: true,
  })
  await page.fill('#bk-code', code)
  await page.click('[data-testid=bk-confirm]')
  await page.waitForSelector('[data-testid=bk-slot-taken]')
  check(await page.locator('[data-testid=bk-step-3]').isVisible(), 'saat doldu: saat seçimine dönüldü')
  check(await page.locator(`[data-testid=bk-time][data-start="${chosenStart}"]`).count() === 0, 'dolan saat listeden kalktı')
  await page.screenshot({ path: out('hata-3-saat-doldu') })
  await page.locator('[data-testid=bk-time]').nth(6).click()
  await page.waitForSelector('[data-testid=bk-step-4]:visible')
  check(await page.inputValue('#bk-code') === code && await page.inputValue('#bk-name') === 'Mehmet Yılmaz', 'yeni saatte bilgiler ve kod korunuyor')

  // Yeni KVKK sürümü yayınlandı → onaylar sıfırlanır, hasta yeniden onaylar
  const texts = await call(c.admin, 'GET', '/api/v1/clinic/consent-texts')
  const notice = texts.current.find((x) => x.kind === 'InformationNotice')
  await call(c.admin, 'POST', '/api/v1/clinic/consent-texts', {
    kind: 'InformationNotice', body: { tr: notice.body.tr + '\n\nGüncelleme: bekleme salonunda kamera bulunmaktadır.', en: notice.body.en }, basedOnVersion: notice.version,
  })
  await page.click('[data-testid=bk-confirm]')
  await page.waitForSelector('[data-testid=bk-consent-changed]')
  check(!(await page.isChecked('[data-testid=bk-notice]')), 'yeni KVKK sürümü: aydınlatma onayı sıfırlandı')
  check(await page.locator('[data-testid=bk-confirm]').isDisabled(), 'yeniden onay verilmeden randevu onaylanamaz')
  await page.locator('[data-testid=bk-consent]').scrollIntoViewIfNeeded()
  await page.screenshot({ path: out('hata-4-yeni-kvkk') })
  await page.locator('[data-testid=bk-read-notice] summary').click()
  await page.waitForSelector('[data-testid=bk-read-notice] .legal-text')
  check((await page.locator('[data-testid=bk-read-notice]').textContent()).includes('bekleme salonunda kamera'), 'yeni metin gösteriliyor')
  await page.check('[data-testid=bk-notice]')

  // Süresi dolan kod ve randevu sınırı: sunucu yanıtı taklit edilir (kurallar entegrasyon testlerinde)
  await page.route('**/booking/appointments', (r) => r.fulfill({ status: 400, contentType: 'application/problem+json', body: JSON.stringify({ errorCode: 'otp.expired' }) }))
  await page.click('[data-testid=bk-confirm]')
  await page.waitForSelector('[data-testid=bk-code-error]')
  check((await page.locator('[data-testid=bk-code-error]').textContent()).includes('süresi doldu'), 'süresi dolan kod mesajı')
  await page.locator('[data-testid=bk-code-step]').scrollIntoViewIfNeeded()
  await page.screenshot({ path: out('hata-5-kod-suresi-doldu') })
  await page.unroute('**/booking/appointments')
  await page.route('**/booking/appointments', (r) => r.fulfill({ status: 409, contentType: 'application/problem+json', body: JSON.stringify({ errorCode: 'booking.limitReached' }) }))
  await page.fill('#bk-code', code)
  await page.click('[data-testid=bk-confirm]')
  await page.waitForSelector('[data-testid=bk-limit]')
  check((await page.locator('[data-testid=bk-limit]').textContent()).includes('en fazla 3'), 'randevu sınırı mesajı ve telefon')
  await page.locator('[data-testid=bk-limit]').scrollIntoViewIfNeeded()
  await page.screenshot({ path: out('hata-6-randevu-siniri') })
  await page.unroute('**/booking/appointments')

  // Klinik onayı bekleyen randevu (otomatik onay kapalı): gerçek kod ile tamamla
  const s = await call(c.admin, 'GET', '/api/v1/clinic/settings')
  await call(c.admin, 'PUT', '/api/v1/clinic/settings', { ...s, onlineBookingAutoConfirm: false })
  await page.click('[data-testid=bk-confirm]')
  await page.waitForSelector('[data-testid=bk-done]')
  check(await page.locator('#bk-done-h').textContent() === 'Randevu talebiniz alındı', 'otomatik onay kapalı: "talebiniz alındı"')
  await page.screenshot({ path: out('mobil-tr-6b-sonuc-onay-bekliyor'), fullPage: true })
  check(seen.errors.length === 0, `hata senaryolarında konsol hatası yok ${JSON.stringify(seen.errors)}`)

  // Geçersiz bağlantı
  await page.goto(`${WEB}/randevu/gecersiz-baglanti`)
  await page.waitForSelector('[data-testid=mg-invalid]')
  check(true, 'geçersiz yönetim bağlantısı: açıklayıcı sayfa')
  await page.screenshot({ path: out('hata-7-gecersiz-baglanti') })

  // Hasta yolculuğunun panel tarafı: hastanın taşıyıp iptal ettiği randevu personel takviminde iptal olarak görünür
  // (varsayılan görünümde yok, "İptalleri göster" ile çıkar), geçmişinde hastanın taşıması ve iptali yazar.
  await panelSeesPatientChanges(browser, c, journeys)

  // Personel takviminde online randevu ve şikâyet (yalnızca açık rızayla gönderilen) görünür
  const list = await call(c.admin, 'GET', `/api/v1/clinic/appointments?from=${new Date().toISOString().slice(0, 10)}&to=${new Date(Date.now() + 20 * 864e5).toISOString().slice(0, 10)}`)
  check(list.some((a) => a.source === 'Online'), 'online randevular personel takviminde')
  await browser.close()
})
