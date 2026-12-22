using PlanMi.Application.Scheduling;
using PlanMi.Domain.Entities;

namespace PlanMi.Application.Notifications;

/// <summary>
/// Memnuniyet anketinin gönderim zamanı (4.2 kararı): "Geldi" işaretlendikten 3 saat sonra; bu an klinik saatiyle 21:00 veya
/// sonrasına denk gelirse ertesi gün 10:00. Gece yarısından sonra 10:00'dan önceye denk gelirse (ör. "Geldi" gece işaretlendi)
/// aynı gün 10:00 — hastaya gece e-postası gitmez.
/// </summary>
public static class SurveySchedule
{
    public static DateTime DueAtUtc(DateTime completedUtc, TimeZoneInfo tz) => NextAllowedUtc(completedUtc + SatisfactionSurveyRules.Delay, tz);

    /// <summary>Gönderim anında da uygulanan gece kuralı: <see cref="QuietHours.NextAllowedUtc"/>.</summary>
    public static DateTime NextAllowedUtc(DateTime fromUtc, TimeZoneInfo tz) => QuietHours.NextAllowedUtc(fromUtc, tz);
}
