import { describe, expect, it } from 'vitest'
import { bookingTarget, detectPlatform, directionsUrl, telHref } from './links'
import { readMapTiles } from './mapConfig'

const moda = { lat: 40.9839, lng: 29.0258, address: 'Moda Cd. No: 12, Kadıköy', name: 'Gülümseme Diş' }

describe('telHref / bookingTarget', () => {
  it('telefonu tel: bağlantısına çevirir', () => {
    expect(telHref('0216 555 00 11')).toBe('tel:02165550011')
    expect(telHref('+90 (216) 555-00-11')).toBe('tel:+902165550011')
  })
  it('Randevu Al online akışa gider; tedavi kartından tedavi ve EN dili taşınır', () => {
    expect(bookingTarget({ slug: 'gulus' })).toEqual({ kind: 'online', href: '/klinik/gulus/randevu' })
    expect(bookingTarget({ slug: 'gulus' }, 'tid-1')).toEqual({ kind: 'online', href: '/klinik/gulus/randevu?tedavi=tid-1' })
    expect(bookingTarget({ slug: 'gulus' }, 'tid-1', 'en').href).toBe('/klinik/gulus/randevu?tedavi=tid-1&lang=en')
    expect(bookingTarget({ slug: 'gulus' }, undefined, 'en').href).toBe('/klinik/gulus/randevu?lang=en')
  })
})

describe('detectPlatform', () => {
  it('Android, iPhone, iPadOS (masaüstü kimliği + dokunmatik) ve masaüstü', () => {
    expect(detectPlatform('Mozilla/5.0 (Linux; Android 14; Pixel 8)')).toBe('android')
    expect(detectPlatform('Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X)')).toBe('ios')
    expect(detectPlatform('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', 5)).toBe('ios')
    expect(detectPlatform('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', 0)).toBe('other')
    expect(detectPlatform('Mozilla/5.0 (Windows NT 10.0; Win64; x64)')).toBe('other')
  })
})

describe('directionsUrl', () => {
  it('koordinatla platformun harita uygulamasını açar', () => {
    expect(directionsUrl(moda, 'android')).toBe('geo:40.9839,29.0258?q=40.9839,29.0258(G%C3%BCl%C3%BCmseme%20Di%C5%9F)')
    expect(directionsUrl(moda, 'ios')).toBe('https://maps.apple.com/?daddr=40.9839,29.0258&q=G%C3%BCl%C3%BCmseme%20Di%C5%9F')
    expect(directionsUrl(moda, 'other')).toBe('https://www.openstreetmap.org/directions?to=40.9839,29.0258#map=17/40.9839/29.0258')
  })
  it('konum gizliyse adresle arar', () => {
    const noCoords = { ...moda, lat: null, lng: null }
    expect(directionsUrl(noCoords, 'android')).toBe('geo:0,0?q=Moda%20Cd.%20No%3A%2012%2C%20Kad%C4%B1k%C3%B6y')
    expect(directionsUrl(noCoords, 'ios')).toContain('daddr=Moda%20Cd.')
    expect(directionsUrl(noCoords, 'other')).toBe('https://www.openstreetmap.org/search?query=Moda%20Cd.%20No%3A%2012%2C%20Kad%C4%B1k%C3%B6y')
  })
  it('ne koordinat ne adres varsa bağlantı yok', () => {
    expect(directionsUrl({ ...moda, lat: null, lng: null, address: null }, 'other')).toBeNull()
  })
})

describe('readMapTiles', () => {
  it('karo adresi yoksa veya https değilse harita sunulmaz', () => {
    expect(readMapTiles({})).toBeNull()
    expect(readMapTiles({ VITE_MAP_TILE_URL: '  ' })).toBeNull()
    expect(readMapTiles({ VITE_MAP_TILE_URL: 'http://tiles.example/{z}/{x}/{y}.png' })).toBeNull()
  })
  it('sağlayıcı adı verilmezse karo sunucusunun alan adı kullanılır', () => {
    expect(readMapTiles({ VITE_MAP_TILE_URL: 'https://tile.openstreetmap.org/{z}/{x}/{y}.png' }))
      .toEqual({ url: 'https://tile.openstreetmap.org/{z}/{x}/{y}.png', attribution: '', provider: 'tile.openstreetmap.org' })
    expect(readMapTiles({ VITE_MAP_TILE_URL: 'https://a.example/{z}/{x}/{y}.png', VITE_MAP_PROVIDER_NAME: 'Örnek', VITE_MAP_TILE_ATTRIBUTION: '© Örnek' }))
      .toEqual({ url: 'https://a.example/{z}/{x}/{y}.png', attribution: '© Örnek', provider: 'Örnek' })
  })
})
