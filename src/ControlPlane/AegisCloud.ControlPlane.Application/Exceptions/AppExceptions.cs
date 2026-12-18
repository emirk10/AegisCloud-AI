namespace AegisCloud.ControlPlane.Application.Exceptions;

public abstract class AppException(string message, int statusCode, string title) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
}

public sealed class AppValidationException(string message)
    : AppException(message, 400, "Validation Error");

public sealed class AppUnauthorizedException(string message)
    : AppException(message, 401, "Unauthorized");

public sealed class AppForbiddenException(string message)
    : AppException(message, 403, "Forbidden");

public sealed class AppNotFoundException(string message)
    : AppException(message, 404, "Resource Not Found");
