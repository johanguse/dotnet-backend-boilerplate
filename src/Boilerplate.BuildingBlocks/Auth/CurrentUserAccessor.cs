using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Boilerplate.BuildingBlocks.Auth;

public sealed class CurrentUserAccessor(IHttpContextAccessor httpContext) : ICurrentUserAccessor
{
    public CurrentUser? User => httpContext.HttpContext?.User is { Identity.IsAuthenticated: true } principal
        ? principal.ToCurrentUser()
        : null;
}

public static class ClaimsPrincipalExtensions
{
    public const string RoleClaim = "client_role";

    public static CurrentUser ToCurrentUser(this ClaimsPrincipal principal) => new(
        principal.FindFirstValue("sub") ?? throw new InvalidOperationException("Token without sub."),
        principal.FindFirstValue("preferred_username"),
        principal.FindFirstValue("email"),
        bool.TryParse(principal.FindFirstValue("email_verified"), out var verified) ? verified : null,
        principal.FindFirstValue("scope")?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [],
        [.. principal.FindAll(RoleClaim).Select(c => c.Value)]);

    /// <summary>Reads roles from resource_access.{clientId}.roles. Realm roles are ignored.</summary>
    public static void AddClientRoles(this ClaimsPrincipal principal, string clientId)
    {
        if (principal.Identity is not ClaimsIdentity identity
            || principal.FindFirstValue("resource_access") is not { } json)
        {
            return;
        }

        using var document = JsonDocument.Parse(json);
        if (document.RootElement.TryGetProperty(clientId, out var client)
            && client.TryGetProperty("roles", out var roles))
        {
            identity.AddClaims(roles.EnumerateArray().Select(r => new Claim(RoleClaim, r.GetString()!)));
        }
    }
}
