using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Notifications;

/// <summary>
/// Günlük gönderim sınırı (ör. Brevo ücretsiz 300/gün). <c>Email__DailyLimit</c> = 0 → sınırsız. Kuyruk, sınırın
/// <c>Email__ImmediateReserve</c> kadar altında durur: kalan pay anında gitmesi gereken e-postalara (doğrulama kodu,
/// şifre sıfırlama) bırakılır. Sınır dolunca bildirimler bekler, ertesi UTC gününde gönderilir.
/// </summary>
public sealed class EmailDeliveryOptions
{
    public int DailyLimit { get; set; }
    public int ImmediateReserve { get; set; } = 20;
}

/// <summary>Günlük gönderim sayacı (Infrastructure: kendi DbContext'iyle, isteğin değişiklik izleyicisinden bağımsız).</summary>
public interface IEmailUsage
{
    Task RecordSentAsync(CancellationToken ct);
    Task<int> SentTodayAsync(DateTime nowUtc, CancellationToken ct);
}

/// <summary>Kuyruktaki bildirimleri gönderir (PlanMi.Jobs). <paramref name="onlyIds"/> verilirse yalnızca onları (anında gönderim).</summary>
public interface INotificationDispatcher
{
    Task<int> DispatchAsync(IReadOnlyCollection<Guid>? onlyIds, CancellationToken ct);
}

/// <summary>
/// Outbox: bildirim satırı randevu değişikliğiyle <b>aynı işlemde</b> yazılır (işlem geri alınırsa bildirim de yoktur),
/// işlem bittikten sonra <see cref="FlushAsync"/> hemen göndermeyi dener. Gönderim hatası isteği asla bozmaz; satır
/// kuyrukta kalır ve zamanlanmış iş yeniden dener.
/// </summary>
public sealed class NotificationOutbox(IAppDbContext db, INotificationDispatcher dispatcher, ILogger<NotificationOutbox> log)
{
    private readonly List<Guid> _pending = new();

    /// <summary>
    /// Randevu olayı için bildirim. Hastanın e-postası yoksa veya hasta anonimleştirildiyse yazılmaz. Tekrar anahtarı
    /// olay başına: randevunun her değişikliği yeni <c>Version</c> alır, aynı değişiklik iki kez kuyruğa girmez.
    /// </summary>
    /// <param name="dueAtUtc">Gönderim zamanı (varsayılan: hemen). İleri tarihli bildirim zamanlanmış işle gider.</param>
    public async Task EnqueueAsync(Appointment a, NotificationKind kind, DateTime nowUtc, CancellationToken ct, DateTime? dueAtUtc = null)
    {
        // Aynı işlemde yeni eklenen hasta henüz veritabanında değildir: önce izlenen kayda bakılır.
        var p = db.Patients.Local.Where(x => x.Id == a.PatientId).Select(x => new { x.Email, x.PreferredLanguage, x.IsAnonymized }).FirstOrDefault()
                ?? await db.Patients.IgnoreQueryFilters().AsNoTracking()
                    .Where(x => x.Id == a.PatientId).Select(x => new { x.Email, x.PreferredLanguage, x.IsAnonymized }).FirstOrDefaultAsync(ct);
        if (p is null || p.IsAnonymized || string.IsNullOrWhiteSpace(p.Email)) return;
        var key = EventKey(kind, a);
        // Olay başına bir kez (ör. "Geldi" → "Gelmedi" → "Geldi" düzeltmesinde ikinci anket yok); benzersiz indeks son güvence.
        if (db.Notifications.Local.Any(x => x.DedupKey == key)
            || await db.Notifications.IgnoreQueryFilters().AnyAsync(x => x.DedupKey == key, ct)) return;
        var due = dueAtUtc ?? nowUtc;
        var n = new Notification
        {
            ClinicId = a.ClinicId, Kind = kind, AppointmentId = a.Id, PatientId = a.PatientId, AppointmentStartUtc = a.StartUtc,
            Recipient = p.Email!, Language = p.PreferredLanguage, DueAtUtc = due, DedupKey = key,
        };
        db.Notifications.Add(n);
        if (due <= nowUtc) _pending.Add(n.Id);
    }

    /// <summary>
    /// Silme talebi bildirimi (4.3): alıcı ve dil çağıran tarafından verilir (onayda hasta aynı işlemde anonimleşir; adres satırda kalır,
    /// 30 gün sonra gece işi siler). Talep ve tür başına bir kez.
    /// </summary>
    public void EnqueueDataRequest(DataSubjectRequest r, NotificationKind kind, string recipient, Language language, DateTime nowUtc)
    {
        var key = $"dr:{(int)kind}:{r.Id:N}";
        if (db.Notifications.Local.Any(x => x.DedupKey == key)) return;
        var n = new Notification
        {
            ClinicId = r.ClinicId, Kind = kind, PatientId = r.PatientId, DataRequestId = r.Id, Recipient = recipient, Language = language,
            DueAtUtc = nowUtc, DedupKey = key,
        };
        db.Notifications.Add(n);
        _pending.Add(n.Id);
    }

    public static string EventKey(NotificationKind kind, Appointment a) => kind switch
    {
        NotificationKind.AppointmentBooked => $"booked:{a.Id:N}",
        NotificationKind.AppointmentCancelledByPatient or NotificationKind.AppointmentCancelledByClinic => $"cancelled:{a.Id:N}",
        NotificationKind.SatisfactionSurvey => $"survey:{a.Id:N}",
        _ => $"{kind}:{a.Id:N}:{a.Version:N}",
    };

    /// <summary>İşlem kaydedildikten sonra çağrılır: bu istekte kuyruğa girenleri hemen göndermeyi dener.</summary>
    public async Task FlushAsync(CancellationToken ct)
    {
        if (_pending.Count == 0) return;
        var ids = _pending.ToArray();
        _pending.Clear();
        try { await dispatcher.DispatchAsync(ids, ct); }
        catch (Exception ex) { log.LogWarning("Immediate notification dispatch failed: {Error}", SafeLog.Describe(ex)); }
    }
}
