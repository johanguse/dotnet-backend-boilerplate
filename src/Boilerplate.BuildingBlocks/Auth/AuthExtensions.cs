using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.BuildingBlocks.Web;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Boilerplate.BuildingBlocks.Auth;

public static class AuthExtensions
{
    public static IServiceCollection AddKeycloakAuth(this IServiceCollection services)
    {
        services.AddOptions<KeycloakOptions>()
            .BindConfiguration(KeycloakOptions.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserAccessor, CurrentUserAccessor>();
        services.AddSingleton<IAuthorizationHandler, RolesHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ForbiddenResultHandler>();
        services.AddAuthorization();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<KeycloakOptions>>((jwt, options) =>
            {
                var keycloak = options.Value;
                jwt.MapInboundClaims = false;
                jwt.MetadataAddress = keycloak.DiscoveryUrl;
                jwt.RequireHttpsMetadata = keycloak.RequireHttpsMetadata;
                jwt.TokenValidationParameters.ValidIssuer = keycloak.Authority.TrimEnd('/');
                jwt.TokenValidationParameters.ValidAudience = keycloak.ClientId;
                jwt.TokenValidationParameters.NameClaimType = "preferred_username";
                jwt.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        if (context.Principal?.FindFirst("sub") is null)
                        {
                            context.Fail("Token without sub claim.");
                        }

                        context.Principal?.AddClientRoles(keycloak.ClientId);
                        return Task.CompletedTask;
                    },
                    OnChallenge = context =>
                    {
                        context.HandleResponse();
                        context.Response.Headers.WWWAuthenticate = "Bearer";
                        return context.HttpContext.WriteErrorAsync(
                            StatusCodes.Status401Unauthorized, ErrorCodes.AuthInvalidToken);
                    },
                };
            });

        return services;
    }
}
