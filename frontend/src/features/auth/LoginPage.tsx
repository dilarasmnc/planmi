import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, Navigate, useLocation, useNavigate } from 'react-router-dom'
import { useAuth } from '../../auth/AuthContext'
import { ErrorAlert } from '../../components/ui'
import { AuthShell } from './AuthShell'

export function LoginPage() {
  const { t } = useTranslation()
  const { login, user } = useAuth()
  const navigate = useNavigate()
  const location = useLocation()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)

  if (user) return <Navigate to="/panel" replace />

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await login(email, password)
      const from = (location.state as { from?: string } | null)?.from
      navigate(from && from.startsWith('/panel') ? from : '/panel', { replace: true })
    } catch (err) {
      setError(err)
    } finally {
      setBusy(false)
    }
  }

  return (
    <AuthShell title={t('auth.loginTitle')}>
      <form onSubmit={submit} noValidate>
        <ErrorAlert error={error} />
        <div className="field">
          <label htmlFor="email">{t('auth.email')}</label>
          <input id="email" className="input" type="email" autoComplete="username" required value={email} onChange={(e) => setEmail(e.target.value)} />
        </div>
        <div className="field">
          <label htmlFor="password">{t('auth.password')}</label>
          <input id="password" className="input" type="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)} />
        </div>
        <button className="btn btn-cta" disabled={busy || !email || !password}>{busy ? t('common.loading') : t('auth.submit')}</button>
        <p style={{ textAlign: 'center', marginBottom: 0 }}><Link to="/forgot-password">{t('auth.forgot')}</Link></p>
      </form>
    </AuthShell>
  )
}
