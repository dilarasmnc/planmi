namespace PlanMi.Application.Common;

/// <summary>Sıralama isteği: kaydın tüm öğelerinin (pasifler dahil) yeni sırası. Sıra 0'dan yazılır, arayüz 1'den gösterir.</summary>
public sealed record ReorderRequest(IReadOnlyList<Guid> Ids);

public static class Reorder
{
    /// <summary>
    /// <paramref name="ids"/> mevcut öğelerin tam bir permütasyonu olmalı (eksik/fazla/tekrar yok); aksi halde
    /// <c>reorder.mismatch</c> (ör. başka sekmede eklenen öğe → arayüz listeyi yeniler).
    /// </summary>
    public static void Apply<T>(IReadOnlyList<T> items, IReadOnlyList<Guid>? ids, Func<T, Guid> id, Action<T, int> set)
    {
        if (ids is null || ids.Count != items.Count || ids.Distinct().Count() != ids.Count)
            throw new ValidationAppException("reorder.mismatch");
        var byId = items.ToDictionary(id);
        for (var i = 0; i < ids.Count; i++)
        {
            if (!byId.TryGetValue(ids[i], out var item)) throw new ValidationAppException("reorder.mismatch");
            set(item, i);
        }
    }
}
