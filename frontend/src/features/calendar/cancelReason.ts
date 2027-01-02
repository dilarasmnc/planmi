const BY_PATIENT = 'patient.cancelled'

/** Sistem kodları metne çevrilir; hastanın yazdığı gerekçe `patient.cancelled: …` biçiminde gelir. Personelin yazdığı metin aynen kalır. */
export function cancelReasonText(reason: string, t: (key: string) => string): string {
  if (reason.startsWith(`${BY_PATIENT}: `)) return `${t('appointment.cancelledByPatient')}: ${reason.slice(BY_PATIENT.length + 2)}`
  switch (reason) {
    case BY_PATIENT: return t('appointment.cancelledByPatient')
    case 'series.cancelled': return t('appointment.cancelledWithSeries')
    case 'dataRequest.approved': return t('appointment.cancelledByDataRequest')
    default: return reason
  }
}
