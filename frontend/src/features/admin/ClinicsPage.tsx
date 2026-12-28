import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { useNavigate } from 'react-router-dom'
import { api, qs } from '../../api/client'
import type { ClinicListItem, PagedResult, ViewSessionResult } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'
import { ErrorAlert, FieldError, Modal, Pagination } from '../../components/ui'
import { useDateTime } from '../../components/hooks'

export function ClinicsPage() {
  const { t } = useTranslation()
  const fmt = useDateTime()
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [creating, setCreating] = useState(false)
  const [suspending, setSuspending] = useState<ClinicListItem | null>(null)
  const [viewing, setViewing] = useState<ClinicListItem | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const qc = useQueryClient()

  const { data, error, isLoading } = useQuery({
    queryKey: ['admin-clinics', search, page],
    queryFn: () => api<PagedResult<ClinicListItem>>(`/api/v1/admin/clinics${qs({ search, page, pageSize: 20 })}`),
  })

  const activate = useMutation({
    mutationFn: (id: string) => api(`/api/v1/admin/clinics/${id}/activate`, { method: 'POST' }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['admin-clinics'] }),
  })

  return (
    <div className="stack">
      <div className="row">
        <h1 style={{ margin: 0 }}>{t('admin.clinicsTitle')}</h1>
        <span className="spacer" />
        <button className="btn btn-cta" onClick={() => setCreating(true)}>+ {t('admin.newClinic')}</button>
      </div>
      {notice && <div className="alert alert-success">{notice}</div>}
      <ErrorAlert error={error ?? activate.error} />
      <div className="card">
        <input className="input" style={{ maxWidth: 320, marginBottom: '1rem' }} placeholder={t('common.search')} value={search}
          onChange={(e) => { setSearch(e.target.value); setPage(1) }} />
        {isLoading ? <p className="muted">{t('common.loading')}</p> : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr>
                <th>{t('admin.clinicName')}</th><th>{t('admin.slug')}</th><th>{t('admin.city')}</th>
                <th>{t('admin.userCount')}</th><th>{t('admin.status')}</th><th>{t('common.actions')}</th>
              </tr></thead>
              <tbody>
                {data?.items.length === 0 && <tr><td colSpan={6} className="muted">{t('common.empty')}</td></tr>}
                {data?.items.map((c) => (
                  <tr key={c.id}>
                    <td><strong>{c.name}</strong><div className="hint">{fmt(c.createdAtUtc)}</div></td>
                    <td>{c.slug}</td>
                    <td>{c.city ?? '—'}</td>
                    <td>{c.userCount}</td>
                    <td><span className={`badge ${c.status === 'Active' ? 'badge-ok' : 'badge-off'}`}>{t(`clinicStatus.${c.status}`)}</span></td>
                    <td><div className="row" style={{ gap: '.4rem' }}>
                      <button className="btn btn-outline btn-sm" onClick={() => setViewing(c)}>{t('viewSession.open')}</button>
                      {c.status === 'Active'
                        ? <button className="btn btn-outline btn-sm" onClick={() => setSuspending(c)}>{t('admin.suspend')}</button>
                        : <button className="btn btn-outline btn-sm" onClick={() => activate.mutate(c.id)}>{t('admin.activate')}</button>}
                    </div></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        {data && <Pagination page={data.page} pageSize={data.pageSize} total={data.total} onPage={setPage} />}
      </div>

      {creating && <CreateClinicModal onClose={() => setCreating(false)} onCreated={(sent) => {
        setCreating(false)
        setNotice(sent ? t('admin.created') : `${t('admin.created')} ${t('admin.emailNotSent')}`)
        void qc.invalidateQueries({ queryKey: ['admin-clinics'] })
      }} />}
      {suspending && <SuspendModal clinic={suspending} onClose={() => setSuspending(null)} onDone={() => {
        setSuspending(null)
        void qc.invalidateQueries({ queryKey: ['admin-clinics'] })
      }} />}
      {viewing && <ViewSessionModal clinic={viewing} onClose={() => setViewing(null)} />}
    </div>
  )
}

function CreateClinicModal({ onClose, onCreated }: { onClose: () => void; onCreated: (emailSent: boolean) => void }) {
  const { t } = useTranslation()
  const [f, setF] = useState({ name: '', slug: '', phone: '', email: '', address: '', city: '', district: '', adminFullName: '', adminEmail: '', adminLanguage: 'Tr' })
  const set = (k: keyof typeof f) => (e: { target: { value: string } }) => setF({ ...f, [k]: e.target.value })
  const m = useMutation({
    mutationFn: () => api<{ invitationEmailSent: boolean }>('/api/v1/admin/clinics', { method: 'POST', json: f }),
    onSuccess: (r) => onCreated(r.invitationEmailSent),
  })
  const submit = (e: FormEvent) => { e.preventDefault(); m.mutate() }

  return (
    <Modal title={t('admin.newClinic')} onClose={onClose}>
      <form onSubmit={submit}>
        <ErrorAlert error={m.error} />
        <div className="field"><label>{t('admin.clinicName')} *</label><input className="input" value={f.name} onChange={set('name')} required /><FieldError error={m.error} field="name" /></div>
        <div className="field"><label>{t('admin.slug')} *</label><input className="input" value={f.slug} onChange={(e) => setF({ ...f, slug: e.target.value.toLowerCase() })} required /><span className="hint">{t('admin.slugHelp')}</span><FieldError error={m.error} field="slug" /></div>
        <div className="grid-2">
          <div className="field"><label>{t('admin.phone')}</label><input className="input" value={f.phone} onChange={set('phone')} /></div>
          <div className="field"><label>{t('admin.clinicEmail')}</label><input className="input" type="email" value={f.email} onChange={set('email')} /></div>
          <div className="field"><label>{t('admin.city')}</label><input className="input" value={f.city} onChange={set('city')} /></div>
          <div className="field"><label>{t('admin.district')}</label><input className="input" value={f.district} onChange={set('district')} /></div>
        </div>
        <div className="field"><label>{t('admin.address')}</label><input className="input" value={f.address} onChange={set('address')} /></div>
        <h3>{t('admin.adminSection')}</h3>
        <div className="grid-2">
          <div className="field"><label>{t('admin.adminName')} *</label><input className="input" value={f.adminFullName} onChange={set('adminFullName')} required /></div>
          <div className="field"><label>{t('admin.adminEmail')} *</label><input className="input" type="email" value={f.adminEmail} onChange={set('adminEmail')} required /><FieldError error={m.error} field="email" /></div>
        </div>
        <div className="field"><label>{t('common.language')}</label>
          <select className="input" value={f.adminLanguage} onChange={set('adminLanguage')}>
            <option value="Tr">{t('languages.Tr')}</option><option value="En">{t('languages.En')}</option>
          </select>
        </div>
        <p className="hint">{t('admin.invitationInfo')}</p>
        <div className="row"><span className="spacer" />
          <button type="button" className="btn btn-outline" onClick={onClose}>{t('common.cancel')}</button>
          <button className="btn btn-cta" disabled={m.isPending}>{t('common.create')}</button>
        </div>
      </form>
    </Modal>
  )
}

function SuspendModal({ clinic, onClose, onDone }: { clinic: ClinicListItem; onClose: () => void; onDone: () => void }) {
  const { t } = useTranslation()
  const [reason, setReason] = useState('')
  const m = useMutation({
    mutationFn: () => api(`/api/v1/admin/clinics/${clinic.id}/suspend`, { method: 'POST', json: { reason } }),
    onSuccess: onDone,
  })
  return (
    <Modal title={t('admin.suspend')} onClose={onClose}>
      <p>{t('admin.suspendConfirm', { name: clinic.name })}</p>
      <ErrorAlert error={m.error} />
      <div className="field"><label>{t('admin.suspendReason')} *</label><textarea className="input" rows={3} value={reason} onChange={(e) => setReason(e.target.value)} /></div>
      <div className="row"><span className="spacer" />
        <button className="btn btn-outline" onClick={onClose}>{t('common.cancel')}</button>
        <button className="btn btn-danger" disabled={!reason.trim() || m.isPending} onClick={() => m.mutate()}>{t('admin.suspend')}</button>
      </div>
    </Modal>
  )
}

function ViewSessionModal({ clinic, onClose }: { clinic: ClinicListItem; onClose: () => void }) {
  const { t } = useTranslation()
  const { startViewSession } = useAuth()
  const navigate = useNavigate()
  const [editMode, setEditMode] = useState(false)
  const [reason, setReason] = useState('')
  const m = useMutation({
    mutationFn: () => api<ViewSessionResult>(`/api/v1/admin/clinics/${clinic.id}/view-session`, { method: 'POST', json: { editMode, reason } }),
    onSuccess: (v) => { startViewSession(v); navigate('/panel') },
  })
  return (
    <Modal title={`${t('viewSession.title')}: ${clinic.name}`} onClose={onClose}>
      <ErrorAlert error={m.error} />
      <label className="row" style={{ marginBottom: '1rem' }}>
        <input type="checkbox" checked={editMode} onChange={(e) => setEditMode(e.target.checked)} /> {t('viewSession.editMode')}
      </label>
      {!editMode && <p className="hint" data-testid="view-readonly-note">{t('viewSession.readonlyNote')}</p>}
      {editMode && (
        <div className="field"><label>{t('viewSession.reason')} *</label>
          <textarea className="input" rows={3} value={reason} onChange={(e) => setReason(e.target.value)} />
          <span className="hint">{t('viewSession.reasonHelp')}</span>
        </div>
      )}
      <div className="row"><span className="spacer" />
        <button className="btn btn-outline" onClick={onClose}>{t('common.cancel')}</button>
        <button className="btn btn-cta" disabled={m.isPending || (editMode && reason.trim().length < 10)} onClick={() => m.mutate()}>{t('viewSession.start')}</button>
      </div>
    </Modal>
  )
}
