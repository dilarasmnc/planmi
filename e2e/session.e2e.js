// Oturum değişince önceki hesabın verisi ekranda kalmamalı: aynı sekmede, sayfa yenilenmeden çıkış → başka klinikle giriş, oturumun
// sona ermesi ve süper admin görüntüleme oturumunun başlangıcı, bitişi ve süresinin dolması.
const { chromium } = require('playwright')
const {
  WEB, SA_EMAIL, SA_PASSWORD, check, shot, call, createClinicViaApi, standardWeek, todayIstanbul, login, run,
} = require('./lib')

/** Yalnızca bu kliniğe ait, ekranda aranabilir adlarla hekim + bugüne randevu + telefon. */
async function clinicWith(prefix, names) {
  const c = await createClinicViaApi(prefix)
  const s = await call(c.admin, 'GET', '/api/v1/clinic/settings')
  await call(c.admin, 'PUT', '/api/v1/clinic/settings', { ...s, phone: names.phone })
  const d = await call(c.admin, 'POST', '/api/v1/clinic/dentists', {
    fullName: names.dentist, title: 'Dt.', isBookableOnline: true, isVisibleOnPage: true, displayOrder: 0, isActive: true,
  })
  await call(c.admin, 'PUT', `/api/v1/clinic/dentists/${d.id}/schedule`, standardWeek())
  await call(c.admin, 'POST', '/api/v1/clinic/units', { name: names.unit, isActive: true, displayOrder: 0 })
  const exam = (await call(c.admin, 'GET', '/api/v1/clinic/treatment-types')).find((x) => x.name.tr === 'Muayene')
  await call(c.admin, 'POST', '/api/v1/clinic/appointments', {
    patient: { fullName: names.patient, phone: '0532 000 00 00' }, treatmentTypeId: exam.id, dentistId: d.id, source: 'Phone',
    start: `${todayIstanbul()}T12:00:00+03:00`, informationNoticeConfirmed: true, allowOutsideWorkingHours: true,
  })
  return { ...c, names }
}

/**
 * Sayfadaki her değişiklikte (tek kare bile olsa) metinlerde ve form alanlarında yasak adları arar. Aynı zamanda sayfanın yenilenmediğinin
 * kanıtıdır: tam yenilemede `__leaks` kaybolur ve `leaks` hata verir.
 */
const forbid = (page, words) => page.evaluate((list) => {
  window.__observer?.disconnect()
  window.__leaks = new Set()
  window.__scan = () => {
    const text = [document.body.textContent, ...[...document.querySelectorAll('input, textarea')].map((e) => e.value)].join('\n')
    for (const w of list) if (text.includes(w)) window.__leaks.add(`${w} @ ${location.pathname}`)
  }
  window.__observer = new MutationObserver(window.__scan)
  window.__observer.observe(document.body, { childList: true, subtree: true, characterData: true })
}, Object.values(words))
const leaks = (page) => page.evaluate(() => {
  if (!window.__leaks) throw new Error('sayfa yenilendi: test aynı sekmede yenilemeden geçişi sınar')
  window.__scan()
  return [...window.__leaks]
})

const PAGES = [
  ['/panel/dentists', (n) => n.dentist], ['/panel/units', (n) => n.unit],
  ['/panel/calendar', (n) => n.patient], ['/panel/settings', (n) => n.phone],
]
/** Menüden sayfaları gezer; her sayfada kliniğin kendi verisi görünene kadar bekler. */
async function visit(page, names) {
  for (const [href, expected] of PAGES) {
    await page.click(`nav.sidebar a[href="${href}"]`)
    await page.waitForURL(WEB + href)
    await page.waitForFunction((w) => [document.body.textContent, ...[...document.querySelectorAll('input')].map((e) => e.value)].some((t) => t.includes(w)),
      expected(names), { timeout: 10_000 }).catch(() => { throw new Error(`CHECK FAILED: ${href} sayfasında ${expected(names)} görünmedi`) })
  }
}
const none = async (page, what) => { const l = await leaks(page); check(l.length === 0, `${what} ${l.join(' | ')}`) }

/** Yenilemeden (page.goto olmadan) giriş. */
async function loginInPlace(page, c) {
  await page.waitForURL('**/login')
  await page.fill('#email', c.email)
  await page.fill('#password', c.password)
  await page.click('button.btn-cta')
  await page.waitForURL('**/panel**')
}
const logout = (page) => page.locator('header.topbar button.btn-outline').click()
const storedKeys = (page) => page.evaluate(() => [...Object.keys(localStorage), ...Object.keys(sessionStorage)].filter((k) => k.startsWith('planmi.')).sort())

run('Oturum: hesap değişince önceki hesabın verisi görünmez', async () => {
  const A = { patient: 'Asya Birinci', dentist: 'Aras Önceki', unit: 'Ünite Alfa', phone: '0216 555 11 11' }
  const B = { patient: 'Beril İkinci', dentist: 'Berk Sonraki', unit: 'Ünite Beta', phone: '0216 555 22 22' }
  const a = await clinicWith('oturum-a', A)
  const b = await clinicWith('oturum-b', B)
  const browser = await chromium.launch()
  // Senaryolar ayrı tarayıcı oturumlarında aynı anda koşar; biri düşse de diğerlerinin sonucu görülür.
  const failures = []
  const running = []
  const scenario = (name, fn) => running.push((async () => {
    const context = await browser.newContext({ viewport: { width: 1280, height: 900 } })
    try { await fn(await context.newPage()) } catch (e) { failures.push(`${name}: ${e.message}`) }
  })())

  // 1) Çıkış → başka klinikle giriş. Sunucu yanıtları geciktirilir ki önbellekten çizilen eski veri kaçmasın.
  scenario('çıkış → giriş', async (page) => {
    await login(page, a.email, a.password)
    await visit(page, A)
    await page.evaluate(() => {
      sessionStorage.setItem('planmi.booking.patient', JSON.stringify({ fullName: 'Asya Birinci', phone: '05320000000' }))
      sessionStorage.setItem('planmi.manage.token', 'x')
    })
    await page.selectOption('.topbar select', 'tr')
    await logout(page)
    await page.waitForURL('**/login')
    const keys = await storedKeys(page)
    await forbid(page, A)
    await page.route('**/api/v1/clinic/**', async (r) => { await new Promise((ok) => setTimeout(ok, 400)); await r.continue() })
    await loginInPlace(page, b)
    await visit(page, B)
    await page.screenshot({ path: shot('session', '1-ikinci-klinik') })
    await page.unrouteAll({ behavior: 'wait' })
    await none(page, 'çıkış → giriş: önceki kliniğin hekimi, hastası, ünitesi, telefonu hiç görünmedi')
    check(keys.join() === 'planmi.lang', `çıkışta tarayıcıda yalnızca dil tercihi kaldı (${keys.join(', ')})`)
  })

  // 2) A'nın kaydet isteği çıkıştan sonra sonuçlanır: yanıtı yeni oturumun önbelleğine yazılmamalı.
  scenario('geç dönen kayıt', async (page) => {
    await login(page, a.email, a.password)
    await visit(page, A)
    let release
    const held = new Promise((ok) => { release = ok })
    await page.route('**/api/v1/clinic/settings', async (r) => {
      if (r.request().method() !== 'PUT') return r.continue()
      const response = await r.fetch()
      await held
      return r.fulfill({ response })
    })
    const sent = page.waitForRequest((r) => r.method() === 'PUT' && r.url().endsWith('/clinic/settings'))
    await page.locator('#cn').press('Enter')
    await sent
    await logout(page)
    await page.waitForURL('**/login')
    await forbid(page, A)
    await loginInPlace(page, b)
    await visit(page, B)
    await page.click('nav.sidebar a[href="/panel"]')
    await page.waitForURL(WEB + '/panel')
    const late = page.waitForResponse((r) => r.request().method() === 'PUT' && r.url().endsWith('/clinic/settings'))
    release()
    await (await late).finished()
    await visit(page, B)
    await page.unroute('**/api/v1/clinic/settings')
    await none(page, 'geç dönen kayıt yeni oturuma karışmadı')
  })

  // 2b) A'nın süren token yenilemesi B girdikten sonra sonuçlanır: B'nin token'ının yerine geçmemeli.
  scenario('geç dönen oturum yenilemesi', async (page) => {
    await login(page, a.email, a.password)
    await visit(page, A)
    let release
    const held = new Promise((ok) => { release = ok })
    let first = true
    await page.route('**/api/v1/clinic/staff**', (r) => {
      if (!first) return r.continue()
      first = false
      return r.fulfill({ status: 401, json: {}, headers: { 'Access-Control-Allow-Origin': WEB } })
    })
    await page.route('**/api/v1/auth/refresh', async (r) => { const response = await r.fetch(); await held; await r.fulfill({ response }) })
    const asked = page.waitForRequest('**/api/v1/auth/refresh')
    await page.click('nav.sidebar a[href="/panel/staff"]')
    await asked
    await logout(page)
    await page.waitForURL('**/login')
    await forbid(page, A)
    await loginInPlace(page, b)
    const late = page.waitForResponse('**/api/v1/auth/refresh')
    release()
    await late // gövdesi okunmadan atılır; bu yüzden finished() beklenmez
    await page.waitForTimeout(300)
    await visit(page, B)
    await none(page, 'geç dönen oturum yenilemesi yeni oturuma karışmadı')
  })

  // 3) Oturumun sona ermesi: istek 401, yenileme de 401 → giriş ekranı → başka klinik
  scenario('oturum sona erdi', async (page) => {
    await login(page, b.email, b.password)
    await visit(page, B)
    const expired = (r) => r.fulfill({ status: 401, json: { errorCode: 'auth.invalidRefreshToken' }, headers: { 'Access-Control-Allow-Origin': WEB } })
    await page.route('**/api/v1/clinic/**', expired)
    await page.route('**/api/v1/auth/refresh', expired)
    await page.click('nav.sidebar a[href="/panel/staff"]')
    await page.waitForURL('**/login')
    await page.unroute('**/api/v1/clinic/**')
    await page.unroute('**/api/v1/auth/refresh')
    await forbid(page, B)
    await loginInPlace(page, a)
    await visit(page, A)
    await none(page, 'oturum sona erdi → giriş: önceki kliniğin verisi hiç görünmedi')
  })

  // 4) Süper admin: A'yı görüntüle → çık → B'yi görüntüle → çık
  const openView = async (page, c) => {
    await page.fill('main.content input', c.slug)
    await page.locator('tr', { hasText: c.slug }).locator('button', { hasText: 'Görüntüle' }).click()
    await page.click('.modal button.btn-cta')
    await page.waitForSelector('.view-banner')
  }
  scenario('görüntüleme oturumu', async (page) => {
    const denied = []
    page.on('response', (r) => r.status() === 403 && denied.push(new URL(r.url()).pathname))
    await login(page, SA_EMAIL, SA_PASSWORD)
    await page.click('nav.sidebar a[href="/panel/admin/clinics"]')
    await openView(page, a)
    await visit(page, A)
    await page.click('nav.sidebar a[href="/panel/dentists"]')
    await page.waitForSelector(`text=${A.dentist}`)
    await page.click('.view-banner button')
    await page.waitForURL('**/panel/admin/clinics')
    await page.waitForSelector('.view-banner', { state: 'detached' })
    await forbid(page, A)
    await openView(page, b)
    await visit(page, B)
    await none(page, 'görüntüleme oturumu A → B: önceki kliniğin verisi hiç görünmedi')
    await page.click('.view-banner button')
    await page.waitForURL('**/panel/admin/clinics')
    await page.waitForSelector('.view-banner', { state: 'detached' })
    await forbid(page, B)
    for (const href of ['/panel', '/panel/admin/users', '/panel/admin/clinics']) {
      await page.click(`nav.sidebar a[href="${href}"]`)
      await page.waitForURL(WEB + href)
      await page.waitForSelector('main.content h1')
    }
    await none(page, 'görüntüleme oturumu bitince klinik verisi süper admin sayfalarında yok')
    check(denied.length === 0, `görüntüleme oturumuna giriş/çıkışta 403 yok ${denied.join(' | ')}`)
  })

  // 5) Görüntüleme oturumunun süresi ekran açıkken dolar → panelden çıkılır, klinik verisi ekranda kalmaz
  scenario('görüntüleme süresi doldu', async (page) => {
    await login(page, SA_EMAIL, SA_PASSWORD)
    await page.click('nav.sidebar a[href="/panel/admin/clinics"]')
    await page.route('**/view-session', async (r) => {
      const response = await r.fetch()
      await r.fulfill({ response, json: { ...(await response.json()), expiresAtUtc: new Date(Date.now() + 5000).toISOString() } })
    })
    await openView(page, a)
    await page.click('nav.sidebar a[href="/panel/dentists"]')
    await page.waitForSelector(`text=${A.dentist}`)
    await page.waitForSelector('.view-banner', { state: 'detached', timeout: 10_000 }).catch(() => { throw new Error('CHECK FAILED: süre doldu ama klinik ekranı açık kaldı') })
    await page.waitForSelector('[data-testid=summary-kvkk]')
    check(!(await page.locator('body').innerText()).includes(A.dentist), 'görüntüleme süresi dolunca klinik ekranı kendiliğinden kapandı')
  })

  await Promise.all(running)
  await browser.close()
  if (failures.length) throw new Error(`${failures.length} senaryo başarısız:\n${failures.join('\n')}`)
})
