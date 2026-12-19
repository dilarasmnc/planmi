namespace PlanMi.Application.Common;

/// <summary>
/// İş kuralı hataları. Middleware bunları ProblemDetails'e çevirir; ErrorCode frontend'de çevrilir
/// (ör. "errors.auth.invalidCredentials"). Teknik ayrıntı kullanıcıya gösterilmez.
/// </summary>
public abstract class AppException(string errorCode, string message) : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
    public abstract int StatusCode { get; }
    /// <summary>İstemcinin işine yarayan ek alanlar (ör. kalan deneme, yeniden deneme süresi); yanıta aynen eklenir.</summary>
    public Dictionary<string, object>? Extensions { get; init; }
}

public sealed class ValidationAppException(string errorCode, string message = "Validation failed", IDictionary<string, string[]>? fields = null)
    : AppException(errorCode, message)
{
    public IDictionary<string, string[]>? Fields { get; } = fields;
    public override int StatusCode => 400;
}

public sealed class UnauthorizedAppException(string errorCode = "auth.unauthorized", string message = "Unauthorized")
    : AppException(errorCode, message) { public override int StatusCode => 401; }

public sealed class ForbiddenAppException(string errorCode = "auth.forbidden", string message = "Forbidden")
    : AppException(errorCode, message) { public override int StatusCode => 403; }

public sealed class NotFoundAppException(string errorCode = "common.notFound", string message = "Not found")
    : AppException(errorCode, message) { public override int StatusCode => 404; }

public sealed class ConflictAppException(string errorCode, string message = "Conflict")
    : AppException(errorCode, message) { public override int StatusCode => 409; }

/// <summary>Çok sık istek (ör. e-posta kodu yeniden gönderimi); <c>retryAfterSeconds</c> ile döner.</summary>
public sealed class TooManyRequestsAppException(string errorCode, int retryAfterSeconds)
    : AppException(errorCode, "Too many requests")
{
    public int RetryAfterSeconds { get; } = retryAfterSeconds;
    public override int StatusCode => 429;
}

/// <summary>Dış servis (ör. e-posta) geçici olarak kullanılamıyor.</summary>
public sealed class ServiceUnavailableAppException(string errorCode, string message = "Service unavailable")
    : AppException(errorCode, message) { public override int StatusCode => 503; }
