import { describe, expect, it } from 'vitest'
import { parseLegal } from './legalTextParser'

describe('parseLegal', () => {
  it('başlık, paragraf ve maddeleri ayırır', () => {
    const text = '## Veri sorumlusu\nBu metin\nikinci satır\n\n- Adres: X\n- Telefon: Y\nSon paragraf\n\n## Haklar\r\nMetin'
    expect(parseLegal(text)).toEqual([
      { type: 'heading', text: 'Veri sorumlusu' },
      { type: 'paragraph', lines: ['Bu metin', 'ikinci satır'] },
      { type: 'list', items: ['Adres: X', 'Telefon: Y'] },
      { type: 'paragraph', lines: ['Son paragraf'] },
      { type: 'heading', text: 'Haklar' },
      { type: 'paragraph', lines: ['Metin'] },
    ])
  })
  it('HTML yorumlanmaz, düz metin olarak kalır', () => {
    expect(parseLegal('<script>alert(1)</script>')).toEqual([{ type: 'paragraph', lines: ['<script>alert(1)</script>'] }])
  })
  it('boş metin ve fazla boş satırlar', () => {
    expect(parseLegal('')).toEqual([])
    expect(parseLegal('\n\n\nA\n\n\n\nB\n')).toEqual([{ type: 'paragraph', lines: ['A'] }, { type: 'paragraph', lines: ['B'] }])
  })
  it('paragraftan sonra gelen madde listesi paragrafı kapatır', () => {
    expect(parseLegal('Giriş:\n- bir\n- iki')).toEqual([
      { type: 'paragraph', lines: ['Giriş:'] }, { type: 'list', items: ['bir', 'iki'] },
    ])
  })
})
