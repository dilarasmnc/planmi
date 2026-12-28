// KVKK metinleri (3.3): panelde sürümlü aydınlatma/açık rıza metni, yöneticinin yeni sürüm yayınlaması,
// sekreterin salt okuması, randevu formunda yürürlükteki metin, tanıtım sayfası alt bilgisinden herkese açık metin (TR/EN).
const { chromium, devices } = require('playwright')
const { WEB, check, shot, call, createClinicViaApi, resetLinkFor, login, watchErrors, run } = require('./lib')

const out = (n) => shot('consent', n)
const L = (tr, en = null) => ({ tr, en })

async function setup() {
  const c = await createClinicViaApi('kvkk')
  const t = c.admin
  const s = await call(t, 'GET', '/api/v1/clinic/settings')
  await call(t, 'PUT', '/api/v1/clinic/settings', {
    ...s, phone: '0216 555 00 11', email: 'kvkk@gulumseme.example', address: 'Moda Cd. No: 12', city: 'İstanbul', district: 'Kadıköy',
  })
  await call(t, 'PUT', '/api/v1/clinic/page', {
    tagline: L('Aile diş kliniği'), about: L('Kliniğimiz 2010’dan beri Moda’da.', 'Our clinic has served Moda since 2010.'),
    seoTitle: L(''), seoDescription: L(''), showMap: false,
  })
  await call(t, 'POST', '/api/v1/clinic/page/publish', { publish: true })
  await call(t, 'POST', '/api/v1/clinic/dentists', {
    userId: null, fullName: 'Elif Kaya', title: 'Dt.', isBookableOnline: true, isVisibleOnPage: true, displayOrder: 0, isActive: true, treatmentTypeIds: null,
  })
  const recEmail = `sekreter-${c.slug}@klinik.test`
  await call(t, 'POST', '/api/v1/clinic/staff', { fullName: 'Sena Sekreter', email: recEmail, role: 'Receptionist' })
  const token = decodeURIComponent(new URL(await resetLinkFor(recEmail)).searchParams.get('token'))
  await call(null, 'POST', '/api/v1/auth/reset-password', { token, newPassword: 'Sekreter-Sifre-2026' })
  return { ...c, recEmail, recPassword: 'Sekreter-Sifre-2026' }
}

run('KVKK metinleri', async () => {
  const c = await setup()
  const browser = await chromium.launch()

  // 1) Yönetici: menü, kalıcı uyarı, şablondan v1 (klinik bilgileri yerleşik)
  const ctx = await browser.newContext({ viewport: { width: 1400, height: 900 }, deviceScaleFactor: 2 })
  const page = await ctx.newPage()
  const seen = watchErrors(page)
  page.on('dialog', (d) => d.accept())
  await login(page, c.email, c.password)
  await page.click('nav >> text=KVKK metinleri')
  await page.waitForSelector('[data-testid=consent-current]')
  check(await page.locator('[data-testid=consent-notice]').isVisible(), 'kalıcı hukukçu teyidi uyarısı görünüyor')
  check(await page.locator('[data-testid=current-version]').textContent() === 'v1', 'aydınlatma metni v1')
  const body1 = await page.locator('.consent-body').textContent()
  check(body1.includes('Gülümseme Diş Kliniği') && body1.includes('Moda Cd. No: 12, Kadıköy / İstanbul') && body1.includes('kvkk@gulumseme.example'),
    'şablon alanları klinik bilgileriyle dolduruldu')
  check(!/\{[a-z_]+\}/.test(body1), 'görünümde doldurulmamış alan kalmadı')
  check(body1.includes('120 ay') || body1.includes('120'), 'saklama süresi klinik ayarından')
  await page.screenshot({ path: out('1-panel'), fullPage: false })

  // 2) Düzenle: bilinmeyen alan reddedilir, sonra v2 yayınlanır
  await page.click('#consent-edit')
  await page.waitForSelector('[data-testid=consent-editor]')
  const tr = await page.inputValue('#consent-body-tr')
  check(tr.includes('{klinik_adi}'), 'düzenleyicide ham şablon alanları')
  await page.fill('#consent-body-tr', tr + '\n\nEk bilgi: {klinik_adı}')
  await page.click('#consent-publish')
  await page.click('#consent-publish-confirm')
  await page.waitForSelector('[data-testid=unknown-fields]')
  check((await page.locator('[data-testid=unknown-fields]').textContent()).includes('{klinik_adı}'), 'bilinmeyen alan adıyla gösterildi')
  await page.screenshot({ path: out('2-unknown-field') })
  await page.fill('#consent-body-tr', tr + '\n\n## Kamera kaydı\nBekleme salonunda güvenlik kamerası bulunmaktadır.')
  await page.click('#consent-publish')
  await page.waitForSelector('#consent-publish-confirm')
  await page.screenshot({ path: out('3-publish-confirm') })
  await page.click('#consent-publish-confirm')
  await page.waitForFunction(() => document.querySelector('[data-testid=current-version]')?.textContent === 'v2')
  check(true, 'v2 yayınlandı ve yürürlükte')
  check((await page.locator('.consent-body').textContent()).includes('Bekleme salonunda güvenlik kamerası'), 'yeni metin görünüyor')
  const rows = page.locator('[data-testid=consent-history] tbody tr')
  check(await rows.count() === 2, 'geçmişte 2 sürüm')
  check((await page.locator('[data-testid=consent-history] tr[data-version="1"]').textContent()).includes('Devora şablonu'), 'v1 kaynağı: şablon')
  check((await page.locator('[data-testid=consent-history] tr[data-version="2"]').textContent()).includes('Ayşe Yönetici'), 'v2 yayınlayan: yönetici')
  await page.click('[data-testid=consent-history] tr[data-version="1"] >> text=Görüntüle')
  await page.waitForSelector('[data-testid=version-modal]')
  const v1 = await page.locator('[data-testid=version-modal]').textContent()
  check(v1.includes('Yerini yeni sürüme bıraktı') && !v1.includes('güvenlik kamerası'), 'eski sürüm değişmeden görüntüleniyor')
  await page.screenshot({ path: out('4-history-modal') })
  await page.keyboard.press('Escape')
  await page.screenshot({ path: out('5-panel-v2'), fullPage: true })

  // Açık rıza sekmesi
  await page.click('#tab-ExplicitConsent')
  await page.waitForFunction(() => document.querySelector('#current-title')?.textContent.includes('Açık rıza'))
  check(await page.locator('[data-testid=current-version]').textContent() === 'v1', 'açık rıza metni v1')

  // 3) Sekreter: okur, düzenleyemez; randevu formunda yürürlükteki aydınlatma metni
  const rp = await browser.newPage({ viewport: { width: 1200, height: 860 } })
  const rseen = watchErrors(rp)
  await login(rp, c.recEmail, c.recPassword)
  await rp.click('nav >> text=KVKK metinleri')
  await rp.waitForSelector('[data-testid=consent-current]')
  check(await rp.locator('#consent-edit').count() === 0, 'sekreterde "Düzenle" yok')
  check(await rp.locator('[data-testid=consent-notice]').count() === 0, 'yöneticiye yönelik hukukçu uyarısı sekreterde yok')
  check(await rp.locator('[data-testid=current-version]').textContent() === 'v2', 'sekreter v2 görüyor')
  await rp.goto(WEB + '/panel/calendar')
  await rp.click('text=+ Yeni randevu')
  await rp.waitForSelector('[data-testid=form-kvkk-notice]')
  check(await rp.locator('.consent-notice-body').count() === 0, 'metin kapalıyken yüklenmiyor')
  await rp.click('[data-testid=form-kvkk-notice] summary')
  await rp.waitForSelector('.consent-notice-body')
  const fn = await rp.locator('.consent-notice-body').textContent()
  check(fn.includes('Yürürlükteki sürüm: v2') && fn.includes('güvenlik kamerası'), 'randevu formunda yürürlükteki aydınlatma metni (v2)')
  await rp.screenshot({ path: out('6-appointment-form') })
  await rp.close()

  // 4) Ziyaretçi: alt bilgide bağlantılar → herkese açık KVKK sayfası
  const anon = await browser.newContext({ viewport: { width: 1280, height: 900 }, deviceScaleFactor: 2 })
  const ap = await anon.newPage()
  const aseen = watchErrors(ap)
  await ap.goto(`${WEB}/klinik/${c.slug}`)
  await ap.waitForSelector('[data-testid=footer-kvkk]')
  check(await ap.locator('[data-testid=footer-kvkk]').textContent() === 'KVKK Aydınlatma Metni', 'alt bilgide "KVKK Aydınlatma Metni"')
  check(await ap.locator('[data-testid=footer-consent]').getAttribute('href') === `/klinik/${c.slug}/kvkk#acik-riza`, 'açık rıza bağlantısı #acik-riza')
  await ap.locator('.pp-footer').screenshot({ path: out('7-footer') })
  await ap.click('[data-testid=footer-kvkk]')
  await ap.waitForSelector('[data-testid=kvkk-aydinlatma]')
  check(ap.url() === `${WEB}/klinik/${c.slug}/kvkk`, 'KVKK sayfası adresi')
  check((await ap.locator('[data-testid=kvkk-aydinlatma-version]').textContent()).match(/^Sürüm 2 ·.*\d{2}\.\d{2}\.\d{4}(?!.*\d{2}:\d{2})/), 'aydınlatma metni sürüm 2 ve tarih (saatsiz)')
  check((await ap.locator('[data-testid=kvkk-acik-riza-version]').textContent()).startsWith('Sürüm 1 ·'), 'açık rıza metni sürüm 1')
  const pub = await ap.locator('main').textContent()
  check(pub.includes('güvenlik kamerası') && pub.includes('kvkk@gulumseme.example') && !/\{[a-z_]+\}/.test(pub), 'herkese açık metin klinik bilgileriyle')
  check(await ap.locator('meta[name=robots][content="noindex, follow"]').count() === 1, 'KVKK sayfası noindex')
  check((await ap.title()).startsWith('KVKK metinleri · Gülümseme'), 'sayfa başlığı')
  await ap.screenshot({ path: out('8-public-tr') })
  await ap.click('[data-testid=kvkk-back]')
  await ap.waitForSelector('.pp-hero h1')
  check(true, 'geri bağlantısı klinik sayfasına döner')

  // Açık rıza bağlantısı bölüme kaydırır
  await ap.click('[data-testid=footer-consent]')
  await ap.waitForSelector('#acik-riza')
  await ap.waitForFunction(() => {
    const r = document.getElementById('acik-riza-h').getBoundingClientRect()
    return scrollY > 0 && r.top >= 60 && r.bottom <= innerHeight
  })
  check(true, '#acik-riza bölümüne kaydırıldı')

  // EN: v2'nin EN metni şablondan geldi; dil düğmesi adresi günceller
  await ap.goto(`${WEB}/klinik/${c.slug}?lang=en`)
  await ap.waitForSelector('[data-testid=footer-kvkk]')
  check(await ap.locator('[data-testid=footer-kvkk]').textContent() === 'Privacy Notice (KVKK)', 'EN alt bilgi bağlantısı')
  check(await ap.locator('[data-testid=footer-kvkk]').getAttribute('href') === `/klinik/${c.slug}/kvkk?lang=en`, 'EN bağlantısı dili korur')
  await ap.click('[data-testid=footer-kvkk]')
  await ap.waitForSelector('[data-testid=kvkk-aydinlatma]')
  check((await ap.locator('#aydinlatma-h').textContent()) === 'Privacy notice', 'EN başlık')
  check((await ap.locator('[data-testid=kvkk-aydinlatma-version]').textContent()).startsWith('Version 2 ·'), 'EN sürüm bilgisi')
  check((await ap.locator('[data-testid=kvkk-aydinlatma]').getAttribute('lang')) === null && await ap.locator('.pp-legal').getAttribute('lang') === 'en', 'sayfa dili en')
  await ap.screenshot({ path: out('9-public-en') })
  await ap.click('.pp-lang button:has-text("TR")')
  await ap.waitForFunction(() => !location.search.includes('lang=en'))
  await ap.waitForFunction(() => document.getElementById('aydinlatma-h')?.textContent === 'Aydınlatma metni', null, { timeout: 5000 })
  check(true, 'TR düğmesi Türkçeye döner ve adresten ?lang=en kalkar')

  // Bilinmeyen klinik → 404
  await ap.goto(`${WEB}/klinik/yok-boyle-klinik/kvkk`)
  await ap.waitForSelector('text=Sayfa bulunamadı')
  check(true, 'bilinmeyen klinik 404')

  // 5) Mobil: taşma yok
  const mob = await browser.newContext({ ...devices['iPhone 13'] })
  const mp = await mob.newPage()
  await mp.goto(`${WEB}/klinik/${c.slug}/kvkk`)
  await mp.waitForSelector('[data-testid=kvkk-aydinlatma]')
  check(await mp.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth), 'mobil KVKK sayfasında yatay taşma yok')
  await mp.screenshot({ path: out('10-public-mobile') })
  const mpanel = await mob.newPage()
  await login(mpanel, c.email, c.password)
  await mpanel.goto(WEB + '/panel/kvkk')
  await mpanel.waitForSelector('[data-testid=consent-history]')
  check(await mpanel.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth), 'mobil panelde yatay taşma yok')
  await mpanel.screenshot({ path: out('11-panel-mobile'), fullPage: true })

  for (const [n, s] of [['yönetici', seen], ['sekreter', rseen], ['ziyaretçi', aseen]]) {
    check(s.errors.length === 0, `${n}: konsol hatası yok ` + JSON.stringify(s.errors))
  }
  const unexpected = seen.responses.filter((r) => r !== '400 POST /api/v1/clinic/consent-texts')
  check(unexpected.length === 0, 'yönetici: beklenmeyen hata yanıtı yok ' + JSON.stringify(unexpected))
  check(rseen.responses.length === 0, 'sekreter: hata yanıtı yok ' + JSON.stringify(rseen.responses))
  check(aseen.responses.every((r) => r.includes('yok-boyle-klinik')), 'ziyaretçi: yalnızca beklenen 404 ' + JSON.stringify(aseen.responses))
  await browser.close()
})
