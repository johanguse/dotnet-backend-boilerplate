using Boilerplate.BuildingBlocks.Auth;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Boilerplate.Api.Endpoints;

public static class InfoEndpoints
{
    public static void MapMeEndpoints(this IEndpointRouteBuilder routes)
    {
        var me = routes.MapGroup("/me").WithTags("me").RequireAuthorization();

        me.MapGet("/", (HttpContext context) => TypedResults.Ok(context.User.ToCurrentUser()))
            .WithName("GetMe")
            .WithSummary("The authenticated user and their client roles");

        me.MapGet("/admin", (HttpContext context) =>
                TypedResults.Ok(new { message = "admin access granted", username = context.User.Identity!.Name }))
            .RequireRoles(SystemRoles.Superuser)
            .WithName("GetAdminArea")
            .WithSummary("Requires system:admin");
    }

    public static RouteGroupBuilder MapHealthEndpoints(this RouteGroupBuilder health)
    {
        health.MapGet("/", HealthAsync);
        health.MapGet("/ping", () => TypedResults.Ok(new { pong = true }));
        health.MapGet("/live", () => TypedResults.Ok(new { live = true }));
        health.MapGet("/ready", async (IConfiguration configuration, CancellationToken cancellationToken) =>
        {
            var ready = await CanConnectAsync(configuration, cancellationToken);
            return TypedResults.Json(new { ready }, statusCode: ready ? 200 : 503);
        });
        return health;
    }

    public static async Task<IResult> HealthAsync(
        IConfiguration configuration,
        IHttpClientFactory clients,
        IOptions<KeycloakOptions> keycloak,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        var logger = loggers.CreateLogger("Health");
        var dependencies = new Dictionary<string, string>
        {
            ["database"] = await CanConnectAsync(configuration, cancellationToken) ? "healthy" : "unhealthy",
        };

        try
        {
            using var client = clients.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(5);
            using var response = await client.GetAsync(keycloak.Value.DiscoveryUrl, cancellationToken);
            response.EnsureSuccessStatusCode();
            dependencies["keycloak"] = "healthy";
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(exception, "Health check failed for Keycloak");
            dependencies["keycloak"] = "unhealthy";
        }

        var healthy = dependencies.Values.All(v => v == "healthy");
        return TypedResults.Json(
            new
            {
                status = healthy ? "healthy" : "unhealthy",
                timestamp = DateTimeOffset.UtcNow,
                version = typeof(InfoEndpoints).Assembly.GetName().Version?.ToString(3),
                uptime_seconds = (long)(DateTime.UtcNow - System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime()).TotalSeconds,
                dependencies,
            },
            statusCode: healthy ? 200 : 503);
    }

    private static async Task<bool> CanConnectAsync(IConfiguration configuration, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = new NpgsqlConnection(configuration.GetConnectionString("Database"));
            await connection.OpenAsync(cancellationToken);
            return true;
        }
        catch (NpgsqlException)
        {
            return false;
        }
    }
}
