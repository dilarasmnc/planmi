// Takvim: tıklayarak randevu, e-postasız hasta uyarısı, KVKK zorunluluğu, mesai dışı onayı, sürükle-bırak taşıma,
// çift randevu engeli, çok seanslı seri + seri iptali sorusu, tarih seçici, durum renkleri, iptalleri gösterme,
// tedavi türü sıralaması, özet sayfası (bugünün randevuları). Kurulum API ile yapılır; test edilen akış arayüzdedir.
const { chromium } = require('playwright')
const { WEB, check, shot, call, createClinicViaApi, standardWeek, nextMonday, trDate, todayIstanbul, login, watchErrors, run } = require('./lib')

const out = (n) => shot('cal', n)

/** Rapor sayfasında tüm yüzdeler dile uygun mu (TR: %80, EN: 80%), mobilde tablolar kart düzeninde ve taşmıyor mu. */
async function checkReportFormat(page, lang, mobile) {
  const texts = await page.locator('.stat-value, .meter-value, .hbar-value .hint').allTextContents()
  const percents = texts.map((x) => x.replace(/^\s*·\s*/, '').trim()).filter((x) => x.includes('%'))
  const ok = lang === 'en' ? /^\d[\d.,]*%$/ : /^%\d[\d.,]*$/
  // Doluluk yüzdeleri haftanın gününe bağlıdır (pazar günü klinik kapalı → ünite doluluğu "—"); iptal ve gelmeme oranı her zaman var.
  check(percents.length >= 4 && percents.every((x) => ok.test(x)), `${lang.toUpperCase()} yüzde biçimi (${percents.length} değer): ${percents.join(' ')}`)
  if (!mobile) return
  await page.click('.report-page button[aria-pressed]')
  await page.waitForSelector('[data-testid=daily-table]')
  for (const name of ['dentists', 'units', 'daily']) {
    const table = page.locator(`[data-testid=${name}-table]`)
    if (await table.count() === 0) continue
    check(await table.locator('thead').isHidden(), `${lang.toUpperCase()} mobil: ${name} tablosu kart düzeninde (başlık gizli)`)
    const display = await table.locator('tbody tr').first().evaluate((e) => getComputedStyle(e).display)
    check(display === 'flex', `${lang.toUpperCase()} mobil: ${name} satırları kart (${display})`)
  }
  const overflow = await page.evaluate(() => {
    const bad = [...document.querySelectorAll('.report-page .table-wrap, .report-page .card')]
      .filter((e) => e.scrollWidth > e.clientWidth + 1).map((e) => `${e.className}:${e.firstElementChild?.dataset.testid}:${e.scrollWidth}/${e.clientWidth}`)
    return { bad, page: document.documentElement.scrollWidth > window.innerWidth }
  })
  check(overflow.bad.length === 0 && !overflow.page, `${lang.toUpperCase()} mobil: rapor tablolarında yatay taşma yok ${JSON.stringify(overflow)}`)
  await page.click('.report-page button[aria-pressed]')
}

run('Takvim ve randevu formu', async () => {
  // ---- Kurulum (API) ----
  const { admin, email, password } = await createClinicViaApi('takvim')
  const s = await call(admin, 'GET', '/api/v1/clinic/settings')
  await call(admin, 'PUT', '/api/v1/clinic/settings', { ...s, phone: '0212 555 00 00', address: 'Test Cad. 1' })
  const dentists = []
  for (const name of ['Dt. Ali Kaya', 'Dt. Zeynep Ak']) {
    const d = await call(admin, 'POST', '/api/v1/clinic/dentists', { fullName: name, isBookableOnline: true, isVisibleOnPage: true, displayOrder: dentists.length, isActive: true })
    await call(admin, 'PUT', `/api/v1/clinic/dentists/${d.id}/schedule`, standardWeek())
    dentists.push(d)
  }
  await call(admin, 'POST', '/api/v1/clinic/units', { name: 'Ünite 2', isActive: true, displayOrder: 1 })
  const monday = nextMonday()

  // ---- Arayüz ----
  const browser = await chromium.launch()
  const page = await browser.newPage({ viewport: { width: 1400, height: 900 }, deviceScaleFactor: 2 })
  const seen = watchErrors(page)
  await login(page, email, password)
  await page.click('nav >> text=Takvim')
  await page.waitForSelector('.cal')
  // Tarih seçici: açılır ay takviminden gün seç
  await page.click('.cal-toolbar .date-btn')
  await page.waitForSelector('.date-pop')
  while (await page.locator(`.date-pop-day[data-date="${monday}"]`).count() === 0) await page.click('.date-pop [aria-label="Sonraki ay"]')
  await page.screenshot({ path: out('0-date-picker') })
  await page.click(`.date-pop-day[data-date="${monday}"]`)
  check(await page.inputValue('.cal-toolbar .date-text') === trDate(monday), 'açılır takvimden seçilen gün GG.AA.YYYY gösterildi')
  await page.waitForTimeout(400)
  const gridStart = await page.locator('.cal-time').first().textContent()
  const gs = Number(gridStart.slice(0, 2)) * 60 + Number(gridStart.slice(3, 5))
  const yFor = (min) => (min - gs) * 1.1
  const cols = page.locator('.cal-col')
  check(await cols.count() === 2, 'gün görünümünde 2 hekim sütunu')
  const tt = async () => page.locator('#tt option').allTextContents()

  // 1) Boş alana tıkla → 10:00 formu; e-postasız hasta uyarısı; KVKK zorunlu
  await cols.nth(0).click({ position: { x: 60, y: yFor(600) + 3 } })
  await page.waitForSelector('.modal')
  check(await page.inputValue('#tm') === '10:00', 'tıklanan saat forma geldi (10:00)')
  check(await page.inputValue('#dd') === trDate(monday), 'formda tarih GG.AA.YYYY')
  await page.fill('#pn', 'Mehmet Demir')
  await page.fill('#pp', '0532 111 22 33')
  check(await page.locator('.modal .alert-warning').first().textContent().then((t) => t.includes('hatırlatma gönderilemez')), 'e-postasız hasta uyarısı')
  const types = await tt()
  await page.selectOption('#tt', { label: types.find((x) => x.startsWith('Muayene')) })
  check(await page.locator('.modal button[type=submit]').isDisabled(), 'KVKK işaretlenmeden kaydet kapalı')
  await page.waitForSelector('.chip')
  check(await page.locator('#cp').count() === 0 && await page.isVisible('[data-testid=complaint-locked]'), 'şikâyet alanı açık rıza olmadan kapalı')
  await page.check('[data-testid=staff-explicit]')
  await page.fill('#cp', 'Sağ üst dişte hassasiyet')
  await page.screenshot({ path: out('1-form') })
  await page.check('[data-testid=staff-notice]')
  await page.click('.modal button[type=submit]')
  await page.waitForSelector('.modal .facts')
  check(await page.locator('.modal .alert-warning').textContent().then((t) => t.includes('hatırlatma gönderilemez')), 'kayıt sonrası e-posta uyarısı ayrıntıda')
  await page.click('.modal [aria-label=Kapat]')

  // 2) Mesai dışı (19:00) → onay → kayıt ve işaret; tarih elle "GG.AA.YYYY" yazılır
  await page.click('text=+ Yeni randevu')
  await page.fill('#pn', 'Elif Şahin')
  await page.fill('#pe', 'elif@example.com')
  await page.selectOption('#tt', { label: types.find((x) => x.startsWith('Muayene')) })
  await page.selectOption('#dt', dentists[1].id)
  await page.fill('#dd', '31.02.2027')
  check(await page.locator('#dd.is-invalid').count() === 1, 'geçersiz tarih (31.02) işaretlendi')
  await page.fill('#dd', trDate(monday))
  await page.fill('#tm', '19:00')
  await page.check('[data-testid=staff-notice]')
  await page.click('.modal button[type=submit]')
  await page.waitForSelector('text=Mesai dışı, yine de kaydet')
  await page.screenshot({ path: out('2-outside-confirm') })
  await page.click('text=Mesai dışı, yine de kaydet')
  await page.waitForSelector('.modal .badge-outside')
  check(true, 'mesai dışı randevu onayla kaydedildi ve işaretlendi')
  await page.click('.modal [aria-label=Kapat]')
  await page.waitForSelector('.appt.is-outside')
  check(await page.locator('.appt.is-outside').count() === 1, 'takvimde mesai dışı işareti')

  // 3) Sürükle-bırak: 10:00 (Ali) → 11:00 (Zeynep)
  const range = `from=${monday}T00:00:00%2B03:00&to=${monday}T23:59:00%2B03:00`
  await page.locator('.appt', { hasText: 'Mehmet Demir' }).dragTo(cols.nth(1), { sourcePosition: { x: 20, y: 4 }, targetPosition: { x: 60, y: yFor(660) + 4 } })
  // Takvim sunucudan yenilenene kadar beklenir (sabit süre yük altında yetmiyor); sonra kayıt API'den denetlenir.
  const landed = (time) => cols.nth(1).locator('.appt', { hasText: 'Mehmet Demir' }).filter({ hasText: time }).waitFor({ timeout: 10_000 })
  await landed('11:00')
  let m = (await call(admin, 'GET', `/api/v1/clinic/appointments?${range}`)).find((x) => x.patientName === 'Mehmet Demir')
  check(m.dentistId === dentists[1].id && m.startUtc.startsWith(`${monday}T08:00`), 'sürükle-bırak: hekim ve saat değişti (11:00 TR = 08:00Z)')

  // 4) Molaya sürükle → onay penceresi
  await page.locator('.appt', { hasText: 'Mehmet Demir' }).dragTo(cols.nth(1), { sourcePosition: { x: 20, y: 4 }, targetPosition: { x: 60, y: yFor(12 * 60 + 45) + 4 } })
  await page.waitForSelector('.modal >> text=Mesai dışı randevu')
  check((await page.locator('.modal p').first().textContent()).includes(trDate(monday)), 'onay sorusunda tarih GG.AA.YYYY')
  await page.screenshot({ path: out('3-drag-outside') })
  await page.click('.modal >> text=Mesai dışı, yine de kaydet')
  await landed('12:45')
  m = (await call(admin, 'GET', `/api/v1/clinic/appointments?${range}`)).find((x) => x.patientName === 'Mehmet Demir')
  check(m.isOutsideWorkingHours && m.startUtc.startsWith(`${monday}T09:45`), 'molaya sürüklenen randevu onayla kaydedildi')

  // 5) Çift randevu: Elif'in 19:00'una Mehmet'i sürükle → hata
  await page.evaluate(() => { document.querySelector('.cal-scroll').scrollTop = 450 })
  await page.waitForTimeout(200)
  await page.locator('.appt', { hasText: 'Mehmet Demir' }).dragTo(cols.nth(1), { sourcePosition: { x: 20, y: 4 }, targetPosition: { x: 60, y: yFor(19 * 60) + 4 } })
  await page.waitForSelector('.alert-error')
  check(true, 'çift randevu reddedildi: ' + await page.locator('.alert-error').first().textContent())
  await page.locator('.alert-error').first().click()

  // 6) Çok seanslı seri
  await page.click('text=+ Yeni randevu')
  await page.fill('#pn', 'Can Yıldız')
  await page.fill('#pe', 'can@example.com')
  await page.selectOption('#tt', { label: types.find((x) => x.startsWith('Kanal')) })
  await page.selectOption('#dt', dentists[0].id)
  await page.fill('#dd', trDate(monday))
  await page.fill('#tm', '14:00')
  await page.check('[data-testid=staff-notice]')
  await page.click('.modal button[type=submit]')
  await page.waitForSelector('text=Çok seanslı seriye dönüştür')
  await page.click('text=Çok seanslı seriye dönüştür')
  await page.waitForSelector('.session-list')
  check(await page.locator('.session-list li').count() === 3, 'seri: 3 seans')
  check(/\d{2}\.\d{2}\.\d{4}/.test(await page.locator('.session-list').innerText()), 'seans tarihleri GG.AA.YYYY')
  await page.click('.session-list >> text=Randevu ver')
  await page.waitForSelector('text=2. seans için randevu')
  check(await page.inputValue('#dd') !== trDate(monday), 'seans formu planlanan günle açıldı')
  await page.fill('#tm', '10:00')
  await page.check('[data-testid=staff-notice]')
  await page.click('.modal button[type=submit]')
  await page.waitForSelector('.modal .facts')
  await page.waitForSelector('text=Seans 2/3')
  check(true, 'seans 2 randevusu verildi')
  await page.click('.modal >> text=Seriyi iptal et')
  await page.waitForSelector('text=gelecek randevu var')
  await page.screenshot({ path: out('4-series-cancel') })
  await page.click('text=Hayır, randevular kalsın')
  await page.waitForSelector('.modal >> text=İptal')
  await page.click('.modal [aria-label=Kapat]')

  // 7) Durum renkleri + iptalleri göster
  const byName = (await call(admin, 'GET', `/api/v1/clinic/appointments?${range}`))
  const elif = byName.find((x) => x.patientName === 'Elif Şahin')
  await call(admin, 'POST', `/api/v1/clinic/appointments/${elif.id}/status`, { version: elif.version, status: 'Cancelled', reason: 'Hasta aradı' })
  await page.goto(`${WEB}/panel/calendar?date=${monday}`)
  await page.waitForSelector('.appt')
  check(await page.locator('.appt.status-Cancelled').count() === 0, 'iptaller varsayılan olarak gizli')
  await page.check('.cal-toggle input')
  await page.waitForSelector('.appt.status-Cancelled')
  check((await page.locator('.appt.status-Cancelled').textContent()).includes('İptal'), 'iptal edilen randevu "İptal" etiketiyle görünüyor')
  const colors = await page.locator('.appt.status-Confirmed').first().evaluate((e) => {
    const c = getComputedStyle(e); return [c.borderLeftColor, c.backgroundColor, c.borderLeftWidth]
  })
  check(colors[0] === 'rgb(91, 79, 209)' && colors[1] === 'rgb(230, 225, 255)' && colors[2] === '4px', 'onaylı: mor kenar + açık mor zemin ' + colors.join(' / '))
  await page.locator('.cal-scroll').evaluate((e) => { e.scrollTop = 0 })
  await page.screenshot({ path: out('5-day') })
  await page.click('.seg >> text=Ünite')
  await page.waitForTimeout(600)
  await page.screenshot({ path: out('6-day-units') })
  await page.click('.seg >> text=Hekim')
  await page.click('.seg >> text=Hafta')
  await page.waitForTimeout(800)
  check(/\d{2}\.\d{2}\.\d{4} – \d{2}\.\d{2}\.\d{4}/.test(await page.locator('.cal-toolbar strong').textContent()), 'haftalık başlık GG.AA.YYYY – GG.AA.YYYY')
  await page.screenshot({ path: out('7-week') })
  await page.uncheck('.cal-toggle input')

  // 8) Tedavi türü: "Tüm hekimlere ekle" varsayılan işaretli; sıralama okları
  await page.click('nav >> text=Tedavi türleri')
  // Liste yüklenmeden "Yeni" düğmesi pasif: yeni öğe her zaman listenin sonuna eklenir.
  await page.click('text=+ Yeni tedavi türü')
  check(await page.isChecked('.consent input'), '"Tüm hekimlere ekle" varsayılan işaretli')
  check(await page.locator('#ord').count() === 0, 'tedavi formunda sıra sayı alanı yok')
  await page.fill('#ntr', 'Diş beyazlatma')
  await page.fill('#nen', 'Teeth whitening')
  await page.screenshot({ path: out('8-treatment-form') })
  await page.click('.modal button[type=submit]')
  await page.waitForSelector('tr[data-treatment="Diş beyazlatma"]')
  const newNo = await page.locator('tr[data-treatment="Diş beyazlatma"] .order-no').textContent()
  check(newNo === '9', 'yeni tedavi listenin sonunda (9.): ' + newNo)
  const saved = page.waitForResponse((r) => r.url().endsWith('/api/v1/clinic/treatment-types/order') && r.request().method() === 'PUT')
  await page.click('[aria-label="Diş beyazlatma yukarı taşı"]')
  check((await saved).ok() && await page.locator('tr[data-treatment="Diş beyazlatma"] .order-no').textContent() === '8', 'yukarı ok: 9. → 8.')
  const tts = await call(admin, 'GET', '/api/v1/clinic/treatment-types?includeInactive=true')
  check(tts[7].name.tr === 'Diş beyazlatma', 'tedavi sırası kaydedildi (8.)')
  const ds = await call(admin, 'GET', '/api/v1/clinic/dentists')
  check(ds.every((d) => d.treatmentTypeIds.includes(tts[7].id)), 'yeni tedavi türü tüm hekimlere eklendi')

  // 9) Özet: bugünün randevuları (hekim bazında) ve sayılar. Bugün 00:00 her zaman geçmişte ve bugündür.
  const today = todayIstanbul()
  const exam = tts.find((x) => x.name.tr === 'Muayene')
  const book = (dentistId, time, name) => call(admin, 'POST', '/api/v1/clinic/appointments', {
    patient: { fullName: name, phone: '0532 000 00 00' }, treatmentTypeId: exam.id, dentistId,
    start: `${today}T${time}:00+03:00`, informationNoticeConfirmed: true, source: 'Phone', allowOutsideWorkingHours: true })
  await book(dentists[0].id, '00:00', 'Bugün Hasta 1')
  // Durumu değişecek randevular 00:00'da: gece yarısından hemen sonra çalışsa da başlangıçları geçmiştir.
  await book(dentists[1].id, '00:30', 'Bugün Hasta 2')
  const cancelled = (await book(dentists[0].id, '00:30', 'Bugün İptal')).appointment
  await call(admin, 'POST', `/api/v1/clinic/appointments/${cancelled.id}/status`, { version: cancelled.version, status: 'Cancelled', reason: 'Hasta aradı' })
  // Geçmişteki randevular geldi/gelmedi işaretlenebilir → tüm durumlar takvimde ve özette görünür.
  const t1 = (await call(admin, 'GET', `/api/v1/clinic/appointments?from=${today}T00:00:00%2B03:00&to=${today}T23:59:00%2B03:00`))
  const h1 = t1.find((x) => x.patientName === 'Bugün Hasta 1')
  await call(admin, 'POST', `/api/v1/clinic/appointments/${h1.id}/status`, { version: h1.version, status: 'Completed' })
  const ns = (await book(dentists[1].id, '00:00', 'Bugün Gelmedi')).appointment
  await call(admin, 'POST', `/api/v1/clinic/appointments/${ns.id}/status`, { version: ns.version, status: 'NoShow' })
  await page.goto(`${WEB}/panel/calendar?date=${today}`)
  await page.waitForSelector('.appt.status-Completed')
  await page.check('.cal-toggle input')
  await page.waitForSelector('.appt.status-Cancelled')
  await page.locator('.cal-scroll').evaluate((e) => { e.scrollTop = 0 })
  check(await page.locator('.appt.status-NoShow .appt-status').textContent() === 'Gelmedi', 'takvimde "Gelmedi" durumu yazıyla da görünüyor')
  await page.screenshot({ path: out('5b-statuses') })
  await page.uncheck('.cal-toggle input')
  await page.click('nav >> text=Özet')
  await page.waitForSelector('.today-group')
  check(await page.locator('[data-stat=today] .stat-value').textContent() === '3', 'özet: bugünkü randevu 3 (iptal hariç)')
  check(Number(await page.locator('[data-stat=weekCancelled] .stat-value').textContent()) >= 1, 'özet: bu haftaki iptal ≥ 1')
  check(await page.locator('.today-group').count() === 2, 'özet: hekim bazında 2 grup')
  check(await page.locator('.today-item >> text=Bugün İptal').count() === 0, 'özet listesinde iptal yok')
  await page.screenshot({ path: out('9-dashboard') })

  // 9b) Raporlar: varsayılan "Bu ay"; bugüne daraltınca sayılar ve oranlar API ile tutarlı.
  await page.click('nav >> text=Raporlar')
  await page.waitForSelector('[data-stat=total]')
  check(await page.locator('[aria-checked=true]').textContent() === 'Bu ay', 'rapor varsayılan dönemi "Bu ay"')
  check((await page.locator('[data-testid=survey-card]').textContent()).includes('henüz anket yanıtı yok') && await page.locator('[data-testid=survey-sent]').textContent() === '0',
    'iç memnuniyet anketi kartı (yanıt yokken)')
  await page.screenshot({ path: out('10-reports-month'), fullPage: true })
  const [fromInput, toInput] = await page.locator('.report-filters .date-text').all()
  await fromInput.fill(trDate(today)); await fromInput.press('Tab')
  await toInput.fill(trDate(today)); await toInput.press('Tab')
  await page.waitForFunction(() => document.querySelector('[data-stat=total] .stat-value')?.textContent === '4')
  check(await page.locator('[aria-checked=true]').textContent() === 'Özel', 'tarih elle değişince dönem "Özel"')
  check(await page.locator('[data-stat=cancellationRate] .stat-value').textContent() === '%25', 'iptal oranı %25 (1/4)')
  check(await page.locator('[data-stat=noShowRate] .stat-value').textContent() === '%50', 'gelmeme oranı %50 (1 gelmedi / 2 sonuçlanan)')
  check(await page.locator('[data-testid=dentists-table] tbody tr').count() === 2, 'hekim doluluk tablosunda 2 hekim')
  await checkReportFormat(page, 'tr', false)
  await page.click('text=Tablo görünümü')
  check(await page.locator('[data-testid=daily-table] tbody tr').count() === 1, 'günlük tablo görünümü: 1 gün')
  await page.selectOption('#report-dentist', { label: 'Dt. Ali Kaya' })
  await page.waitForFunction(() => document.querySelector('[data-stat=total] .stat-value')?.textContent === '2')
  check(await page.locator('[data-testid=units-table]').count() === 0, 'hekim filtresinde ünite tablosu yok')

  // 10) Mobil + EN
  const mob = await browser.newPage({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2 })
  const mseen = watchErrors(mob)
  await mob.goto(WEB + '/login')
  await mob.evaluate(() => localStorage.setItem('planmi.lang', 'en'))
  await login(mob, email, password)
  await mob.waitForSelector('.stat-row')
  await mob.screenshot({ path: out('m0-dashboard-en') })
  await mob.goto(`${WEB}/panel/calendar?date=${monday}`)
  await mob.waitForSelector('.cal')
  check(await mob.inputValue('.cal-toolbar .date-text') === monday.split('-').reverse().join('/'), 'EN arayüzde tarih DD/MM/YYYY')
  await mob.waitForTimeout(600)
  await mob.screenshot({ path: out('m1-calendar-en') })
  await mob.goto(`${WEB}/panel/reports`)
  await mob.waitForSelector('[data-stat=total]')
  check((await mob.locator('[data-testid=report-range]').textContent()).includes('/'), 'EN raporda tarih DD/MM/YYYY')
  await checkReportFormat(mob, 'en', true)
  await mob.screenshot({ path: out('m2-reports-en'), fullPage: true })
  await mob.evaluate(() => localStorage.setItem('planmi.lang', 'tr'))
  await mob.reload()
  await mob.waitForSelector('[data-stat=total]')
  await checkReportFormat(mob, 'tr', true)
  await mob.screenshot({ path: out('m3-reports-tr'), fullPage: true })

  const conflicts = seen.responses.filter((r) => r.startsWith('409'))
  check(seen.errors.filter((e) => !/409|Conflict/.test(e)).length === 0 && mseen.errors.length === 0, 'konsol hatası yok ' + JSON.stringify(seen.errors))
  check(conflicts.length >= 1, 'beklenen 409 (mesai dışı / çift randevu) yanıtları alındı')
  await browser.close()
})
