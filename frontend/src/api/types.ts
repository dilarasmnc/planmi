export type UserRole = 'SuperAdmin' | 'ClinicAdmin' | 'Dentist' | 'Receptionist'
export type ClinicStatus = 'Active' | 'Suspended'
export type Language = 'Tr' | 'En'

export interface UserDto {
  id: string
  email: string
  fullName: string
  role: UserRole
  clinicId: string | null
  clinicName: string | null
  preferredLanguage: Language
}

export interface AuthResult {
  accessToken: string
  accessTokenExpiresAtUtc: string
  refreshToken: string
  refreshTokenExpiresAtUtc: string
  user: UserDto
}

export interface PagedResult<T> {
  items: T[]
  total: number
  page: number
  pageSize: number
}

export interface ClinicListItem {
  id: string; name: string; slug: string; status: ClinicStatus; city: string | null; userCount: number; createdAtUtc: string
}

export interface UserListItem {
  id: string; email: string; fullName: string; role: UserRole; clinicId: string | null; clinicName: string | null
  isActive: boolean; lastLoginAtUtc: string | null; createdAtUtc: string
}

export interface AuditLogItem {
  id: string; createdAtUtc: string; actorUserId: string | null; actorEmail: string | null; actorRole: UserRole | null
  clinicId: string | null; action: string; entityType: string | null; entityId: string | null; details: string | null; ipAddress: string | null
}

export interface StaffItem {
  id: string; email: string; fullName: string; role: UserRole; isActive: boolean; preferredLanguage: Language; lastLoginAtUtc: string | null
}

export interface ViewSessionResult {
  accessToken: string; expiresAtUtc: string; clinicId: string; clinicName: string; editMode: boolean
}

/** Panelde uyarı için gereken hekim alanları (tam DTO 2.4'teki hekim ekranında). */
export interface DentistSummary {
  id: string
  fullName: string
  isActive: boolean
  treatmentTypeIds: string[]
  hasNoTreatmentTypes: boolean
}

// ---- Klinik kaynakları ve randevular (2.4b) ----
export interface LocalizedText { tr: string | null; en: string | null }
export type AppointmentStatus = 'Pending' | 'Confirmed' | 'Cancelled' | 'NoShow' | 'Completed'
export type AppointmentSource = 'Online' | 'Phone' | 'WalkIn' | 'Staff'

export interface ClinicSettings {
  id: string; name: string; slug: string; status: ClinicStatus; timeZoneId: string; defaultLanguage: Language
  phone: string | null; email: string | null; address: string | null; city: string | null; district: string | null
  latitude: number | null; longitude: number | null; slotStepMinutes: number; onlineBookingAutoConfirm: boolean
  patientChangeDeadlineHours: number; reminder2hEnabled: boolean; patientDataRetentionMonths: number; complaintRetentionDays: number
  onlineBookingMinLeadHours: number; onlineBookingMaxDaysAhead: number; checkupReminderEnabled: boolean
}
export interface OpeningHour { dayOfWeek: string; open: string | null; close: string | null; isClosed: boolean }

export interface TreatmentType {
  id: string; name: LocalizedText; description: LocalizedText; durationMinutes: number; isMultiSession: boolean
  defaultSessionCount: number | null; defaultSessionIntervalDays: number | null; isEmergencyType: boolean
  isOnlineBookable: boolean; price: number | null; isActive: boolean; displayOrder: number; allowedUnitIds: string[]
}

export interface Unit { id: string; name: string; isActive: boolean; displayOrder: number; treatmentTypeIds: string[] }

export interface Dentist extends DentistSummary {
  title: string | null; displayOrder: number; userId: string | null; specialty: LocalizedText; education: LocalizedText
  bio: LocalizedText; experienceYears: number | null; photoUrl: string | null; isBookableOnline: boolean; isVisibleOnPage: boolean
}

export interface TimeRange { start: string; end: string }
export interface DaySchedule { dayOfWeek: string; working: TimeRange[]; breaks: TimeRange[] }
export interface WeeklySchedule { dentistId: string; days: DaySchedule[] }

export interface AppointmentItem {
  id: string; patientId: string; patientName: string; patientPhone: string | null; dentistId: string; unitId: string
  treatmentTypeId: string; treatmentName: LocalizedText; startUtc: string; endUtc: string; status: AppointmentStatus
  source: AppointmentSource; isEmergency: boolean; isOutsideWorkingHours: boolean; version: string
  seriesId: string | null; sessionNo: number | null; sessionCount: number | null
}

export interface AppointmentNote { id: string; authorUserId: string; authorName: string; body: string; createdAtUtc: string }
export interface AppointmentHistory {
  change: 'Created' | 'Rescheduled' | 'StatusChanged' | 'Updated'; fromStatus: AppointmentStatus | null; toStatus: AppointmentStatus
  oldStartUtc: string | null; newStartUtc: string | null; changedByName: string | null
  outsideWorkingHoursConfirmed: boolean; reason: string | null; atUtc: string
}
export interface AppointmentDetail {
  appointment: AppointmentItem; patientEmail: string | null; patientLanguage: Language; complaintText: string | null
  cancelReason: string | null; notes: AppointmentNote[]; history: AppointmentHistory[]; warnings: string[]
}

export interface Patient { id: string; fullName: string; phone: string | null; email: string | null; preferredLanguage: Language }
export interface Slot { startUtc: string; endUtc: string; dentistId: string; unitId: string; inReservedBlock: boolean }

export interface SeriesSession {
  id: string; sessionNo: number; plannedDate: string; appointmentId: string | null
  appointmentStartUtc: string | null; appointmentStatus: AppointmentStatus | null
}
export interface Series {
  id: string; patientId: string; patientName: string; treatmentTypeId: string; treatmentName: LocalizedText
  dentistId: string; intervalDays: number; status: 'Active' | 'Cancelled'; isCompleted: boolean; createdAtUtc: string
  sessions: SeriesSession[]; futureAppointmentCount: number
}

export type TimeOffType = 'Leave' | 'Holiday' | 'Other'
export interface TimeOff {
  id: string; dentistId: string | null; startUtc: string; endUtc: string; type: TimeOffType; reason: string | null
  affectedAppointmentCount?: number | null
}
