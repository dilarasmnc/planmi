import { describe, expect, it } from 'vitest'
import { AUDIT_ACTION_CODES, auditActionLabel } from './auditActions'

// Backend kaynağı metin olarak okunur: audit'e yazılan her sabit işlem kodunun okunur adı olmalı.
const sources = Object.values(import.meta.glob('../../../../backend/src/**/*.cs', { query: '?raw', import: 'default', eager: true })) as string[]

describe('denetim kaydı işlem adları', () => {
  it('backend\'in yazdığı her işlem kodunun adı var, listede fazladan kod yok', () => {
    const used = new Set<string>()
    for (const s of sources) {
      for (const call of s.matchAll(/(?:audit\.(?:Add|AddFor|WriteAsync)|SafeAudit)\(([^;]*?);|\bAction = ([^,]+),/g)) {
        for (const m of (call[1] ?? call[2]).matchAll(/"([a-z][A-Za-z]*(?:\.[a-z][A-Za-z]*)+)"/g)) used.add(m[1])
      }
    }
    expect(used.size).toBeGreaterThan(40)
    expect([...used].sort()).toEqual([...AUDIT_ACTION_CODES].sort())
  })
  it('dile göre ad verir; bilinmeyen kod kodun kendisidir', () => {
    expect(auditActionLabel('appointment.create', 'tr')).toBe('Randevu oluşturuldu')
    expect(auditActionLabel('appointment.create', 'en-US')).toBe('Appointment created')
    expect(auditActionLabel('gelecek.yeniKod', 'tr')).toBe('gelecek.yeniKod')
    expect(auditActionLabel('constructor', 'tr')).toBe('constructor')
  })
})
