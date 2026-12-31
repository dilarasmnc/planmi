export type ContentTarget = 'Tagline' | 'About' | 'SeoTitle' | 'SeoDescription' | 'TreatmentDescription' | 'DentistBio' | 'Faq'
export type ContentCategory = 'guarantee' | 'superlative' | 'price' | 'painless' | 'testimonial' | 'beforeAfter' | 'title'

export interface ContentFinding { category: ContentCategory; text: string }

export interface ContentDraft {
  id: string; target: ContentTarget; targetId: string | null; language: 'Tr' | 'En'
  question: string | null; text: string; findings: ContentFinding[]; provider: string
}

export interface ContentCheckResponse { findings: Record<string, ContentFinding[]> }
