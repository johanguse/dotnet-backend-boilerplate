using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Modules;
using Boilerplate.BuildingBlocks.Persistence;
using Boilerplate.Modules.Organizations.Data;
using Boilerplate.Modules.Organizations.Domain;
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
        organizations.MapCreateOrganization();
        organizations.MapListOrganizations();
        organizations.MapGetOrganization();
        organizations.MapUpdateOrganization();
        organizations.MapDeleteOrganization();
        organizations.MapUploadOrganizationLogo();
        organizations.MapDeleteOrganizationLogo();
        organizations.MapListMembers();
        organizations.MapRemoveMember();
        organizations.MapInviteMember();

        routes.MapGroup("/invitations").WithTags("organizations").RequireAuthorization().MapAcceptInvitation();

        var projects = routes.MapGroup("/projects").WithTags("projects").RequireAuthorization();
        projects.MapCreateProject();
        projects.MapListProjects();
        projects.MapGetProject();
        projects.MapUpdateProject();
        projects.MapDeleteProject();
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OrganizationsDbContext>().Database
            .MigrateAsync(cancellationToken);
    }

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserDirectory>();
        var alice = await users.FindByEmailAsync("alice@example.com", cancellationToken);
        if (alice is null)
        {
            return;
        }

        var db = scope.ServiceProvider.GetRequiredService<OrganizationsDbContext>();
        var organization = await db.Organizations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(o => o.Slug == "demo-workspace", cancellationToken);
        if (organization is null)
        {
            organization = new Organization
            {
                Name = "Demo Workspace",
                Slug = "demo-workspace",
                Description = "Sample workspace seeded for local development and staging",
                PlanName = "free",
                SubscriptionStatus = "active",
            };
            db.Organizations.Add(organization);
            await db.SaveChangesAsync(cancellationToken);
        }

        var manager = await users.FindByEmailAsync("manager@example.com", cancellationToken);
        var bob = await users.FindByEmailAsync("bob@example.com", cancellationToken);
        (int UserId, OrgRole Role)[] memberships =
        [
            (alice.Id, OrgRole.Owner),
            ..(manager is null ? Array.Empty<(int, OrgRole)>() : [(manager.Id, OrgRole.Admin)]),
            ..(bob is null ? Array.Empty<(int, OrgRole)>() : [(bob.Id, OrgRole.Member)]),
        ];

        foreach (var (userId, role) in memberships)
        {
            var exists = await db.Members.AnyAsync(
                m => m.OrganizationId == organization.Id && m.UserId == userId, cancellationToken);
            if (!exists)
            {
                db.Members.Add(new Member { OrganizationId = organization.Id, UserId = userId, Role = role });
            }
        }

        (string Name, string Description)[] sampleProjects =
        [
            ("Core API", "Primary backend service and integrations"),
            ("Customer Portal", "Tenant-facing web application"),
        ];

        foreach (var (name, description) in sampleProjects)
        {
            var exists = await db.Projects.IgnoreQueryFilters().AnyAsync(
                p => p.OrganizationId == organization.Id && p.Name == name, cancellationToken);
            if (!exists)
            {
                db.Projects.Add(new Project
                {
                    OrganizationId = organization.Id,
                    Name = name,
                    Description = description,
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        organization.ActiveProjects = await db.Projects.IgnoreQueryFilters()
            .CountAsync(p => p.OrganizationId == organization.Id, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}
