import { describe, expect, it } from 'vitest'
import { cancelReasonText } from './cancelReason'

describe('cancelReasonText', () => {
  const t = (key: string) => key
  it.each([
    ['patient.cancelled', 'appointment.cancelledByPatient'],
    ['patient.cancelled: şehir dışındayım', 'appointment.cancelledByPatient: şehir dışındayım'],
    ['series.cancelled', 'appointment.cancelledWithSeries'],
    ['dataRequest.approved', 'appointment.cancelledByDataRequest'],
    ['Hekim hasta', 'Hekim hasta'],
  ])('%s', (reason, text) => expect(cancelReasonText(reason, t)).toBe(text))
})
