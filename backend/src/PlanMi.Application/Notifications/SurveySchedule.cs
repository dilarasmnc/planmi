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
    public static DateTime DueAtUtc(DateTime completedUtc, TimeZoneInfo tz)
    {
        var due = completedUtc + SatisfactionSurveyRules.Delay;
        var local = TimeZoneInfo.ConvertTimeFromUtc(due, tz);
        var day = DateOnly.FromDateTime(local);
        var time = TimeOnly.FromDateTime(local);
        if (time >= SatisfactionSurveyRules.QuietFrom) return SlotEngine.LocalToUtc(day.AddDays(1), SatisfactionSurveyRules.SendFrom, tz);
        if (time < SatisfactionSurveyRules.SendFrom) return SlotEngine.LocalToUtc(day, SatisfactionSurveyRules.SendFrom, tz);
        return due;
    }
}
