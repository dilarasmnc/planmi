// Cihaz kaybı (F2.2): "Tüm cihazlardan çıkış" (Hesabım) ve yöneticinin "Oturumlarını kapat" düğmesi, iki ayrı tarayıcıyla (telefon + bilgisayar).
const { chromium } = require('playwright')
const { WEB, check, shot, call, resetLinkFor, createClinicViaApi, login, watchErrors, run } = require('./lib')

run('Cihaz kaybı: oturumları kapatma', async () => {
  const c = await createClinicViaApi('cihaz')
  const email = `sena-${c.slug}@klinik.test`
  await call(c.admin, 'POST', '/api/v1/clinic/staff', { fullName: 'Sena Sekreter', email, role: 'Receptionist' })
  const token = decodeURIComponent(new URL(await resetLinkFor(email)).searchParams.get('token'))
  await call(null, 'POST', '/api/v1/auth/reset-password', { token, newPassword: c.password })

  const browser = await chromium.launch()
  const open = async (mail, viewport = { width: 1280, height: 900 }) => {
    const page = await (await browser.newContext({ viewport })).newPage()
    const seen = watchErrors(page)
    await login(page, mail, c.password)
    return { page, seen }
  }
  /** Yenileyince oturumun sürüp sürmediği (refresh token sunucuda hâlâ geçerli mi). */
  const signedIn = async (page) => {
    await page.goto(WEB + '/panel')
    await page.waitForSelector('#email, nav.sidebar')
    return (await page.locator('nav.sidebar').count()) === 1
  }
  /** Onay penceresini yanıtlar, metnini döner. */
  const answer = (page, accept) => new Promise((resolve) => page.once('dialog', async (d) => {
    const text = d.message()
    await (accept ? d.accept() : d.dismiss())
    resolve(text)
  }))
  const noOverflow = (page) => page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)

  // ---- 1. Tüm cihazlardan çıkış ----
  const phone = await open(email, { width: 375, height: 800 })
  const pc = await open(email)
  await phone.page.goto(WEB + '/panel/account')
  await phone.page.waitForSelector('[data-testid=logout-all]')
  check(await noOverflow(phone.page), 'hesap sayfası mobilde taşmaz')
  await phone.page.screenshot({ path: shot('devices', '1-hesabim-mobil'), fullPage: true })

  await pc.page.goto(WEB + '/panel/account')
  const card = pc.page.locator('[data-testid=logout-all]')
  for (const [lang, title] of [['en', 'Sign out on all devices'], ['tr', 'Tüm cihazlardan çıkış']]) {
    await pc.page.selectOption('.topbar select', lang)
    await card.locator('button', { hasText: title }).waitFor()
    check((await card.locator('button').textContent()) === title && (await card.locator('h2').textContent()) === title, `düğme (${lang}): "${title}"`)
  }
  let asked = answer(pc.page, false)
  await card.locator('button').click()
  check((await asked).includes('Bu cihaz dahil'), 'onay penceresi bu cihazın da kapanacağını söylüyor')
  check(await signedIn(phone.page), 'vazgeçince oturumlar açık kalır')

  // Sunucuya ulaşılamazsa oturum kapanmış gibi davranılmaz
  await pc.page.goto(WEB + '/panel/account')
  await pc.page.route('**/auth/logout-all', (r) => r.abort())
  asked = answer(pc.page, true)
  await card.locator('button').click()
  await asked
  await card.locator('.alert-error').waitFor()
  check(pc.page.url().endsWith('/panel/account'), 'bağlantı hatasında hata görünür, oturum açık kalır')
  await pc.page.unroute('**/auth/logout-all')

  // Erişim token'ının süresi dolmuşsa (401) oturum yenilenip istek tekrarlanır
  let calls = 0
  await pc.page.route('**/auth/logout-all', (r) => (r.request().method() === 'POST' && ++calls === 1
    ? r.fulfill({ status: 401, json: { errorCode: 'auth.unauthorized' }, headers: { 'Access-Control-Allow-Origin': WEB, 'Access-Control-Allow-Credentials': 'true' } })
    : r.continue()))
  asked = answer(pc.page, true)
  await card.locator('button').click()
  await asked
  await pc.page.waitForURL('**/login')
  check(calls === 2, 'süresi dolan erişim token\'ında yenilenip tekrarlandı')
  check(!(await signedIn(phone.page)), 'diğer cihazın oturumu da kapandı')
  check(!(await signedIn(pc.page)), 'bu cihazın oturumu kapandı')
  await login(phone.page, email, c.password)
  check(await signedIn(phone.page), 'aynı şifreyle yeniden giriş')

  // ---- 2. Yönetici personelin oturumlarını kapatır ----
  const admin = await open(c.email)
  await admin.page.goto(WEB + '/panel/staff')
  const row = admin.page.locator('tr', { hasText: email })
  const button = row.locator('[data-testid=close-sessions]')
  await button.waitFor()
  await admin.page.selectOption('.topbar select', 'en')
  await row.locator('button', { hasText: 'Sign out everywhere' }).waitFor()
  check((await button.textContent()) === 'Sign out everywhere', 'düğme (en)')
  await admin.page.selectOption('.topbar select', 'tr')
  await row.locator('button', { hasText: 'Oturumlarını kapat' }).waitFor()
  check((await button.textContent()) === 'Oturumlarını kapat', 'düğme (tr)')
  asked = answer(admin.page, false)
  await button.click()
  check((await asked).includes('Sena Sekreter'), 'onay penceresi personelin adını söylüyor')
  check(await signedIn(phone.page), 'vazgeçince personelin oturumu açık kalır')
  const press = async () => { const a = answer(admin.page, true); await button.click(); await a }
  await press()
  await admin.page.waitForSelector('text=Sena Sekreter için tüm oturumlar kapatıldı.')
  await admin.page.screenshot({ path: shot('devices', '2-personel') })
  check(!(await signedIn(phone.page)), 'personelin oturumu kapandı')
  check(await signedIn(admin.page), 'yöneticinin oturumu açık kaldı')
  await admin.page.goto(WEB + '/panel/staff')
  await button.waitFor()
  await press()
  await admin.page.waitForSelector('text=Sena Sekreter için açık oturum yoktu.')
  await login(phone.page, email, c.password)
  check(await signedIn(phone.page), 'personel aynı şifreyle yeniden giriş yapabildi')

  const errors = [...phone.seen.errors, ...pc.seen.errors, ...admin.seen.errors]
  check(errors.length === 0, `konsol hatası yok ${JSON.stringify(errors)}`)
  await browser.close()
})
