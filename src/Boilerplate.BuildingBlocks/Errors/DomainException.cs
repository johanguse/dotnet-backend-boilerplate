namespace Boilerplate.BuildingBlocks.Errors;

/// <summary>A business error. The message is returned to the client as "detail".</summary>
public class ApiException(
    string code,
    int status,
    string message,
    IReadOnlyDictionary<string, object?>? details = null) : Exception(message)
{
    public string Code { get; } = code;

    public int Status { get; } = status;

    public IReadOnlyDictionary<string, object?>? Details { get; } = details;

    public static ApiException BadRequest(string code, string message) => new(code, 400, message);

    public static ApiException Forbidden(string message) =>
        new(ErrorCodes.AuthInsufficientPermissions, 403, message);

    public static ApiException NotFound(string code, string message) => new(code, 404, message);

    public static ApiException Conflict(string code, string message) => new(code, 409, message);

    public static ApiException Unavailable(string message) => new(ErrorCodes.GeneralNotConfigured, 503, message);
}
