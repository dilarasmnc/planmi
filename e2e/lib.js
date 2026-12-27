// Uçtan uca testlerin ortak yardımcıları. Adresler ortam değişkeniyle değişir (CI ve lokal aynı betikleri kullanır).
// Varsayılanlar serve.js'in açtığı ayrı E2E ortamıdır; demo (5080 / 5173) değil.
const fs = require('node:fs')
const path = require('node:path')

const WEB = (process.env.E2E_WEB_URL ?? 'http://localhost:5174').replace(/\/$/, '')
const API = (process.env.E2E_API_URL ?? 'http://localhost:5081').replace(/\/$/, '')
const MAILPIT = (process.env.E2E_MAILPIT_URL ?? 'http://localhost:8025').replace(/\/$/, '')
const SA_EMAIL = process.env.E2E_SUPERADMIN_EMAIL ?? 'admin@planmi.local'
const SA_PASSWORD = process.env.E2E_SUPERADMIN_PASSWORD ?? 'ChangeMe!12345'
const SHOTS = path.resolve(process.env.E2E_SHOTS_DIR ?? path.join(__dirname, 'shots'))
const FIXTURES = path.join(__dirname, 'fixtures')
fs.mkdirSync(SHOTS, { recursive: true })

function check(cond, msg) {
  if (!cond) throw new Error('CHECK FAILED: ' + msg)
  console.log('  ok -', msg)
}

/** Dosya adı önekli ekran görüntüsü yolu: shot('onb', '1-dashboard') → shots/onb-1-dashboard.png */
const shot = (prefix, name) => path.join(SHOTS, `${prefix}-${name}.png`)

/** Yalnızca kurulum için doğrudan API çağrısı (onboarding testi bunu KULLANMAZ: her şey panelden). */
async function call(token, method, p, body) {
  const res = await fetch(API + p, {
    method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: 'Bearer ' + token } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  })
  const t = await res.text()
  if (!res.ok) throw new Error(`${method} ${p} → ${res.status} ${t}`)
  return t ? JSON.parse(t) : null
}

/** Kurulum için dosya yükleme (multipart, alan adı `file`). */
async function upload(token, p, file, fields = {}) {
  const form = new FormData()
  const type = file.endsWith('.png') ? 'image/png' : 'image/jpeg'
  form.append('file', new Blob([fs.readFileSync(path.join(FIXTURES, file))], { type }), file)
  for (const [k, v] of Object.entries(fields)) form.append(k, v)
  const res = await fetch(API + p, { method: 'POST', headers: { Authorization: 'Bearer ' + token }, body: form })
  if (!res.ok) throw new Error(`POST ${p} → ${res.status} ${await res.text()}`)
  return res.json()
}

/** Mailpit'ten verilen adrese giden son şifre belirleme linkini okur. */
async function resetLinkFor(email) {
  for (let i = 0; i < 40; i++) {
    const list = await (await fetch(`${MAILPIT}/api/v1/messages?limit=500`)).json()
    const msg = list.messages.find((m) => m.To.some((x) => x.Address === email))
    if (msg) {
      const full = await (await fetch(`${MAILPIT}/api/v1/message/${msg.ID}`)).json()
      const m = full.Text.match(/https?:\/\/\S+reset-password\?token=\S+/)
      if (m) return m[0].replace(/^https?:\/\/[^/]+/, WEB)
    }
    await new Promise((r) => setTimeout(r, 500))
  }
  throw new Error('Şifre belirleme e-postası gelmedi: ' + email)
}

/** Süper admin API ile klinik + yönetici oluşturur, yöneticinin şifresini belirler, token döner. */
async function createClinicViaApi(prefix, password = 'Yeni-Sifre-2026') {
  const sa = (await call(null, 'POST', '/api/v1/auth/login', { email: SA_EMAIL, password: SA_PASSWORD })).accessToken
  const slug = `${prefix}-${Math.random().toString(36).slice(2, 8)}`
  const email = `${slug}@klinik.test`
  await call(sa, 'POST', '/api/v1/admin/clinics', { name: 'Gülümseme Diş Kliniği', slug, adminFullName: 'Ayşe Yönetici', adminEmail: email })
  const link = await resetLinkFor(email)
  const token = decodeURIComponent(new URL(link).searchParams.get('token'))
  await call(null, 'POST', '/api/v1/auth/reset-password', { token, newPassword: password })
  const admin = (await call(null, 'POST', '/api/v1/auth/login', { email, password })).accessToken
  return { admin, email, password, slug }
}

const WEEKDAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']
/** Hafta içi 09:00–18:00, 12:30–13:30 mola. */
const standardWeek = () => [1, 2, 3, 4, 5].map((d) => ({
  dayOfWeek: WEEKDAYS[d], working: [{ start: '09:00:00', end: '18:00:00' }], breaks: [{ start: '12:30:00', end: '13:30:00' }],
}))

/** En az 7 gün sonraki pazartesi (yyyy-MM-dd). */
function nextMonday() {
  const d = new Date(); d.setUTCDate(d.getUTCDate() + 7)
  while (d.getUTCDay() !== 1) d.setUTCDate(d.getUTCDate() + 1)
  return d.toISOString().slice(0, 10)
}
const addDays = (s, n) => { const d = new Date(s + 'T12:00:00Z'); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10) }
/** 'yyyy-MM-dd' → arayüzdeki TR biçimi 'GG.AA.YYYY' (tarih alanına yazmak için). */
const trDate = (iso) => iso.split('-').reverse().join('.')
/** Klinik saat dilimindeki (İstanbul) bugünün tarihi. */
const todayIstanbul = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Istanbul' }).format(new Date())

async function login(page, email, password) {
  await page.goto(WEB + '/login')
  await page.fill('#email', email)
  await page.fill('#password', password)
  await page.click('button.btn-cta')
  await page.waitForURL('**/panel')
}

async function setPassword(page, email, password) {
  await page.goto(await resetLinkFor(email))
  await page.fill('#pw', password)
  await page.fill('#pw2', password)
  await page.click('button.btn-cta')
  await page.waitForSelector('.alert-success, .alert-error')
  if (await page.locator('.alert-error').count()) throw new Error('reset: ' + await page.locator('.alert-error').textContent())
}

/**
 * Sayfadaki hataları toplar: yakalanmamış istisnalar ve konsol hataları. Ağ hataları (4xx/5xx) ayrıca
 * `responses` listesine yazılır; test beklenenleri kendisi ayıklar.
 */
function watchErrors(page, sink = { errors: [], responses: [] }) {
  page.on('pageerror', (e) => sink.errors.push(e.message))
  page.on('console', (m) => m.type() === 'error' && !m.text().startsWith('Failed to load resource') && sink.errors.push(m.text()))
  page.on('response', (r) => r.status() >= 400 && sink.responses.push(`${r.status()} ${r.request().method()} ${new URL(r.url()).pathname}`))
  return sink
}

/** Adres yanıt veriyor mu? (durum kodu 2xx) */
const up = (url) => fetch(url, { signal: AbortSignal.timeout(5000) }).then((r) => r.ok, () => false)

/** Testler klinik ve hasta oluşturur: ortam açık olmalı ve demo veritabanı olmamalı (demo kliniği varsa durur). */
async function requireE2eEnvironment() {
  if (!await up(`${API}/health`)) throw new Error(`E2E ortamı kapalı (${API}). Önce başka bir pencerede: cd e2e; npm run serve`)
  if (await up(`${API}/api/v1/public/clinics/demo`)) {
    throw new Error(`${API} demo veritabanını kullanıyor; testler orada çalıştırılmaz. E2E_API_URL / E2E_WEB_URL değerlerini kaldırıp "npm run serve" kullanın.`)
  }
}

/** Betiği çalıştırır; hata olursa çıkış kodu 1 ile biter. `demo`: yalnızca demo kliniğiyle çalışan betik (screenshots.js). */
function run(name, fn, { demo = false } = {}) {
  const started = Date.now()
  console.log(`▶ ${name}`)
  Promise.resolve(demo ? undefined : requireE2eEnvironment())
    .then(fn)
    .then(() => console.log(`✔ ${name} (${((Date.now() - started) / 1000).toFixed(1)} sn)`))
    .catch((e) => { console.error(`✘ ${name}\n`, e); process.exit(1) })
}

module.exports = {
  WEB, API, MAILPIT, SA_EMAIL, SA_PASSWORD, SHOTS, FIXTURES, check, shot, call, upload, resetLinkFor, createClinicViaApi,
  standardWeek, nextMonday, addDays, trDate, todayIstanbul, login, setPassword, watchErrors, up, run,
}
