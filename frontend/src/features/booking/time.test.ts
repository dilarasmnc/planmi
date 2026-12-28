import { describe, expect, it } from 'vitest'
import { addDays, daysBetween, formatSlot, formatZoned, insideChangeWindow, monthShort, weekdayShort, zoned } from './time'

describe('booking time (klinik saat dilimi)', () => {
  it('UTC anını klinik saat diliminde gösterir, cihaz saat diliminden bağımsız', () => {
    expect(zoned('2027-01-05T07:30:00Z', 'Europe/Istanbul')).toEqual({ date: '2027-01-05', time: '10:30' })
    expect(zoned('2027-01-05T22:15:00Z', 'Europe/Istanbul')).toEqual({ date: '2027-01-06', time: '01:15' })
    expect(zoned('2027-07-01T08:00:00Z', 'Europe/London')).toEqual({ date: '2027-07-01', time: '09:00' }) // yaz saati
  })
  it('gün aritmetiği ay ve yıl sınırını aşar', () => {
    expect(addDays('2026-12-30', 3)).toBe('2027-01-02')
    expect(addDays('2027-03-01', -1)).toBe('2027-02-28')
    expect(daysBetween('2026-12-30', '2027-01-13')).toBe(14)
  })
  it('tarih TR GG.AA.YYYY, EN DD/MM/YYYY; saat 24 saat', () => {
    expect(formatZoned('2027-01-05T13:45:00Z', 'Europe/Istanbul', 'tr')).toBe('05.01.2027 16:45')
    expect(formatZoned('2027-01-05T13:45:00Z', 'Europe/Istanbul', 'en')).toBe('05/01/2027 16:45')
    expect(formatSlot('2027-01-05T07:30:00Z', 'Europe/Istanbul', 'tr')).toBe('Salı, 05.01.2027 · 10:30')
    expect(formatSlot('2027-01-05T07:30:00Z', 'Europe/Istanbul', 'en')).toBe('Tuesday, 05/01/2027 · 10:30')
    expect(weekdayShort('2027-01-04', 'tr')).toBe('Pzt')
    expect([monthShort('2026-12-29', 'tr'), monthShort('2026-12-29', 'en'), monthShort('2027-09-01', 'en')]).toEqual(['Ara', 'Dec', 'Sep'])
  })
})

describe('insideChangeWindow', () => {
  const now = Date.parse('2027-01-05T09:00:00Z')
  it('süre içine düşen saat uyarı verir', () => {
    expect(insideChangeWindow('2027-01-06T08:45:00Z', 24, now)).toBe(true)   // 23 sa 45 dk kala
    expect(insideChangeWindow('2027-01-06T09:00:00Z', 24, now)).toBe(true)   // tam sınır
  })
  it('süre dışındaki saat uyarı vermez', () => {
    expect(insideChangeWindow('2027-01-06T09:15:00Z', 24, now)).toBe(false)
    expect(insideChangeWindow('2027-01-05T09:15:00Z', 0, now)).toBe(false)   // süre 0: her zaman değiştirilebilir
  })
})
