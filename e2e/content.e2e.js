// AI içerik asistanı (3.7, sahte sağlayıcı): taslak hiçbir zaman kendiliğinden yayına girmez ("Uygula" yalnızca forma aktarır,
// sayfa "Kaydet" ile değişir), yasak ifade uyarıları hem elle yazılan metinde hem AI taslağında görünür ama kaydı engellemez,
// yöneticinin notundaki telefon AI'a gitmeden temizlenir; Hakkımızda, SSS, tedavi açıklaması ve hekim özgeçmişi; mobil EN.
const { chromium, devices } = require('playwright')
const { WEB, check, shot, call, createClinicViaApi, login, watchErrors, run } = require('./lib')

const out = (n) => shot('content', n)

run('AI içerik asistanı', async () => {
  const { admin, email, password, slug } = await createClinicViaApi('icerik')
  const s = await call(admin, 'GET', '/api/v1/clinic/settings')
  await call(admin, 'PUT', '/api/v1/clinic/settings', {
    ...s, phone: '0216 555 00 11', email: 'iletisim@klinik.test', address: 'Moda Cd. No: 12', city: 'İstanbul', district: 'Kadıköy',
  })
  await call(admin, 'POST', '/api/v1/clinic/dentists', {
    fullName: 'Elif Kaya', title: 'Dt.', specialty: { tr: 'Endodonti', en: 'Endodontics' },
    education: { tr: 'Ankara Üniversitesi Diş Hekimliği Fakültesi', en: 'Ankara University Faculty of Dentistry' }, experienceYears: 8,
    isBookableOnline: true, isVisibleOnPage: true, displayOrder: 0, isActive: true,
  })
  const aboutNow = async () => (await call(admin, 'GET', '/api/v1/clinic/page')).about.tr

  const browser = await chromium.launch()
  const page = await browser.newPage({ viewport: { width: 1280, height: 900 }, deviceScaleFactor: 2 })
  const seen = watchErrors(page)
  const draftRequests = []
  page.on('request', (r) => { if (r.url().endsWith('/api/v1/clinic/content/drafts')) draftRequests.push(JSON.parse(r.postData())) })
  await login(page, email, password)
  await page.goto(WEB + '/panel/page')
  await page.waitForSelector('#about-tr')

  // 1) Elle yazılan metin: uyarı görünür, kayıt engellenmez
  await page.fill('#about-tr', 'Bölgenin en iyi kliniğiyiz. Ağrısız tedavi garantisi veriyoruz.')
  await page.waitForSelector('[data-testid=warn-about] li')
  const cats = await page.locator('[data-testid=warn-about] li').evaluateAll((ls) => ls.map((l) => l.dataset.category))
  check(['guarantee', 'superlative', 'painless'].every((c) => cats.includes(c)), 'elle yazılan metinde uyarı: ' + cats.join(', '))
  check((await page.locator('[data-testid=warn-about]').textContent()).includes('“en iyi”'), 'uyarı asıl metindeki ifadeyi gösteriyor')
  await page.locator('[data-testid=warn-about]').scrollIntoViewIfNeeded()
  await page.screenshot({ path: out('1-elle-yazilan-uyari') })
  await page.click('form[aria-labelledby=texts-title] button.btn-cta')
  await page.waitForSelector('form[aria-labelledby=texts-title] [role=status]')
  check(await aboutNow() === 'Bölgenin en iyi kliniğiyiz. Ağrısız tedavi garantisi veriyoruz.', 'uyarıya rağmen kaydedildi (engellemez)')

  // 2) AI taslağı: not alanındaki telefon temizlenir; taslak sayfaya yazılmaz
  await page.click('[data-testid=ai-about-open]')
  check((await page.locator('[data-testid=ai-about-panel]').textContent()).includes('yalnızca klinik ve hekim bilgileri'), 'panelde hasta verisi uyarısı')
  await page.fill('[data-testid=ai-about-notes]', 'Çocuk diş hekimliği, metroya yakın. Bilgi hattı: 0532 111 22 33')
  await page.click('[data-testid=ai-about-generate]')
  await page.waitForSelector('[data-testid=ai-about-result]')
  const draft = await page.inputValue('[data-testid=ai-about-text]')
  check(draft.includes('Gülümseme Diş Kliniği') && draft.includes('Kadıköy, İstanbul'), 'taslak klinik bilgilerinden üretildi')
  check(!draft.includes('0532') && draft.includes('[numara]'), 'nottaki telefon AI\'a gitmeden temizlendi')
  check(draftRequests.at(-1).language === 'Tr' && draftRequests.at(-1).target === 'About', 'istek: Hakkımızda, Türkçe')
  check(await page.locator('[data-testid=ai-about-warning]').count() === 0, 'kurallara uygun taslakta uyarı yok')
  check(await page.inputValue('#about-tr') === 'Bölgenin en iyi kliniğiyiz. Ağrısız tedavi garantisi veriyoruz.', 'taslak üretildi ama forma yazılmadı')
  check(await aboutNow() === 'Bölgenin en iyi kliniğiyiz. Ağrısız tedavi garantisi veriyoruz.', 'taslak sayfaya yazılmadı')
  await page.locator('[data-testid=ai-about-panel]').scrollIntoViewIfNeeded()
  await page.screenshot({ path: out('2-ai-taslak') })

  // Yönetici düzenler → Uygula: yalnızca forma aktarılır; sayfa Kaydet'e kadar değişmez
  const edited = draft.replace('[numara]', 'bilgi için bizi arayın') + '\n\nOtopark binanın önündedir.'
  await page.fill('[data-testid=ai-about-text]', edited)
  await page.click('[data-testid=ai-about-apply]')
  await page.waitForSelector('[data-testid=ai-about-applied]')
  check(await page.inputValue('#about-tr') === edited, 'Uygula: düzenlenmiş taslak forma aktarıldı')
  check(await aboutNow() === 'Bölgenin en iyi kliniğiyiz. Ağrısız tedavi garantisi veriyoruz.', 'Uygula sonrası sayfa hâlâ eski metin (Kaydet bekleniyor)')
  await page.waitForFunction(() => !document.querySelector('[data-testid=warn-about]'))
  check(true, 'uygulanan metinde uyarı kalmadı')
  await page.locator('[data-testid=ai-about-applied]').scrollIntoViewIfNeeded()
  await page.screenshot({ path: out('3-uygulandi-kaydet-bekleniyor') })
  await Promise.all([
    page.waitForResponse((r) => r.url().endsWith('/api/v1/clinic/page') && r.request().method() === 'PUT' && r.ok()),
    page.click('form[aria-labelledby=texts-title] button.btn-cta'),
  ])
  check(await aboutNow() === edited, 'Kaydet ile sayfaya girdi')

  // 3) AI taslağında yasak ifade → uyarı; Vazgeç → form değişmez
  await page.click('[data-testid=ai-about-open]')
  await page.fill('[data-testid=ai-about-notes]', 'En iyi sonuç garantili, %100 ağrısız; bu ay indirim')
  await page.click('[data-testid=ai-about-generate]')
  await page.waitForSelector('[data-testid=ai-about-warning] li')
  const aiCats = await page.locator('[data-testid=ai-about-warning] li').evaluateAll((ls) => ls.map((l) => l.dataset.category))
  check(['guarantee', 'superlative', 'painless', 'price'].every((c) => aiCats.includes(c)), 'AI taslağında uyarı: ' + aiCats.join(', '))
  await page.locator('[data-testid=ai-about-panel]').scrollIntoViewIfNeeded()
  await page.screenshot({ path: out('4-ai-taslak-uyari') })
  await page.click('[data-testid=ai-about-discard]')
  check(await page.locator('[data-testid=ai-about-panel]').count() === 0 && await page.inputValue('#about-tr') === edited, 'Vazgeç: form değişmedi')

  // 4) İngilizce SEO açıklaması
  await page.click('[data-testid=ai-seo-desc-open]')
  await page.check('[data-testid=ai-seo-desc-lang-en]')
  await page.click('[data-testid=ai-seo-desc-generate]')
  await page.waitForSelector('[data-testid=ai-seo-desc-result]')
  const seo = await page.inputValue('[data-testid=ai-seo-desc-text]')
  check(seo.length <= 160 && seo.includes('Book your appointment online'), 'EN SEO açıklaması ≤160')
  await page.click('[data-testid=ai-seo-desc-apply]')
  await page.waitForSelector('[data-testid=ai-seo-desc-panel]', { state: 'detached' })
  const seoTr = await page.inputValue('#seod-tr')
  check(await page.inputValue('#seod-en') === seo && seoTr !== seo, 'EN taslak yalnızca EN alanına aktarıldı ' + JSON.stringify([seoTr, seo]))

  // 5) SSS: soru + cevap
  await page.click('text=+ Soru ekle')
  await page.click('[data-testid=ai-faq-open]')
  await page.fill('[data-testid=ai-faq-notes]', 'Otopark var mı')
  await page.click('[data-testid=ai-faq-generate]')
  await page.waitForSelector('[data-testid=ai-faq-result]')
  check(await page.inputValue('[data-testid=ai-faq-question]') === 'Otopark var mı?', 'SSS taslağında soru')
  await page.screenshot({ path: out('5-sss-taslak') })
  await page.click('[data-testid=ai-faq-apply]')
  await page.waitForSelector('[data-testid=ai-faq-panel]', { state: 'detached' })
  check(await page.inputValue('#fq-tr') === 'Otopark var mı?' && (await page.inputValue('#fa-tr')).length > 20, 'SSS soru ve cevabı forma aktarıldı')
  await page.click('.modal button.btn-cta')
  await page.waitForSelector('[data-faq="Otopark var mı?"]')
  check(true, 'SSS kaydedildi')

  // 6) Tedavi açıklaması (EN) — yeni tedavide önce kaydet notu
  await page.goto(WEB + '/panel/treatment-types')
  await page.click('[data-treatment=Dolgu] >> text=Düzenle')
  await page.click('[data-testid=ai-treatment-open]')
  await page.check('[data-testid=ai-treatment-lang-en]')
  await page.click('[data-testid=ai-treatment-generate]')
  await page.waitForSelector('[data-testid=ai-treatment-result]')
  await page.click('[data-testid=ai-treatment-apply]')
  await page.waitForSelector('[data-testid=ai-treatment-panel]', { state: 'detached' })
  check((await page.inputValue('#den')).startsWith('Filling'), 'tedavi açıklaması EN alanına aktarıldı')
  await page.screenshot({ path: out('6-tedavi-aciklamasi') })
  await page.click('.modal button.btn-cta:has-text("Kaydet")')
  await page.waitForSelector('.modal', { state: 'detached' })

  // 7) Hekim özgeçmişi: kayıtlı hekim bilgilerinden
  await page.goto(WEB + '/panel/dentists')
  await page.click('button:has-text("Düzenle")')
  await page.click('[data-testid=ai-bio-open]')
  await page.click('[data-testid=ai-bio-generate]')
  await page.waitForSelector('[data-testid=ai-bio-result]')
  const bio = await page.inputValue('[data-testid=ai-bio-text]')
  check(bio.includes('Dt. Elif Kaya') && bio.includes('Endodonti') && bio.includes('8 yıllık'), 'özgeçmiş hekim bilgilerinden')
  await page.click('[data-testid=ai-bio-apply]')
  await page.waitForSelector('[data-testid=ai-bio-panel]', { state: 'detached' })
  check(await page.inputValue('#bio-tr') === bio, 'özgeçmiş forma aktarıldı')
  await page.screenshot({ path: out('7-hekim-ozgecmisi') })
  // Unvan uyuşmazlığı: kayıtta "Dt." olan hekime "Dr." yazılırsa uyarır (kaydı engellemez), düzelince uyarı kalkar
  await page.fill('#bio-en', 'Dr. Elif Kaya works at the clinic.')
  await page.waitForSelector('[data-testid=warn-bio] li[data-category=title]')
  check((await page.locator('[data-testid=warn-bio]').textContent()).includes('“Dr. Elif Kaya” — hekimin kayıtlı unvanında "Dr." yok'), 'unvan uyuşmazlığı uyarısı')
  await page.fill('#bio-en', 'Dt. Elif Kaya works at the clinic.')
  await page.waitForSelector('[data-testid=warn-bio]', { state: 'detached' })
  await page.click('.modal button.btn-cta:has-text("Kaydet")')
  await page.waitForSelector('.modal', { state: 'detached' })

  // Herkese açık sayfa yalnızca kaydedilen metni gösterir (yayınla)
  await call(admin, 'POST', '/api/v1/clinic/page/publish', { publish: true })
  const pub = await call(null, 'GET', `/api/v1/public/clinics/${slug}`)
  check(pub.about === edited || pub.about?.tr === edited || JSON.stringify(pub).includes('Otopark binanın önündedir'), 'herkese açık sayfada kaydedilen Hakkımızda')
  check(!JSON.stringify(pub).includes('bu ay indirim'), 'vazgeçilen taslak hiçbir yerde yok')

  check(seen.errors.length === 0, 'konsol hatası yok ' + JSON.stringify(seen.errors))
  check(seen.responses.length === 0, 'beklenmeyen HTTP hatası yok ' + JSON.stringify(seen.responses))

  // 8) Mobil (EN): panel ve uyarılar taşmadan
  const m = await browser.newContext({ ...devices['iPhone 13'] })
  const mp = await m.newPage()
  const mseen = watchErrors(mp)
  await mp.goto(WEB + '/login')
  await mp.evaluate(() => localStorage.setItem('planmi.lang', 'en'))
  await login(mp, email, password)
  await mp.goto(WEB + '/panel/page')
  await mp.waitForSelector('#tagline-en')
  await mp.fill('#tagline-en', 'The best painless dental care')
  await mp.waitForSelector('[data-testid=warn-tagline] li')
  check((await mp.locator('[data-testid=warn-tagline]').textContent()).includes('superiority or comparison claim'), 'EN: uyarı metni İngilizce')
  await mp.click('[data-testid=ai-tagline-open]')
  await mp.check('[data-testid=ai-tagline-lang-en]')
  await mp.click('[data-testid=ai-tagline-generate]')
  await mp.waitForSelector('[data-testid=ai-tagline-result]')
  check((await mp.locator('[data-testid=ai-tagline-apply]').textContent()).includes('Apply'), 'EN: panel İngilizce')
  check(!(await mp.evaluate(() => document.documentElement.scrollWidth > window.innerWidth)), 'mobilde yatay taşma yok')
  await mp.locator('[data-testid=warn-tagline]').scrollIntoViewIfNeeded()
  await mp.screenshot({ path: out('m1-en-panel') })
  check(mseen.errors.length === 0, 'mobilde konsol hatası yok')
  await browser.close()
})
