import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { api, qs } from '../../api/client'
import type { AuditLogItem, ClinicListItem, PagedResult } from '../../api/types'
import { ErrorAlert, Pagination } from '../../components/ui'
import { useDateTime } from '../../components/hooks'
import { AUDIT_ACTION_CODES, auditActionLabel } from './auditActions'

export function AuditLogsPage() {
  const { t, i18n } = useTranslation()
  const fmt = useDateTime()
  const [clinicId, setClinicId] = useState('')
  const [action, setAction] = useState('')
  const [page, setPage] = useState(1)

  const clinics = useQuery({
    queryKey: ['admin-clinics-all'],
    queryFn: () => api<PagedResult<ClinicListItem>>('/api/v1/admin/clinics?pageSize=100'),
  })
  const { data, error, isLoading } = useQuery({
    queryKey: ['audit', clinicId, action, page],
    queryFn: () => api<PagedResult<AuditLogItem>>(`/api/v1/admin/audit-logs${qs({ clinicId, action, page, pageSize: 50 })}`),
  })
  const clinicName = (id: string | null) => clinics.data?.items.find((c) => c.id === id)?.name ?? (id ? id.slice(0, 8) : '—')

  return (
    <div className="stack">
      <h1>{t('admin.auditTitle')}</h1>
      <ErrorAlert error={error} />
      <div className="card">
        <div className="row" style={{ marginBottom: '1rem' }}>
          <select className="input" style={{ maxWidth: 260 }} value={clinicId} onChange={(e) => { setClinicId(e.target.value); setPage(1) }}>
            <option value="">{t('admin.allClinics')}</option>
            {clinics.data?.items.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </select>
          <input className="input" style={{ maxWidth: 260 }} placeholder={t('admin.filterAction')} aria-label={t('admin.filterAction')} list="audit-actions"
            value={action} onChange={(e) => { setAction(e.target.value); setPage(1) }} />
          <datalist id="audit-actions">
            {AUDIT_ACTION_CODES.map((c) => <option key={c} value={c}>{auditActionLabel(c, i18n.language)}</option>)}
          </datalist>
        </div>
        {isLoading ? <p className="muted">{t('common.loading')}</p> : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr>
                <th>{t('admin.when')}</th><th>{t('admin.actor')}</th><th>{t('admin.action')}</th>
                <th>{t('admin.clinic')}</th><th>{t('common.details')}</th><th>{t('admin.ip')}</th>
              </tr></thead>
              <tbody>
                {data?.items.length === 0 && <tr><td colSpan={6} className="muted">{t('common.empty')}</td></tr>}
                {data?.items.map((a) => (
                  <tr key={a.id}>
                    <td style={{ whiteSpace: 'nowrap' }}>{fmt(a.createdAtUtc)}</td>
                    <td>{a.actorEmail ?? '—'}{a.actorRole && <div className="hint">{t(`roles.${a.actorRole}`)}</div>}</td>
                    <td data-testid="audit-action" title={a.action}>{auditActionLabel(a.action, i18n.language)}</td>
                    <td>{clinicName(a.clinicId)}</td>
                    <td>
                      <details data-testid="audit-details">
                        <summary>{t('admin.rawDetails')}</summary>
                        <code style={{ fontSize: '.75rem', wordBreak: 'break-all' }}>{a.action}{a.details ? ` ${a.details}` : ''}</code>
                      </details>
                    </td>
                    <td>{a.ipAddress ?? '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        {data && <Pagination page={data.page} pageSize={data.pageSize} total={data.total} onPage={setPage} />}
      </div>
    </div>
  )
}
