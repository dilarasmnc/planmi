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

    /// <summary>
    /// Verilen andan itibaren anketin gönderilebileceği ilk an (klinik saatiyle 10:00–21:00). Gönderim anında da uygulanır (4.4): bildirim
    /// işi seyrek çalıştığında (demoda 03:05 ve 10:05) zamanı gelmiş anket gece çalıştırmasında gitmez, 10:00'a ertelenir.
    /// </summary>
    public static DateTime NextAllowedUtc(DateTime fromUtc, TimeZoneInfo tz)
    {
        var due = fromUtc;
        var local = TimeZoneInfo.ConvertTimeFromUtc(due, tz);
        var day = DateOnly.FromDateTime(local);
        var time = TimeOnly.FromDateTime(local);
        if (time >= SatisfactionSurveyRules.QuietFrom) return SlotEngine.LocalToUtc(day.AddDays(1), SatisfactionSurveyRules.SendFrom, tz);
        if (time < SatisfactionSurveyRules.SendFrom) return SlotEngine.LocalToUtc(day, SatisfactionSurveyRules.SendFrom, tz);
        return due;
    }
}
