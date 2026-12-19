using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PlanMi.Application.Common;

namespace PlanMi.Api.Infrastructure;

/// <summary>
/// Tüm hataları yakalar. İş kuralı hataları errorCode ile anlaşılır yanıt olur; beklenmeyen hatalar
/// ayrıntısıyla loglanır ama kullanıcıya yalnızca genel mesaj ve traceId döner.
/// </summary>
public sealed class AppExceptionHandler(ILogger<AppExceptionHandler> log, IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        ProblemDetails pd;
        if (ex is AppException app)
        {
            if (app.StatusCode >= 500) log.LogError(ex, "Application error"); else log.LogInformation("{Code}: {Message}", app.ErrorCode, app.Message);
            pd = new ProblemDetails { Status = app.StatusCode, Title = app.ErrorCode };
            pd.Extensions["errorCode"] = app.ErrorCode;
            if (app is ValidationAppException { Fields: not null } v) pd.Extensions["fields"] = v.Fields;
            if (app.Extensions is { } extra) foreach (var (k, val) in extra) pd.Extensions[k] = val;
            if (app is TooManyRequestsAppException tm)
            {
                pd.Extensions["retryAfterSeconds"] = tm.RetryAfterSeconds;
                ctx.Response.Headers.RetryAfter = tm.RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        else if (ex is Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            pd = new ProblemDetails { Status = 409, Title = "common.concurrency" };
            pd.Extensions["errorCode"] = "common.concurrency";
        }
        else if (ex is OperationCanceledException && ctx.RequestAborted.IsCancellationRequested)
        {
            return true; // istemci bağlantıyı kapattı
        }
        else
        {
            log.LogError(ex, "Unhandled exception on {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
            pd = new ProblemDetails { Status = 500, Title = "common.unexpected" };
            pd.Extensions["errorCode"] = "common.unexpected";
        }
        pd.Extensions["traceId"] = ctx.TraceIdentifier;
        ctx.Response.StatusCode = pd.Status!.Value;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = ctx, ProblemDetails = pd, Exception = ex });
    }
}
