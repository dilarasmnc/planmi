// KVKK işleri (4.3): hasta e-postasındaki "Verilerimin silinmesini istiyorum" bağlantısı → talep sayfası (belirteç adresten silinir,
// onay kutusu zorunlu, TR mobil + EN masaüstü) → Özet uyarısı → Veri talepleri sayfası (kaç gündür bekliyor, "Bu işlem geri alınamaz"
// onay penceresi gelecek randevuyla, gerekçeli red, saklama süresi uyarısı ve listesi) → hastaya sonuç e-postaları (Mailpit) →
// süper admin "Zamanlanmış işler" kuru çalıştırma. Anonimleştirme envanteri ve gece işinin süre kuralları entegrasyon testlerinde (KvkkTests).
const { chromium, devices } = require('playwright')
const { WEB, MAILPIT, SA_EMAIL, SA_PASSWORD, check, shot, call, createClinicViaApi, standardWeek, nextMonday, login, watchErrors, run } = require('./lib')

const out = (n) => shot('kvkk', n)
const AXE_SOURCE = require('node:fs').readFileSync(require('node:path').join(require('node:path').dirname(require.resolve('axe-core')), 'axe.min.js'), 'utf8')
/** Panel ekranlarının axe taraması (WCAG 2.2 AA; ciddi/kritik bulgu olmamalı). */
async function axe(page, name) {
  if (!(await page.evaluate(() => !!window.axe))) await page.evaluate(AXE_SOURCE)
  const res = await page.evaluate(() => window.axe.run(document, {
    runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] }, resultTypes: ['violations'],
  }))
  const serious = res.violations.filter((v) => v.impact === 'serious' || v.impact === 'critical')
  check(serious.length === 0, `${name}: ciddi/kritik erişilebilirlik bulgusu yok` + (serious.length ? ' ' + JSON.stringify(serious.map((v) => ({ id: v.id, nodes: v.nodes.map((n) => n.target.join(' ')).slice(0, 4) }))) : ''))
}
const noOverflow = (p) => p.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)

/** Mailpit'te adrese giden ve konusu verilen önekle başlayan e-postaları (yeniden eskiye) okur. */
async function mailsTo(email, subjectStart, min = 1) {
  for (let i = 0; i < 40; i++) {
    const list = await (await fetch(`${MAILPIT}/api/v1/messages?limit=500`)).json()
    const found = list.messages.filter((m) => m.To.some((x) => x.Address === email) && m.Subject.startsWith(subjectStart))
    if (found.length >= min) return Promise.all(found.map(async (m) => (await fetch(`${MAILPIT}/api/v1/message/${m.ID}`)).json()))
    await new Promise((r) => setTimeout(r, 500))
  }
  throw new Error(`E-posta gelmedi: ${email} / ${subjectStart}`)
}
const linkIn = (mail) => mail.Text.match(/https?:\/\/\S+\/veri-silme\S*#t=\S+/)[0].replace(/^https?:\/\/[^/]+/, WEB)

run('KVKK: veri silme talebi ve gece işi ekranları', async () => {
  const c = await createClinicViaApi('kvkk')
  const s = await call(c.admin, 'GET', '/api/v1/clinic/settings')
  await call(c.admin, 'PUT', '/api/v1/clinic/settings', { ...s, phone: '0216 555 00 11', email: 'info@gulumseme.example', address: 'Moda Cd. 1', city: 'İstanbul', district: 'Kadıköy' })
  const d = await call(c.admin, 'POST', '/api/v1/clinic/dentists', { fullName: 'Dt. Elif Kaya', isBookableOnline: true, isVisibleOnPage: true, displayOrder: 0, isActive: true })
  await call(c.admin, 'PUT', `/api/v1/clinic/dentists/${d.id}/schedule`, standardWeek())
  const types = await call(c.admin, 'GET', '/api/v1/clinic/treatment-types')
  const exam = types.find((t) => t.name.tr === 'Muayene')
  const monday = nextMonday()
  const book = (name, email, hhmm) => call(c.admin, 'POST', '/api/v1/clinic/appointments', {
    patient: { fullName: name, phone: '0532 111 22 33', email, language: name.startsWith('Jane') ? 'En' : 'Tr' }, treatmentTypeId: exam.id,
    dentistId: d.id, start: `${monday}T${hhmm}:00+03:00`, source: 'Phone', informationNoticeConfirmed: true,
  })
  const stamp = Date.now()
  const approveEmail = `silme-${stamp}@example.com`
  const rejectEmail = `red-${stamp}@example.com`
  await book('Deniz Yıldız', approveEmail, '10:00')
  await book('Jane Doe', rejectEmail, '11:00')

  // 1) E-postanın altında bağlantı
  const [booked] = await mailsTo(approveEmail, 'Randevunuz onaylandı')
  check(booked.HTML.includes('Verilerimin silinmesini istiyorum'), 'hasta e-postasının altında "Verilerimin silinmesini istiyorum" bağlantısı')
  const link = linkIn(booked)
  const [bookedEn] = await mailsTo(rejectEmail, 'Your appointment')
  check(bookedEn.HTML.includes('I want my data deleted'), 'İngilizce e-postada "I want my data deleted"')
  const linkEn = linkIn(bookedEn)
  check(linkEn.includes('?lang=en'), 'İngilizce bağlantı dili taşır')

  const browser = await chromium.launch()

  // 2) Hasta sayfası: mobil TR (onay) ve masaüstü EN (red)
  for (const [tag, url, opts] of [['mobil-tr', link, devices['iPhone 13']], ['masaustu-en', linkEn, { viewport: { width: 1280, height: 800 }, deviceScaleFactor: 2 }]]) {
    const en = tag.endsWith('en')
    const ctx = await browser.newContext(opts)
    const p = await ctx.newPage()
    const pseen = watchErrors(p)
    await p.goto(`${WEB}/veri-silme${en ? "?lang=en" : ""}#t=gecersiz`)
    await p.waitForSelector('[data-testid=dr-invalid]')
    check((await p.locator('h1').textContent()) === (en ? 'Invalid link' : 'Bağlantı geçersiz'), `${tag}: geçersiz bağlantı mesajı`)
    await p.goto('about:blank')
    await p.goto(url)
    await p.waitForSelector('[data-testid=dr-form]')
    check(!p.url().includes('#t='), `${tag}: belirteç adres çubuğundan silindi`)
    const text = await p.locator('[data-testid=dr-form]').textContent()
    check(text.includes('Gülümseme Diş Kliniği') && !text.includes(en ? 'Jane' : 'Deniz'), `${tag}: klinik adı var, hasta adı yok`)
    check(text.includes(en ? 'Your future appointments are cancelled' : 'İleri tarihli randevularınız iptal edilir'), `${tag}: ne olacağı açıklanıyor`)
    await p.click('[data-testid=dr-submit]')
    await p.waitForSelector('.bk-field-error')
    check(await p.evaluate(() => document.activeElement?.id === 'dr-confirm'), `${tag}: kutu işaretlenmeden gönderilemez, odak kutuda`)
    await p.screenshot({ path: out(`1-sayfa-${tag}`), fullPage: true })
    check(await noOverflow(p), `${tag}: yatay taşma yok`)
    await p.check('#dr-confirm')
    await p.click('[data-testid=dr-submit]')
    await p.waitForSelector('[data-testid=dr-received]')
    check((await p.locator('h1').textContent()) === (en ? 'Your request has been received' : 'Talebiniz alındı'), `${tag}: talep alındı`)
    await p.reload()
    await p.waitForSelector('[data-testid=dr-received]')
    check(true, `${tag}: yenileyince de "alındı" (sekmede saklanan belirteçle; ikinci talep açılmaz)`)
    await p.screenshot({ path: out(`2-alindi-${tag}`), fullPage: true })
    check(pseen.errors.length === 0, `${tag}: konsol hatası yok ${pseen.errors.join(' | ')}`)
    await ctx.close()
  }
  check((await mailsTo(approveEmail, 'Veri silme talebiniz alındı')).length === 1, 'hastaya tek "talebiniz alındı" e-postası')
  await mailsTo(rejectEmail, 'Your data deletion request has been received')

  // 3) Panel: Özet uyarısı ve Veri talepleri
  const page = await browser.newPage({ viewport: { width: 1400, height: 900 }, deviceScaleFactor: 2 })
  const seen = watchErrors(page)
  await login(page, c.email, c.password)
  await page.goto(WEB + '/panel')
  await page.waitForSelector('[data-testid=dash-privacy]')
  check((await page.locator('[data-testid=dash-privacy-requests]').textContent()).includes('2 kişisel veri silme talebi karar bekliyor'), 'özet: bekleyen talep uyarısı')
  await page.click('[data-testid=dash-privacy] a')
  await page.waitForSelector('[data-testid=dr-table]')
  check(page.url().endsWith('/panel/data-requests'), 'özet bağlantısı Veri talepleri sayfasına gider')
  check(await page.locator('nav a[href="/panel/data-requests"]').isVisible(), 'menüde "Veri talepleri"')
  const waits = await page.locator('[data-testid=dr-waiting]').allTextContents()
  check(waits.length === 2 && waits.every((w) => w === '0 gündür bekliyor'), 'talepler kaç gündür beklediğiyle listeleniyor')
  check(await page.locator('[data-testid=dr-retention-empty]').isVisible(), 'saklama süresi: dolacak hasta yok mesajı')
  await page.screenshot({ path: out('3-panel'), fullPage: true })
  await axe(page, 'panel: veri talepleri')

  // Onay: "Bu işlem geri alınamaz", gelecek randevu listede
  const denizRow = page.locator('[data-testid=dr-row]', { hasText: 'Deniz Yıldız' })
  await denizRow.locator('[data-testid=dr-approve]').click()
  await page.waitForSelector('[data-testid=dr-approve-dialog]')
  const dialog = await page.locator('[data-testid=dr-approve-dialog]').textContent()
  check(dialog.includes('Bu işlem geri alınamaz.'), 'onay penceresi: "Bu işlem geri alınamaz."')
  check(dialog.includes('1 gelecek randevu "veri silme talebi" nedeniyle iptal edilecek') && dialog.includes('10:00') && dialog.includes('Dt. Elif Kaya'),
    'onay penceresi: gelecek randevu saat ve hekimle listeleniyor')
  await page.locator('.modal').screenshot({ path: out('4-onay-penceresi') })
  await axe(page, 'panel: onay penceresi')
  await page.click('[data-testid=dr-approve-confirm]')
  await page.waitForSelector('[data-testid=dr-row][data-status=Completed]')
  const done = await page.locator('[data-testid=dr-row][data-status=Completed]').textContent()
  check(done.includes('Anonim hasta') && done.includes('Tamamlandı') && done.includes('1 gelecek randevu iptal edildi') && done.includes('Ayşe Yönetici'),
    'onaydan sonra: Anonim hasta, Tamamlandı, iptal sayısı, karar veren')
  const [completed] = await mailsTo(approveEmail, 'Veri silme talebiniz tamamlandı')
  check(completed.Text.includes('ileri tarihli 1 randevunuz iptal edildi') && completed.Text.includes('en geç 7 gün'), 'sonuç e-postası: iptal sayısı ve yedek süresi')
  const all = await (await fetch(`${MAILPIT}/api/v1/messages?limit=500`)).json()
  check(!all.messages.some((m) => m.To.some((x) => x.Address === approveEmail) && m.Subject.startsWith('Randevunuz iptal')), 'ayrı iptal e-postası gitmedi')

  // Rapor: veri silme talebiyle iptal edilen randevu iptal oranına katılmaz, ayrı satırda gösterilir (4.3 ek karar)
  const [y, m, dd] = monday.split('-')
  await page.goto(WEB + '/panel/reports')
  await page.waitForSelector('[data-stat=total]')
  const fillDate = async (label, v) => { const f = page.getByLabel(label, { exact: true }); await f.fill(v); await f.press('Tab') }
  await fillDate('Bitiş', `${dd}.${m}.${y}`)
  await fillDate('Başlangıç', `${dd}.${m}.${y}`)
  await page.waitForSelector('[data-testid=report-data-request-cancelled]')
  check((await page.textContent('[data-testid=report-data-request-cancelled]')).includes('Veri silme nedeniyle iptal: 1'), 'rapor: "Veri silme nedeniyle iptal: 1" ayrı satır')
  check((await page.textContent('[data-stat=cancellationRate]')).includes('0 iptal'), 'rapor: iptal oranına katılmadı (0 iptal / toplam)')
  await page.locator('.stat-row').first().screenshot({ path: out('5b-rapor') })
  await page.goto(WEB + '/panel/data-requests')
  await page.waitForSelector('[data-testid=dr-row]')

  // Red: gerekçe zorunlu (en az 10 karakter), hastaya iletilir
  await page.locator('[data-testid=dr-row]', { hasText: 'Jane Doe' }).locator('[data-testid=dr-reject]').click()
  await page.waitForSelector('[data-testid=dr-reject-dialog]')
  await page.fill('[data-testid=dr-reason]', 'kısa')
  await page.click('[data-testid=dr-reject-confirm]')
  check((await page.locator('#dr-reason-hint').textContent()) === 'Gerekçe en az 10 karakter olmalı.', 'red: kısa gerekçe uyarısı')
  const reason = 'Devam eden tedaviniz nedeniyle kayıtları yasal süre boyunca saklamamız gerekiyor.'
  await page.fill('[data-testid=dr-reason]', reason)
  await page.locator('.modal').screenshot({ path: out('5-red-penceresi') })
  await page.click('[data-testid=dr-reject-confirm]')
  await page.waitForSelector('[data-testid=dr-row][data-status=Rejected]')
  check((await page.locator('[data-testid=dr-row][data-status=Rejected]').textContent()).includes(reason), 'red: gerekçe listede')
  const [rejected] = await mailsTo(rejectEmail, 'About your data deletion request')
  check(rejected.Text.includes(reason), 'red e-postası gerekçeyi hastanın dilinde iletir')
  await page.goto(WEB + '/panel')
  await page.waitForSelector('[data-testid=today-list], .stat-grid, h1')
  check(await page.locator('[data-testid=dash-privacy]').count() === 0, 'karar sonrası özet uyarısı kalkar')

  // Saklama süresi uyarısı ve listesi (yanıta iki hasta eklenerek ekran denetlenir; kural ve gece işi entegrasyon testinde)
  await page.route('**/api/v1/clinic/data-requests', async (route) => {
    const res = await route.fetch()
    const body = await res.json()
    body.retentionUpcoming = [
      { patientId: '00000000-0000-0000-0000-0000000000b1', patientName: 'Can Öz', lastActivityUtc: '2017-01-09T07:00:00Z', anonymizeOnOrAfterUtc: '2027-01-21T07:00:00Z', noticeRecorded: true },
      { patientId: '00000000-0000-0000-0000-0000000000b2', patientName: 'Selin Ak', lastActivityUtc: '2017-01-16T07:00:00Z', anonymizeOnOrAfterUtc: '2027-01-21T07:00:00Z', noticeRecorded: false },
    ]
    await route.fulfill({ response: res, json: body })
  })
  await page.goto(WEB + '/panel/data-requests')
  await page.waitForSelector('[data-testid=dr-retention-alert]')
  check((await page.locator('[data-testid=dr-retention-alert]').textContent())
    === 'Önümüzdeki 30 gün içinde 2 hastanın verisi saklama süresi dolduğu için anonimleştirilecek', 'saklama süresi uyarısı birebir metinle')
  const rows = await page.locator('[data-testid=dr-retention-row]').allTextContents()
  check(rows.length === 2 && rows[0].includes('Can Öz') && rows[0].includes('09.01.2017') && rows[0].includes('21.01.2027'), 'saklama listesi: hasta, son randevu, en erken anonimleştirme')
  await page.locator('[data-testid=dr-retention]').screenshot({ path: out('6-saklama') })
  await axe(page, 'panel: saklama süresi listesi')

  // Mobil panel: taşma yok
  await page.setViewportSize({ width: 390, height: 844 })
  await page.reload()
  await page.waitForSelector('[data-testid=dr-table]')
  check(await noOverflow(page), 'mobil panel: yatay taşma yok')
  await page.screenshot({ path: out('7-panel-mobil'), fullPage: true })
  await page.unroute('**/api/v1/clinic/data-requests')
  check(seen.errors.length === 0, `panel: konsol hatası yok ${seen.errors.join(' | ')}`)
  await page.close()

  // 4) Süper admin: Zamanlanmış işler, kuru çalıştırma
  const sa = await browser.newPage({ viewport: { width: 1400, height: 900 }, deviceScaleFactor: 2 })
  const saSeen = watchErrors(sa)
  await login(sa, SA_EMAIL, SA_PASSWORD)
  await sa.goto(WEB + '/panel/admin/jobs')
  await sa.waitForSelector('[data-testid=jobs-dry-run]')
  const before = await sa.locator('[data-testid=jobs-row]').count()
  await sa.click('[data-testid=jobs-dry-run]')
  await sa.waitForFunction((n) => document.querySelectorAll('[data-testid=jobs-row]').length > n, before)
  const first = sa.locator('[data-testid=jobs-row]').first()
  const ft = await first.textContent()
  check((await first.getAttribute('data-dry')) === 'true' && ft.includes('Kuru çalıştırma') && ft.includes('Elle'), 'kuru çalıştırma tabloda en üstte: tür ve tetikleyici')
  check(ft.includes('Anonimleştirilen hasta') && ft.includes('Silinen şikâyet') && ft.includes('Yönetici hatırlatması'), 'kalem başına sayılar')
  check((await first.locator('[data-testid=jobs-ok]').textContent()) === 'Yok', 'hata yok')
  check(await sa.locator('[data-testid=jobs-run]').isVisible(), 'geliştirmede "Şimdi çalıştır" düğmesi görünür')
  check(await sa.locator('nav a[href="/panel/admin/jobs"]').isVisible(), 'süper admin menüsünde "Zamanlanmış işler"')
  await sa.screenshot({ path: out('8-isler') })
  await axe(sa, 'süper admin: zamanlanmış işler')
  await sa.setViewportSize({ width: 390, height: 844 })
  check(await noOverflow(sa), 'mobil işler sayfası: yatay taşma yok')
  check(saSeen.errors.length === 0, `süper admin: konsol hatası yok ${saSeen.errors.join(' | ')}`)
  await browser.close()
})
