import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { telHref } from '../public/links'
import { ConsentText } from './ConsentText'
import type { ComplaintCheck } from './types'

export interface AssistState {
  explicit: boolean
  complaint: string
  aiConsent: boolean
}

/**
 * Adım 1, isteğe bağlı: şikâyet (yalnızca açık rızayla) + ayrı, varsayılan işaretsiz AI aktarım onayı.
 * Acil belirti kontrolü sunucuda, AI onayından bağımsız yapılır; AI onayı yoksa metin hiçbir dış servise gitmez.
 * Uyarı metni ("Bu bir tanı değildir…") AI seçeneği görünür olduğu sürece hep görünür; tedavi her zaman elle de seçilebilir.
 */
export function ComplaintAssist({ slug, s, onChange, onCheck, checking, error, consentChanged }: {
  slug: string; s: AssistState; onChange: (s: AssistState) => void; onCheck: () => void
  checking: boolean; error: string | null; consentChanged: boolean
}) {
  const { t } = useTranslation()
  // Kapalı gelir (tedavi listesi ilk ekranda görünsün); rıza veya şikâyet varsa geri dönüldüğünde açık kalır.
  const [open, setOpen] = useState(s.explicit || !!s.complaint)
  return (
    <details className="bk-assist" data-testid="bk-assist" open={open || consentChanged}
      onToggle={(e) => { if (e.target === e.currentTarget) setOpen(e.currentTarget.open) }}>
      <summary className="bk-assist-toggle" data-testid="bk-assist-toggle">
        {t('booking.assistTitle')} <span className="bk-opt">{t('booking.optional')}</span>
        {!open && <span className="hint">{t('booking.assistSummary')}</span>}
      </summary>
      <p className="hint">{t('booking.assistIntro')}</p>
      {consentChanged && <p className="alert alert-warning" role="alert" data-testid="bk-assist-consent-changed">{t('booking.err.consentChanged')}</p>}
      {/* Rıza istenmeden ÖNCE iki metin de okunabilir: hasta neye rıza verdiğini görmeden rıza vermez (onaylı). */}
      <div className="bk-assist-texts" data-testid="bk-assist-texts">
        <p className="hint">{t('booking.assistReadFirst')}</p>
        <ConsentText slug={slug} kind="InformationNotice" label={t('booking.readNotice')} testId="bk-assist-read-notice" changed={consentChanged} />
        <ConsentText slug={slug} kind="ExplicitConsent" label={t('booking.readConsent')} testId="bk-assist-read-consent" changed={consentChanged} />
      </div>
      <label className="bk-check">
        <input type="checkbox" checked={s.explicit} data-testid="bk-assist-explicit"
          onChange={(e) => onChange({ ...s, explicit: e.target.checked, aiConsent: e.target.checked && s.aiConsent })} />
        <span>{t('booking.explicitConsent')} <span className="bk-opt">{t('booking.optional')}</span></span>
      </label>
      {!s.explicit ? (
        <p className="hint bk-locked" data-testid="bk-assist-locked">{t('booking.assistLocked')}</p>
      ) : (
        <>
          <div className="field bk-complaint">
            <label htmlFor="bk-assist-complaint">{t('booking.complaint')}</label>
            <textarea id="bk-assist-complaint" rows={3} maxLength={2000} value={s.complaint} data-testid="bk-assist-complaint"
              onChange={(e) => onChange({ ...s, complaint: e.target.value })} placeholder={t('booking.complaintPlaceholder')}
              aria-describedby="bk-assist-complaint-hint" />
            <span className="hint" id="bk-assist-complaint-hint">{t('booking.complaintHint')}</span>
          </div>
          <label className="bk-check">
            <input type="checkbox" checked={s.aiConsent} data-testid="bk-ai-consent"
              onChange={(e) => onChange({ ...s, aiConsent: e.target.checked })} aria-describedby="bk-ai-hint" />
            <span>{t('booking.aiConsent')} <span className="bk-opt">{t('booking.optional')}</span></span>
          </label>
          <span className="hint bk-indent" id="bk-ai-hint">{t('booking.aiConsentHint')}</span>
          <p className="bk-disclaimer" data-testid="bk-ai-disclaimer">{t('booking.aiDisclaimer')}</p>
          {error && <p className="alert alert-error" role="alert" data-testid="bk-assist-error">{error}</p>}
          <button type="button" className="btn btn-cta bk-primary" onClick={onCheck} disabled={checking} data-testid="bk-assist-submit">
            {checking ? t('booking.checking') : t(s.aiConsent ? 'booking.suggest' : 'booking.checkContinue')}
          </button>
        </>
      )}
    </details>
  )
}

/** Acil belirti uyarısı: online acil randevu yok, yalnızca klinik telefonu (CLAUDE.md → Acil randevu). */
export function EmergencyAlert({ phone, testId = 'bk-emergency-alert', booked = false }: { phone: string | null; testId?: string; booked?: boolean }) {
  const { t } = useTranslation()
  return (
    <div className="alert alert-error bk-urgent" role="alert" data-testid={testId}>
      <p className="bk-urgent-title"><strong>{t('booking.emergencyTitle')}</strong></p>
      <p>{t('booking.emergencyText')}</p>
      {phone && <a className="btn btn-danger bk-urgent-call" href={telHref(phone)} data-testid="bk-emergency-call">{t('booking.emergencyCall', { phone })}</a>}
      {!booked && <p className="hint">{t('booking.emergencyContinue')}</p>}
    </div>
  )
}

/** AI sonucu: yalnızca kliniğin listesindeki tedavi vurgulanır; uyarı metni her zaman yanında. */
export function SuggestionNote({ check, suggestedName, onUse }: { check: ComplaintCheck; suggestedName: string | null; onUse: () => void }) {
  const { t } = useTranslation()
  if (check.aiStatus === 'Suggested' && suggestedName) {
    return (
      <div className="bk-suggestion" data-testid="bk-suggestion" aria-live="polite">
        <span className="bk-chosen-label">{t('booking.suggested')}</span>
        <strong className="bk-suggestion-name">{suggestedName}</strong>
        <p className="bk-disclaimer">{t('booking.aiDisclaimer')}</p>
        <button type="button" className="btn btn-cta" onClick={onUse} data-testid="bk-use-suggestion">{t('booking.useSuggestion')}</button>
        <p className="hint">{t('booking.suggestionOther')}</p>
      </div>
    )
  }
  const key = check.aiStatus === 'Unavailable' ? 'booking.aiUnavailable'
    : check.aiStatus === 'NoMatch' ? 'booking.aiNoMatch' : 'booking.complaintNoted'
  return <p className={`alert ${check.aiStatus === 'Unavailable' ? 'alert-warning' : 'bk-note'}`} aria-live="polite" data-testid="bk-ai-status" data-status={check.aiStatus}>{t(key)}</p>
}
