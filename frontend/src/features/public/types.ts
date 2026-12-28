import type { LocalizedText } from '../../api/types'
import type { SectionKey, SocialPlatform } from '../page/types'

/** Herkese açık klinik sayfası sözleşmesi (GET /api/v1/public/clinics/{slug}). Fiyat, not, hasta verisi içermez. */
export interface PublicClinicPage {
  slug: string; name: string; defaultLanguage: 'Tr' | 'En'
  isPreview: boolean; isPublished: boolean; timeZoneId: string
  phone: string | null; email: string | null; address: string | null; city: string | null; district: string | null
  latitude: number | null; longitude: number | null
  tagline: LocalizedText; about: LocalizedText; seoTitle: LocalizedText; seoDescription: LocalizedText
  logoUrl: string | null; coverUrl: string | null
  sections: SectionKey[]
  socialLinks: { platform: SocialPlatform; url: string }[]
  gallery: { url: string; caption: LocalizedText }[]
  faqs: { question: LocalizedText; answer: LocalizedText }[]
  dentists: {
    id: string; fullName: string; title: string | null; specialty: LocalizedText; education: LocalizedText
    bio: LocalizedText; experienceYears: number | null; photoUrl: string | null
  }[]
  treatments: { id: string; name: LocalizedText; description: LocalizedText; durationMinutes: number; isMultiSession: boolean; canBookOnline: boolean }[]
  openingHours: { dayOfWeek: string; open: string | null; close: string | null; isClosed: boolean }[]
  updatedAtUtc: string | null
}

/** Bölüm çapaları: başlıktaki menü ve paylaşılan bağlantılar (#tedaviler) için. */
export const SECTION_ANCHORS: Record<SectionKey, string> = {
  About: 'hakkimizda', Treatments: 'tedaviler', Dentists: 'hekimler', Gallery: 'galeri',
  Faq: 'sss', OpeningHours: 'calisma-saatleri', Contact: 'iletisim',
}
