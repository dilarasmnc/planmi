import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { api } from '../../api/client'
import type { Language, StaffItem, UserRole } from '../../api/types'
import { useAuth, useClinicAccess } from '../../auth/AuthContext'
import { ErrorAlert, FieldError, Modal } from '../../components/ui'
import { useDateTime } from '../../components/hooks'

const ROLES: UserRole[] = ['ClinicAdmin', 'Dentist', 'Receptionist']

export function StaffPage() {
  const { t } = useTranslation()
  const fmt = useDateTime()
  const { user } = useAuth()
  const { readOnly } = useClinicAccess()
  const qc = useQueryClient()
  const [adding, setAdding] = useState(false)
  const [editing, setEditing] = useState<StaffItem | null>(null)
  const [notice, setNotice] = useState<string | null>(null)

  const { data, error, isLoading } = useQuery({ queryKey: ['staff'], queryFn: () => api<StaffItem[]>('/api/v1/clinic/staff') })
  const invite = useMutation({
    mutationFn: (id: string) => api(`/api/v1/clinic/staff/${id}/password-reset`, { method: 'POST' }),
    onSuccess: () => setNotice(t('staff.invited')),
  })
  const closeSessions = useMutation({
    mutationFn: (s: StaffItem) => api<{ closedSessions: number }>(`/api/v1/clinic/staff/${s.id}/revoke-sessions`, { method: 'POST' }),
    onMutate: () => setNotice(null),
    onSuccess: (r, s) => setNotice(t(r.closedSessions > 0 ? 'staff.sessionsClosed' : 'staff.noOpenSessions', { name: s.fullName })),
  })
  const refresh = () => qc.invalidateQueries({ queryKey: ['staff'] })

  return (
    <div className="stack">
      <div className="row">
        <h1 style={{ margin: 0 }}>{t('staff.title')}</h1>
        <span className="spacer" />
        {!readOnly && <button className="btn btn-cta" onClick={() => setAdding(true)}>+ {t('staff.new')}</button>}
      </div>
      {notice && <div className="alert alert-success" role="status">{notice}</div>}
      <ErrorAlert error={error ?? invite.error ?? closeSessions.error} />
      <div className="card table-wrap">
        {isLoading ? <p className="muted">{t('common.loading')}</p> : (
          <table className="table">
            <thead><tr><th>{t('staff.fullName')}</th><th>{t('staff.role')}</th><th>{t('staff.status')}</th><th>{t('admin.lastLogin')}</th><th>{t('common.actions')}</th></tr></thead>
            <tbody>
              {data?.map((s) => (
                <tr key={s.id}>
                  <td><strong>{s.fullName}</strong><div className="hint">{s.email}</div></td>
                  <td>{t(`roles.${s.role}`)}</td>
                  <td><span className={`badge ${s.isActive ? 'badge-ok' : 'badge-off'}`}>{t(s.isActive ? 'common.active' : 'common.inactive')}</span></td>
                  <td>{s.lastLoginAtUtc ? fmt(s.lastLoginAtUtc) : t('common.never')}</td>
                  <td><div className="row" style={{ gap: '.4rem' }}>
                    {!readOnly && <button className="btn btn-outline btn-sm" onClick={() => setEditing(s)} disabled={s.id === user?.id}>{t('common.edit')}</button>}
                    {!readOnly && <button className="btn btn-outline btn-sm" onClick={() => invite.mutate(s.id)}>{t('staff.invite')}</button>}
                    {!readOnly && s.id !== user?.id && <button className="btn btn-outline btn-sm" disabled={closeSessions.isPending} data-testid="close-sessions"
                      onClick={() => { if (window.confirm(t('staff.closeSessionsConfirm', { name: s.fullName }))) closeSessions.mutate(s) }}>{t('staff.closeSessions')}</button>}
                  </div></td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
      {adding && <StaffModal onClose={() => setAdding(false)} onSaved={() => { setAdding(false); setNotice(t('staff.invited')); void refresh() }} />}
      {editing && <StaffModal staff={editing} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); setNotice(t('common.saved')); void refresh() }} />}
    </div>
  )
}

function StaffModal({ staff, onClose, onSaved }: { staff?: StaffItem; onClose: () => void; onSaved: () => void }) {
  const { t } = useTranslation()
  const [f, setF] = useState({
    fullName: staff?.fullName ?? '', email: staff?.email ?? '', role: staff?.role ?? ('Dentist' as UserRole),
    isActive: staff?.isActive ?? true, preferredLanguage: staff?.preferredLanguage ?? ('Tr' as Language),
  })
  const m = useMutation({
    mutationFn: () => staff
      ? api(`/api/v1/clinic/staff/${staff.id}`, { method: 'PUT', json: f })
      : api('/api/v1/clinic/staff', { method: 'POST', json: f }),
    onSuccess: onSaved,
  })
  const submit = (e: FormEvent) => { e.preventDefault(); m.mutate() }
  return (
    <Modal title={staff ? t('common.edit') : t('staff.new')} onClose={onClose}>
      <form onSubmit={submit}>
        <ErrorAlert error={m.error} />
        <div className="field"><label>{t('staff.fullName')} *</label><input className="input" value={f.fullName} onChange={(e) => setF({ ...f, fullName: e.target.value })} required /></div>
        {!staff && <div className="field"><label>{t('staff.email')} *</label><input className="input" type="email" value={f.email} onChange={(e) => setF({ ...f, email: e.target.value })} required /><FieldError error={m.error} field="email" /></div>}
        <div className="grid-2">
          <div className="field"><label>{t('staff.role')}</label>
            <select className="input" value={f.role} onChange={(e) => setF({ ...f, role: e.target.value as UserRole })}>
              {ROLES.map((r) => <option key={r} value={r}>{t(`roles.${r}`)}</option>)}
            </select>
          </div>
          <div className="field"><label>{t('common.language')}</label>
            <select className="input" value={f.preferredLanguage} onChange={(e) => setF({ ...f, preferredLanguage: e.target.value as Language })}>
              <option value="Tr">{t('languages.Tr')}</option><option value="En">{t('languages.En')}</option>
            </select>
          </div>
        </div>
        {staff && <label className="row" style={{ marginBottom: '1rem' }}><input type="checkbox" checked={f.isActive} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> {t('common.active')}</label>}
        <div className="row"><span className="spacer" />
          <button type="button" className="btn btn-outline" onClick={onClose}>{t('common.cancel')}</button>
          <button className="btn btn-cta" disabled={m.isPending}>{t('common.save')}</button>
        </div>
      </form>
    </Modal>
  )
}
