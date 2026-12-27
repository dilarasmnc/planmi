import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router-dom'
import App from './App'
import { AuthProvider } from './auth/AuthContext'
import './i18n'
import './theme/theme.css'

// Yeni sürüm yayınlanınca açık sekmedeki eski sayfa paketleri sunucudan kalkar; paket inemezse sayfa bir kez yenilenir.
window.addEventListener('vite:preloadError', () => {
  const key = 'planmi.chunkReloadAt'
  if (Date.now() - Number(sessionStorage.getItem(key) ?? 0) < 60_000) return
  sessionStorage.setItem(key, String(Date.now()))
  window.location.reload()
})

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <BrowserRouter>
      <AuthProvider>
        <App />
      </AuthProvider>
    </BrowserRouter>
  </StrictMode>,
)
