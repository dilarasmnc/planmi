import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { api } from '../../api/client'
import { useClinicAccess } from '../../auth/AuthContext'
import { formatInstant } from '../calendar/time'

interface UpgradeNotice { templateVersion: string; upgradedAtUtc: string }

/**
 * Devora KVKK şablonu kliniğin (düzenlenmemiş) metninde yeni sürüme yükseltildiyse yöneticiye panelin her sayfasında
 * gösterilir; yönetici "İnceledim, kapat" diyene kadar kalır (kapatma audit'li). Salt okunur süper admin göremez kapatamaz.
 */
export function ConsentUpgradeBanner() {
  const { t, i18n } = useTranslation()
  const qc = useQueryClient()
  const { readOnly } = useClinicAccess()
  const notice = useQuery({
    queryKey: ['consent-upgrade-notice'],
    queryFn: async () => (await api<UpgradeNotice | undefined>('/api/v1/clinic/consent-texts/upgrade-notice')) ?? null,
    staleTime: 5 * 60_000,
  })
  const dismiss = useMutation({
    mutationFn: () => api<void>('/api/v1/clinic/consent-texts/upgrade-notice/dismiss', { method: 'POST' }),
    onSuccess: () => qc.setQueryData(['consent-upgrade-notice'], null),
  })
  const n = notice.data
  if (!n) return null
  return (
    <div className="alert alert-warning consent-upgrade" role="status" data-testid="consent-upgrade-banner">
      <p style={{ margin: 0 }}>
        <strong>{t('consent.upgradeTitle')}</strong>{' '}
        {t('consent.upgradeBody', { version: n.templateVersion, date: formatInstant(n.upgradedAtUtc, i18n.language) })}
      </p>
      <div className="row" style={{ marginTop: '.5rem', gap: '.5rem' }}>
        <Link to="/panel/kvkk" className="btn btn-sm btn-cta">{t('consent.upgradeReview')}</Link>
        {!readOnly && (
          <button type="button" className="btn btn-sm btn-outline" disabled={dismiss.isPending} onClick={() => dismiss.mutate()}
            data-testid="consent-upgrade-dismiss">{t('consent.upgradeDismiss')}</button>
        )}
      </div>
    </div>
  )
}
