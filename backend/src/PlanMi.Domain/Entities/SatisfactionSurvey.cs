using PlanMi.Domain.Common;

namespace PlanMi.Domain.Entities;

/// <summary>
/// İç memnuniyet anketi yanıtı (4.2). Randevu başına en fazla bir yanıt (e-postadaki tek kullanımlık, 7 gün geçerli bağlantıyla).
/// Yalnızca kliniğin panelinde (raporlar) görünür; hiçbir herkese açık yerde yayınlanmaz (hasta yorumu/puanı yasağı).
/// <c>Comment</c> isteğe bağlıdır ve şikâyet metniyle aynı saklama süresine tabidir (klinik ayarı ComplaintRetentionDays; 4.3 işi siler).
/// CreatedAtUtc = yanıt zamanı.
/// </summary>
public class SatisfactionSurvey : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public Guid AppointmentId { get; set; }
    public Guid PatientId { get; set; }
    public Guid DentistId { get; set; }
    /// <summary>1–5 genel memnuniyet.</summary>
    public int Score { get; set; }
    public string? Comment { get; set; }
}

public static class SatisfactionSurveyRules
{
    public const int MaxCommentLength = 500;
    public const int LinkValidDays = 7;
    /// <summary>"Geldi"den bu kadar sonra gönderilir.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromHours(3);
    /// <summary>Klinik saatiyle bu aralığa düşerse sabah 10:00'a ertelenir (gece e-postası yok).</summary>
    public static readonly TimeOnly QuietFrom = new(21, 0), SendFrom = new(10, 0);
    /// <summary>Bundan eski bir ziyaret geç işaretlenirse anket gönderilmez.</summary>
    public static readonly TimeSpan MaxVisitAge = TimeSpan.FromDays(7);
}
