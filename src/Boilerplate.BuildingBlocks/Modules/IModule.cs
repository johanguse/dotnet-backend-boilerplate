using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Boilerplate.BuildingBlocks.Modules;

/// <summary>A self-contained feature area. Modules never reference each other.</summary>
public interface IModule
{
    void AddServices(IServiceCollection services, IConfiguration configuration);

    void MapEndpoints(IEndpointRouteBuilder routes);

    Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken);

    /// <summary>Idempotent sample data for Development and Staging. Never called in Production.</summary>
    Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken) => Task.CompletedTask;
}

public static class SeedGuard
{
    public static bool CanSeed(IHostEnvironment environment) =>
        environment.IsDevelopment() || environment.IsStaging();
}
