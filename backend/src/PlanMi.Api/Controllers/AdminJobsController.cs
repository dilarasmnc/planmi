using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PlanMi.Api.Auth;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;
using PlanMi.Jobs.Privacy;

namespace PlanMi.Api.Controllers;

public sealed record JobRunDto(Guid Id, string Job, bool DryRun, JobTrigger Trigger, DateTime StartedAtUtc, DateTime? FinishedAtUtc,
    IReadOnlyDictionary<string, int> Counts, int ErrorCount, string? Errors);

public sealed record JobRunsDto(IReadOnlyList<JobRunDto> Runs, bool ManualRunAllowed, IReadOnlyList<string> CountKeys);

/// <summary>
/// Zamanlanmış işler (süper admin, 4.3): son KVKK gece işi çalıştırmaları ve "Kuru çalıştır" (hiçbir şey değiştirmez). Gerçek çalıştırma
/// Functions'ta her gece 03:00; elle gerçek çalıştırma yalnızca Development'ta veya <c>Jobs__AllowManualKvkkRun=true</c> ile.
/// Her elle çalıştırma audit'lidir. Sayılar platform toplamıdır (klinik bazında kişisel veri yok).
/// </summary>
[ApiController]
[Route("api/v1/admin/jobs")]
[Authorize(Policy = Policies.SuperAdmin)]
public sealed class AdminJobsController(KvkkJob job, IAppDbContext db, IAuditLogger audit, ITenantContext tenant, IHostEnvironment env,
    IConfiguration config) : ControllerBase
{
    public const int Listed = 30;

    private bool ManualRunAllowed => env.IsDevelopment() || config.GetValue("Jobs:AllowManualKvkkRun", false);

    [HttpGet("runs")]
    public async Task<JobRunsDto> Runs(CancellationToken ct)
    {
        var runs = await db.JobRuns.AsNoTracking().OrderByDescending(r => r.CreatedAtUtc).Take(Listed).ToListAsync(ct);
        return new JobRunsDto(runs.Select(ToDto).ToList(), ManualRunAllowed, KvkkJob.CountKeys);
    }

    [HttpPost("kvkk/dry-run")]
    public Task<JobRunDto> DryRun(CancellationToken ct) => RunAsync(dryRun: true, ct);

    [HttpPost("kvkk/run")]
    public Task<JobRunDto> Run(CancellationToken ct) =>
        ManualRunAllowed ? RunAsync(dryRun: false, ct) : throw new ForbiddenAppException("jobs.manualRunDisabled");

    private async Task<JobRunDto> RunAsync(bool dryRun, CancellationToken ct)
    {
        var run = await job.RunAsync(JobTrigger.Manual, dryRun, tenant.UserId, ct);
        audit.Add(dryRun ? "admin.kvkkJob.dryRun" : "admin.kvkkJob.run", nameof(JobRun), run.Id.ToString(), new { run.ErrorCount });
        await db.SaveChangesAsync(ct);
        return ToDto(run);
    }

    private static JobRunDto ToDto(JobRun r) => new(r.Id, r.Job, r.DryRun, r.Trigger, r.CreatedAtUtc, r.FinishedAtUtc,
        JsonSerializer.Deserialize<Dictionary<string, int>>(r.CountsJson) ?? [], r.ErrorCount, r.Errors);
}

/// <summary>Kişisel veri silme talepleri ve saklama süresi uyarısı (4.3). Yalnızca klinik yöneticisi (görüntüleyen süper admin salt okunur).</summary>
[ApiController]
[Route("api/v1/clinic/data-requests")]
[Authorize(Policy = Policies.ClinicAdmin)]
public sealed class ClinicDataRequestsController(PlanMi.Application.Privacy.DataRequestService svc) : ControllerBase
{
    [HttpGet] public Task<PlanMi.Application.Privacy.DataRequestOverview> Overview(CancellationToken ct) => svc.OverviewAsync(ct);

    [HttpPost("{id:guid}/approve")]
    public Task<PlanMi.Application.Privacy.DataRequestItem> Approve(Guid id, PlanMi.Application.Privacy.DecideDataRequest r, CancellationToken ct)
        => svc.ApproveAsync(id, r, ct);

    [HttpPost("{id:guid}/reject")]
    public Task<PlanMi.Application.Privacy.DataRequestItem> Reject(Guid id, PlanMi.Application.Privacy.DecideDataRequest r, CancellationToken ct)
        => svc.RejectAsync(id, r, ct);
}
