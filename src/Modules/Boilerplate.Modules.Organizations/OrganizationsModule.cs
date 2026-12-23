using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Modules;
using Boilerplate.BuildingBlocks.Persistence;
using Boilerplate.Modules.Organizations.Data;
using Boilerplate.Modules.Organizations.Features;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Boilerplate.Modules.Organizations;

public sealed class OrganizationsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<OrganizationsDbContext>(configuration, OrganizationsDbContext.Schema);
        services.AddScoped<IOrganizationDirectory, OrganizationDirectory>();
        services.AddValidation();
    }

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        var organizations = routes.MapGroup("/organizations").WithTags("organizations").RequireAuthorization();
        organizations.MapOrganizations();
        organizations.MapMembers();
        organizations.MapInvite();

        routes.MapGroup("/invitations").WithTags("organizations").RequireAuthorization().MapAccept();

        var projects = routes.MapGroup("/projects").WithTags("projects").RequireAuthorization();
        projects.MapCreateProject();
        projects.MapProjects();
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OrganizationsDbContext>().Database
            .MigrateAsync(cancellationToken);
    }
}
