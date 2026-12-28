// Herkese açık klinik sayfası (/klinik/{slug}) ve düzenleyicideki "Sayfayı görüntüle" + bölüm menüsü.
// Kurulum API ile; doğrulamalar tarayıcıda: taslak ziyaretçiye 404, yöneticiye önizleme; yayındaki içerik, fiyat yok,
// gizli hekim/bölüm görünmez, TR/EN, SEO etiketleri ve JSON-LD (puan yok), galeri büyütme, mobilde taşma yok.
const fs = require('node:fs')
const path = require('node:path')
const { chromium, devices } = require('playwright')
const { WEB, FIXTURES, check, shot, call, upload, createClinicViaApi, login, watchErrors, run } = require('./lib')

const out = (n) => shot('public', n)
const TILE = fs.readFileSync(path.join(FIXTURES, 'tile.png'))

/**
 * Harita karolarını yakalar ve yerel görselle yanıtlar: test hiçbir dış karo sunucusuna istek göndermez
 * (CI'da sahte alan adı, lokalde .env'deki sağlayıcı). Yakalanan istekler sayılır: harita açılmadan önce 0 olmalı.
 */
async function stubTiles(context) {
  const requests = []
  await context.route(/\/\d+\/\d+\/\d+\.png(\?.*)?$/, (route) => {
    requests.push(route.request().url())
    return route.fulfill({ status: 200, contentType: 'image/png', body: TILE })
  })
  return requests
}
const L = (tr, en = null) => ({ tr, en })

async function setup() {
  const c = await createClinicViaApi('vitrin')
  const t = c.admin
  const s = await call(t, 'GET', '/api/v1/clinic/settings')
  await call(t, 'PUT', '/api/v1/clinic/settings', {
    ...s, phone: '0216 555 00 11', email: 'iletisim@gulumseme.example', address: 'Moda Cd. No: 12',
    city: 'İstanbul', district: 'Kadıköy', latitude: 40.9839, longitude: 29.0258,
  })
  const days = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday']
  await call(t, 'PUT', '/api/v1/clinic/opening-hours', days.map((d, i) => i < 5
    ? { dayOfWeek: d, open: '09:00:00', close: '19:00:00', isClosed: false }
    : i === 5 ? { dayOfWeek: d, open: '10:00:00', close: '15:00:00', isClosed: false } : { dayOfWeek: d, open: null, close: null, isClosed: true }))

  const descs = {
    'Muayene': L('Ağız ve diş sağlığının genel değerlendirmesi, çürük kontrolü ve tedavi planı.', 'General oral health assessment, cavity check and treatment plan.'),
    'Diş taşı temizliği': L('Diş yüzeyindeki plak ve tartarın profesyonel olarak temizlenmesi.'),
    'Kanal tedavisi': L('Enfekte veya iltihaplı diş pulpasının temizlenip doldurulması.', 'Cleaning and filling an infected or inflamed dental pulp.'),
  }
  const types = await call(t, 'GET', '/api/v1/clinic/treatment-types')
  for (const [i, ty] of types.entries()) {
    // Fiyat yalnızca iç kullanım: herkese açık sayfada asla görünmemeli.
    await call(t, 'PUT', `/api/v1/clinic/treatment-types/${ty.id}`, { ...ty, description: descs[ty.name.tr] ?? ty.description, price: 4321 + i })
  }
  const dentist = (fullName, extra) => call(t, 'POST', '/api/v1/clinic/dentists', {
    userId: null, fullName, title: 'Dt.', isBookableOnline: true, isVisibleOnPage: true, displayOrder: 0, isActive: true, treatmentTypeIds: null, ...extra,
  })
  const d1 = await dentist('Elif Kaya', { displayOrder: 0,
    specialty: L('Endodonti', 'Endodontics'), education: L('İstanbul Üniversitesi', 'Istanbul University'), experienceYears: 12,
    bio: L('Kanal tedavisi ve koruyucu diş hekimliği alanında çalışıyor.', 'Works in root canal treatment and preventive dentistry.'),
  })
  await upload(t, `/api/v1/clinic/dentists/${d1.id}/photo`, 'dentist-photo.png')
  await dentist('Can Demir', { displayOrder: 1, specialty: L('Pedodonti', 'Paediatric dentistry'), experienceYears: 1, bio: L('Çocuk diş hekimliği.') })
  await dentist('Gizli Hekim', { isVisibleOnPage: false })

  await call(t, 'PUT', '/api/v1/clinic/page', {
    tagline: L('Kadıköy’de aile diş kliniği', 'Family dental clinic in Kadıköy'),
    about: L('Kliniğimiz 2010’dan beri Moda’da hizmet veriyor.\n\nGenel diş hekimliği, kanal tedavisi ve çocuk diş hekimliği alanlarında çalışıyoruz.',
      'Our clinic has served Moda since 2010.\n\nWe work in general dentistry, root canal treatment and paediatric dentistry.'),
    seoTitle: L('Gülümseme Diş Kliniği | Kadıköy'), seoDescription: L('Moda’da genel ve çocuk diş hekimliği.', 'General and paediatric dentistry in Moda.'),
    showMap: true,
  })
  await upload(t, '/api/v1/clinic/page/logo', 'logo.png')
  await upload(t, '/api/v1/clinic/page/cover', 'cover.jpg')
  for (const [f, tr, en] of [['gallery-1.jpg', 'Bekleme salonu', 'Waiting room'], ['gallery-2.jpg', 'Muayene odası', 'Treatment room'], ['gallery-3.jpg', 'Resepsiyon', '']])
    await upload(t, '/api/v1/clinic/page/gallery', f, { captionTr: tr, captionEn: en })
  await call(t, 'POST', '/api/v1/clinic/page/faqs', { question: L('Otopark var mı?', 'Is there parking?'), answer: L('Evet, binanın önünde ücretsiz otopark var.', 'Yes, free parking in front of the building.') })
  await call(t, 'POST', '/api/v1/clinic/page/faqs', { question: L('Kartla ödeme yapabilir miyim?'), answer: L('Evet, tüm kartlar geçerlidir.') })
  await call(t, 'POST', '/api/v1/clinic/page/faqs', { question: L('Pasif soru'), answer: L('Görünmemeli.'), isActive: false })
  await call(t, 'PUT', '/api/v1/clinic/page/social-links', { links: [
    { platform: 'Instagram', url: 'instagram.com/gulumsemedis' }, { platform: 'Website', url: 'gulumsemedis.example' }] })
  return c
}

run('Herkese açık klinik sayfası', async () => {
  const c = await setup()
  const url = `${WEB}/klinik/${c.slug}`
  const browser = await chromium.launch()

  // 1) Taslak: ziyaretçiye 404, önizleme parametresi de işe yaramaz
  const anon = await browser.newContext({ viewport: { width: 1280, height: 900 } })
  const tiles = await stubTiles(anon)
  const ap = await anon.newPage()
  await ap.goto(url)
  await ap.waitForSelector('text=Sayfa bulunamadı')
  check(true, 'taslak sayfa ziyaretçiye görünmüyor (404)')
  check(await ap.locator('meta[name=robots][content=noindex]').count() === 1, '404 sayfası noindex')
  await ap.goto(url + '?preview=1')
  await ap.waitForSelector('[data-testid=preview-login]')
  check(true, 'oturumsuz önizleme: yönetici girişi gerekir')

  // 2) Düzenleyici: bölüm menüsü ve "Önizle" düğmesi (taslak → ?preview=1, yeni sekme)
  const adminCtx = await browser.newContext({ viewport: { width: 1400, height: 900 }, deviceScaleFactor: 2 })
  const page = await adminCtx.newPage()
  const seen = watchErrors(page)
  await login(page, c.email, c.password)
  await page.goto(WEB + '/panel/page')
  await page.waitForSelector('[data-testid=jump-nav]')
  const jumps = await page.locator('[data-testid=jump-nav] a').allTextContents()
  check(jumps.join(' · ') === 'Görseller · Metinler · Bölümler · Galeri · SSS · Sosyal medya', 'bölüm menüsü: ' + jumps.join(' · '))
  await page.click('[data-testid=jump-nav] >> text=Galeri')
  await page.waitForFunction(() => { const r = document.getElementById('edit-gallery').getBoundingClientRect(); return r.top >= 56 && r.top < 160 })
  check(true, 'Galeri bağlantısı galeri kartına kaydırdı (menünün altında)')
  check(await page.evaluate(() => document.activeElement?.id) === 'edit-gallery', 'odak galeri kartına taşındı')
  await page.screenshot({ path: out('0-editor-jump') })
  check(await page.locator('[data-testid=jump-nav]').evaluate((n) => getComputedStyle(n).position) === 'sticky', 'bölüm menüsü yapışkan')
  await page.evaluate(() => window.scrollTo(0, 0))
  const view = page.locator('#view-page')
  check(await view.getAttribute('href') === `/klinik/${c.slug}?preview=1` && await view.getAttribute('target') === '_blank', 'taslakta "Önizle" yeni sekmede ?preview=1 açar')
  await page.screenshot({ path: out('0-editor-top') })
  const [pv] = await Promise.all([adminCtx.waitForEvent('page'), view.click()])
  await pv.waitForSelector('[data-testid=preview-banner]')
  check((await pv.locator('[data-testid=preview-banner]').textContent()).includes('ziyaretçiler bu sayfayı göremez'), 'yöneticiye taslak önizleme bandı')
  check(await pv.locator('meta[name=robots][content="noindex, nofollow"]').count() === 1, 'önizleme arama motorlarına kapalı')
  await pv.screenshot({ path: out('1-preview-draft') })
  await pv.close()

  // 3) Yayınla → ziyaretçi görür
  await call(c.admin, 'POST', '/api/v1/clinic/page/publish', { publish: true })
  await page.reload()
  await page.waitForSelector('#view-page')
  check(await page.locator('#view-page').getAttribute('href') === `/klinik/${c.slug}`, 'yayında "Sayfayı görüntüle" doğrudan herkese açık adres')

  const aseen = watchErrors(ap)
  await ap.goto(url)
  await ap.waitForSelector('.pp-hero h1')
  check(await ap.locator('[data-testid=preview-banner]').count() === 0, 'ziyaretçide önizleme bandı yok')
  check(await ap.locator('.pp-hero h1').textContent() === 'Gülümseme Diş Kliniği', 'klinik adı')
  check(await ap.title() === 'Gülümseme Diş Kliniği | Kadıköy', 'SEO başlığı <title>')
  check(await ap.locator('meta[name=description]').getAttribute('content') === 'Moda’da genel ve çocuk diş hekimliği.', 'meta açıklama')
  check(await ap.locator('link[rel=canonical]').getAttribute('href') === url, 'canonical')
  check(await ap.locator('link[hreflang=en]').getAttribute('href') === url + '?lang=en', 'hreflang en')
  const ld = JSON.parse(await ap.locator('script[type="application/ld+json"]').textContent())
  check(ld['@type'] === 'Dentist' && ld.telephone === '0216 555 00 11' && ld.address.addressLocality === 'Kadıköy', 'JSON-LD Dentist')
  check(!JSON.stringify(ld).match(/rating|review/i), 'JSON-LD puan/yorum içermiyor')
  check(ld.openingHoursSpecification.length === 6, 'JSON-LD 6 açık gün')
  const body = await ap.locator('body').innerText()
  check(!/4321|4322|4323|₺|TL\b/.test(body), 'fiyat hiçbir yerde görünmüyor')
  check(!body.includes('Gizli Hekim') && !body.includes('Pasif soru'), 'sayfada gösterilmeyen hekim ve pasif SSS yok')
  check(await ap.locator('.pp-dentist').count() === 2, 'iki hekim kartı')
  check(await ap.locator('.pp-treatments li').count() >= 3, 'tedaviler listelendi')
  check(await ap.locator('[data-testid=call-cta]').getAttribute('href') === 'tel:02165550011', '"Ara" düğmesi tel: bağlantısı')
  // "Randevu Al" (şartname md. 20): online randevu akışına gider
  const book = ap.locator('[data-testid=book-cta]')
  check(await book.isVisible() && await book.textContent() === 'Randevu Al' && (await book.getAttribute('href')).endsWith(`/klinik/${c.slug}/randevu`),
    'üst çubukta "Randevu Al" → online randevu akışı')
  check(!(await ap.locator('[data-testid=book-cta-mobile]').isVisible()), 'masaüstünde alttaki sabit çubuk yok')
  const tCount = await ap.locator('.pp-treatments li').count()
  const tLinks = ap.locator('[data-testid=book-treatment]')
  const calls = ap.locator('[data-testid=call-treatment]')
  check(await calls.count() === 1 && await tLinks.count() === tCount - 1 && (await tLinks.first().textContent()) === 'Bu tedavi için randevu al',
    'online tedavi kartlarında "Bu tedavi için randevu al"')
  const emergencyCard = ap.locator('.pp-treatments li', { hasText: 'Acil muayene' })
  check(await emergencyCard.locator('[data-testid=book-treatment]').count() === 0
    && await emergencyCard.locator('[data-testid=call-treatment]').textContent() === 'Kliniği ara'
    && await emergencyCard.locator('[data-testid=call-treatment]').getAttribute('href') === 'tel:02165550011', 'acil kartında online randevu yok, "Kliniği ara" (tel:)')
  check(/^[0-9a-f-]{36}$/.test(await tLinks.first().getAttribute('data-treatment-id')) && (await tLinks.first().getAttribute('href')).includes('/randevu?tedavi='),
    'tedavi bağlantısı akışı tedavi önceden seçili açar')
  // Harita ve gizlilik: varsayılan yüklenmez, yol tarifi her zaman görünür
  check(await ap.locator('[data-testid=directions]').getAttribute('href') === 'https://www.openstreetmap.org/directions?to=40.9839,29.0258#map=17/40.9839/29.0258',
    'masaüstünde "Yol tarifi al" koordinatla OSM yol tarifini açar')
  check(await ap.locator('[data-testid=clinic-map]').count() === 0 && await ap.locator('[data-testid=map-placeholder]').isVisible(), 'harita varsayılan olarak yüklenmedi')
  check((await ap.locator('[data-testid=map-placeholder]').innerText()).includes('IP adresiniz bu hizmete iletilir'), 'açmadan önce üçüncü taraf/IP uyarısı')
  check(tiles.length === 0, 'sayfa açılınca hiçbir karo isteği gitmedi')
  check(await ap.evaluate(() => !document.querySelector('.leaflet-container')), 'Leaflet yüklenmedi')
  check(await ap.locator('.pp-hours tr').count() === 7 && await ap.locator('.pp-hours tr.is-today').count() === 1, 'çalışma saatleri, bugün vurgulu')
  const sections = await ap.locator('.pp-section').evaluateAll((s) => s.map((x) => x.id))
  check(sections.join(',') === 'hakkimizda,tedaviler,hekimler,galeri,sss,calisma-saatleri,iletisim', 'bölüm sırası: ' + sections.join(','))
  await ap.screenshot({ path: out('2-desktop-tr'), fullPage: true })

  // "Haritayı göster" → harita yüklenir, altında üçüncü taraf notu
  await ap.click('[data-testid=show-map]')
  await ap.waitForSelector('[data-testid=clinic-map] .leaflet-tile-loaded')
  check(tiles.length > 0, `tıklayınca karolar yüklendi (${tiles.length} istek)`)
  check((await ap.locator('[data-testid=map-notice]').textContent()).includes('üçüncü taraf bir hizmetten'), 'haritanın altında üçüncü taraf notu')
  check(await ap.locator('.leaflet-control-attribution').isVisible(), 'sağlayıcı atfı görünür')
  await ap.locator('#iletisim').screenshot({ path: out('2b-map-open') })

  // Galeri büyütme
  await ap.click('.pp-gallery button >> nth=1')
  await ap.waitForSelector('dialog.pp-lightbox[open]')
  check(await ap.locator('.pp-lightbox figcaption').innerText().then((x) => x.includes('Muayene odası') && x.includes('2 / 3')), 'galeri büyütme: açıklama ve sıra')
  await ap.keyboard.press('ArrowRight')
  check((await ap.locator('.pp-lightbox figcaption').innerText()).includes('3 / 3'), 'ok tuşuyla sonraki görsel')
  await ap.keyboard.press('Escape')
  await ap.waitForSelector('dialog.pp-lightbox:not([open])', { state: 'attached' })
  check(true, 'Esc ile kapandı')

  // 4) EN: düğmeyle geçiş, adres ?lang=en, boş EN alanı TR'ye düşer
  await ap.click('.pp-lang button >> text=EN')
  await ap.waitForURL('**?lang=en')
  await ap.waitForSelector('#tedaviler-h >> text=Treatments')
  check(await ap.locator('.pp-tagline').textContent() === 'Family dental clinic in Kadıköy', 'EN slogan')
  check(await ap.locator('.pp-nav >> text=Our dentists').count() === 1 || await ap.locator('.pp-nav a').count() === 7, 'EN bölüm menüsü')
  const enBody = await ap.locator('body').innerText()
  check(enBody.includes('Kartla ödeme yapabilir miyim?'), 'EN boş SSS → TR metni')
  check(enBody.includes('Resepsiyon'), 'EN boş galeri açıklaması → TR')
  check(await ap.locator('link[rel=canonical]').getAttribute('href') === url + '?lang=en', 'EN canonical ?lang=en')
  check(await ap.locator('html').getAttribute('lang') === 'en', '<html lang=en>')
  await ap.evaluate(() => window.scrollTo(0, 0))
  await ap.screenshot({ path: out('3-desktop-en'), fullPage: true })
  // ?lang=en ile açılan sayfada TR düğmesi Türkçeye döner (adres güncellenirken eski ?lang=en yeniden uygulanmaz)
  await ap.goto(url + '?lang=en')
  await ap.waitForSelector('html[lang=en]')
  await ap.click('.pp-lang button >> text=TR')
  await ap.waitForFunction(() => !location.search.includes('lang=en') && document.documentElement.lang === 'tr', null, { timeout: 5000 })
  check(true, '?lang=en adresinden TR düğmesiyle Türkçeye dönülür')

  // 5) Mobil TR ve EN: taşma yok, menü yatay kaydırılır
  for (const lang of ['tr', 'en']) {
    const m = await browser.newContext({ ...devices['iPhone 13'] })
    const mtiles = await stubTiles(m)
    const mp = await m.newPage()
    const ms = watchErrors(mp)
    await mp.goto(url + (lang === 'en' ? '?lang=en' : ''))
    await mp.waitForSelector('.pp-hero h1')
    check(!(await mp.evaluate(() => document.documentElement.scrollWidth > window.innerWidth)), `mobil ${lang}: yatay taşma yok`)
    check(await mp.locator('.pp-nav').evaluate((n) => getComputedStyle(n).overflowX === 'auto'), `mobil ${lang}: bölüm menüsü yatay kaydırılabilir`)
    const bar = mp.locator('[data-testid=book-cta-mobile]')
    check(await bar.isVisible() && !(await mp.locator('[data-testid=book-cta]').isVisible()), `mobil ${lang}: "Randevu Al" altta, üst çubukta gizli`)
    check(await bar.textContent() === (lang === 'en' ? 'Book an appointment' : 'Randevu Al'), `mobil ${lang}: düğme metni`)
    check(await mp.locator('.pp-book-bar').evaluate((n) => getComputedStyle(n).position) === 'fixed', `mobil ${lang}: alt çubuk sabit`)
    await mp.evaluate(() => window.scrollTo(0, document.body.scrollHeight))
    const covered = await mp.evaluate(() => {
      const last = document.querySelector('.pp-footer p:last-child').getBoundingClientRect()
      return last.bottom > document.querySelector('.pp-book-bar').getBoundingClientRect().top
    })
    check(!covered, `mobil ${lang}: sayfa sonunda alt çubuk altbilgiyi örtmüyor`)
    check((await mp.locator('[data-testid=directions]').getAttribute('href')).startsWith('https://maps.apple.com/?daddr=40.9839,29.0258'), `mobil ${lang}: iPhone'da yol tarifi Apple Haritalar`)
    check(mtiles.length === 0, `mobil ${lang}: karo isteği yok`)
    await mp.evaluate(() => window.scrollTo(0, 0))
    await mp.screenshot({ path: out(`4-mobile-${lang}`), fullPage: true })
    await mp.screenshot({ path: out(`4-mobile-${lang}-top`) })
    check(ms.errors.length === 0, `mobil ${lang}: konsol hatası yok ` + JSON.stringify(ms.errors))
    await m.close()
  }

  // 6) Bölüm gizleme ve yayından kaldırma hemen yansır (ayrı taslak yok)
  const cur = await call(c.admin, 'GET', '/api/v1/clinic/page')
  await call(c.admin, 'PUT', '/api/v1/clinic/page/sections', { sections: cur.sections.map((x) => ({ ...x, isVisible: x.key !== 'Dentists' })) })
  await ap.goto(url + '?lang=tr')
  await ap.waitForSelector('.pp-hero h1')
  check(await ap.locator('#hekimler').count() === 0 && await ap.locator('.pp-nav >> text=Hekimlerimiz').count() === 0, 'gizlenen bölüm hemen kalktı')
  await call(c.admin, 'POST', '/api/v1/clinic/page/publish', { publish: false })
  await ap.goto(url + '?lang=tr')
  await ap.waitForSelector('text=Sayfa bulunamadı')
  check(true, 'yayından kaldırılınca yeniden 404')
  check(aseen.errors.length === 0, 'ziyaretçide konsol hatası yok ' + JSON.stringify(aseen.errors))

  // 7) Mobil düzenleyici: bölüm menüsü yatay kaydırılır, taşma yok
  const me = await browser.newContext({ ...devices['iPhone 13'] })
  const mep = await me.newPage()
  await login(mep, c.email, c.password)
  await mep.goto(WEB + '/panel/page')
  await mep.waitForSelector('[data-testid=jump-nav]')
  check(await mep.locator('[data-testid=jump-nav]').evaluate((n) => n.scrollWidth > n.clientWidth), 'mobil düzenleyici: menü yatay kaydırılıyor')
  check(!(await mep.evaluate(() => document.documentElement.scrollWidth > window.innerWidth)), 'mobil düzenleyici: sayfa taşmıyor')
  await mep.screenshot({ path: out('5-editor-mobile') })
  check(seen.errors.length === 0, 'panelde konsol hatası yok ' + JSON.stringify(seen.errors))
  await browser.close()
})
