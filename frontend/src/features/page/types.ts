import type { LocalizedText } from '../../api/types'

/** Tanıtım sayfası API sözleşmesi (GET/PUT /api/v1/clinic/page). */
export type SectionKey = 'About' | 'Treatments' | 'Dentists' | 'Gallery' | 'Faq' | 'OpeningHours' | 'Contact'
export type SocialPlatform = 'Website' | 'Instagram' | 'Facebook' | 'X' | 'YouTube' | 'LinkedIn' | 'TikTok'
export const SOCIAL_PLATFORMS: SocialPlatform[] = ['Website', 'Instagram', 'Facebook', 'X', 'YouTube', 'LinkedIn', 'TikTok']

export interface PageData {
  slug: string; isPublished: boolean; publishedAtUtc: string | null; updatedAtUtc: string | null
  tagline: LocalizedText; about: LocalizedText; seoTitle: LocalizedText; seoDescription: LocalizedText
  logoUrl: string | null; coverUrl: string | null; showMap: boolean; hasLocation: boolean
  sections: { key: SectionKey; isVisible: boolean }[]
  socialLinks: { platform: SocialPlatform; url: string }[]
  gallery: { id: string; url: string; caption: LocalizedText }[]
  faqs: { id: string; question: LocalizedText; answer: LocalizedText; isActive: boolean }[]
  publishBlockers: string[]
}
