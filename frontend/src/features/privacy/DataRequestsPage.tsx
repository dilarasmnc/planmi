import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { api } from '../../api/client'
import type { LocalizedText } from '../../api/types'
import { useClinicAccess } from '../../auth/AuthContext'
import { ErrorAlert, Modal } from '../../components/ui'
import { formatZoned } from '../booking/time'
import { useClinicData, useLocalized } from '../calendar/data'
import { formatDate, utcToZoned } from '../calendar/time'
import './privacy.css'

type Status = 'Received' | 'Approved' | 'Rejected' | 'Completed'
interface FutureAppointment { startUtc: string; dentistName: string; treatment: LocalizedText }
interface RequestItem {
  id: string; version: string; patientId: string; patientName: string; patientAnonymized: boolean; status: Status
  requestedAtUtc: string; daysWaiting: number; decidedAtUtc: string | null; decidedByName: string | null; rejectionReason: string | null
  cancelledAppointments: number; futureAppointments: FutureAppointment[]
}
interface RetentionItem { patientId: string; patientName: string; lastActivityUtc: string; anonymizeOnOrAfterUtc: string; noticeRecorded: boolean }
interface Overview { requests: RequestItem[]; openCount: number; retentionUpcoming: RetentionItem[]; retentionMonths: number }

export const ADMIN_REMINDER_DAYS = 7
export const SUPER_ADMIN_DAYS = 20
const MIN_REASON = 10
const MAX_REASON = 1000

/**
 * Kişisel veri silme talepleri ve saklama süresi uyarısı (4.3; yalnızca klinik yöneticisi). Karar her zaman personelde, otomatik silme yok.
 * Onay geri alınamaz: gelecek randevular "veri silme talebi" nedeniyle iptal edilir, hasta anonimleştirilir; red gerekçesi hastaya iletilir.
 */
export function DataRequestsPage() {
  const { t, i18n } = useTranslation()
  const { isClinicAdmin } = useClinicAccess()
  const { settings } = useClinicData()
  const tz = settings?.timeZoneId ?? 'Europe/Istanbul'
  const lang = i18n.language
  const day = (iso: string) => formatDate(utcToZoned(iso, tz).date, lang)
  const q = useQuery({ queryKey: ['data-requests'], queryFn: () => api<Overview>('/api/v1/clinic/data-requests'), enabled: isClinicAdmin })
  const [approve, setApprove] = useState<RequestItem | null>(null)
  const [reject, setReject] = useState<RequestItem | null>(null)

  if (!isClinicAdmin) return <div className="alert alert-error" role="alert">{t('errors.auth.forbidden')}</div>
  const data = q.data
  return (
    <div className="stack priv-page">
      <h1>{t('dataRequests.title')}</h1>
      <p className="muted" style={{ marginTop: 0 }}>{t('dataRequests.intro')}</p>
      <ErrorAlert error={q.error} />

      <section className="card" aria-labelledby="dr-requests-title">
        <h2 id="dr-requests-title">{t('dataRequests.requests')}{data ? ` (${data.openCount})` : ''}</h2>
        <p className="hint">{t('dataRequests.rules', { admin: ADMIN_REMINDER_DAYS, superAdmin: SUPER_ADMIN_DAYS })}</p>
        {!data ? <p className="muted">{t('common.loading')}</p> : data.requests.length === 0 ? (
          <p className="muted" data-testid="dr-empty">{t('dataRequests.empty')}</p>
        ) : (
          <div className="table-wrap">
            <table className="table priv-table" data-testid="dr-table">
              <thead><tr>
                <th>{t('dataRequests.col.requested')}</th><th>{t('dataRequests.col.patient')}</th><th>{t('dataRequests.col.status')}</th>
                <th>{t('dataRequests.col.decision')}</th><th><span className="sr-only">{t('common.actions')}</span></th>
              </tr></thead>
              <tbody>
                {data.requests.map((r) => (
                  <tr key={r.id} data-testid="dr-row" data-status={r.status}>
                    <td className="card-title" data-label={t('dataRequests.col.requested')}>{day(r.requestedAtUtc)}</td>
                    <td data-label={t('dataRequests.col.patient')}>{r.patientAnonymized ? t('dataRequests.anonymous') : r.patientName}</td>
                    <td data-label={t('dataRequests.col.status')}>
                      <span className={`priv-badge priv-${r.status.toLowerCase()}`}>{t(`dataRequests.status.${r.status}`)}</span>
                      {r.status === 'Received' && (
                        <div className={`hint priv-wait ${waitLevel(r.daysWaiting)}`} data-testid="dr-waiting">
                          {t('dataRequests.waiting', { count: r.daysWaiting })}
                        </div>
                      )}
                    </td>
                    <td data-label={t('dataRequests.col.decision')}>
                      {r.decidedAtUtc ? (
                        <>
                          {day(r.decidedAtUtc)}{r.decidedByName ? ` · ${r.decidedByName}` : ''}
                          {r.status === 'Completed' && <div className="hint">{t('dataRequests.cancelledCount', { count: r.cancelledAppointments })}</div>}
                          {r.rejectionReason && <div className="hint priv-reason">{r.rejectionReason}</div>}
                        </>
                      ) : r.status === 'Completed' ? <span className="hint">{t('dataRequests.byRetention')}</span> : '—'}
                    </td>
                    <td className="priv-actions">
                      {r.status === 'Received' && (
                        <>
                          <button type="button" className="btn btn-cta btn-sm" onClick={() => setApprove(r)} data-testid="dr-approve">{t('dataRequests.approve')}</button>
                          <button type="button" className="btn btn-outline btn-sm" onClick={() => setReject(r)} data-testid="dr-reject">{t('dataRequests.reject')}</button>
                        </>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <section className="card" aria-labelledby="dr-retention-title" data-testid="dr-retention">
        <h2 id="dr-retention-title">{t('dataRequests.retention.heading')}</h2>
        {data && (data.retentionUpcoming.length === 0 ? (
          <p className="muted" data-testid="dr-retention-empty">{t('dataRequests.retention.empty', { months: data.retentionMonths })}</p>
        ) : (
          <>
            <p className="alert alert-warning" role="status" data-testid="dr-retention-alert">
              {t('dataRequests.retention.title', { count: data.retentionUpcoming.length })}
            </p>
            <p className="hint">{t('dataRequests.retention.rule', { months: data.retentionMonths })}</p>
            <div className="table-wrap">
              <table className="table priv-table" data-testid="dr-retention-table">
                <thead><tr>
                  <th>{t('dataRequests.col.patient')}</th><th>{t('dataRequests.retention.last')}</th><th>{t('dataRequests.retention.from')}</th>
                </tr></thead>
                <tbody>
                  {data.retentionUpcoming.map((p) => (
                    <tr key={p.patientId} data-testid="dr-retention-row">
                      <td className="card-title" data-label={t('dataRequests.col.patient')}>{p.patientName}</td>
                      <td data-label={t('dataRequests.retention.last')}>{day(p.lastActivityUtc)}</td>
                      <td data-label={t('dataRequests.retention.from')}>{day(p.anonymizeOnOrAfterUtc)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </>
        ))}
      </section>

      {approve && <ApproveDialog item={approve} tz={tz} onClose={() => setApprove(null)} />}
      {reject && <RejectDialog item={reject} onClose={() => setReject(null)} />}
    </div>
  )
}

const waitLevel = (days: number) => (days >= SUPER_ADMIN_DAYS ? 'priv-wait-danger' : days >= ADMIN_REMINDER_DAYS ? 'priv-wait-warn' : '')

function ApproveDialog({ item, tz, onClose }: { item: RequestItem; tz: string; onClose: () => void }) {
  const { t, i18n } = useTranslation()
  const loc = useLocalized()
  const qc = useQueryClient()
  const m = useMutation({
    mutationFn: () => api<RequestItem>(`/api/v1/clinic/data-requests/${item.id}/approve`, { method: 'POST', json: { version: item.version } }),
    onSuccess: () => { void qc.invalidateQueries({ queryKey: ['data-requests'] }); void qc.invalidateQueries({ queryKey: ['dashboard'] }); onClose() },
    onError: () => void qc.invalidateQueries({ queryKey: ['data-requests'] }),
  })
  return (
    <Modal title={t('dataRequests.approveTitle')} onClose={onClose}>
      <div className="stack" data-testid="dr-approve-dialog">
        <p className="alert alert-error" role="alert"><strong>{t('dataRequests.irreversible')}</strong></p>
        <p>{t('dataRequests.approveText', { name: item.patientName })}</p>
        <ul className="priv-list">
          <li>{t('dataRequests.effect1')}</li>
          <li>{t('dataRequests.effect2')}</li>
          <li>{t('dataRequests.effect3')}</li>
        </ul>
        {item.futureAppointments.length > 0 ? (
          <div data-testid="dr-future">
            <p><strong>{t('dataRequests.futureTitle', { count: item.futureAppointments.length })}</strong></p>
            <ul className="priv-list">
              {item.futureAppointments.map((a) => (
                <li key={a.startUtc}>{formatZoned(a.startUtc, tz, i18n.language)} · {a.dentistName} · {loc(a.treatment)}</li>
              ))}
            </ul>
          </div>
        ) : <p className="muted" data-testid="dr-no-future">{t('dataRequests.noFuture')}</p>}
        <p className="hint">{t('dataRequests.approveEmail')}</p>
        <ErrorAlert error={m.error} />
        <div className="row">
          <span className="spacer" />
          <button type="button" className="btn btn-outline" onClick={onClose}>{t('common.cancel')}</button>
          <button type="button" className="btn btn-danger" onClick={() => m.mutate()} disabled={m.isPending} data-testid="dr-approve-confirm">
            {t('dataRequests.approveConfirm')}
          </button>
        </div>
      </div>
    </Modal>
  )
}

function RejectDialog({ item, onClose }: { item: RequestItem; onClose: () => void }) {
  const { t } = useTranslation()
  const qc = useQueryClient()
  const [reason, setReason] = useState('')
  const [tooShort, setTooShort] = useState(false)
  const m = useMutation({
    mutationFn: () => api<RequestItem>(`/api/v1/clinic/data-requests/${item.id}/reject`, { method: 'POST', json: { version: item.version, reason: reason.trim() } }),
    onSuccess: () => { void qc.invalidateQueries({ queryKey: ['data-requests'] }); void qc.invalidateQueries({ queryKey: ['dashboard'] }); onClose() },
  })
  const submit = () => {
    if (reason.trim().length < MIN_REASON) { setTooShort(true); document.getElementById('dr-reason')?.focus(); return }
    m.mutate()
  }
  return (
    <Modal title={t('dataRequests.rejectTitle')} onClose={onClose}>
      <div className="stack" data-testid="dr-reject-dialog">
        <p>{t('dataRequests.rejectText', { name: item.patientName })}</p>
        <label className="field">
          <span>{t('dataRequests.reason')}</span>
          <textarea id="dr-reason" className="input" rows={4} maxLength={MAX_REASON} value={reason} data-testid="dr-reason"
            aria-invalid={tooShort || undefined} aria-describedby="dr-reason-hint"
            onChange={(e) => { setReason(e.target.value); setTooShort(false) }} />
          <span id="dr-reason-hint" className="hint" style={tooShort ? { color: 'var(--pm-danger)' } : undefined}>
            {tooShort ? t('errors.dataRequest.reasonTooShort') : t('dataRequests.reasonHint', { min: MIN_REASON })}
          </span>
        </label>
        <ErrorAlert error={m.error} />
        <div className="row">
          <span className="spacer" />
          <button type="button" className="btn btn-outline" onClick={onClose}>{t('common.cancel')}</button>
          <button type="button" className="btn btn-cta" onClick={submit} disabled={m.isPending} data-testid="dr-reject-confirm">{t('dataRequests.rejectConfirm')}</button>
        </div>
      </div>
    </Modal>
  )
}
