using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Clinics;
using PlanMi.Application.Common;
using PlanMi.Application.Privacy;
using PlanMi.Application.Scheduling;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Reports;

/// <summary>
/// Tarih aralığındaki randevu sayıları (başlangıç günü, klinik saat dilimi).
/// <c>Total</c> iptaller dahil tüm randevular; <c>Cancelled</c> veri silme talebi nedeniyle (sistemce) iptal edilenleri <b>saymaz</b>,
/// onlar ayrıca <c>DataRequestCancelled</c>'da; <c>CancellationRate</c> = iptal / (toplam − veri silme iptali);
/// <c>NoShowRate</c> = gelmedi / (geldi + gelmedi) — yalnızca sonucu belli olan randevular üzerinden.
/// </summary>
public sealed record ReportTotals(int Total, int Pending, int Confirmed, int Completed, int NoShow, int Cancelled,
    double? CancellationRate, double? NoShowRate, int DataRequestCancelled);

/// <summary>Günlük iptal ve hekim tablosundaki iptal sayısı da veri silme talebi iptallerini saymaz (4.3 ek karar).</summary>
public sealed record ReportDay(DateOnly Date, int Active, int Cancelled);

/// <summary>
/// Doluluk = randevuyla dolu dakika / müsait dakika. Müsait: hekimin çalışma saatleri − molalar − izinler − klinik tatilleri.
/// Dolu dakika yalnızca müsait zaman içindeki kısmı sayar (mesai dışı randevu doluluğu %100'ün üstüne çıkarmaz).
/// İptaller dolu sayılmaz; gelmedi sayılır (zaman ayrılmıştı).
/// </summary>
public sealed record ReportDentist(Guid Id, string Name, bool IsActive, int Appointments, int Completed, int NoShow, int Cancelled,
    int BookedMinutes, int AvailableMinutes, double? Occupancy);

/// <summary>Ünite müsaitliği klinik açılış saatleri − klinik tatilleridir.</summary>
public sealed record ReportUnit(Guid Id, string Name, bool IsActive, int Appointments, int BookedMinutes, int AvailableMinutes, double? Occupancy);

public sealed record ReportTreatment(Guid Id, LocalizedText Name, int Count);
public sealed record ReportSource(AppointmentSource Source, int Count);

/// <summary>
/// İç memnuniyet anketi özeti (4.2): seçili aralıktaki randevular için gönderilen anket, yanıt, ortalama puan, puan dağılımı
/// (<c>ScoreCounts[0]</c> = 1 puan … <c>[4]</c> = 5 puan) ve yorumlu son yanıtlar (en fazla 20, yeniden eskiye). Yalnızca panelde;
/// hiçbir herkese açık uçta dönmez (hasta yorumu/puanı yayınlanmaz). Hekim yalnızca kendi randevularının yanıtlarını görür.
/// </summary>
public sealed record ReportSurvey(bool Enabled, int Sent, int Responses, double? AverageScore, double? ResponseRate,
    IReadOnlyList<int> ScoreCounts, IReadOnlyList<ReportSurveyComment> Comments);

/// <summary>
/// Anket yorumu raporda <b>isimsiz</b> döner (4.2 ek karar): yalnızca randevunun haftası (klinik saatiyle, haftanın pazartesisi;
/// gün/saat yok), hekim, puan ve yorum. Hasta adı/iletişim bilgisi, randevu kimliği, gün, saat ve yanıt zamanı dönmez (yeniden tanımlamayı
/// zorlaştırmak için).
/// </summary>
public sealed record ReportSurveyComment(DateOnly WeekStart, string DentistName, int Score, string Comment);

public sealed record ReportDto(DateOnly From, DateOnly To, Guid? DentistId, ReportTotals Totals, IReadOnlyList<ReportDay> Daily,
    IReadOnlyList<ReportDentist> Dentists, IReadOnlyList<ReportUnit> Units, IReadOnlyList<ReportTreatment> Treatments,
    IReadOnlyList<ReportSource> Sources, ReportSurvey Survey);

/// <summary>
/// Klinik raporları. Yönetici (ve süper admin görüntüleme oturumu) tüm kliniği, isterse tek hekimi görür;
/// hekim yalnızca kendi verisini görür (ünite tablosu boş); sekreter erişemez.
/// </summary>
public sealed class ReportService(IAppDbContext db, ClinicAccess access, AvailabilityService availability)
{
    public const int MaxDays = 366;

    public async Task<ReportDto> GetAsync(DateOnly from, DateOnly to, Guid? dentistId, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber + 1 > MaxDays) throw new ValidationAppException("validation.range");
        if (!access.IsAdmin)
        {
            if (!access.IsDentist || await access.CurrentDentistIdAsync(ct) is not { } own) throw new ForbiddenAppException();
            dentistId = own;
        }

        var tz = AvailabilityService.TimeZoneFor(await availability.LoadClinicAsync(ct));
        var rangeStart = SlotEngine.LocalToUtc(from, TimeOnly.MinValue, tz);
        var rangeEnd = SlotEngine.LocalToUtc(to.AddDays(1), TimeOnly.MinValue, tz);

        var q = db.Appointments.AsNoTracking().Where(a => a.StartUtc >= rangeStart && a.StartUtc < rangeEnd);
        if (dentistId is { } did) q = q.Where(a => a.DentistId == did);
        var appts = await q.Select(a => new Appt(a.DentistId, a.UnitId, a.TreatmentTypeId, a.StartUtc, a.EndUtc, a.Status, a.Source,
            a.Status == AppointmentStatus.Cancelled && a.CancelReason == DataRequestService.CancelReasonCode)).ToListAsync(ct);
        var active = appts.Where(a => a.Status != AppointmentStatus.Cancelled).ToList();

        int Count(AppointmentStatus s) => appts.Count(a => a.Status == s);
        var completed = Count(AppointmentStatus.Completed);
        var noShow = Count(AppointmentStatus.NoShow);
        // Veri silme talebi nedeniyle sistemin iptal ettiği randevular iptal oranına katılmaz, ayrı sayılır (4.3 ek karar).
        var dataRequestCancelled = appts.Count(a => a.DataRequestCancel);
        var cancelled = Count(AppointmentStatus.Cancelled) - dataRequestCancelled;
        var totals = new ReportTotals(appts.Count, Count(AppointmentStatus.Pending), Count(AppointmentStatus.Confirmed), completed, noShow,
            cancelled, Rate(cancelled, appts.Count - dataRequestCancelled), Rate(noShow, completed + noShow), dataRequestCancelled);

        var dates = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays).ToList();
        var byDay = appts.GroupBy(a => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(a.StartUtc, tz))).ToDictionary(g => g.Key, g => g.ToList());
        var daily = dates.Select(d => byDay.TryGetValue(d, out var l)
            ? new ReportDay(d, l.Count(a => a.Status != AppointmentStatus.Cancelled), l.Count(a => a.Status == AppointmentStatus.Cancelled && !a.DataRequestCancel))
            : new ReportDay(d, 0, 0)).ToList();

        // Kapasite: izin/tatil aralığı ve klinik tatilleri (DentistId null)
        var offs = await db.TimeOffs.AsNoTracking().Where(o => o.StartUtc < rangeEnd && o.EndUtc > rangeStart)
            .Select(o => new { o.DentistId, o.StartUtc, o.EndUtc }).ToListAsync(ct);
        var clinicOffs = offs.Where(o => o.DentistId is null).Select(o => new Interval(o.StartUtc, o.EndUtc)).ToList();

        var dentistQuery = db.Dentists.AsNoTracking().Include(d => d.WorkingHours).Include(d => d.Breaks).AsQueryable();
        if (dentistId is { } only) dentistQuery = dentistQuery.Where(d => d.Id == only);
        var dentists = await dentistQuery.OrderBy(d => d.DisplayOrder).ThenBy(d => d.FullName).ToListAsync(ct);
        var dentistRows = new List<ReportDentist>();
        foreach (var d in dentists)
        {
            var mine = appts.Where(a => a.DentistId == d.Id).ToList();
            var open = new List<Interval>();
            foreach (var date in dates)
            {
                var work = d.WorkingHours.Where(w => w.DayOfWeek == date.DayOfWeek).Select(w => Local(date, w.Start, w.End, tz));
                var brk = d.Breaks.Where(b => b.DayOfWeek == date.DayOfWeek).Select(b => Local(date, b.Start, b.End, tz));
                open.AddRange(IntervalSet.Subtract(work, brk));
            }
            var unavailable = offs.Where(o => o.DentistId == d.Id).Select(o => new Interval(o.StartUtc, o.EndUtc)).Concat(clinicOffs);
            var (booked, available) = Occupancy(IntervalSet.Subtract(open, unavailable), mine);
            if (!d.IsActive && mine.Count == 0) continue; // pasif ve bu aralıkta randevusu olmayan hekim listelenmez
            dentistRows.Add(new ReportDentist(d.Id, d.FullName, d.IsActive, mine.Count(a => a.Status != AppointmentStatus.Cancelled),
                mine.Count(a => a.Status == AppointmentStatus.Completed), mine.Count(a => a.Status == AppointmentStatus.NoShow),
                mine.Count(a => a.Status == AppointmentStatus.Cancelled && !a.DataRequestCancel), booked, available, Rate(booked, available)));
        }

        var unitRows = new List<ReportUnit>();
        if (dentistId is null)
        {
            var hours = await db.ClinicOpeningHours.AsNoTracking().ToListAsync(ct);
            var clinicOpen = new List<Interval>();
            foreach (var date in dates)
                foreach (var h in hours.Where(h => h.DayOfWeek == date.DayOfWeek && !h.IsClosed && h.Open is not null && h.Close is not null))
                    clinicOpen.Add(Local(date, h.Open!.Value, h.Close!.Value, tz));
            var unitOpen = IntervalSet.Subtract(clinicOpen, clinicOffs);
            foreach (var u in await db.Units.AsNoTracking().OrderBy(u => u.DisplayOrder).ThenBy(u => u.Name).ToListAsync(ct))
            {
                var mine = appts.Where(a => a.UnitId == u.Id).ToList();
                if (!u.IsActive && mine.Count == 0) continue;
                var (booked, available) = Occupancy(unitOpen, mine);
                unitRows.Add(new ReportUnit(u.Id, u.Name, u.IsActive, mine.Count(a => a.Status != AppointmentStatus.Cancelled), booked, available, Rate(booked, available)));
            }
        }

        var typeNames = await db.TreatmentTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var treatments = active.GroupBy(a => a.TreatmentTypeId)
            .Select(g => new ReportTreatment(g.Key, typeNames.GetValueOrDefault(g.Key) ?? new LocalizedText(), g.Count()))
            .OrderByDescending(x => x.Count).ToList();
        var sources = active.GroupBy(a => a.Source).Select(g => new ReportSource(g.Key, g.Count())).OrderByDescending(x => x.Count).ToList();

        return new ReportDto(from, to, dentistId, totals, daily, dentistRows, unitRows, treatments, sources,
            await SurveyAsync(rangeStart, rangeEnd, dentistId, tz, ct));
    }

    public const int MaxSurveyComments = 20;

    /// <summary>Haftanın pazartesisi.</summary>
    public static DateOnly WeekStartOf(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    private async Task<ReportSurvey> SurveyAsync(DateTime rangeStart, DateTime rangeEnd, Guid? dentistId, TimeZoneInfo tz, CancellationToken ct)
    {
        var appts = db.Appointments.AsNoTracking().Where(a => a.StartUtc >= rangeStart && a.StartUtc < rangeEnd);
        if (dentistId is { } did) appts = appts.Where(a => a.DentistId == did);
        var ids = appts.Select(a => a.Id);
        var sent = await db.Notifications.AsNoTracking()
            .CountAsync(n => n.Kind == NotificationKind.SatisfactionSurvey && n.Status == NotificationStatus.Sent && ids.Contains(n.AppointmentId!.Value), ct);
        var surveys = db.SatisfactionSurveys.AsNoTracking().Where(s => ids.Contains(s.AppointmentId));
        var scores = await surveys.GroupBy(s => s.Score).Select(g => new { Score = g.Key, Count = g.Count() }).ToListAsync(ct);
        var responses = scores.Sum(x => x.Count);
        var counts = Enumerable.Range(1, 5).Select(i => scores.FirstOrDefault(x => x.Score == i)?.Count ?? 0).ToList();
        double? average = responses == 0 ? null : Math.Round(scores.Sum(x => x.Score * x.Count) / (double)responses, 2);
        var comments = await surveys.Where(s => s.Comment != null).OrderByDescending(s => s.CreatedAtUtc).Take(MaxSurveyComments)
            .Join(db.Appointments.AsNoTracking(), s => s.AppointmentId, a => a.Id,
                (s, a) => new { a.StartUtc, Dentist = a.Dentist!.FullName, s.Score, Comment = s.Comment!, s.CreatedAtUtc })
            .ToListAsync(ct);
        return new ReportSurvey(true, sent, responses, average, Rate(responses, Math.Max(sent, responses)), counts,
            comments.OrderByDescending(c => c.CreatedAtUtc)
                .Select(c => new ReportSurveyComment(WeekStartOf(DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(c.StartUtc, tz))), c.Dentist, c.Score, c.Comment))
                .ToList());
    }

    private sealed record Appt(Guid DentistId, Guid UnitId, Guid TreatmentTypeId, DateTime StartUtc, DateTime EndUtc,
        AppointmentStatus Status, AppointmentSource Source, bool DataRequestCancel);

    private static Interval Local(DateOnly date, TimeOnly start, TimeOnly end, TimeZoneInfo tz) =>
        new(SlotEngine.LocalToUtc(date, start, tz), SlotEngine.LocalToUtc(date, end, tz));

    /// <summary>(dolu dakika, müsait dakika): dolu = iptal olmayan randevuların müsait zamanla kesişimi.</summary>
    private static (int Booked, int Available) Occupancy(IReadOnlyList<Interval> open, IEnumerable<Appt> appts)
    {
        var normalized = IntervalSet.Normalize(open);
        var busy = IntervalSet.Normalize(appts.Where(a => a.Status != AppointmentStatus.Cancelled).Select(a => new Interval(a.StartUtc, a.EndUtc)));
        var bookedInOpen = IntervalSet.Subtract(normalized, IntervalSet.Subtract(normalized, busy));
        return (Minutes(bookedInOpen), Minutes(normalized));
    }

    private static int Minutes(IEnumerable<Interval> xs) => (int)Math.Round(xs.Sum(x => (x.End - x.Start).TotalMinutes));
    private static double? Rate(int part, int whole) => whole == 0 ? null : Math.Round((double)part / whole, 4);
}
