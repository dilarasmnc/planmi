import { describe, expect, it } from 'vitest'
import { formatWeek } from './time'

describe('formatWeek (anket yorumu haftası)', () => {
  it('TR: perşembenin düştüğü ay ve o aydaki sıra', () => {
    expect(formatWeek('2026-12-14', 'tr')).toBe('Aralık 2026, 3. hafta')
    // 30 Kasım haftasının perşembesi 3 Aralık → Aralık'ın 1. haftası
    expect(formatWeek('2026-11-30', 'tr')).toBe('Aralık 2026, 1. hafta')
    expect(formatWeek('2026-12-28', 'tr')).toBe('Aralık 2026, 5. hafta')
    // 29 Aralık 2025 haftasının perşembesi 1 Ocak 2026
    expect(formatWeek('2025-12-29', 'tr')).toBe('Ocak 2026, 1. hafta')
  })
  it('EN: haftanın pazartesisi', () => {
    expect(formatWeek('2026-12-14', 'en')).toBe('Week of 14 Dec')
    expect(formatWeek('2026-11-30', 'en')).toBe('Week of 30 Nov')
  })
})
