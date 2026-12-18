import { useMutation, useQueryClient, type QueryKey } from '@tanstack/react-query'
import { api } from '../api/client'

/**
 * Sıralama: listede yukarı/aşağı ok düğmeleri. Kullanıcıya sıra 1'den gösterilir (API'de 0'dan yazılır).
 * Tüm öğelerin (pasifler dahil) yeni sırası tek istekte `PUT {path}/order` ile gönderilir; liste anında güncellenir,
 * hata olursa sunucudaki sıraya geri döner.
 */
export function useReorder<T extends { id: string }>(path: string, listKey: QueryKey, invalidate: QueryKey) {
  const qc = useQueryClient()
  const mutation = useMutation({
    mutationFn: (items: T[]) => api<T[]>(`${path}/order`, { method: 'PUT', json: { ids: items.map((x) => x.id) } }),
    onMutate: async (items) => {
      await qc.cancelQueries({ queryKey: listKey })
      qc.setQueryData(listKey, items)
    },
    onSettled: () => qc.invalidateQueries({ queryKey: invalidate }),
  })
  const move = (items: T[], index: number, dir: -1 | 1) => {
    const j = index + dir
    if (j < 0 || j >= items.length) return
    const next = [...items]
    ;[next[index], next[j]] = [next[j], next[index]]
    mutation.mutate(next)
  }
  return { move, error: mutation.error, isPending: mutation.isPending }
}
