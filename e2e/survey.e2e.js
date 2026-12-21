// İç memnuniyet anketi (4.2): e-postadaki /anket#t=… sayfası (mobil TR + masaüstü EN): 1–5 puan zorunlu, isteğe bağlı yorum ve
// "sağlık bilgisi yazmayın" uyarısı, belirteç adresten silinir ve başlıkta gider, gönderim sonrası teşekkür; geçersiz / süresi dolmuş /
// zaten yanıtlanmış bağlantı, "isminiz olmadan iletilir" bilgisi. Panel: raporlardaki anket kartı (dağılım, isimsiz yorumlar). Gönderim zamanlaması, tek kullanımlık bağlantı ve
// kayıt entegrasyon testlerinde (NotificationTests); 3 saat beklenemeyeceği için burada API yanıtları taklit edilir.
const { chromium, devices } = require('playwright')
const { WEB, check, shot, createClinicViaApi, login, watchErrors, run } = require('./lib')

const out = (n) => shot('survey', n)
const noOverflow = (p) => p.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)
const HEAD = { clinicName: 'Gülümseme Diş Kliniği', dentistName: 'Dt. Elif Kaya', appointmentStartUtc: '2027-01-11T07:30:00Z', timeZoneId: 'Europe/Istanbul', language: 'Tr' }

run('İç memnuniyet anketi', async () => {
  const browser = await chromium.launch()

  for (const [tag, lang, opts] of [['mobil-tr', 'tr', devices['iPhone 13']], ['masaustu-en', 'en', { viewport: { width: 1280, height: 860 }, deviceScaleFactor: 2 }]]) {
    const ctx = await browser.newContext(opts)
    const p = await ctx.newPage()
    const seen = watchErrors(p)
    const q = lang === 'en' ? '?lang=en' : ''

    // Geçersiz bağlantı (gerçek API)
    await p.goto(`${WEB}/anket${q}#t=gecersiz`)
    await p.waitForSelector('[data-testid=sv-invalid]')
    check(!p.url().includes('#t='), `${tag}: belirteç adres çubuğundan silindi`)

    // Form (taklit): puansız gönderim engellenir, yorum isteğe bağlı, uyarı görünür
    const posts = []
    await p.route('**/api/v1/public/surveys', async (route) => {
      const req = route.request()
      if (req.method() === 'GET') return route.fulfill({ json: { ...HEAD, language: lang === 'en' ? 'En' : 'Tr' } })
      posts.push({ body: req.postDataJSON(), header: req.headers()['x-appointment-token'], url: req.url() })
      return route.fulfill({ json: { clinicName: HEAD.clinicName } })
    })
    await p.goto('about:blank')
    await p.goto(`${WEB}/anket${q}#t=ornek-anket`)
    await p.waitForSelector('[data-testid=sv-form]')
    const h1 = await p.locator('h1').textContent()
    check(h1 === (lang === 'en' ? 'How was your visit to Gülümseme Diş Kliniği?' : 'Gülümseme Diş Kliniği ziyaretiniz nasıldı?'), `${tag}: başlık klinik adıyla`)
    check((await p.locator('.sv-card .muted').textContent()).includes('11.01.2027 10:30') || (await p.locator('.sv-card .muted').textContent()).includes('11/01/2027 10:30'),
      `${tag}: randevu tarihi klinik saatiyle`)
    check(await p.locator('[data-testid=sv-health-warning]').isVisible(), `${tag}: "sağlık bilgisi yazmayın" uyarısı`)
    check((await p.locator('[data-testid=sv-anonymous]').textContent()) === (lang === 'en'
      ? 'Your comment and score are shared with the clinic without your name.' : 'Yorumunuz ve puanınız kliniğe isminiz olmadan iletilir.'), `${tag}: "isminiz olmadan iletilir" bilgisi`)
    check(await p.locator('[data-testid^=sv-score-]').count() === 5, `${tag}: 1–5 puan seçenekleri`)
    check(await noOverflow(p), `${tag}: yatay taşma yok`)
    const spill = await p.evaluate(() => {
      const card = document.querySelector('.sv-card').getBoundingClientRect()
      return [...document.querySelectorAll('.sv-card *')].filter((el) => el.getBoundingClientRect().right > card.right + 0.5).length
    })
    check(spill === 0, `${tag}: kart içeriği kart sınırından taşmıyor (${spill})`)
    await p.screenshot({ path: out(`1-form-${tag}`), fullPage: true })
    await p.click('[data-testid=sv-submit]')
    await p.waitForSelector('#sv-score-err')
    check(posts.length === 0, `${tag}: puan seçilmeden gönderilmez`)
    check(await p.evaluate(() => document.activeElement?.id) === 'sv-score-1', `${tag}: odak puan seçeneğine taşındı`)
    await p.click('[data-testid=sv-score-4]')
    check(await p.locator('#sv-score-err').count() === 0, `${tag}: puan seçilince hata kalkar`)
    await p.fill('[data-testid=sv-comment]', 'Randevu saatinde başladı.')
    check((await p.locator('#sv-count').textContent()).startsWith('25 / 500'), `${tag}: karakter sayacı`)
    await p.screenshot({ path: out(`2-dolu-${tag}`), fullPage: true })
    await p.click('[data-testid=sv-submit]')
    await p.waitForSelector('[data-testid=sv-done]')
    check(posts.length === 1 && posts[0].body.score === 4 && posts[0].body.comment === 'Randevu saatinde başladı.', `${tag}: puan ve yorum gönderildi`)
    check(posts[0].header === 'ornek-anket' && !posts[0].url.includes('ornek-anket'), `${tag}: belirteç adreste değil başlıkta`)
    check((await p.locator('[data-testid=sv-done]').textContent()).includes('Gülümseme Diş Kliniği'), `${tag}: teşekkür mesajı klinik adıyla`)
    await p.screenshot({ path: out(`3-tamam-${tag}`) })

    // Zaten yanıtlanmış ve süresi dolmuş bağlantılar
    for (const [code, status, testId] of [['survey.alreadyAnswered', 409, 'sv-answered'], ['survey.expired', 404, 'sv-expired']]) {
      await p.unroute('**/api/v1/public/surveys')
      await p.route('**/api/v1/public/surveys', (route) => route.fulfill({ status, json: { status, errorCode: code, title: 'x' } }))
      await p.goto('about:blank')
      await p.goto(`${WEB}/anket${q}#t=baska`)
      await p.waitForSelector(`[data-testid=${testId}]`)
      check(true, `${tag}: ${code} mesajı`)
    }
    check(seen.errors.length === 0, `${tag}: konsol hatası yok ${seen.errors.join(' | ')}`)
    await ctx.close()
  }

  // Panel: rapor kartı (sunucu yanıtının anket bölümü taklit edilir)
  const c = await createClinicViaApi('anket')
  const page = await browser.newPage({ viewport: { width: 1400, height: 900 }, deviceScaleFactor: 2 })
  const seen = watchErrors(page)
  await login(page, c.email, c.password)
  await page.route('**/api/v1/clinic/reports?*', async (route) => {
    const res = await route.fetch()
    const body = await res.json()
    body.survey = {
      enabled: true, sent: 12, responses: 8, averageScore: 4.25, responseRate: 0.6667, scoreCounts: [0, 1, 1, 1, 5],
      comments: [
        { date: body.from, dentistName: 'Dt. Elif Kaya', score: 5, comment: 'Randevu saatinde başladı.' },
        { date: body.from, dentistName: 'Dt. Ali Kaya', score: 2, comment: 'Bekleme süresi uzundu.' },
      ],
    }
    await route.fulfill({ response: res, json: body })
  })
  await page.click('nav >> text=Raporlar')
  await page.waitForSelector('[data-testid=survey-distribution]')
  const avg = await page.locator('[data-testid=survey-average]').textContent()
  check(avg === '4,3', `rapor: ortalama puan TR biçiminde (${avg})`)
  check((await page.locator('[data-testid=survey-card]').textContent()).includes('yanıt oranı %67'), 'rapor: yanıt oranı')
  const bars = await page.locator('[data-testid=survey-distribution] li').allTextContents()
  check(bars.length === 5 && bars[0].startsWith('5 puan') && bars[0].includes('5 · %63'), 'rapor: puan dağılımı (5 → 1, sayı ve yüzde)')
  check(await page.locator('[data-testid=survey-comments] li').count() === 2, 'rapor: yorumlar listelendi')
  const metas = await page.locator('[data-testid=survey-comments] li .hint').allTextContents()
  check(metas.length === 2 && metas.every((m) => m.split(' · ').length === 2) && metas[0].endsWith('Dt. Elif Kaya'), `rapor: yorumlar isimsiz (yalnızca gün · hekim) ${metas.join(' | ')}`)
  check((await page.locator('[data-testid=survey-card]').textContent()).includes('isimsiz'), 'rapor: isimsiz notu')
  check((await page.locator('[data-testid=survey-card]').textContent()).includes('hiçbir zaman herkese açık yayınlanmaz'), 'rapor: yayınlanmaz notu')
  await page.locator('[data-testid=survey-card]').screenshot({ path: out('4-rapor') })
  check(seen.errors.length === 0, `panel: konsol hatası yok ${seen.errors.join(' | ')}`)
  await browser.close()
})
