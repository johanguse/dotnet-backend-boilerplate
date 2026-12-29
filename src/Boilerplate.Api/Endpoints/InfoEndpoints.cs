using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Boilerplate.Api.Endpoints;

public sealed record AdminAccessResponse(string Message, string? Username);

public sealed record PongResponse(bool Pong);

public sealed record LiveResponse(bool Live);

public sealed record ReadyResponse(bool Ready);

public sealed record HealthResponse(
    string Status, DateTimeOffset Timestamp, string? Version, long UptimeSeconds,
    IReadOnlyDictionary<string, string> Dependencies) : ISnakeCase;

public static class InfoEndpoints
{
    public static void MapMeEndpoints(this IEndpointRouteBuilder routes)
    {
        var me = routes.MapGroup("/me").WithTags("me").RequireAuthorization();

        me.MapGet("/", (HttpContext context) => TypedResults.Ok(context.User.ToCurrentUser()))
            .WithName("GetMe")
            .WithSummary("The authenticated user and their client roles");

        me.MapGet("/admin", (HttpContext context) =>
                TypedResults.Ok(new AdminAccessResponse("admin access granted", context.User.Identity!.Name)))
            .RequireRoles(SystemRoles.Superuser)
            .WithName("GetAdminArea")
            .WithSummary("Requires system:admin");
    }

    public static RouteGroupBuilder MapHealthEndpoints(this RouteGroupBuilder health)
    {
        health.MapGet("/", HealthAsync);
        health.MapGet("/ping", () => TypedResults.Ok(new PongResponse(true)));
        health.MapGet("/live", () => TypedResults.Ok(new LiveResponse(true)));
        health.MapGet("/ready", async (IConfiguration configuration, CancellationToken cancellationToken) =>
        {
            var ready = await CanConnectAsync(configuration, cancellationToken);
            return TypedResults.Json(new ReadyResponse(ready), statusCode: ready ? 200 : 503);
        });
        return health;
    }

    public static async Task<JsonHttpResult<HealthResponse>> HealthAsync(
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
            new HealthResponse(
                healthy ? "healthy" : "unhealthy",
                DateTimeOffset.UtcNow,
                typeof(InfoEndpoints).Assembly.GetName().Version?.ToString(3),
                (long)(DateTime.UtcNow - System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime()).TotalSeconds,
                dependencies),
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
