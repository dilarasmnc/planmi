using PlanMi.Application.Notifications;

namespace PlanMi.UnitTests;

/// <summary>Anket zamanı: "Geldi" + 3 saat; klinik saatiyle 21:00 ve sonrası → ertesi gün 10:00, 10:00 öncesi → aynı gün 10:00.</summary>
public class SurveyScheduleTests
{
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    private static DateTime Utc(int day, int hour, int minute = 0) =>
        TimeZoneInfo.ConvertTimeToUtc(new DateTime(2027, 3, day, hour, minute, 0, DateTimeKind.Unspecified), Istanbul);

    [Theory]
    [InlineData(10, 0, 10, 13, 0)]   // sabah → 3 saat sonra
    [InlineData(17, 59, 10, 20, 59)] // 20:59 hâlâ uygun
    [InlineData(18, 0, 11, 10, 0)]   // tam 21:00 → ertesi gün 10:00
    [InlineData(20, 30, 11, 10, 0)]  // 23:30 → ertesi gün 10:00
    [InlineData(23, 0, 11, 10, 0)]   // gece yarısından sonra 02:00 → aynı (ertesi) gün 10:00
    [InlineData(6, 0, 10, 10, 0)]    // 09:00 → 10:00
    [InlineData(7, 0, 10, 10, 0)]    // tam 10:00
    public void Survey_is_sent_three_hours_later_but_never_at_night(int hour, int minute, int dueDay, int dueHour, int dueMinute)
    {
        Assert.Equal(Utc(dueDay, dueHour, dueMinute), SurveySchedule.DueAtUtc(Utc(10, hour, minute), Istanbul));
    }

    [Theory]
    [InlineData(3, 5, 10, 10, 0)]    // demo gece çalıştırması 03:05 → aynı gün 10:00
    [InlineData(10, 5, 10, 10, 5)]   // 10:05 → hemen
    [InlineData(21, 0, 11, 10, 0)]   // 21:00 → ertesi gün 10:00
    public void Survey_is_not_sent_at_night_even_when_due(int hour, int minute, int day, int h, int m)
    {
        Assert.Equal(Utc(day, h, m), SurveySchedule.NextAllowedUtc(Utc(10, hour, minute), Istanbul));
    }
}
