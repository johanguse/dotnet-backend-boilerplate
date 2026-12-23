using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
namespace Boilerplate.BuildingBlocks.Auth;

public sealed record CurrentUser(
    string Sub,
    string? Username,
    string? Email,
    bool? EmailVerified,
    IReadOnlyList<string> Scopes,
    IReadOnlyList<string> Roles)
{
    public bool HasRole(string role) =>
        Roles.Contains(role) || Roles.Contains(SystemRoles.Superuser);
}

public static class SystemRoles
{
    /// <summary>Bypasses every role requirement. Each bypass is logged.</summary>
    public const string Superuser = "system:admin";
}

public interface ICurrentUserAccessor
{
    /// <summary>Null outside an authenticated request.</summary>
    CurrentUser? User { get; }
}
