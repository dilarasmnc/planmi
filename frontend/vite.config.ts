import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// .env dosyası proje kökünde tutulur (backend ile ortak). Yalnızca VITE_ ile başlayanlar istemciye gömülür.
export default defineConfig({
  plugins: [react()],
  envDir: '..',
  server: { port: 5173 },
})
