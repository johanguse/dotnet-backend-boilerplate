namespace Boilerplate.BuildingBlocks.Errors;

/// <summary>Cross-cutting error codes. Modules declare their own. Convention: DOMAIN_ERROR.</summary>
public static class ErrorCodes
{
    public const string GeneralUnknown = "GENERAL_UNKNOWN";
    public const string GeneralValidationError = "GENERAL_VALIDATION_ERROR";
    public const string GeneralNotFound = "GENERAL_NOT_FOUND";
    public const string GeneralRateLimited = "GENERAL_RATE_LIMITED";
    public const string GeneralNotConfigured = "GENERAL_NOT_CONFIGURED";
    public const string AuthAccountDisabled = "AUTH_ACCOUNT_DISABLED";

    public const string AuthInvalidToken = "AUTH_INVALID_TOKEN";
    public const string AuthInsufficientPermissions = "AUTH_INSUFFICIENT_PERMISSIONS";
}
