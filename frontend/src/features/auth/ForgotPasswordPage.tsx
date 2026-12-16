import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { api } from '../../api/client'
import { ErrorAlert } from '../../components/ui'
import { AuthShell } from './AuthShell'

export function ForgotPasswordPage() {
  const { t } = useTranslation()
  const [email, setEmail] = useState('')
  const [sent, setSent] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await api('/api/v1/auth/forgot-password', { method: 'POST', json: { email } })
      setSent(true)
    } catch (err) {
      setError(err)
    } finally {
      setBusy(false)
    }
  }

  return (
    <AuthShell title={t('auth.forgotTitle')}>
      {sent ? (
        <div className="alert alert-success">{t('auth.forgotSent')}</div>
      ) : (
        <form onSubmit={submit}>
          <p className="muted">{t('auth.forgotHelp')}</p>
          <ErrorAlert error={error} />
          <div className="field">
            <label htmlFor="email">{t('auth.email')}</label>
            <input id="email" className="input" type="email" required value={email} onChange={(e) => setEmail(e.target.value)} />
          </div>
          <button className="btn btn-cta" disabled={busy || !email}>{t('auth.sendLink')}</button>
        </form>
      )}
      <p style={{ textAlign: 'center', marginBottom: 0 }}><Link to="/login">{t('auth.backToLogin')}</Link></p>
    </AuthShell>
  )
}
