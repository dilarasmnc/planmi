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
  return seen
}

async function settled(page) {
  await page.waitForLoadState('networkidle')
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
  for (const [role, name] of [['Dentist', 'Elif Kaya'], ['Receptionist', 'Sena Sekreter']]) {
    const email = `${role.toLowerCase()}-${c.slug}@klinik.test`
    await call(c.admin, 'POST', '/api/v1/clinic/staff', { fullName: name, email, role })
    const token = decodeURIComponent(new URL(await resetLinkFor(email)).searchParams.get('token'))
    await call(null, 'POST', '/api/v1/auth/reset-password', { token, newPassword: c.password })
    staff[role] = email
  }
  const dentistUser = (await call(c.admin, 'GET', '/api/v1/clinic/staff')).find((u) => u.email === staff.Dentist)
  check(!!dentistUser, 'hekim hesabı hazır (bağlı olmayan hekim hesabına API bilerek 403 verir)')
  const d = await call(c.admin, 'POST', '/api/v1/clinic/dentists', {
    fullName: 'Elif Kaya', title: 'Dt.', userId: dentistUser.id, isBookableOnline: true, isVisibleOnPage: true, displayOrder: 0, isActive: true,
  })
  await call(c.admin, 'PUT', `/api/v1/clinic/dentists/${d.id}/schedule`, standardWeek())
  await call(c.admin, 'POST', '/api/v1/clinic/units', { name: 'Ünite 2', isActive: true, displayOrder: 1 })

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

  // 2) Süper admin salt okunur görüntüleme oturumunda klinik panelini gezer, sonra çıkar
  await sa.page.goto(WEB + '/panel/admin/clinics')
  await sa.page.fill('main.content input', c.slug)
  await sa.page.locator('tr', { hasText: c.slug }).locator('button', { hasText: 'Görüntüle' }).click()
  await sa.page.click('.modal button.btn-cta')
  await sa.page.waitForSelector('.view-banner')
  const viewLinks = await visitMenu(sa.page, sa.seen, 'süper admin (salt okunur oturum)')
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
  for (const [who, email] of [['yönetici', c.email], ['hekim', staff.Dentist], ['sekreter', staff.Receptionist]]) {
    const x = await open(email, c.password)
    await visitMenu(x.page, x.seen, who)
    await x.context.close()
  }
  await browser.close()
})
