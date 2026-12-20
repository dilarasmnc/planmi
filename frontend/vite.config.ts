import { readFileSync, writeFileSync } from 'node:fs'
import { resolve } from 'node:path'
import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv, type Plugin } from 'vite'
import { securityHeaders } from './security-headers.js'

/** Derleme sonunda dist/staticwebapp.config.json'a güvenlik başlıklarını (CSP dahil) yazar (Azure Static Web Apps). */
function staticWebAppHeaders(headers: Record<string, string>): Plugin {
  let outDir = 'dist'
  return {
    name: 'planmi-swa-headers',
    apply: 'build',
    configResolved(c) { outDir = resolve(c.root, c.build.outDir) },
    closeBundle() {
      const file = resolve(outDir, 'staticwebapp.config.json')
      const config = JSON.parse(readFileSync(file, 'utf8'))
      config.globalHeaders = { ...config.globalHeaders, ...headers }
      writeFileSync(file, JSON.stringify(config, null, 2) + '\n')
    },
  }
}

// .env dosyası proje kökünde tutulur (backend ile ortak). Yalnızca VITE_ ile başlayanlar istemciye gömülür.
export default defineConfig(({ mode }) => {
  const headers = securityHeaders({ ...loadEnv(mode, '..', 'VITE_'), ...process.env })
  return {
    plugins: [react(), staticWebAppHeaders(headers)],
    envDir: '..',
    server: { port: 5173 },
    // CI'daki E2E derlenmiş uygulamayı canlıdaki başlıklarla (CSP altında) çalıştırır.
    preview: { headers },
  }
})
