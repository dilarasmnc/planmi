using Microsoft.EntityFrameworkCore;
using PlanMi.Domain.Entities;

namespace PlanMi.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Clinic> Clinics { get; }
    DbSet<User> Users { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<PasswordResetToken> PasswordResetTokens { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<Dentist> Dentists { get; }
    DbSet<TreatmentType> TreatmentTypes { get; }
    DbSet<DentistTreatmentType> DentistTreatmentTypes { get; }
    DbSet<Unit> Units { get; }
    DbSet<TreatmentTypeUnit> TreatmentTypeUnits { get; }
    DbSet<WorkingHour> WorkingHours { get; }
    DbSet<BreakTime> BreakTimes { get; }
    DbSet<TimeOff> TimeOffs { get; }
    DbSet<ReservedBlock> ReservedBlocks { get; }
    DbSet<ClinicOpeningHour> ClinicOpeningHours { get; }
    DbSet<Patient> Patients { get; }
    DbSet<Appointment> Appointments { get; }
    DbSet<AppointmentStatusHistory> AppointmentStatusHistory { get; }
    DbSet<AppointmentNote> AppointmentNotes { get; }
    DbSet<ConsentRecord> ConsentRecords { get; }
    DbSet<ConsentText> ConsentTexts { get; }
    DbSet<EmailVerificationCode> EmailVerificationCodes { get; }
    DbSet<AppointmentAccessToken> AppointmentAccessTokens { get; }
    DbSet<TreatmentSeries> TreatmentSeries { get; }
    DbSet<TreatmentSeriesSession> TreatmentSeriesSessions { get; }
    DbSet<ClinicPage> ClinicPages { get; }
    DbSet<ClinicPageSection> ClinicPageSections { get; }
    DbSet<ClinicSocialLink> ClinicSocialLinks { get; }
    DbSet<GalleryImage> GalleryImages { get; }
    DbSet<Faq> Faqs { get; }
    DbSet<AiContentDraft> AiContentDrafts { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<EmailDailyUsage> EmailDailyUsages { get; }
    DbSet<SatisfactionSurvey> SatisfactionSurveys { get; }
    DbSet<DataSubjectRequest> DataSubjectRequests { get; }
    DbSet<JobRun> JobRuns { get; }

    /// <summary>
    /// Randevu yazımları için işlem: SERIALIZABLE transaction + işlemin başında klinik satırına yazma kilidi.
    /// Kilit, aynı klinikteki randevu yazımlarını sıraya sokar (kilitlenme/deadlock olmadan "ya biri ya öteki");
    /// serializable seviye ise okunan aralıkları ayrıca korur. Geçici hatada değişiklik izleyicisi temizlenip
    /// işlem baştan tekrarlanır; bu yüzden <paramref name="action"/> ihtiyaç duyduğu her şeyi kendisi yüklemelidir.
    /// </summary>
    Task<T> InBookingTransactionAsync<T>(Guid clinicId, Func<CancellationToken, Task<T>> action, CancellationToken ct);

    /// <summary>
    /// Oturum (refresh token) yazımları için işlem: başında kullanıcı satırına yazma kilidi alınır; aynı kullanıcının yenileme, çıkış ve
    /// oturum kapatma istekleri sıraya girer. Geçici hatada baştan tekrarlanır; <paramref name="action"/> ihtiyacını kendisi yüklemeli ve
    /// yazdığı değişikliklerin kalması gerekiyorsa hata fırlatmak yerine sonuç döndürmelidir (hata işlemi geri alır).
    /// </summary>
    Task<T> InSessionTransactionAsync<T>(Guid userId, Func<CancellationToken, Task<T>> action, CancellationToken ct);

    /// <summary>Yalnızca platform işleri (süper admin klinik kurulumu, zamanlanmış işler) için tenant yazma korumasını kapatır.</summary>
    void DisableTenantGuard();

    /// <summary>Değişiklik izleyicisini boşaltır (uzun süren işlerde adımlar arası; hata sonrası yarım kalan değişiklikler atılır).</summary>
    void ClearTracking();

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
