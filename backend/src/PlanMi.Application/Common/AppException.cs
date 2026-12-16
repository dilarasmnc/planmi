namespace PlanMi.Application.Common;

/// <summary>
/// İş kuralı hataları. Middleware bunları ProblemDetails'e çevirir; ErrorCode frontend'de çevrilir
/// (ör. "errors.auth.invalidCredentials"). Teknik ayrıntı kullanıcıya gösterilmez.
/// </summary>
public abstract class AppException(string errorCode, string message) : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
    public abstract int StatusCode { get; }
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
