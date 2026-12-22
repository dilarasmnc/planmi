using PlanMi.Domain.Common;
using PlanMi.Domain.Enums;

namespace PlanMi.Domain.Entities;

/// <summary>
/// Hastaya giden bildirim (outbox). Randevu değişikliğiyle aynı işlemde yazılır, hemen gönderilmeye çalışılır;
/// gönderilemezse zamanlanmış iş yeniden dener (en fazla 3 deneme; sağlayıcı/kota kesintisi deneme saymaz).
/// İçerik saklanmaz: gönderim anında randevunun güncel hâlinden üretilir (yönetim bağlantısı da o an yeni belirteçle).
/// <see cref="DedupKey"/> benzersizdir: aynı olay/hatırlatma iki kez kuyruğa girmez.
/// </summary>
public class Notification : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public NotificationKind Kind { get; set; }
    public NotificationChannel Channel { get; set; } = NotificationChannel.Email;
    public string DedupKey { get; set; } = "";

    public Guid? AppointmentId { get; set; }
    public Guid? PatientId { get; set; }
    public Guid? SeriesSessionId { get; set; }
    /// <summary>Silme talebi bildirimleri (4.3) için talep.</summary>
    public Guid? DataRequestId { get; set; }
    /// <summary>Kuyruğa girdiği andaki randevu başlangıcı; gönderimde randevu taşınmışsa eski hatırlatma atlanır.</summary>
    public DateTime? AppointmentStartUtc { get; set; }

    /// <summary>Alıcı adresi (kuyruğa girdiği andaki). KVKK saklama işi eski kayıtları siler.</summary>
    public string Recipient { get; set; } = "";
    public Language Language { get; set; } = Language.Tr;

    public DateTime DueAtUtc { get; set; }
    public NotificationStatus Status { get; set; } = NotificationStatus.Pending;
    public int Attempts { get; set; }
    public DateTime? NextAttemptAtUtc { get; set; }
    /// <summary>İşleniyor kilidi; süresi geçen kayıt (çöken çalıştırma) yeniden alınır.</summary>
    public DateTime? LockedUntilUtc { get; set; }
    public DateTime? SentAtUtc { get; set; }
    /// <summary>Son hata/atlama nedeni: yalnızca kod veya hata türü (kişisel veri içermez).</summary>
    public string? LastError { get; set; }
}

/// <summary>Günlük e-posta sayacı (UTC gün). Sağlayıcının günlük sınırı (ör. Brevo ücretsiz 300) aşılmadan kuyruk bekletilir.</summary>
public class EmailDailyUsage
{
    public DateOnly DateUtc { get; set; }
    public int Count { get; set; }
}
