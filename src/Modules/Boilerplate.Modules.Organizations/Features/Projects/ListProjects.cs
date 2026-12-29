using Boilerplate.BuildingBlocks.Api;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

public static class ListProjects
{
    public static void MapListProjects(this RouteGroupBuilder projects) =>
        projects.MapGet("/", HandleAsync).WithName("projectsList");

    private static async Task<Ok<Page<ProjectResponse>>> HandleAsync(
        OrganizationsDbContext db, CancellationToken cancellationToken,
        int? page = null, int? size = null, int? organizationId = null)
    {
        var (number, take) = Paging.Normalize(page, size);
        // The tenant query filter limits this to the caller's organizations.
        var query = db.Projects.AsNoTracking();
        if (organizationId is not null)
        {
            query = query.Where(p => p.OrganizationId == organizationId);
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            .Skip((number - 1) * take).Take(take)
            .Join(db.Organizations, p => p.OrganizationId, o => o.Id,
                (p, o) => new { Project = p, Organization = new OrganizationRef(o.Id, o.Name, o.Slug) })
            .ToListAsync(cancellationToken);
        var items = rows.OrderByDescending(r => r.Project.CreatedAt).ThenByDescending(r => r.Project.Id)
            .Select(r => ProjectResponse.From(r.Project, r.Organization)).ToList();
        return TypedResults.Ok(Paging.Of(items, total, number, take));
    }
}
