import { describe, expect, it } from 'vitest'
import { formatNumber, formatPercent } from './format'

describe('formatPercent', () => {
  it('TR: yüzde işareti başta, ondalık virgül', () => {
    expect(formatPercent(0.8, 'tr')).toBe('%80')
    expect(formatPercent(1, 'tr')).toBe('%100')
    expect(formatPercent(0.286, 'tr')).toBe('%28,6')
    expect(formatPercent(0, 'tr')).toBe('%0')
  })
  it('EN: yüzde işareti sonda, ondalık nokta', () => {
    expect(formatPercent(0.8, 'en')).toBe('80%')
    expect(formatPercent(1, 'en')).toBe('100%')
    expect(formatPercent(0.286, 'en')).toBe('28.6%')
    expect(formatPercent(0.005, 'en-US')).toBe('0.5%')
  })
  it('tam sayı istenirse yuvarlar', () => {
    expect(formatPercent(0.2857, 'tr', 0)).toBe('%29')
    expect(formatPercent(0.2857, 'en', 0)).toBe('29%')
  })
  it('değer yoksa tire', () => {
    expect(formatPercent(null, 'en')).toBe('—')
    expect(formatPercent(undefined, 'tr')).toBe('—')
  })
})

describe('formatNumber', () => {
  it('binlik ve ondalık ayırıcılar dile göre', () => {
    expect(formatNumber(1234.5, 'tr')).toBe('1.234,5')
    expect(formatNumber(1234.5, 'en')).toBe('1,234.5')
  })
})
