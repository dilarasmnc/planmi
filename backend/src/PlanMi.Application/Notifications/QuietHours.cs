using PlanMi.Application.Scheduling;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Notifications;

/// <summary>
/// Gece kuralı (4.4, onaylı): zamanlanmış hasta e-postaları (24 saat ve 2 saat hatırlatması, sonraki seans daveti, kontrol hatırlatması,
/// memnuniyet anketi) klinik saatiyle 21:00–10:00 arasında gönderilmez; gönderim anında denetlenir, gece denk gelirse deneme sayılmadan
/// 10:00'a ertelenir. Kod, onay, değişiklik, iptal ve silme talebi e-postaları bu kurala tabi değildir (anında gider).
/// </summary>
public static class QuietHours
{
    public static readonly TimeOnly From = SatisfactionSurveyRules.QuietFrom, Until = SatisfactionSurveyRules.SendFrom;

    public const string DeferredCode = "notification.quietHours";

    public static bool Applies(NotificationKind kind) => kind is NotificationKind.Reminder24h or NotificationKind.Reminder2h
        or NotificationKind.NextSessionReminder or NotificationKind.CheckupReminder or NotificationKind.SatisfactionSurvey;

    /// <summary>Verilen andan itibaren gönderimin serbest olduğu ilk an (klinik saatiyle 10:00–21:00); gündüzse kendisi.</summary>
    public static DateTime NextAllowedUtc(DateTime fromUtc, TimeZoneInfo tz)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc), tz);
        var day = DateOnly.FromDateTime(local);
        var time = TimeOnly.FromDateTime(local);
        if (time >= From) return SlotEngine.LocalToUtc(day.AddDays(1), Until, tz);
        if (time < Until) return SlotEngine.LocalToUtc(day, Until, tz);
        return fromUtc;
    }
}
