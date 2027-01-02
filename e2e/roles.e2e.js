// Her rol panelde menüsündeki tüm sayfaları gezer: hiçbir istek 4xx/5xx dönmemeli, tarayıcı konsolunda hata olmamalı.
// Yetkisiz uç noktayı çağıran ekranı yakalar (ör. klinik uçlarının süper admin özetinde çağrılması → 403).
const { chromium } = require('playwright')
const {
  WEB, SA_EMAIL, SA_PASSWORD, check, shot, call, resetLinkFor, createClinicViaApi, standardWeek, login, run,
} = require('./lib')

/** watchErrors'tan farklı olarak ağ kaynaklı konsol hataları ("Failed to load resource") da hatadır; hiçbiri ayıklanmaz. */
function watchAll(page) {
  const seen = []
  page.on('pageerror', (e) => seen.push(`istisna: ${e.message}`))
  page.on('console', (m) => m.type() === 'error' && seen.push(`konsol: ${m.text()}`))
  page.on('response', (r) => r.status() >= 400 && seen.push(`${r.status()} ${r.request().method()} ${new URL(r.url()).pathname}`))
  const track = { open: 0, last: Date.now() }
  const step = (n) => () => { track.open += n; track.last = Date.now() }
  page.on('request', step(1))
  page.on('requestfinished', step(-1))
  page.on('requestfailed', step(-1))
  traffic.set(page, track)
  return seen
}
const traffic = new WeakMap()

/**
 * Sayfa çizildi ve 200 ms'dir açık istek yok. `networkidle` yetmez: ilk yüklemede bir kez gerçekleşir, menüden sayfa
 * değiştirince hemen döner; yeni sayfanın istekleri beklenmeden geçilir.
 */
async function settled(page) {
  const track = traffic.get(page)
  track.last = Date.now()
  await page.waitForSelector('main.content h1')
  const until = Date.now() + 15_000
  while (track.open > 0 || Date.now() - track.last < 200) {
    if (Date.now() > until) throw new Error(`Sayfa durulmadı: ${page.url()} (açık istek: ${track.open})`)
    await page.waitForTimeout(50)
  }
  await page.waitForSelector('main.content h1')
}

async function visitMenu(page, seen, who) {
  await settled(page)
  const links = await page.locator('nav.sidebar a').evaluateAll((as) => as.map((a) => a.getAttribute('href')))
  for (const href of links) {
    await page.click(`nav.sidebar a[href="${href}"]`)
    await page.waitForURL(WEB + href)
    await settled(page)
    const alerts = await page.locator('main.content .alert-error').allTextContents()
    check(seen.length === 0 && alerts.length === 0, `${who}: ${href} hatasız ${[...seen, ...alerts].join(' | ')}`)
  }
  return links
}

run('Roller: panel sayfaları hatasız açılır', async () => {
  const c = await createClinicViaApi('roller')
  const s = await call(c.admin, 'GET', '/api/v1/clinic/settings')
  await call(c.admin, 'PUT', '/api/v1/clinic/settings', { ...s, phone: '0216 555 00 11', address: 'Moda Cd. No: 12' })
  const staff = {}
  for (const [role, name] of [['Dentist', 'Elif Kaya'], ['Dentist', 'Baran Yeni'], ['Receptionist', 'Sena Sekreter']]) {
    const email = `${name.split(' ')[0].toLowerCase()}-${c.slug}@klinik.test`
    await call(c.admin, 'POST', '/api/v1/clinic/staff', { fullName: name, email, role })
    const token = decodeURIComponent(new URL(await resetLinkFor(email)).searchParams.get('token'))
    await call(null, 'POST', '/api/v1/auth/reset-password', { token, newPassword: c.password })
    staff[name] = email
  }
  const users = await call(c.admin, 'GET', '/api/v1/clinic/staff')
  const userId = (name) => users.find((u) => u.email === staff[name]).id
  const d = await call(c.admin, 'POST', '/api/v1/clinic/dentists', {
    fullName: 'Elif Kaya', title: 'Dt.', userId: userId('Elif Kaya'), isBookableOnline: true, isVisibleOnPage: true, displayOrder: 0, isActive: true,
  })
  await call(c.admin, 'PUT', `/api/v1/clinic/dentists/${d.id}/schedule`, standardWeek())
  await call(c.admin, 'POST', '/api/v1/clinic/units', { name: 'Ünite 2', isActive: true, displayOrder: 1 })
  // Dolu sayfa metni: salt okunur oturumda düzenleyicinin yasak ifade denetimi (POST) çağrılmamalı
  const empty = { tr: '', en: '' }
  await call(c.admin, 'PUT', '/api/v1/clinic/page', {
    tagline: { tr: 'Kadıköy diş kliniği', en: '' }, about: { tr: 'Muayene ve dolgu yapılır.', en: '' }, seoTitle: empty, seoDescription: empty, showMap: false,
  })

  const browser = await chromium.launch()
  const open = async (email, password) => {
    const context = await browser.newContext({ viewport: { width: 1280, height: 900 } })
    const page = await context.newPage()
    const seen = watchAll(page)
    await login(page, email, password)
    return { context, page, seen }
  }

  // 1) Süper admin: kendi menüsü; özet ve hesap sayfası hiçbir klinik ucunu çağırmaz
  const sa = await open(SA_EMAIL, SA_PASSWORD)
  const clinicCalls = []
  sa.page.on('request', (r) => { if (new URL(r.url()).pathname.startsWith('/api/v1/clinic/')) clinicCalls.push(new URL(r.url()).pathname) })
  await sa.page.reload()
  const saLinks = await visitMenu(sa.page, sa.seen, 'süper admin')
  check(['/panel', '/panel/admin/clinics', '/panel/admin/jobs'].every((x) => saLinks.includes(x)), 'süper admin menüsü gezildi')
  check(clinicCalls.length === 0, `süper admin: klinik ucu çağrılmadı ${clinicCalls.join(', ')}`)
  await sa.page.goto(WEB + '/panel')
  await settled(sa.page)
  await sa.page.screenshot({ path: shot('roles', '1-super-admin-ozet') })
  const saToken = (await call(null, 'POST', '/api/v1/auth/login', { email: SA_EMAIL, password: SA_PASSWORD })).accessToken
  // Aynı anda çalışan başka betikler klinik ekleyebilir: ekrandaki sayılar sayfanın kendi aldığı yanıtla karşılaştırılır.
  const [res] = await Promise.all([sa.page.waitForResponse('**/api/v1/admin/summary'), sa.page.reload()])
  const sum = await res.json()
  await settled(sa.page)
  const tile = async (k) => Number((await sa.page.locator(`[data-stat=${k}] .stat-value`).textContent()).replace(/\D/g, ''))
  const shown = [await tile('clinicsTotal'), await tile('clinicsActive'), await tile('clinicsSuspended'), await tile('users')]
  check(shown.join() === [sum.clinicsTotal, sum.clinicsActive, sum.clinicsSuspended, sum.userCount].join() && shown[0] === shown[1] + shown[2],
    `platform özeti: toplam/aktif/askıda/kullanıcı ${shown.join(' / ')}`)
  const listed = await call(saToken, 'GET', '/api/v1/admin/clinics?pageSize=1')
  check(shown[0] > 0 && shown[0] <= listed.total, 'platform özeti klinik listesiyle tutarlı')
  await sa.page.click('[data-testid=summary-kvkk] a')
  await sa.page.waitForURL('**/panel/admin/jobs')
  // Gece işinin üç durumu (gerçek iş çalıştırılmaz, yanıt taklit edilir): hatasız, hatalı, hiç çalışmamış
  const kvkkCard = async (lastKvkkRun, lang) => {
    await sa.page.route('**/api/v1/admin/summary', (r) => r.fulfill({
      json: { ...sum, lastKvkkRun }, headers: { 'Access-Control-Allow-Origin': WEB, 'Access-Control-Allow-Credentials': 'true' },
    }))
    await sa.page.goto(WEB + '/panel')
    await sa.page.selectOption('.topbar select', lang)
    await settled(sa.page)
    const text = await sa.page.locator('[data-testid=summary-kvkk]').innerText()
    await sa.page.unroute('**/api/v1/admin/summary')
    return text
  }
  const startedAtUtc = '2026-12-26T00:00:00Z'
  let card = await kvkkCard({ startedAtUtc, trigger: 'Schedule', errorCount: 0 }, 'tr')
  check(/Son çalışma: 2[56]\.12\.2026/.test(card) && card.includes('Hatasız'), 'KVKK gece işi: tarih ve "Hatasız"')
  card = await kvkkCard({ startedAtUtc, trigger: 'Schedule', errorCount: 2 }, 'tr')
  check(card.includes('2 hata') && !card.includes('Hatasız'), 'KVKK gece işi: hata sayısı')
  await sa.page.setViewportSize({ width: 375, height: 800 })
  card = await kvkkCard({ startedAtUtc, trigger: 'Schedule', errorCount: 1 }, 'en')
  check(/Last run: 2[56]\/12\/2026/.test(card) && card.includes('1 error'), 'KVKK gece işi (EN): tarih ve hata')
  check(await sa.page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth), 'platform özeti mobilde taşmaz')
  await sa.page.screenshot({ path: shot('roles', '1-super-admin-ozet-mobil-en') })
  await sa.page.setViewportSize({ width: 1280, height: 900 })
  card = await kvkkCard(null, 'tr')
  check(card.includes('Henüz çalışmadı.'), 'KVKK gece işi: hiç çalışmamış')
  check(clinicCalls.length === 0 && sa.seen.length === 0, `platform özeti: klinik ucu yok, hata yok ${[...clinicCalls, ...sa.seen].join(' | ')}`)

  // 1b) Denetim kayıtları: okunur işlem adı (TR/EN), ham ayrıntı kapalı; bilinmeyen kod kodun kendisiyle görünür
  await sa.page.route('**/api/v1/admin/audit-logs?*', async (r) => {
    const res = await r.fetch()
    const body = await res.json()
    body.items.unshift({ ...body.items[0], id: '00000000-0000-0000-0000-0000000000f1', action: 'gelecek.yeniIslem', details: '{"a":1}' },
      { ...body.items[0], id: '00000000-0000-0000-0000-0000000000f2', action: 'auth.login', details: null })
    await r.fulfill({ response: res, json: body })
  })
  for (const [lang, name] of [['en', 'Logged in'], ['tr', 'Giriş yapıldı']]) {
    await sa.page.goto(WEB + '/panel/admin/audit-logs')
    await sa.page.selectOption('.topbar select', lang)
    await sa.page.waitForSelector('[data-testid=audit-action]')
    const names = await sa.page.locator('[data-testid=audit-action]').allTextContents()
    check(names[0] === 'gelecek.yeniIslem' && names[1] === name, `denetim kaydı (${lang}): "${name}", bilinmeyen kod olduğu gibi`)
    check(names.slice(1).every((x) => !/^[a-zA-Z]+(\.[a-zA-Z]+)+$/.test(x)), `denetim kaydı (${lang}): diğer satırlarda ham kod yok`)
  }
  const raw = sa.page.locator('[data-testid=audit-details]').first()
  check(!(await raw.locator('code').isVisible()), 'denetim kaydı: ham ayrıntı kapalı geliyor')
  await raw.locator('summary').click()
  check((await raw.locator('code').textContent()) === 'gelecek.yeniIslem {"a":1}', 'denetim kaydı: tıklayınca kod ve ham ayrıntı')
  await sa.page.screenshot({ path: shot('roles', '1b-denetim-kayitlari') })
  await sa.page.unroute('**/api/v1/admin/audit-logs?*')

  // 2) Süper admin salt okunur görüntüleme oturumunda klinik panelini gezer, sonra çıkar
  await sa.page.goto(WEB + '/panel/admin/clinics')
  await sa.page.fill('main.content input', c.slug)
  await sa.page.locator('tr', { hasText: c.slug }).locator('button', { hasText: 'Görüntüle' }).click()
  check(await sa.page.locator('[data-testid=view-readonly-note]').isVisible(), 'görüntüleme penceresi salt okunur açılacağını söylüyor')
  await sa.page.click('.modal button.btn-cta')
  await sa.page.waitForSelector('.view-banner')
  const viewLinks = await visitMenu(sa.page, sa.seen, 'süper admin (salt okunur oturum)')
  await sa.page.goto(WEB + '/panel/staff')
  await settled(sa.page)
  check(await sa.page.locator('[data-testid=close-sessions]').count() === 0, 'salt okunur oturumda "Oturumlarını kapat" yok')
  await sa.page.goto(WEB + '/panel/account')
  await settled(sa.page)
  check(await sa.page.locator('[data-testid=logout-all]').count() === 0, 'görüntüleme oturumunda "Tüm cihazlardan çıkış" yok')
  check(viewLinks.includes('/panel/settings') && !viewLinks.includes('/panel/admin/clinics'), 'görüntüleme oturumunda klinik menüsü gezildi')
  await sa.page.click('nav.sidebar a[href="/panel"]')
  await settled(sa.page)
  await sa.page.click('.view-banner button')
  await sa.page.waitForURL('**/panel/admin/clinics')
  await sa.page.click('nav.sidebar a[href="/panel"]')
  await settled(sa.page)
  check(sa.seen.length === 0, `görüntüleme oturumundan çıkınca hata yok ${sa.seen.join(' | ')}`)
  await sa.context.close()

  // 3) Klinik rolleri
  for (const [who, email] of [['yönetici', c.email], ['hekim', staff['Elif Kaya']], ['sekreter', staff['Sena Sekreter']]]) {
    const x = await open(email, c.password)
    await visitMenu(x.page, x.seen, who)
    await x.page.goto(WEB + '/panel/account')
    await settled(x.page)
    check(await x.page.locator('[data-testid=logout-all] button').isVisible(), `${who}: "Tüm cihazlardan çıkış" görünüyor`)
    if (who === 'yönetici') {
      await x.page.goto(WEB + '/panel/staff')
      await x.page.waitForSelector('[data-testid=close-sessions]')
      check(await x.page.locator('[data-testid=close-sessions]').count() === 3
        && await x.page.locator('tr', { hasText: 'Ayşe Yönetici' }).locator('[data-testid=close-sessions]').count() === 0, 'yönetici: "Oturumlarını kapat" kendi satırı dışındaki 3 personelde')
    }
    await x.context.close()
  }

  // 4) Hesabı hekim profiline bağlı olmayan hekim: randevu/özet/rapor uçları 403 verir; sayfalar bunları çağırmaz, açıklama gösterir
  const NOT_LINKED = {
    tr: 'Hesabınız henüz bir hekim profiline bağlı değil. Klinik yöneticinizden Hekimler sayfasında hesabınızı bağlamasını isteyin.',
    en: 'Your account is not linked to a dentist profile yet. Ask your clinic administrator to link your account on the Dentists page.',
  }
  const notice = '[data-testid=dentist-not-linked]'
  const u = await open(staff['Baran Yeni'], c.password)
  const unlinkedLinks = await visitMenu(u.page, u.seen, 'bağlı olmayan hekim')
  const personal = ['/panel', '/panel/calendar', '/panel/schedule', '/panel/reports']
  check(personal.every((x) => unlinkedLinks.includes(x)), 'bağlı olmayan hekim: kişisel sayfalar menüde')
  for (const lang of ['tr', 'en']) {
    await u.page.selectOption('.topbar select', lang)
    for (const href of personal) {
      await u.page.click(`nav.sidebar a[href="${href}"]`)
      await u.page.waitForURL(WEB + href)
      await settled(u.page)
      check((await u.page.locator(notice).allTextContents()).join('|') === NOT_LINKED[lang], `bağlı olmayan hekim (${lang}): ${href} açıklama gösterir`)
    }
    await u.page.goto(WEB + '/panel')
    await settled(u.page)
    await u.page.screenshot({ path: shot('roles', `2-bagli-olmayan-hekim-${lang}`) })
  }
  check(u.seen.length === 0, `bağlı olmayan hekim: hata yok ${u.seen.join(' | ')}`)
  await call(c.admin, 'POST', '/api/v1/clinic/dentists', {
    fullName: 'Baran Yeni', title: 'Dt.', userId: userId('Baran Yeni'), isBookableOnline: true, isVisibleOnPage: true, displayOrder: 1, isActive: true,
  })
  await u.page.reload()
  await u.page.waitForSelector('[data-stat=today]')
  check(await u.page.locator(notice).count() === 0 && u.seen.length === 0, `hesap bağlanınca özet açılır, uyarı kalkar ${u.seen.join(' | ')}`)
  await u.context.close()
  await browser.close()
})
