using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;
using PlanMi.Infrastructure.Persistence;
using PlanMi.Jobs.Privacy;

namespace PlanMi.IntegrationTests;

/// <summary>Süper admin özeti (<c>GET /api/v1/admin/summary</c>): sayılar, son KVKK gece işi ve yetki.</summary>
[Collection(ApiCollection.Name)]
public class AdminSummaryTests(PlanMiFactory f)
{
    private const string Url = "/api/v1/admin/summary";
    private readonly TestApi _api = new(f);

    private static async Task<JsonElement> Get(HttpClient sa)
    {
        var res = await sa.GetAsync(Url);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.ReadAs<JsonElement>();
    }

    private static int[] Counts(JsonElement s) =>
        [.. new[] { "clinicsTotal", "clinicsActive", "clinicsSuspended", "userCount" }.Select(k => s.GetProperty(k).GetInt32())];

    private void AddRun(bool dryRun, int errors, DateTime at)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.JobRuns.Add(new JobRun
        {
            Job = KvkkJob.JobName, DryRun = dryRun, Trigger = JobTrigger.Schedule, CreatedAtUtc = at, FinishedAtUtc = at,
            ErrorCount = errors, Errors = errors > 0 ? "retention[gizli-ayrinti]:Exception" : null,
        });
        db.SaveChanges();
    }

    [Fact]
    public async Task Counts_follow_clinics_and_users()
    {
        var sa = await _api.AsSuperAdmin();
        var before = Counts(await Get(sa));
        var (clinicId, _, _) = await _api.CreateClinicWithAdmin();
        Assert.Equal([before[0] + 1, before[1] + 1, before[2], before[3] + 1], Counts(await Get(sa)));
        Assert.Equal(HttpStatusCode.NoContent, (await sa.PostJson($"/api/v1/admin/clinics/{clinicId}/suspend", new { reason = "Özet testi" })).StatusCode);
        Assert.Equal([before[0] + 1, before[1], before[2] + 1, before[3] + 1], Counts(await Get(sa)));
    }

    [Fact]
    public async Task Last_kvkk_run_is_the_latest_real_run_without_error_details()
    {
        var sa = await _api.AsSuperAdmin();
        var now = DateTime.UtcNow;
        AddRun(dryRun: false, errors: 0, now.AddSeconds(-3));
        AddRun(dryRun: false, errors: 2, now.AddSeconds(-2));
        AddRun(dryRun: true, errors: 0, now.AddSeconds(-1)); // kuru çalıştırma "son çalışma" değildir
        var summary = await Get(sa);
        var last = summary.GetProperty("lastKvkkRun");
        Assert.Equal(2, last.GetProperty("errorCount").GetInt32());
        Assert.Equal("Schedule", last.GetProperty("trigger").GetString());
        Assert.Equal(now.AddSeconds(-2), last.GetProperty("startedAtUtc").GetDateTime().ToUniversalTime(), TimeSpan.FromMilliseconds(10));
        Assert.DoesNotContain("gizli-ayrinti", summary.GetRawText());
    }

    [Fact]
    public async Task Only_super_admin_platform_session_can_read()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anon().GetAsync(Url)).StatusCode);
        var (clinicId, email, pw) = await _api.CreateClinicWithAdmin();
        var admin = await _api.As(email, pw);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(Url)).StatusCode);
        foreach (var role in new[] { "Dentist", "Receptionist" })
        {
            var staff = await _api.CreateStaff(admin, role);
            Assert.Equal(HttpStatusCode.Forbidden, (await (await _api.As(staff.Email, staff.Password)).GetAsync(Url)).StatusCode);
        }
        // Görüntüleme oturumu klinik bağlamıdır: platform özeti okunamaz.
        var view = await (await (await _api.AsSuperAdmin()).PostJson($"/api/v1/admin/clinics/{clinicId}/view-session", new { editMode = false }))
            .ReadAs<JsonElement>();
        var viewer = _api.Anon().WithToken(view.GetProperty("accessToken").GetString()!);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync(Url)).StatusCode);
    }
}
