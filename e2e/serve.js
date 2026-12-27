// Yerel E2E ortamı: `npm run serve`. API + web'i ayrı veritabanı (PlanMiE2E) ve ayrı portlarla (5081 / 5174) açar; Ctrl+C ile kapanır.
// Demo veritabanına (PlanMi) ve demo portlarına (5080 / 5173) dokunmaz; demo açıkken de çalışır. CI bunu kullanmaz (e2e.yml).
const { spawn, spawnSync } = require('node:child_process')
const fs = require('node:fs')
const path = require('node:path')
const { WEB, API, up } = require('./lib')

const DATABASE = 'PlanMiE2E'
const root = path.resolve(__dirname, '..')
const frontend = path.join(root, 'frontend')
const vite = 'node_modules/vite/bin/vite.js'
// Ayrı çıktı klasörleri: demo API'si açıkken DLL kilidine takılmaz, frontend/dist değişmez.
const apiOut = path.join(root, 'artifacts', 'e2e-api')
const webOut = path.join(root, 'artifacts', 'e2e-web')

function fail(message) { console.error(`HATA: ${message}`); process.exit(1) }

/** Bağlantı dizesi ortamdan, yoksa .env'den okunur; yalnızca veritabanı adı değişir. Değer (şifre içerir) hiçbir yere yazdırılmaz. */
function e2eConnectionString() {
  const key = 'ConnectionStrings__Default'
  const file = path.join(root, '.env')
  const line = fs.existsSync(file) ? fs.readFileSync(file, 'utf8').split(/\r?\n/).find((l) => l.trim().startsWith(`${key}=`)) : undefined
  const value = process.env[key] ?? line?.trim().slice(key.length + 1).trim().replace(/^"|"$/g, '')
  if (!value) fail(`${key} bulunamadı. Repo kökünde: Copy-Item .env.example .env`)
  const name = /(^|;)(\s*(?:Database|Initial Catalog)\s*=)[^;]*/i
  if (!name.test(value)) fail(`${key} içinde Database= yok.`)
  return value.replace(name, `$1$2${DATABASE}`)
}

function step(text, command, args, cwd = root, env = {}) {
  console.log(`> ${text}`)
  const r = spawnSync(command, args, { cwd, env: { ...process.env, ...env }, stdio: 'inherit' })
  if (r.error || r.status !== 0) fail(`${text}: başarısız${r.error ? ` (${r.error.code})` : ''}.`)
}

const children = []
let closing = false
function close(code) {
  if (closing) return
  closing = true
  for (const c of children) c.kill()
  process.exitCode = code
}
function start(name, command, args, cwd, env) {
  const c = spawn(command, args, { cwd, env: { ...process.env, ...env }, stdio: 'inherit' })
  c.on('error', (e) => { console.error(`${name}: ${e.message}`); close(1) })
  c.on('exit', (code) => { if (!closing) { console.error(`${name} kapandı (çıkış kodu ${code}).`); close(1) } })
  children.push(c)
}

async function main() {
  const connection = e2eConnectionString()
  if (await up(`${API}/health`) || await up(WEB)) fail(`E2E portları zaten kullanımda (${API}, ${WEB}).`)
  step('SQL Server ve Mailpit', 'docker', ['compose', 'up', '-d', '--wait', 'sqlserver', 'mailpit'])
  step('API derleniyor', 'dotnet', ['build', 'backend/src/PlanMi.Api', '--nologo', '-v', 'q', '-o', apiOut])
  // CI'daki gibi derlenmiş web + `vite preview`: Vite aynı projede ikinci bir geliştirme sunucusuna (demo) izin vermez.
  const webEnv = {
    VITE_API_BASE_URL: API,
    VITE_MAP_TILE_URL: 'https://tiles.e2e.invalid/{z}/{x}/{y}.png',
    VITE_MAP_TILE_ATTRIBUTION: 'E2E test karoları',
    VITE_MAP_PROVIDER_NAME: 'E2E Tiles',
  }
  step('Web derleniyor', process.execPath, [vite, 'build', '--outDir', webOut, '--emptyOutDir', '--logLevel', 'warn'], frontend, webEnv)

  // e2e.yml'deki değerlerle aynı: yüksek limitler, sahte AI, e-postalar yalnızca Mailpit'e. Boş değer .env'dekini geçersiz kılar.
  const limits = ['AuthPerMinute', 'PublicPerMinute', 'OtpPerHour', 'BookingPerHour', 'AiPerHour', 'AiContentPerHour']
  start('API', 'dotnet', [path.join(apiOut, 'PlanMi.Api.dll')], path.join(root, 'backend/src/PlanMi.Api'), {
    ASPNETCORE_ENVIRONMENT: 'Development',
    ASPNETCORE_URLS: API,
    ConnectionStrings__Default: connection,
    Cors__AllowedOrigins: WEB,
    App__PublicWebUrl: WEB,
    Seed__SuperAdminEmail: '', Seed__SuperAdminPassword: '',
    Email__Provider: 'Smtp',
    Email__Smtp__Host: 'localhost', Email__Smtp__Port: '1025', Email__Smtp__UseStartTls: 'false',
    Email__Smtp__Username: '', Email__Smtp__Password: '',
    Email__FromAddress: 'no-reply@planmi.local', Email__DailyLimit: '0',
    Storage__Provider: 'LocalDisk',
    Storage__LocalDisk__RootPath: path.join(root, 'uploads', 'e2e'),
    Storage__LocalDisk__PublicBaseUrl: `${API}/files`,
    Ai__Provider: 'Fake',
    ...Object.fromEntries(limits.map((l) => [`RateLimits__${l}`, '1000'])),
  })
  start('Web', process.execPath, [vite, 'preview', '--outDir', webOut, '--port', new URL(WEB).port, '--strictPort'], frontend, webEnv)
  for (let i = 0; i < 120 && !closing; i++) {
    if (await up(`${API}/health`) && await up(WEB)) {
      console.log(`\nE2E ortamı hazır (veritabanı ${DATABASE}): ${WEB}\nBaşka bir pencerede: cd e2e; npm test\nKapatmak için: Ctrl+C`)
      return
    }
    await new Promise((r) => setTimeout(r, 1000))
  }
  if (!closing) { console.error('HATA: API veya web 120 saniyede açılmadı.'); close(1) }
}

process.on('SIGINT', () => close(0))
process.on('SIGTERM', () => close(0))
main().catch((e) => { console.error(e.message); close(1) })
