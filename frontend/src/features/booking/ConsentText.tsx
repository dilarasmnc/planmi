import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { LegalText } from '../../components/LegalText'
import { useLocalized } from '../calendar/data'
import type { PublicConsentTexts } from '../consent/types'
import { bookingApi } from './api'

/** Metin, açılınca kliniğin yürürlükteki sürümünden yüklenir (yeni sürüm yayınlandıysa yeniden çekilir). */
export function ConsentText({ slug, kind, label, testId, changed }: { slug: string; kind: 'InformationNotice' | 'ExplicitConsent'; label: string; testId: string; changed: boolean }) {
  const { t } = useTranslation()
  const loc = useLocalized()
  const [open, setOpen] = useState(false)
  const q = useQuery({
    queryKey: ['public-consent', slug, false, changed],
    queryFn: () => bookingApi<PublicConsentTexts>(`/api/v1/public/clinics/${encodeURIComponent(slug)}/consent-texts`),
    enabled: open,
  })
  const text = q.data?.texts.find((x) => x.kind === kind)
  return (
    <details className="bk-text" onToggle={(e) => setOpen(e.currentTarget.open)} data-testid={testId}>
      <summary>{label}</summary>
      {/* Kaydırılabilir metin klavyeyle de kaydırılabilsin (odaklanabilir bölge). */}
      <div className="bk-text-body" tabIndex={0} role="region" aria-label={label}>
        {q.isPending && open && <p className="muted">{t('common.loading')}</p>}
        {text && <><p className="hint">{t('appointment.noticeVersion', { version: text.version })}</p><LegalText text={loc(text.body)} headingLevel={4} /></>}
      </div>
    </details>
  )
}
