using Boilerplate.BuildingBlocks.Auth;
using Boilerplate.BuildingBlocks.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Boilerplate.BuildingBlocks.Contracts;

/// <summary>The local profile behind a Keycloak user.</summary>
public sealed record Account(int Id, string Sub, string Email, bool EmailVerified, string? Name, bool IsSuperuser)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Email : Name;
}

/// <summary>Scoped. Filled once per authenticated request; also drives the tenant query filters.</summary>
public sealed class AccountContext
{
    public Account? Current { get; set; }

    public Account Require() =>
        Current ?? throw new ApiException(ErrorCodes.AuthInvalidToken, 401, "Authentication required");
}

public interface IAccountResolver
{
    /// <summary>Returns the profile, creating it on first sight. Throws when the account is disabled.</summary>
    Task<Account> ResolveAsync(CurrentUser user, CancellationToken cancellationToken);
}

public static class AccountMiddleware
{
    /// <summary>Run after authentication and before authorization.</summary>
    public static IApplicationBuilder UseAccounts(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var resolver = context.RequestServices.GetRequiredService<IAccountResolver>();
            context.RequestServices.GetRequiredService<AccountContext>().Current =
                await resolver.ResolveAsync(context.User.ToCurrentUser(), context.RequestAborted);
        }

        await next(context);
    });
}
