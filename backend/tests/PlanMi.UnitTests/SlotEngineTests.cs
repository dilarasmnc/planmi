using PlanMi.Application.Scheduling;

namespace PlanMi.UnitTests;

public class SlotEngineTests
{
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul"); // UTC+3, yaz saati yok
    private static readonly DateOnly Monday = new(2030, 1, 7);
    private static readonly Guid D1 = Guid.NewGuid(), D2 = Guid.NewGuid(), U1 = Guid.NewGuid(), U2 = Guid.NewGuid();

    /// <summary>İstanbul yerel saati → UTC (Monday tarihinde).</summary>
    private static DateTime L(int h, int m = 0) => new DateTime(2030, 1, 7, h, m, 0, DateTimeKind.Utc).AddHours(-3);
    private static Interval I(int h1, int m1, int h2, int m2) => new(L(h1, m1), L(h2, m2));

    private static DentistInput Dentist(Guid id, int from = 9, int to = 12, WeeklyRange[]? breaks = null, Interval[]? busy = null,
        Interval[]? off = null, Interval[]? reserved = null, int order = 0) =>
        new(id, order, [new WeeklyRange(DayOfWeek.Monday, new(from, 0), new(to, 0))], breaks ?? [], busy ?? [], off ?? [], reserved ?? []);

    private static UnitInput Unit(Guid id, Interval[]? busy = null, Interval[]? reserved = null, int order = 0) => new(id, order, busy ?? [], reserved ?? []);

    private static SlotQuery Q(int duration = 30, int step = 15, bool emergency = false, Guid[]? allowedUnits = null, DateTime? notBefore = null) =>
        new(Monday, Istanbul, duration, step, notBefore ?? DateTime.MinValue, emergency, allowedUnits?.ToHashSet());

    [Fact]
    public void Basic_day_produces_aligned_slots_in_clinic_time()
    {
        var slots = SlotEngine.FindSlots(Q(), [Dentist(D1)], [Unit(U1)]);
        // 09:00..11:30 her 15 dk (30 dk tedavi 12:00'de bitmeli) = 11 slot
        Assert.Equal(11, slots.Count);
        Assert.Equal(L(9), slots[0].StartUtc);
        Assert.Equal(new DateTime(2030, 1, 7, 6, 0, 0, DateTimeKind.Utc), slots[0].StartUtc); // 09:00 İstanbul = 06:00 UTC
        Assert.Equal(L(11, 30), slots[^1].StartUtc);
        Assert.All(slots, s => Assert.Equal(TimeSpan.FromMinutes(30), s.EndUtc - s.StartUtc));
    }

    [Fact]
    public void Treatment_longer_than_working_window_has_no_slots() =>
        Assert.Empty(SlotEngine.FindSlots(Q(duration: 240), [Dentist(D1)], [Unit(U1)]));

    [Fact]
    public void Break_is_never_overlapped()
    {
        var d = Dentist(D1, 9, 14, breaks: [new WeeklyRange(DayOfWeek.Monday, new(12, 0), new(13, 0))]);
        var slots = SlotEngine.FindSlots(Q(), [d], [Unit(U1)]);
        var lunch = I(12, 0, 13, 0);
        Assert.DoesNotContain(slots, s => new Interval(s.StartUtc, s.EndUtc).Overlaps(lunch));
        Assert.Contains(slots, s => s.StartUtc == L(11, 30)); // 11:30–12:00 bitişik, geçerli
        Assert.Contains(slots, s => s.StartUtc == L(13, 0));
    }

    [Fact]
    public void Existing_appointment_blocks_dentist_but_adjacent_slots_are_allowed()
    {
        var d = Dentist(D1, busy: [I(10, 0, 10, 30)]);
        var slots = SlotEngine.FindSlots(Q(), [d], [Unit(U1)]);
        Assert.DoesNotContain(slots, s => s.StartUtc > L(9, 30) && s.StartUtc < L(10, 30));
        Assert.Contains(slots, s => s.StartUtc == L(9, 30));  // 09:30–10:00 biter, randevu 10:00'da başlar
        Assert.Contains(slots, s => s.StartUtc == L(10, 30));
    }

    [Fact]
    public void Busy_unit_blocks_slot_even_if_dentist_is_free()
    {
        var slots = SlotEngine.FindSlots(Q(), [Dentist(D1)], [Unit(U1, busy: [I(9, 0, 12, 0)])]);
        Assert.Empty(slots);
    }

    [Fact]
    public void Second_unit_is_used_when_first_is_busy()
    {
        var slots = SlotEngine.FindSlots(Q(), [Dentist(D1)], [Unit(U1, busy: [I(9, 0, 10, 0)], order: 0), Unit(U2, order: 1)]);
        Assert.Equal(U2, slots.Single(s => s.StartUtc == L(9)).UnitId);
        Assert.Equal(U1, slots.Single(s => s.StartUtc == L(10)).UnitId); // sıralamada önce gelen ünite tercih edilir
    }

    [Fact]
    public void Treatment_unit_restriction_is_respected()
    {
        var slots = SlotEngine.FindSlots(Q(allowedUnits: [U2]), [Dentist(D1)], [Unit(U1), Unit(U2, busy: [I(9, 0, 11, 0)])]);
        Assert.All(slots, s => Assert.Equal(U2, s.UnitId));
        Assert.Equal(L(11), slots[0].StartUtc);
    }

    [Fact]
    public void Two_dentists_cannot_share_the_only_unit_conceptually_but_both_get_offered()
    {
        // Tek ünite, iki hekim: ikisi de aynı saatte önerilir; rezervasyon anında yeniden kontrol edilir (Check).
        var slots = SlotEngine.FindSlots(Q(), [Dentist(D1), Dentist(D2, order: 1)], [Unit(U1)]);
        Assert.Equal(2, slots.Count(s => s.StartUtc == L(9)));
    }

    [Fact]
    public void Time_off_and_clinic_holiday_remove_availability()
    {
        Assert.Empty(SlotEngine.FindSlots(Q(), [Dentist(D1, off: [I(0, 0, 23, 59)])], [Unit(U1)]));
        var partial = SlotEngine.FindSlots(Q(), [Dentist(D1, off: [I(9, 0, 10, 0)])], [Unit(U1)]);
        Assert.Equal(L(10), partial[0].StartUtc);
    }

    [Fact]
    public void Reserved_emergency_block_is_hidden_for_normal_and_offered_for_emergency()
    {
        var d = Dentist(D1, reserved: [I(11, 0, 12, 0)]);
        var normal = SlotEngine.FindSlots(Q(), [d], [Unit(U1)]);
        Assert.DoesNotContain(normal, s => new Interval(s.StartUtc, s.EndUtc).Overlaps(I(11, 0, 12, 0)));

        var emergency = SlotEngine.FindSlots(Q(emergency: true), [d], [Unit(U1)]);
        var inBlock = emergency.Where(s => s.StartUtc >= L(11)).ToList();
        Assert.NotEmpty(inBlock);
        Assert.All(inBlock, s => Assert.True(s.InReservedBlock));
        Assert.False(emergency.First().InReservedBlock);
    }

    [Fact]
    public void Emergency_block_outside_working_hours_is_usable_only_for_emergency()
    {
        var d = Dentist(D1, 9, 12, reserved: [I(17, 0, 18, 0)]);
        Assert.DoesNotContain(SlotEngine.FindSlots(Q(), [d], [Unit(U1)]), s => s.StartUtc >= L(17));
        Assert.Contains(SlotEngine.FindSlots(Q(emergency: true), [d], [Unit(U1)]), s => s.StartUtc == L(17));
    }

    [Fact]
    public void Unit_reserved_block_hides_unit_for_normal_bookings()
    {
        var slots = SlotEngine.FindSlots(Q(), [Dentist(D1)], [Unit(U1, reserved: [I(9, 0, 10, 0)]), Unit(U2, order: 1)]);
        Assert.Equal(U2, slots.First(s => s.StartUtc == L(9)).UnitId);
    }

    [Fact]
    public void Past_times_are_not_offered()
    {
        var slots = SlotEngine.FindSlots(Q(notBefore: L(10, 5)), [Dentist(D1)], [Unit(U1)]);
        Assert.Equal(L(10, 15), slots[0].StartUtc);
    }

    [Fact]
    public void Slots_align_to_step_even_when_free_window_starts_off_grid()
    {
        var slots = SlotEngine.FindSlots(Q(), [Dentist(D1, busy: [I(9, 0, 9, 40)])], [Unit(U1)]);
        Assert.Equal(L(9, 45), slots[0].StartUtc);
    }

    [Fact]
    public void Other_weekdays_have_no_slots()
    {
        var tuesday = Q() with { Date = Monday.AddDays(1) };
        Assert.Empty(SlotEngine.FindSlots(tuesday, [Dentist(D1)], [Unit(U1)]));
    }

    [Fact]
    public void Daylight_saving_spring_forward_day_is_handled()
    {
        // Berlin 2030-03-31: 02:00 → 03:00. Çalışma 01:00–05:00 yerel = 3 gerçek saat.
        var berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        var date = new DateOnly(2030, 3, 31);
        var d = new DentistInput(D1, 0, [new WeeklyRange(date.DayOfWeek, new(1, 0), new(5, 0))], [], [], [], []);
        var slots = SlotEngine.FindSlots(new SlotQuery(date, berlin, 60, 60, DateTime.MinValue), [d], [Unit(U1)]);
        Assert.Equal(3, slots.Count); // 01:00, 03:00, 04:00 yerel (02:00 yok)
        Assert.Equal(new DateTime(2030, 3, 31, 0, 0, 0, DateTimeKind.Utc), slots[0].StartUtc); // 01:00 CET
        Assert.Equal(new DateTime(2030, 3, 31, 1, 0, 0, DateTimeKind.Utc), slots[1].StartUtc); // 03:00 CEST
    }

    // ---------------- Check (randevu oluşturma / taşıma doğrulaması) ----------------

    [Fact]
    public void Check_detects_each_conflict_type()
    {
        var q = Q(notBefore: L(8));
        var d = Dentist(D1, 9, 14, breaks: [new WeeklyRange(DayOfWeek.Monday, new(12, 0), new(13, 0))],
            busy: [I(10, 0, 10, 30)], off: [I(13, 0, 13, 30)], reserved: [I(11, 0, 11, 30)]);
        var u = Unit(U1, busy: [I(9, 30, 10, 0)]);

        Assert.Equal(SlotConflict.None, SlotEngine.Check(q, d, u, I(9, 0, 9, 30)));
        Assert.Equal(SlotConflict.UnitBusy, SlotEngine.Check(q, d, u, I(9, 15, 9, 45)));
        Assert.Equal(SlotConflict.DentistBusy, SlotEngine.Check(q, d, u, I(10, 15, 10, 45)));
        Assert.Equal(SlotConflict.ReservedForEmergency, SlotEngine.Check(q, d, u, I(11, 0, 11, 30)));
        Assert.Equal(SlotConflict.None, SlotEngine.Check(q with { Emergency = true }, d, u, I(11, 0, 11, 30)));
        Assert.Equal(SlotConflict.OutsideWorkingHours, SlotEngine.Check(q, d, u, I(12, 0, 12, 30))); // mola
        Assert.Equal(SlotConflict.DentistTimeOff, SlotEngine.Check(q, d, u, I(13, 0, 13, 30)));
        Assert.Equal(SlotConflict.OutsideWorkingHours, SlotEngine.Check(q, d, u, I(13, 45, 14, 15))); // mesai taşıyor
        Assert.Equal(SlotConflict.InPast, SlotEngine.Check(q, d, u, I(7, 0, 7, 30)));
        Assert.Equal(SlotConflict.UnitNotAllowed, SlotEngine.Check(q with { AllowedUnitIds = new HashSet<Guid> { U2 } }, d, u, I(9, 0, 9, 30)));
    }

    [Fact]
    public void Check_can_skip_working_hours_but_never_double_booking()
    {
        var d = Dentist(D1, busy: [I(15, 0, 15, 30)]);
        var u = Unit(U1);
        Assert.Equal(SlotConflict.None, SlotEngine.Check(Q(), d, u, I(14, 0, 14, 30), requireWorkingHours: false));
        Assert.Equal(SlotConflict.DentistBusy, SlotEngine.Check(Q(), d, u, I(15, 0, 15, 30), requireWorkingHours: false));
    }

    // ---------------- IntervalSet ----------------

    [Fact]
    public void Interval_subtract_and_normalize()
    {
        var r = IntervalSet.Subtract([I(9, 0, 12, 0)], [I(10, 0, 10, 30), I(10, 15, 11, 0), I(11, 30, 13, 0)]);
        Assert.Equal([I(9, 0, 10, 0), I(11, 0, 11, 30)], r);
        Assert.Equal([I(9, 0, 11, 0)], IntervalSet.Normalize([I(10, 0, 11, 0), I(9, 0, 10, 0)]));
        Assert.False(I(9, 0, 10, 0).Overlaps(I(10, 0, 11, 0)));
    }
}
