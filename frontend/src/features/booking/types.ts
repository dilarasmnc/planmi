import type { LocalizedText } from '../../api/types'

/** GET /public/clinics/{slug}/booking/options — fiyat, iç alan içermez. */
export interface BookingOptions {
  slug: string; name: string; phone: string | null; timeZoneId: string
  minLeadHours: number; maxDaysAhead: number; changeDeadlineHours: number
  earliestStartUtc: string; latestStartUtc: string
  treatments: { id: string; name: LocalizedText; description: LocalizedText; durationMinutes: number; isMultiSession: boolean; dentistIds: string[] }[]
  dentists: { id: string; fullName: string; title: string | null; photoUrl: string | null; specialty: LocalizedText }[]
  consentTexts: { informationNoticeTextId: string; informationNoticeVersion: number; explicitConsentTextId: string; explicitConsentVersion: number }
  /** Klinik 6 aylık kontrol hatırlatmasını açtıysa hastaya isteğe bağlı onay kutusu sunulur. */
  checkupReminderOffered: boolean
}

export interface BookingSlot { startUtc: string; endUtc: string; dentistId: string }

export type PatientStatus = 'Pending' | 'Confirmed' | 'Completed' | 'NoShow' | 'Cancelled'

/** Hastaya dönen randevu özeti (şikâyet, not, ünite yok). */
export interface PatientAppointment {
  clinicSlug: string; clinicName: string; clinicPhone: string | null; clinicAddress: string | null; timeZoneId: string
  treatmentTypeId: string; treatment: LocalizedText; dentistId: string; dentistName: string
  startUtc: string; endUtc: string; status: PatientStatus; canChange: boolean; changeDeadlineUtc: string; language: 'Tr' | 'En'
}

/** Sunucu yanıtı: şikâyette acil belirti var mı (yerel kontrol, AI'dan bağımsız). */
export interface CreateResult { appointment: PatientAppointment; manageToken: string; emergencySigns?: boolean }

export type AiStatus = 'NotRequested' | 'Suggested' | 'NoMatch' | 'Unavailable'
/** POST …/booking/complaint-check — AI'dan serbest metin gelmez; yalnızca acil işareti, durum ve listedeki tedavi kimliği. */
export interface ComplaintCheck { emergency: boolean; aiStatus: AiStatus; suggestedTreatmentTypeId: string | null }
