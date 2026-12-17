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
