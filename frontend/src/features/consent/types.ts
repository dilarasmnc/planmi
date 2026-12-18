import type { LocalizedText } from '../../api/types'

/** KVKK metinleri API sözleşmesi (GET/POST /api/v1/clinic/consent-texts). */
export type ConsentKind = 'InformationNotice' | 'ExplicitConsent'
export const CONSENT_KINDS: ConsentKind[] = ['InformationNotice', 'ExplicitConsent']

export interface ConsentText {
  id: string; kind: ConsentKind; version: number; publishedAtUtc: string; publishedBy: string | null
  isTemplate: boolean; isCurrent: boolean; body: LocalizedText; rendered: LocalizedText
}

export interface ConsentOverview {
  current: ConsentText[]
  history: { id: string; kind: ConsentKind; version: number; publishedAtUtc: string; publishedBy: string | null; isTemplate: boolean }[]
  fields: string[]
  templateVersion: string
}

/** Herkese açık uç (GET /api/v1/public/clinics/{slug}/consent-texts). */
export interface PublicConsentTexts {
  slug: string; name: string
  texts: { id: string; kind: ConsentKind; version: number; publishedAtUtc: string; body: LocalizedText }[]
}
