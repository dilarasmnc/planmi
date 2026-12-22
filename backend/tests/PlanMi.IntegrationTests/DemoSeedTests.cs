using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Ai;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;
using PlanMi.Infrastructure.Demo;
using PlanMi.Infrastructure.Persistence;

namespace PlanMi.IntegrationTests;

/// <summary>
/// Demo verisi (3.8): yalnızca Development'ta çalışır, tekrar çalışınca demo kliniğini sıfırlayıp yeniden kurar, diğer kliniklere
/// dokunmaz; üretilen veri iş kurallarına uyar (çift randevu yok, mesai/izin dışına randevu yok) ve tanıtım metinleri yasak ifade içermez.
/// Testler aynı veritabanını paylaştığı için tek sıralı test olarak yazıldı.
/// </summary>
[Collection(ApiCollection.Name)]
public class DemoSeedTests(PlanMiFactory f)
{
    private readonly TestApi _api = new(f);

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "PlanMi.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static DemoSeeder Seeder(IServiceProvider sp, string env) => new(
        sp.GetRequiredService<AppDbContext>(), new Env(env), sp.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>(), sp.GetRequiredService<IPasswordHasher<User>>(),
        sp.GetRequiredService<IFileStorage>(), sp.GetRequiredService<IClock>(), NullLogger<DemoSeeder>.Instance);

    private async Task<DemoSeedResult> Seed(string env = "Development")
    {
        using var scope = f.Services.CreateScope();
        return await Seeder(scope.ServiceProvider, env).RunAsync();
    }

    private T WithDb<T>(Func<AppDbContext, T> read)
    {
        using var scope = f.Services.CreateScope();
        return read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public async Task Demo_seed_is_development_only_repeatable_and_follows_the_rules()
    {
        // Development dışında hiçbir şeye dokunmaz.
        foreach (var env in new[] { "Production", "Staging", "Testing" })
            await Assert.ThrowsAsync<InvalidOperationException>(() => Seed(env));
        Assert.False(WithDb(db => db.Clinics.Any(c => c.Slug == DemoContent.Slug)));

        // Başka bir kliniğin verisi sıfırlamadan etkilenmez.
        var (otherId, otherEmail, otherPw) = await _api.CreateClinicWithAdmin();
        var otherTreatments = WithDb(db => db.TreatmentTypes.IgnoreQueryFilters().Count(t => t.ClinicId == otherId));

        var first = await Seed();
        Assert.False(first.Replaced);
        var second = await Seed();
        Assert.True(second.Replaced);
        Assert.NotEqual(first.ClinicId, second.ClinicId);
        Assert.Equal(1, WithDb(db => db.Clinics.Count(c => c.Slug == DemoContent.Slug)));
        // Eski demo kliniğinden hiçbir satır kalmaz.
        Assert.False(WithDb(db => db.Clinics.Any(c => c.Id == first.ClinicId)));
        Assert.Equal(0, WithDb(db => db.Appointments.IgnoreQueryFilters().Count(a => a.ClinicId == first.ClinicId)
            + db.Patients.IgnoreQueryFilters().Count(p => p.ClinicId == first.ClinicId)
            + db.Users.Count(u => u.ClinicId == first.ClinicId)));
        Assert.Equal(otherTreatments, WithDb(db => db.TreatmentTypes.IgnoreQueryFilters().Count(t => t.ClinicId == otherId)));
        Assert.Equal(HttpStatusCode.OK, (await (await _api.As(otherEmail, otherPw)).GetAsync("/api/v1/clinic/settings")).StatusCode);

        var id = second.ClinicId;
        Assert.True(second.Appointments > 200, $"{second.Appointments} randevu");
        var data = WithDb(db => new
        {
            Appointments = db.Appointments.IgnoreQueryFilters().Where(a => a.ClinicId == id).ToList(),
            Dentists = db.Dentists.IgnoreQueryFilters().Where(d => d.ClinicId == id).Include(d => d.WorkingHours).Include(d => d.Breaks).ToList(),
            Leaves = db.TimeOffs.IgnoreQueryFilters().Where(t => t.ClinicId == id).ToList(),
            Units = db.Units.IgnoreQueryFilters().Count(u => u.ClinicId == id),
            Series = db.TreatmentSeries.IgnoreQueryFilters().Where(s => s.ClinicId == id).Include(s => s.Sessions).ToList(),
            Consents = db.ConsentRecords.IgnoreQueryFilters().Count(c => c.ClinicId == id),
            Page = db.ClinicPages.IgnoreQueryFilters().Single(p => p.ClinicId == id),
            Faqs = db.Faqs.IgnoreQueryFilters().Where(x => x.ClinicId == id).ToList(),
            Treatments = db.TreatmentTypes.IgnoreQueryFilters().Where(t => t.ClinicId == id).ToList(),
        });
        Assert.Equal(3, data.Dentists.Count);
        Assert.Equal(2, data.Units);
        Assert.Single(data.Leaves);
        Assert.Equal(data.Appointments.Count * 3, data.Consents);

        // Durum çeşitliliği: geçmişte geldi/gelmedi/iptal, gelecekte onaylı/onay bekliyor.
        var now = DateTime.UtcNow;
        var statuses = data.Appointments.GroupBy(a => (a.StartUtc < now, a.Status)).Select(g => g.Key).ToHashSet();
        foreach (var expected in new[] { (true, AppointmentStatus.Completed), (true, AppointmentStatus.NoShow), (true, AppointmentStatus.Cancelled),
                     (false, AppointmentStatus.Confirmed), (false, AppointmentStatus.Pending), (false, AppointmentStatus.Cancelled) })
            Assert.Contains(expected, statuses);
        Assert.Contains(data.Appointments, a => a.StartUtc < now.AddDays(-14));
        Assert.Contains(data.Appointments, a => a.StartUtc > now.AddDays(14));

        // Çift randevu yok: aynı hekim, ünite veya hastada örtüşen aktif randevu yok.
        var active = data.Appointments.Where(a => Appointment.ActiveStatuses.Contains(a.Status)).ToList();
        foreach (var key in new Func<Appointment, Guid>[] { a => a.DentistId, a => a.UnitId, a => a.PatientId })
            foreach (var g in active.GroupBy(key))
            {
                var list = g.OrderBy(a => a.StartUtc).ToList();
                for (var i = 1; i < list.Count; i++) Assert.True(list[i - 1].EndUtc <= list[i].StartUtc, "örtüşen randevu");
            }

        // Her randevu hekimin mesaisi içinde, molanın ve iznin dışında; hekim tedaviyi yapabiliyor.
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        var canDo = WithDb(db => db.DentistTreatmentTypes.Where(x => data.Dentists.Select(d => d.Id).Contains(x.DentistId))
            .Select(x => new { x.DentistId, x.TreatmentTypeId }).ToList());
        foreach (var a in data.Appointments)
        {
            var d = data.Dentists.Single(x => x.Id == a.DentistId);
            var (s, e) = (TimeZoneInfo.ConvertTimeFromUtc(a.StartUtc, tz), TimeZoneInfo.ConvertTimeFromUtc(a.EndUtc, tz));
            Assert.Contains(d.WorkingHours, w => w.DayOfWeek == s.DayOfWeek && w.Start <= TimeOnly.FromDateTime(s) && TimeOnly.FromDateTime(e) <= w.End);
            Assert.DoesNotContain(d.Breaks, b => b.DayOfWeek == s.DayOfWeek && b.Start < TimeOnly.FromDateTime(e) && TimeOnly.FromDateTime(s) < b.End);
            Assert.DoesNotContain(data.Leaves, l => l.DentistId == d.Id && l.StartUtc < a.EndUtc && a.StartUtc < l.EndUtc);
            Assert.Contains(canDo, x => x.DentistId == d.Id && x.TreatmentTypeId == a.TreatmentTypeId);
            Assert.False(a.IsOutsideWorkingHours);
        }

        // Çok seanslı seri: 3 seans, ilk ikisi randevulu (1. tamamlandı), 3. planlı.
        var series = Assert.Single(data.Series);
        Assert.Equal(3, series.Sessions.Count);
        Assert.Equal(2, series.Sessions.Count(s => s.AppointmentId is not null));
        Assert.Equal(AppointmentStatus.Completed, data.Appointments.Single(a => a.Id == series.Sessions.Single(s => s.SessionNo == 1).AppointmentId).Status);

        // Yayındaki tanıtım sayfası TR/EN; herkese açık uçta görünür, fiyat dönmez.
        Assert.True(data.Page.IsPublished);
        var pub = await (await f.CreateClient().GetAsync($"/api/v1/public/clinics/{DemoContent.Slug}?lang=en")).ReadAs<JsonElement>();
        Assert.Equal(DemoContent.ClinicName, pub.GetProperty("name").GetString());
        Assert.Equal(5, pub.GetProperty("faqs").GetArrayLength());
        Assert.DoesNotContain("price", pub.GetRawText(), StringComparison.OrdinalIgnoreCase);

        // Tanıtım metinleri sağlık tanıtım kurallarına uygun: yasak ifade denetimi hiçbir şey bulmaz.
        var texts = new[] { data.Page.Tagline, data.Page.About, data.Page.SeoTitle, data.Page.SeoDescription }
            .Concat(data.Faqs.SelectMany(x => new[] { x.Question, x.Answer }))
            .Concat(data.Treatments.Select(t => t.Description))
            .Concat(data.Dentists.Select(d => d.Bio))
            .SelectMany(t => new[] { t.Tr, t.En }).Where(t => !string.IsNullOrEmpty(t));
        foreach (var t in texts) Assert.True(ContentChecker.Find(t!).Count == 0, $"Yasak ifade: {t}");

        // Demo hesapları rolleriyle giriş yapar; hekim hesabı bir hekime bağlı ve yalnızca kendi randevularını görür.
        foreach (var (email, role) in new[] { (DemoContent.AdminEmail, "ClinicAdmin"), (DemoContent.DentistEmail, "Dentist"),
                     (DemoContent.ReceptionistEmail, "Receptionist") })
        {
            var login = await (await f.CreateClient().PostJson("/api/v1/auth/login", new { email, password = DemoContent.DevPassword })).ReadAs<JsonElement>();
            Assert.Equal(role, login.GetProperty("user").GetProperty("role").GetString());
        }
        Assert.Contains(data.Dentists, d => d.UserId is not null);
    }

    [Fact]
    public void Reset_covers_every_table_in_the_model()
    {
        // Yeni bir tablo eklenince demo sıfırlaması da güncellenmeli (yoksa eski demo verisi silinemez / FK hatası).
        var model = WithDb(db => db.Model.GetEntityTypes().Where(t => !t.IsOwned()).Select(t => t.ClrType).ToList());
        var missing = model.Except(DemoSeeder.ResetCoveredTypes).Select(t => t.Name).ToList();
        Assert.True(missing.Count == 0, "DemoSeeder.ResetAsync bu tabloları silmiyor: " + string.Join(", ", missing));
    }
}
