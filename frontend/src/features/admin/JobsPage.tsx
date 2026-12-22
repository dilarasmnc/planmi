import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { api } from '../../api/client'
import { ErrorAlert, Modal } from '../../components/ui'
import { useDateTime } from '../../components/hooks'
import { formatNumber } from '../../i18n/format'
import '../privacy/privacy.css'

interface JobRun {
  id: string; job: string; dryRun: boolean; trigger: 'Schedule' | 'Manual'; startedAtUtc: string; finishedAtUtc: string | null
  counts: Record<string, number>; errorCount: number; errors: string | null
}
interface JobRuns { runs: JobRun[]; manualRunAllowed: boolean; countKeys: string[] }

/**
 * Zamanlanmış işler (süper admin, 4.3): KVKK gece işinin son çalıştırmaları (tarih, tür, kalem başına sayı, hata) ve "Kuru çalıştır"
 * (hiçbir şeyi değiştirmez). Gerçek çalıştırma her gece 03:00'te Functions'ta; elle gerçek çalıştırma yalnızca geliştirmede.
 * Sayılar platform toplamıdır, hasta bilgisi yoktur.
 */
export function JobsPage() {
  const { t, i18n } = useTranslation()
  const fmt = useDateTime()
  const qc = useQueryClient()
  const q = useQuery({ queryKey: ['job-runs'], queryFn: () => api<JobRuns>('/api/v1/admin/jobs/runs') })
  const [confirmRun, setConfirmRun] = useState(false)
  const run = useMutation({
    mutationFn: (dry: boolean) => api<JobRun>(`/api/v1/admin/jobs/kvkk/${dry ? 'dry-run' : 'run'}`, { method: 'POST' }),
    onSuccess: () => { setConfirmRun(false); void qc.invalidateQueries({ queryKey: ['job-runs'] }) },
  })
  const keys = q.data?.countKeys ?? []
  return (
    <div className="stack priv-page">
      <h1>{t('jobs.title')}</h1>
      <p className="muted" style={{ marginTop: 0 }}>{t('jobs.intro')}</p>
      <ErrorAlert error={q.error ?? run.error} />
      <div className="card">
        <div className="row" style={{ marginBottom: '1rem', flexWrap: 'wrap', gap: '.5rem' }}>
          <h2 style={{ margin: 0 }}>{t('jobs.kvkk')}</h2>
          <span className="spacer" />
          <button type="button" className="btn btn-cta" onClick={() => run.mutate(true)} disabled={run.isPending} data-testid="jobs-dry-run">
            {t('jobs.dryRun')}
          </button>
          {q.data?.manualRunAllowed && (
            <button type="button" className="btn btn-outline" onClick={() => setConfirmRun(true)} disabled={run.isPending} data-testid="jobs-run">
              {t('jobs.run')}
            </button>
          )}
        </div>
        <p className="hint">{t('jobs.dryRunHint')}</p>
        {!q.data ? <p className="muted">{t('common.loading')}</p> : q.data.runs.length === 0 ? <p className="muted">{t('jobs.empty')}</p> : (
          <div className="table-wrap">
            <table className="table priv-table" data-testid="jobs-table">
              <thead><tr><th>{t('jobs.col.when')}</th><th>{t('jobs.col.kind')}</th><th>{t('jobs.col.counts')}</th><th>{t('jobs.col.errors')}</th></tr></thead>
              <tbody>
                {q.data.runs.map((r) => (
                  <tr key={r.id} data-testid="jobs-row" data-dry={r.dryRun}>
                    <td className="card-title" data-label={t('jobs.col.when')}>{fmt(r.startedAtUtc)}</td>
                    <td data-label={t('jobs.col.kind')}>
                      <span className={`priv-badge ${r.dryRun ? 'priv-approved' : 'priv-completed'}`}>{t(r.dryRun ? 'jobs.kind.dry' : 'jobs.kind.real')}</span>
                      <div className="hint">{t(`jobs.trigger.${r.trigger}`)}</div>
                    </td>
                    <td data-label={t('jobs.col.counts')}>
                      <ul className="jobs-counts">
                        {keys.map((k) => (
                          <li key={k} className={(r.counts[k] ?? 0) === 0 ? 'zero' : undefined}>
                            {t(`jobs.count.${k}`)}: {formatNumber(r.counts[k] ?? 0, i18n.language)}
                          </li>
                        ))}
                      </ul>
                    </td>
                    <td data-label={t('jobs.col.errors')}>
                      {r.errorCount === 0 ? <span data-testid="jobs-ok">{t('jobs.noErrors')}</span> : (
                        <><strong className="jobs-errors">{t('jobs.errorCount', { count: r.errorCount })}</strong>
                          {r.errors && <div className="jobs-errors"><code>{r.errors}</code></div>}</>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
      {confirmRun && (
        <Modal title={t('jobs.run')} onClose={() => setConfirmRun(false)}>
          <p className="alert alert-error" role="alert"><strong>{t('dataRequests.irreversible')}</strong></p>
          <p>{t('jobs.runConfirmText')}</p>
          <div className="row">
            <span className="spacer" />
            <button type="button" className="btn btn-outline" onClick={() => setConfirmRun(false)}>{t('common.cancel')}</button>
            <button type="button" className="btn btn-danger" onClick={() => run.mutate(false)} disabled={run.isPending} data-testid="jobs-run-confirm">{t('jobs.run')}</button>
          </div>
        </Modal>
      )}
    </div>
  )
}
