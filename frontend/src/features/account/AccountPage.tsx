import { useMutation } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { useNavigate } from 'react-router-dom'
import { api } from '../../api/client'
import { useAuth } from '../../auth/AuthContext'
import { ErrorAlert } from '../../components/ui'
import './account.css'

/**
 * Hesabım → şifre değiştir (4.4: canlıda ilk girişten sonra süper admin şifresini değiştirir, sonra Seed__SuperAdminPassword silinir).
 * Tüm roller kullanır. API (`POST /auth/change-password`) mevcut şifreyi doğrular, şifre politikasını uygular ve kullanıcının tüm
 * oturumlarını kapatır; bu yüzden başarıdan sonra yeniden giriş istenir. Süper admin görüntüleme oturumunda kapalıdır.
 */
export function AccountPage() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const { user, viewSession, logout } = useAuth()
  const [current, setCurrent] = useState('')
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
      await api('/api/v1/auth/change-password', { method: 'POST', json: { currentPassword: current, newPassword: pw } })
      setDone(true)
      setCurrent(''); setPw(''); setPw2('')
    } catch (err) {
      setError(err)
    } finally {
      setBusy(false)
    }
  }

  const relogin = () => void logout().finally(() => navigate('/login'))

  return (
    <div className="account-page">
      <h1>{t('account.title')}</h1>
      <p className="muted">{user?.email}</p>
      {viewSession ? (
        <div className="alert alert-warning">{t('account.viewSession')}</div>
      ) : done ? (
        <div className="alert alert-success" role="status" data-testid="account-done">
          <p style={{ marginTop: 0 }}>{t('account.done')}</p>
          <button type="button" className="btn btn-cta" onClick={relogin}>{t('account.relogin')}</button>
        </div>
      ) : (
        <form className="card" onSubmit={submit} data-testid="account-form">
          <h2 style={{ marginTop: 0 }}>{t('account.changePassword')}</h2>
          <ErrorAlert error={error} />
          <div className="field">
            <label htmlFor="acc-current">{t('account.currentPassword')}</label>
            <input id="acc-current" className="input" type="password" autoComplete="current-password" value={current} onChange={(e) => setCurrent(e.target.value)} />
          </div>
          <div className="field">
            <label htmlFor="acc-new">{t('auth.newPassword')}</label>
            <input id="acc-new" className="input" type="password" autoComplete="new-password" aria-describedby="acc-rule" value={pw} onChange={(e) => setPw(e.target.value)} />
            <span className="hint" id="acc-rule">{t('auth.passwordRule')}</span>
          </div>
          <div className="field">
            <label htmlFor="acc-new2">{t('auth.newPasswordRepeat')}</label>
            <input id="acc-new2" className="input" type="password" autoComplete="new-password" aria-describedby={mismatch ? 'acc-mismatch' : undefined}
              value={pw2} onChange={(e) => setPw2(e.target.value)} />
            {mismatch && <span className="hint" id="acc-mismatch" style={{ color: 'var(--pm-danger)' }}>{t('auth.passwordMismatch')}</span>}
          </div>
          <p className="hint">{t('account.sessionsNote')}</p>
          <button className="btn btn-cta" data-testid="account-submit" disabled={busy || !current || !pw || pw !== pw2}>{t('account.submit')}</button>
        </form>
      )}
      {!viewSession && !done && <LogoutAllCard />}
    </div>
  )
}

/** Cihaz kaybı (F2.2): bu oturum dahil tüm cihazlardaki oturumlar kapanır. */
function LogoutAllCard() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const { logoutAll } = useAuth()
  const m = useMutation({ mutationFn: logoutAll, onSuccess: () => navigate('/login') })
  return (
    <section className="card" data-testid="logout-all">
      <h2 style={{ marginTop: 0 }}>{t('account.logoutAll')}</h2>
      <ErrorAlert error={m.error} />
      <p>{t('account.logoutAllHelp')}</p>
      <button type="button" className="btn btn-danger" disabled={m.isPending}
        onClick={() => { if (window.confirm(t('account.logoutAllConfirm'))) m.mutate() }}>{t('account.logoutAll')}</button>
    </section>
  )
}
