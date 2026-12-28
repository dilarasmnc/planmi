import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { api, qs } from '../../api/client'
import type { PagedResult, UserListItem, UserRole } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'
import { ErrorAlert, Pagination } from '../../components/ui'
import { useDateTime } from '../../components/hooks'

const CLINIC_ROLES: UserRole[] = ['ClinicAdmin', 'Dentist', 'Receptionist']

export function UsersPage() {
  const { t } = useTranslation()
  const fmt = useDateTime()
  const { user: me } = useAuth()
  const qc = useQueryClient()
  const [search, setSearch] = useState('')
  const [role, setRole] = useState('')
  const [page, setPage] = useState(1)
  const [notice, setNotice] = useState<string | null>(null)

  const { data, error, isLoading } = useQuery({
    queryKey: ['admin-users', search, role, page],
    queryFn: () => api<PagedResult<UserListItem>>(`/api/v1/admin/users${qs({ search, role, page, pageSize: 20 })}`),
  })
  const refresh = () => qc.invalidateQueries({ queryKey: ['admin-users'] })

  const changeRole = useMutation({
    mutationFn: ({ id, role }: { id: string; role: UserRole }) => api(`/api/v1/admin/users/${id}/role`, { method: 'PUT', json: { role } }),
    onSuccess: () => { setNotice(t('common.saved')); void refresh() },
  })
  const toggle = useMutation({
    mutationFn: (u: UserListItem) => api(`/api/v1/admin/users/${u.id}/${u.isActive ? 'deactivate' : 'activate'}`, { method: 'POST' }),
    onSuccess: () => void refresh(),
  })
  const reset = useMutation({
    mutationFn: (id: string) => api(`/api/v1/admin/users/${id}/password-reset`, { method: 'POST' }),
    onSuccess: () => setNotice(t('admin.resetSent')),
  })

  return (
    <div className="stack">
      <h1>{t('admin.usersTitle')}</h1>
      {notice && <div className="alert alert-success">{notice}</div>}
      <ErrorAlert error={error ?? changeRole.error ?? toggle.error ?? reset.error} />
      <div className="card">
        <div className="row" style={{ marginBottom: '1rem' }}>
          <input className="input" style={{ maxWidth: 280 }} placeholder={t('common.search')} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1) }} />
          <select className="input" style={{ maxWidth: 220 }} value={role} onChange={(e) => { setRole(e.target.value); setPage(1) }}>
            <option value="">{t('common.all')}</option>
            {(['SuperAdmin', ...CLINIC_ROLES] as UserRole[]).map((r) => <option key={r} value={r}>{t(`roles.${r}`)}</option>)}
          </select>
        </div>
        {isLoading ? <p className="muted">{t('common.loading')}</p> : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr>
                <th>{t('staff.fullName')}</th><th>{t('admin.clinic')}</th><th>{t('admin.role')}</th>
                <th>{t('admin.status')}</th><th>{t('admin.lastLogin')}</th><th>{t('common.actions')}</th>
              </tr></thead>
              <tbody>
                {data?.items.length === 0 && <tr><td colSpan={6} className="muted">{t('common.empty')}</td></tr>}
                {data?.items.map((u) => {
                  const isSelf = u.id === me?.id
                  return (
                    <tr key={u.id}>
                      <td><strong>{u.fullName}</strong><div className="hint">{u.email}</div></td>
                      <td>{u.clinicName ?? '—'}</td>
                      <td>
                        {u.role === 'SuperAdmin' || isSelf ? t(`roles.${u.role}`) : (
                          <select className="input" style={{ padding: '.3rem .5rem', minWidth: '11rem' }} aria-label={t('admin.changeRole')} value={u.role}
                            onChange={(e) => changeRole.mutate({ id: u.id, role: e.target.value as UserRole })}>
                            {CLINIC_ROLES.map((r) => <option key={r} value={r}>{t(`roles.${r}`)}</option>)}
                          </select>
                        )}
                      </td>
                      <td><span className={`badge ${u.isActive ? 'badge-ok' : 'badge-off'}`}>{t(u.isActive ? 'common.active' : 'common.inactive')}</span></td>
                      <td>{u.lastLoginAtUtc ? fmt(u.lastLoginAtUtc) : t('common.never')}</td>
                      <td><div className="row" style={{ gap: '.4rem' }}>
                        <button className="btn btn-outline btn-sm" onClick={() => reset.mutate(u.id)}>{t('admin.sendReset')}</button>
                        {!isSelf && <button className="btn btn-outline btn-sm" onClick={() => toggle.mutate(u)}>{t(u.isActive ? 'admin.deactivate' : 'admin.activateUser')}</button>}
                      </div></td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
        {data && <Pagination page={data.page} pageSize={data.pageSize} total={data.total} onPage={setPage} />}
      </div>
    </div>
  )
}
