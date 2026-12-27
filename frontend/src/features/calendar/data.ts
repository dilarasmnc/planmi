import { useQueries, useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { api, ApiError } from '../../api/client'
import type { ClinicSettings, Dentist, LocalizedText, TreatmentType, Unit, WeeklySchedule } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'

/** İki dilli metni arayüz diline göre seçer (boşsa diğer dile düşer). */
export function useLocalized() {
  const { i18n } = useTranslation()
  const en = i18n.language?.startsWith('en')
  return (t: LocalizedText | null | undefined) => (en ? t?.en || t?.tr : t?.tr || t?.en) ?? ''
}

/** Takvim ve randevu formunun ortak kaynak verisi. */
export function useClinicData() {
  const settings = useQuery({ queryKey: ['clinic-settings'], queryFn: () => api<ClinicSettings>('/api/v1/clinic/settings') })
  const dentists = useQuery({ queryKey: ['dentists'], queryFn: () => api<Dentist[]>('/api/v1/clinic/dentists') })
  const units = useQuery({ queryKey: ['units'], queryFn: () => api<Unit[]>('/api/v1/clinic/units') })
  const treatments = useQuery({ queryKey: ['treatment-types'], queryFn: () => api<TreatmentType[]>('/api/v1/clinic/treatment-types') })
  const schedules = useQueries({
    queries: (dentists.data ?? []).map((d) => ({
      queryKey: ['schedule', d.id],
      queryFn: () => api<WeeklySchedule>(`/api/v1/clinic/dentists/${d.id}/schedule`),
      staleTime: 5 * 60_000,
    })),
  })
  const scheduleByDentist = new Map(schedules.filter((s) => s.data).map((s) => [s.data!.dentistId, s.data!]))
  const error = settings.error ?? dentists.error ?? units.error ?? treatments.error
  return {
    settings: settings.data,
    dentists: dentists.data ?? [],
    units: units.data ?? [],
    treatments: treatments.data ?? [],
    scheduleByDentist,
    isLoading: settings.isLoading || dentists.isLoading || units.isLoading || treatments.isLoading,
    error,
  }
}

/**
 * Hekim hesabının bağlı olduğu hekim profili. Bağlı değilse (`unlinked`) randevu, özet ve rapor uçları bilerek 403 döner:
 * sayfalar bu uçları çağırmaz, yerine `DentistNotLinked` gösterir.
 */
export function useOwnDentist() {
  const { user, viewSession } = useAuth()
  const isDentist = !viewSession && user?.role === 'Dentist'
  const dentists = useQuery({ queryKey: ['dentists'], queryFn: () => api<Dentist[]>('/api/v1/clinic/dentists'), enabled: isDentist })
  const ownDentistId = isDentist ? dentists.data?.find((d) => d.userId === user?.id)?.id ?? null : null
  return { isDentist, ownDentistId, unlinked: isDentist && !!dentists.data && !ownDentistId, error: isDentist ? dentists.error : null }
}

export const isOutsideHoursError = (e: unknown) => e instanceof ApiError && e.errorCode === 'appointment.outsideWorkingHours'
