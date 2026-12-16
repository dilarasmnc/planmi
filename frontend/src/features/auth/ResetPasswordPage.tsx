import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useSearchParams } from 'react-router-dom'
import { api } from '../../api/client'
import { ErrorAlert } from '../../components/ui'
import { AuthShell } from './AuthShell'

/** Hem "şifremi unuttum" hem de davet (ilk şifre belirleme) bağlantıları buraya gelir. */
export function ResetPasswordPage() {
  const { t } = useTranslation()
  const [params] = useSearchParams()
  const token = params.get('token')
  const [pw, setPw] = useState('')
  const [pw2, setPw2] = useState('')
  const [done, setDone] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  const mismatch = pw2.length > 0 && pw !== pw2

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (pw !== pw2) return
    setBusy(true)
    setError(null)
    try {
      await api('/api/v1/auth/reset-password', { method: 'POST', json: { token, newPassword: pw } })
      setDone(true)
    } catch (err) {
      setError(err)
    } finally {
      setBusy(false)
    }
  }

  return (
    <AuthShell title={t('auth.resetTitle')}>
      {!token ? (
        <div className="alert alert-error">{t('auth.missingToken')}</div>
      ) : done ? (
        <div className="alert alert-success">{t('auth.resetDone')}</div>
      ) : (
        <form onSubmit={submit}>
          <ErrorAlert error={error} />
          <div className="field">
            <label htmlFor="pw">{t('auth.newPassword')}</label>
            <input id="pw" className="input" type="password" autoComplete="new-password" value={pw} onChange={(e) => setPw(e.target.value)} />
            <span className="hint">{t('auth.passwordRule')}</span>
          </div>
          <div className="field">
            <label htmlFor="pw2">{t('auth.newPasswordRepeat')}</label>
            <input id="pw2" className="input" type="password" autoComplete="new-password" value={pw2} onChange={(e) => setPw2(e.target.value)} />
            {mismatch && <span className="hint" style={{ color: 'var(--pm-danger)' }}>{t('auth.passwordMismatch')}</span>}
          </div>
          <button className="btn btn-cta" disabled={busy || !pw || pw !== pw2}>{t('common.save')}</button>
        </form>
      )}
      <p style={{ textAlign: 'center', marginBottom: 0 }}><Link to="/login">{t('auth.backToLogin')}</Link></p>
    </AuthShell>
  )
}
