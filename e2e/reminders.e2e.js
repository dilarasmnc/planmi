// Bildirim ayrıntıları (4.1): kontrol hatırlatması varsayılan kapalı; açılınca personel formunda isteğe bağlı onay kutusu
// (varsayılan işaretsiz); Özet'te 24 saatten uzun onay bekleyenler uyarısı (yalnızca yönetici); e-postadaki
// "bu hatırlatmaları almak istemiyorum" sayfası (geçersiz bağlantı, başarı; belirteç adresten silinir; TR/EN, mobil).
// Kuyruğun zamanlaması ve onay kayıtları entegrasyon testlerinde (NotificationTests); burada ekranlar denetlenir.
const { chromium, devices } = require('playwright')
const { WEB, check, shot, call, createClinicViaApi, standardWeek, nextMonday, trDate, login, watchErrors, run } = require('./lib')

const out = (n) => shot('reminders', n)

run('Bildirim ayarları ve hatırlatma bağlantıları', async () => {
  const c = await createClinicViaApi('hatirlatma')
  const s = await call(c.admin, 'GET', '/api/v1/clinic/settings')
  check(s.checkupReminderEnabled === false, 'kontrol hatırlatması yeni klinikte varsayılan kapalı')
  await call(c.admin, 'PUT', '/api/v1/clinic/settings', { ...s, phone: '0216 555 00 11', email: 'info@gulumseme.example', address: 'Moda Cd. 1', city: 'İstanbul', district: 'Kadıköy' })
  const d = await call(c.admin, 'POST', '/api/v1/clinic/dentists', { fullName: 'Dt. Ali Kaya', isBookableOnline: true, isVisibleOnPage: true, displayOrder: 0, isActive: true })
  await call(c.admin, 'PUT', `/api/v1/clinic/dentists/${d.id}/schedule`, standardWeek())
  const monday = nextMonday()

  const browser = await chromium.launch()
  const page = await browser.newPage({ viewport: { width: 1400, height: 900 }, deviceScaleFactor: 2 })
  const seen = watchErrors(page)
  await login(page, c.email, c.password)

  // 1) Ayarlar: kutu kapalı gelir, açılıp kaydedilir
  await page.goto(WEB + '/panel/settings')
  await page.waitForSelector('[data-testid=settings-checkup]')
  check(!(await page.isChecked('[data-testid=settings-checkup]')), 'ayarlar: kontrol hatırlatması kutusu işaretsiz')
  const hint = await page.locator('label:has([data-testid=settings-checkup])').textContent()
  check(hint.includes('yalnızca') && hint.includes('vazgeçme'), 'ayarlar: açıklamada yalnızca onay verenlere ve tek tıkla vazgeçme')
  await page.check('[data-testid=settings-checkup]')
  await page.locator('button.btn-cta').first().click()
  await page.waitForSelector('.alert-success')
  check((await call(c.admin, 'GET', '/api/v1/clinic/settings')).checkupReminderEnabled === true, 'ayar kaydedildi')

  // 2) Personel formu: isteğe bağlı, işaretsiz onay kutusu; işaretlenip kaydedilir
  await page.goto(`${WEB}/panel/calendar?date=${monday}`)
  await page.waitForSelector('.cal')
  await page.click('text=+ Yeni randevu')
  await page.waitForSelector('.modal')
  await page.fill('#pn', 'Hatırlatma Hasta')
  await page.fill('#pe', `hatirlatma-${Date.now()}@example.com`)
  const types = await page.locator('#tt option').allTextContents()
  await page.selectOption('#tt', { label: types.find((x) => x.startsWith('Muayene')) })
  await page.fill('#pp', '0532 111 22 33')
  await page.selectOption('#dt', d.id)
  await page.fill('#dd', trDate(monday))
  await page.fill('#tm', '10:00')
  check(await page.locator('[data-testid=staff-checkup]').isVisible() && !(await page.isChecked('[data-testid=staff-checkup]')),
    'personel formu: kontrol hatırlatması kutusu görünür ve işaretsiz')
  await page.check('[data-testid=staff-checkup]')
  await page.check('[data-testid=staff-notice]')
  await page.locator('[data-testid=staff-consents]').screenshot({ path: out('1-personel-onay') })
  await page.click('.modal button[type=submit]')
  await page.waitForSelector('.modal .facts')
  check(true, 'kontrol hatırlatması onayıyla randevu kaydedildi')
  await page.click('.modal [aria-label=Kapat]')

  // 3) Özet: uzun süredir onay bekleyenler (sunucu yanıtına iki kayıt eklenerek ekran denetlenir)
  await page.route('**/api/v1/clinic/dashboard', async (route) => {
    const res = await route.fetch()
    const body = await res.json()
    const base = { patientId: '00000000-0000-0000-0000-000000000001', patientPhone: null, dentistId: d.id, unitId: d.id,
      treatmentTypeId: d.id, treatmentName: { tr: 'Muayene', en: 'Examination' }, status: 'Pending', source: 'Online',
      isEmergency: false, isOutsideWorkingHours: false, version: d.id, seriesId: null, sessionNo: null, sessionCount: null }
    body.stalePendingCount = 3
    body.stalePending = [
      { appointment: { ...base, id: '00000000-0000-0000-0000-0000000000a1', patientName: 'Deniz Yıldız', startUtc: `${monday}T07:00:00Z`, endUtc: `${monday}T07:30:00Z` }, pendingSinceUtc: new Date(Date.now() - 3 * 864e5).toISOString(), pendingDays: 3 },
      { appointment: { ...base, id: '00000000-0000-0000-0000-0000000000a2', patientName: 'Can Öz', startUtc: `${monday}T08:00:00Z`, endUtc: `${monday}T08:30:00Z` }, pendingSinceUtc: new Date(Date.now() - 864e5 - 36e5).toISOString(), pendingDays: 1 },
    ]
    await route.fulfill({ response: res, json: body })
  })
  await page.goto(WEB + '/panel')
  await page.waitForSelector('[data-testid=stale-pending]')
  const stale = await page.locator('[data-testid=stale-pending]').textContent()
  check(stale.includes('3 randevu 24 saatten uzun süredir onay bekliyor'), 'özet: uyarı başlığı toplam sayıyla')
  check(stale.includes('Deniz Yıldız') && stale.includes('3 gündür bekliyor') && stale.includes('1 gündür bekliyor'), 'özet: hasta ve kaç gündür beklediği')
  check(stale.includes('ve 1 randevu daha'), 'özet: listelenmeyenler belirtiliyor')
  check(await page.locator('[data-testid=stale-item] a').first().getAttribute('href') === `/panel/calendar?date=${monday}&appointment=00000000-0000-0000-0000-0000000000a1`, 'özet: satır randevuyu o günün takviminde açar')
  await page.locator('[data-testid=stale-pending]').screenshot({ path: out('2-ozet-uyari') })
  await page.unroute('**/api/v1/clinic/dashboard')
  await page.close()

  // 4) "Bu hatırlatmaları almak istemiyorum" sayfası
  for (const [tag, lang, opts] of [['mobil-tr', 'tr', devices['iPhone 13']], ['masaustu-en', 'en', { viewport: { width: 1280, height: 800 }, deviceScaleFactor: 2 }]]) {
    const ctx = await browser.newContext(opts)
    const p = await ctx.newPage()
    const pseen = watchErrors(p)
    // Geçersiz bağlantı (gerçek API)
    await p.goto(`${WEB}/hatirlatma-iptal${lang === 'en' ? '?lang=en' : ''}#t=gecersiz-belirtec`)
    await p.waitForSelector('[data-testid=unsub-invalid]')
    check(!p.url().includes('#t='), `${tag}: belirteç adres çubuğundan silindi`)
    check((await p.locator('h1').textContent()) === (lang === 'en' ? 'Invalid link' : 'Bağlantı geçersiz'), `${tag}: geçersiz bağlantı mesajı`)
    // Başarı (yanıt taklit edilir; kalıcı kayıt entegrasyon testinde): istek bir kez, belirteç başlıkta
    const calls = []
    await p.goto('about:blank') // aynı adreste yalnızca # değişirse sayfa yeniden yüklenmez (gerçekte bağlantı yeni sekmede açılır)
    await p.route('**/api/v1/public/reminders/unsubscribe', (route) => {
      calls.push({ method: route.request().method(), header: route.request().headers()['x-appointment-token'], url: route.request().url() })
      return route.fulfill({ json: { clinicName: 'Gülümseme Diş Kliniği', clinicPhone: '0216 555 00 11' } })
    })
    await p.goto(`${WEB}/hatirlatma-iptal${lang === 'en' ? '?lang=en' : ''}#t=ornek-belirtec`)
    await p.waitForSelector('[data-testid=unsub-done]')
    const text = await p.locator('[data-testid=unsub-done]').textContent()
    check(lang === 'en' ? text.includes('Gülümseme Diş Kliniği will no longer send you check-up reminder emails')
      : text.includes('Gülümseme Diş Kliniği size artık kontrol hatırlatması e-postası göndermeyecek'), `${tag}: başarı mesajı klinik adıyla`)
    check(text.includes(lang === 'en' ? 'confirmation, change and appointment reminder' : 'onay, değişiklik ve randevu hatırlatması'), `${tag}: randevu e-postalarının sürdüğü belirtiliyor`)
    check(calls.length === 1 && calls[0].method === 'POST' && calls[0].header === 'ornek-belirtec' && !calls[0].url.includes('ornek-belirtec'),
      `${tag}: tek istek, belirteç adreste değil başlıkta`)
    check(!p.url().includes('#t='), `${tag}: başarıdan sonra da adreste belirteç yok`)
    await p.screenshot({ path: out(`3-iptal-${tag}`) })
    check(pseen.errors.length === 0, `${tag}: konsol hatası yok`)
    await ctx.close()
  }

  check(seen.errors.length === 0, `panel: konsol hatası yok ${seen.errors.join(' | ')}`)
  await browser.close()
})
