using PlanMi.Api.Auth;
using PlanMi.Application.Abstractions;

namespace PlanMi.Api.Infrastructure;

/// <summary>
/// Süper admin görüntüleme oturumu kuralları:
/// - Token yalnızca klinik paneli (/api/v1/clinic) ve /api/v1/auth/me için geçerlidir.
/// - Salt okunur modda yazma istekleri (POST/PUT/PATCH/DELETE) 403 olur.
/// - Okuma dahil HER istek audit log'a yazılır (KVKK: kim, ne zaman, neye erişti).
/// </summary>
public sealed class SuperAdminViewSessionMiddleware(RequestDelegate next, ILogger<SuperAdminViewSessionMiddleware> log)
{
    public async Task InvokeAsync(HttpContext ctx, ITenantContext tenant, IAuditLogger audit)
    {
        if (!tenant.IsSuperAdminViewSession)
        {
            await next(ctx);
            return;
        }

        var path = ctx.Request.Path;
        var allowed = path.StartsWithSegments("/api/v1/clinic") || path.StartsWithSegments("/api/v1/auth/me");
        var isWrite = !(HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method) || HttpMethods.IsOptions(ctx.Request.Method));

        string? blocked = null;
        if (!allowed) blocked = "admin.viewSessionScope";
        else if (isWrite && !tenant.IsEditMode) blocked = "admin.readOnlySession";

        if (blocked is not null)
        {
            await SafeAudit(audit, "admin.viewSession.blocked", ctx, 403);
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            await ctx.Response.WriteAsJsonAsync(new { status = 403, title = blocked, errorCode = blocked, traceId = ctx.TraceIdentifier });
            return;
        }

        try
        {
            await next(ctx);
        }
        finally
        {
            await SafeAudit(audit, isWrite ? "admin.viewSession.write" : "admin.viewSession.read", ctx, ctx.Response.StatusCode);
        }
    }

    private async Task SafeAudit(IAuditLogger audit, string action, HttpContext ctx, int status)
    {
        try
        {
            await audit.WriteAsync(action, "HttpRequest", null,
                new { method = ctx.Request.Method, path = ctx.Request.Path.Value, query = ctx.Request.QueryString.Value, status });
        }
        catch (Exception ex)
        {
            // Audit yazılamaması isteği bozmamalı ama mutlaka loglanmalı.
            log.LogError(ex, "Audit log write failed for super admin view session request");
        }
    }
}
