using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Boilerplate.BuildingBlocks.Modules;

/// <summary>A self-contained feature area. Modules never reference each other.</summary>
public interface IModule
{
    void AddServices(IServiceCollection services, IConfiguration configuration);

    void MapEndpoints(IEndpointRouteBuilder routes);

    Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken);
}
