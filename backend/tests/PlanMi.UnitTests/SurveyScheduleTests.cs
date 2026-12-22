using PlanMi.Domain.Enums;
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

    [Theory]
    [InlineData(NotificationKind.Reminder24h, true)]
    [InlineData(NotificationKind.Reminder2h, true)]
    [InlineData(NotificationKind.NextSessionReminder, true)]
    [InlineData(NotificationKind.CheckupReminder, true)]
    [InlineData(NotificationKind.SatisfactionSurvey, true)]
    [InlineData(NotificationKind.AppointmentBooked, false)]
    [InlineData(NotificationKind.AppointmentConfirmed, false)]
    [InlineData(NotificationKind.AppointmentRescheduled, false)]
    [InlineData(NotificationKind.AppointmentCancelledByPatient, false)]
    [InlineData(NotificationKind.AppointmentCancelledByClinic, false)]
    [InlineData(NotificationKind.DataRequestReceived, false)]
    [InlineData(NotificationKind.DataRequestCompleted, false)]
    [InlineData(NotificationKind.DataRequestRejected, false)]
    public void Quiet_hours_apply_only_to_scheduled_patient_emails(NotificationKind kind, bool applies)
    {
        Assert.Equal(applies, QuietHours.Applies(kind));
    }

    [Theory]
    [InlineData(10, 22, 0, 11, 10, 0)]  // 24 saat hatırlatması gece 22:00'de → ertesi gün 10:00
    [InlineData(10, 9, 59, 10, 10, 0)]  // 09:59 → 10:00
    [InlineData(10, 20, 59, 10, 20, 59)] // 20:59 serbest
    [InlineData(10, 18, 5, 10, 18, 5)]  // demo çalıştırması 18:05 serbest
    public void Quiet_hours_defer_to_10_00_clinic_time(int day, int hour, int minute, int dDay, int h, int m)
    {
        Assert.Equal(Utc(dDay, h, m), QuietHours.NextAllowedUtc(Utc(day, hour, minute), Istanbul));
    }

    [Fact]
    public void Every_notification_kind_is_classified_for_quiet_hours()
    {
        // Yeni bir bildirim türü eklenince bu listeye bilinçli olarak eklenmeli (anlık mı, zamanlanmış mı).
        Assert.Equal(13, Enum.GetValues<NotificationKind>().Length);
    }
}
