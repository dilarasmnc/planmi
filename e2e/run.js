// Uçtan uca testleri sırayla çalıştırır: `node run.js` (hepsi) veya `node run.js onboarding calendar`.
// Her betik ayrı süreçte çalışır; biri başarısız olursa diğerleri yine çalışır, sonunda çıkış kodu 1 olur.
const { spawnSync } = require('node:child_process')
const fs = require('node:fs')
const path = require('node:path')

const all = fs.readdirSync(__dirname).filter((f) => f.endsWith('.e2e.js')).sort()
const wanted = process.argv.slice(2)
const specs = wanted.length ? all.filter((f) => wanted.some((w) => f.startsWith(w))) : all
if (specs.length === 0) { console.error('Betik bulunamadı:', wanted.join(', ')); process.exit(2) }

const failed = []
for (const spec of specs) {
  const r = spawnSync(process.execPath, [path.join(__dirname, spec)], { stdio: ['inherit', 'inherit', 'pipe'], encoding: 'utf8' })
  process.stderr.write(r.stderr ?? '')
  if (r.status !== 0) {
    failed.push(spec)
    // CI günlüğü yalnızca girişle okunur; hata nedeni koşunun özetinde de görünsün (ör. tekrarlanmayan hatalar).
    if (process.env.GITHUB_ACTIONS) {
      const escape = (s) => s.replace(/%/g, '%25').replace(/\r/g, '%0D').replace(/\n/g, '%0A')
      console.log(`::error title=${spec}::${escape((r.stderr || `çıkış kodu ${r.status}`).trim().slice(0, 1500))}`)
    }
  }
}
console.log(failed.length ? `\n${failed.length}/${specs.length} betik başarısız: ${failed.join(', ')}` : `\n${specs.length} betik başarılı.`)
process.exit(failed.length ? 1 : 0)
