/**
 * Aynı tarayıcıdaki PlanMi sekmeleri arasında oturum haberleşmesi. Refresh token localStorage'da ortaktır: bir sekmede hesap değişince
 * diğerleri eski hesabın ekranında kalmamalıdır. İki yol birbirini tamamlar:
 *  1) Haber (`announce` / `onAnnounce`): BroadcastChannel, desteklenmezse `storage` olayı.
 *  2) Oturum işareti (`accountChange`): her girişte değişen, kişisel veri içermeyen rastgele değer. Haberi kaçıran sekme (uykuda, geri
 *     tuşuyla dönülen) öne gelince ve token yenilemeden önce işaretin değiştiğini görür.
 */
export type SessionEvent = 'signedIn' | 'signedOut' | 'viewChanged'

const MARK_KEY = 'planmi.session'
const SIGNAL_KEY = 'planmi.signal'
const EVENTS: readonly unknown[] = ['signedIn', 'signedOut', 'viewChanged']

const channel = typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel('planmi.session')
/** Bu sekmenin ait olduğu oturum. */
let mine = localStorage.getItem(MARK_KEY)

export const sessionMark = {
  renew() {
    mine = `${Date.now()}.${Math.random().toString(36).slice(2)}`
    localStorage.setItem(MARK_KEY, mine)
  },
  clear() {
    mine = null
    localStorage.removeItem(MARK_KEY)
  },
}

/** Başka bir sekmede hesap değiştiyse ne olduğu, değişmediyse null. */
export function accountChange(): 'signedIn' | 'signedOut' | null {
  const current = localStorage.getItem(MARK_KEY)
  if (current === mine) return null
  return current ? 'signedIn' : 'signedOut'
}

export function announce(event: SessionEvent) {
  if (channel) return channel.postMessage(event)
  localStorage.setItem(SIGNAL_KEY, `${event}:${Date.now()}`)
  localStorage.removeItem(SIGNAL_KEY)
}

/** Diğer sekmelerden gelen haberleri dinler; dönen işlev dinlemeyi bırakır. */
export function onAnnounce(handler: (event: SessionEvent) => void): () => void {
  const receive = (value: unknown) => { if (EVENTS.includes(value)) handler(value as SessionEvent) }
  if (channel) {
    const onMessage = (e: MessageEvent) => receive(e.data)
    channel.addEventListener('message', onMessage)
    return () => channel.removeEventListener('message', onMessage)
  }
  const onStorage = (e: StorageEvent) => { if (e.key === SIGNAL_KEY) receive(e.newValue?.split(':')[0]) }
  window.addEventListener('storage', onStorage)
  return () => window.removeEventListener('storage', onStorage)
}
