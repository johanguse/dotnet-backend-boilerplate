using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.BuildingBlocks.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Boilerplate.BuildingBlocks.Auth;

public sealed record RolesRequirement(string[] Roles) : IAuthorizationRequirement;

public sealed class RolesHandler(ILogger<RolesHandler> logger) : AuthorizationHandler<RolesRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, RolesRequirement requirement)
    {
        var missing = requirement.Roles
            .Where(role => !context.User.HasClaim(ClaimsPrincipalExtensions.RoleClaim, role))
            .ToArray();

        if (missing.Length == 0)
        {
            context.Succeed(requirement);
        }
        else if (context.User.HasClaim(ClaimsPrincipalExtensions.RoleClaim, SystemRoles.Superuser))
        {
            logger.LogWarning("Superuser {User} bypassed the required roles: {Roles}",
                context.User.FindFirst("preferred_username")?.Value, string.Join(", ", missing));
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Makes 403 responses follow the ProblemDetails contract.</summary>
public sealed class ForbiddenResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (!authorizeResult.Forbidden)
        {
            return _default.HandleAsync(next, context, policy, authorizeResult);
        }

        var required = policy.Requirements.OfType<RolesRequirement>().SelectMany(r => r.Roles).ToArray();
        return context.WriteErrorAsync(
            StatusCodes.Status403Forbidden,
            ErrorCodes.AuthInsufficientPermissions,
            new Dictionary<string, object?> { ["required_permissions"] = required });
    }
}

public static class RoleAuthorizationExtensions
{
    public static TBuilder RequireRoles<TBuilder>(this TBuilder builder, params string[] roles)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy => policy
            .RequireAuthenticatedUser()
            .AddRequirements(new RolesRequirement(roles)));
}
