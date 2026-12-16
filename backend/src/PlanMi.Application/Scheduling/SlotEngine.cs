namespace PlanMi.Application.Scheduling;

/// <summary>Haftalık tekrarlayan yerel saat aralığı (çalışma saati veya mola).</summary>
public sealed record WeeklyRange(DayOfWeek DayOfWeek, TimeOnly Start, TimeOnly End);

/// <summary>Bir hekimin belirli gün(ler) için müsaitlik girdisi. Tüm tarihli aralıklar UTC.</summary>
public sealed record DentistInput(
    Guid DentistId,
    int DisplayOrder,
    IReadOnlyList<WeeklyRange> Working,
    IReadOnlyList<WeeklyRange> Breaks,
    IReadOnlyList<Interval> Busy,          // mevcut randevular
    IReadOnlyList<Interval> TimeOff,       // hekim izni + klinik tatili
    IReadOnlyList<Interval> Reserved);     // acil blokları

public sealed record UnitInput(
    Guid UnitId,
    int DisplayOrder,
    IReadOnlyList<Interval> Busy,          // ünitedeki mevcut randevular
    IReadOnlyList<Interval> Reserved);     // bu üniteye bağlı acil blokları

public sealed record SlotQuery(
    DateOnly Date,                         // klinik saat diliminde gün
    TimeZoneInfo TimeZone,
    int DurationMinutes,
    int StepMinutes,
    DateTime NotBeforeUtc,                 // geçmiş saatler önerilmez
    bool Emergency = false,                // acil randevu: acil bloklarını da kullanabilir
    IReadOnlySet<Guid>? AllowedUnitIds = null); // null/boş: tüm üniteler

public sealed record Slot(DateTime StartUtc, DateTime EndUtc, Guid DentistId, Guid UnitId, bool InReservedBlock);

public enum SlotConflict
{
    None = 0,
    InPast,
    OutsideWorkingHours,
    DentistBusy,
    DentistTimeOff,
    ReservedForEmergency,
    UnitBusy,
    UnitNotAllowed,
}

/// <summary>
/// Müsait slot hesaplama. Saf fonksiyonlar: veritabanı, saat veya global durum kullanmaz → kolay test edilir.
/// Bir slot, hekim VE uygun bir ünite aynı aralıkta boşsa geçerlidir.
/// </summary>
public static class SlotEngine
{
    public static IReadOnlyList<Slot> FindSlots(SlotQuery q, IReadOnlyList<DentistInput> dentists, IReadOnlyList<UnitInput> units)
    {
        if (q.DurationMinutes <= 0 || q.StepMinutes <= 0) throw new ArgumentOutOfRangeException(nameof(q));
        var duration = TimeSpan.FromMinutes(q.DurationMinutes);
        var step = TimeSpan.FromMinutes(q.StepMinutes);
        var gridAnchor = LocalToUtc(q.Date, TimeOnly.MinValue, q.TimeZone);
        var candidateUnits = units.Where(u => IsUnitAllowed(q, u.UnitId)).OrderBy(u => u.DisplayOrder).ToList();
        var result = new List<Slot>();

        foreach (var d in dentists.OrderBy(d => d.DisplayOrder))
        {
            var (free, reserved) = DentistFreeTime(q, d);
            foreach (var window in free)
            {
                for (var start = AlignUp(window.Start, gridAnchor, step); start + duration <= window.End; start += step)
                {
                    if (start < q.NotBeforeUtc) continue;
                    var slot = new Interval(start, start + duration);
                    var unit = candidateUnits.FirstOrDefault(u => UnitFree(q, u, slot));
                    if (unit is null) continue;
                    result.Add(new Slot(slot.Start, slot.End, d.DentistId, unit.UnitId, IntervalSet.AnyOverlap(reserved, slot)));
                }
            }
        }
        return result.OrderBy(s => s.StartUtc).ToList();
    }

    /// <summary>
    /// Belirli bir hekim + ünite + aralık için çakışma kontrolü (randevu oluştururken/taşırken).
    /// Hekimin çalışma saatleri o aralığın düştüğü günden okunur.
    /// </summary>
    public static SlotConflict Check(SlotQuery q, DentistInput d, UnitInput u, Interval slot, bool requireWorkingHours = true)
    {
        if (slot.Start < q.NotBeforeUtc) return SlotConflict.InPast;
        if (!IsUnitAllowed(q, u.UnitId)) return SlotConflict.UnitNotAllowed;
        if (IntervalSet.AnyOverlap(d.TimeOff, slot)) return SlotConflict.DentistTimeOff;
        if (IntervalSet.AnyOverlap(d.Busy, slot)) return SlotConflict.DentistBusy;
        if (IntervalSet.AnyOverlap(u.Busy, slot)) return SlotConflict.UnitBusy;
        if (!q.Emergency && (IntervalSet.AnyOverlap(d.Reserved, slot) || IntervalSet.AnyOverlap(u.Reserved, slot)))
            return SlotConflict.ReservedForEmergency;

        if (requireWorkingHours)
        {
            var (free, _) = DentistFreeTime(q with { Emergency = true }, d with { Busy = [], TimeOff = [] });
            // Acil blok mesai dışında tanımlanmış olabilir; acil randevu oraya da yerleşebilir.
            if (!free.Any(w => w.Contains(slot))) return SlotConflict.OutsideWorkingHours;
        }
        return SlotConflict.None;
    }

    /// <summary>Hekimin o günkü boş zamanı ve (bilgi için) acil blokları.</summary>
    private static (List<Interval> Free, List<Interval> Reserved) DentistFreeTime(SlotQuery q, DentistInput d)
    {
        var working = Expand(d.Working, q.Date, q.TimeZone);
        var breaks = Expand(d.Breaks, q.Date, q.TimeZone);
        var reserved = IntervalSet.Normalize(d.Reserved);
        var open = IntervalSet.Subtract(working, breaks);

        // Normal randevu acil bloklarına yerleşemez; acil randevu hem mesaiyi hem acil bloklarını kullanabilir.
        open = q.Emergency ? IntervalSet.Union(open, reserved) : IntervalSet.Subtract(open, reserved);
        var free = IntervalSet.Subtract(open, d.Busy.Concat(d.TimeOff));
        return (free, reserved);
    }

    private static bool UnitFree(SlotQuery q, UnitInput u, Interval slot) =>
        !IntervalSet.AnyOverlap(u.Busy, slot) && (q.Emergency || !IntervalSet.AnyOverlap(u.Reserved, slot));

    private static bool IsUnitAllowed(SlotQuery q, Guid unitId) =>
        q.AllowedUnitIds is null || q.AllowedUnitIds.Count == 0 || q.AllowedUnitIds.Contains(unitId);

    /// <summary>Haftalık yerel aralıkları verilen gün için UTC aralıklarına çevirir.</summary>
    private static List<Interval> Expand(IReadOnlyList<WeeklyRange> ranges, DateOnly date, TimeZoneInfo tz) =>
        IntervalSet.Normalize(ranges.Where(r => r.DayOfWeek == date.DayOfWeek && r.End > r.Start)
            .Select(r => new Interval(LocalToUtc(date, r.Start, tz), LocalToUtc(date, r.End, tz))));

    /// <summary>
    /// Yerel saat → UTC. Yaz saati ileri alındığında var olmayan saatler (ör. 02:30) ileri kaydırılır;
    /// geri alındığında iki kez yaşanan saatler için standart saat (ikincisi) kabul edilir.
    /// </summary>
    public static DateTime LocalToUtc(DateOnly date, TimeOnly time, TimeZoneInfo tz)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(time), DateTimeKind.Unspecified);
        while (tz.IsInvalidTime(local)) local = local.AddMinutes(15);
        return TimeZoneInfo.ConvertTimeToUtc(local, tz);
    }

    /// <summary>t'yi, anchor'dan itibaren step katlarına yukarı yuvarlar (slotlar 09:00, 09:15... gibi hizalı olur).</summary>
    private static DateTime AlignUp(DateTime t, DateTime anchor, TimeSpan step)
    {
        var offset = (t - anchor).Ticks;
        var rem = ((offset % step.Ticks) + step.Ticks) % step.Ticks;
        return rem == 0 ? t : t.AddTicks(step.Ticks - rem);
    }
}
