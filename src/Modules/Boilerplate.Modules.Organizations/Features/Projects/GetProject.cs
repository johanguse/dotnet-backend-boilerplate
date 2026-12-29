using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

public static class GetProject
{
    public static void MapGetProject(this RouteGroupBuilder projects) =>
        projects.MapGet("/{id:int}", HandleAsync).WithName("projectsGet");

    private static async Task<Ok<ProjectResponse>> HandleAsync(
        int id, OrganizationsDbContext db, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw ProjectAccess.NotFound();
        var organization = await db.Organizations.AsNoTracking().Where(o => o.Id == project.OrganizationId)
            .Select(o => new OrganizationRef(o.Id, o.Name, o.Slug)).SingleAsync(cancellationToken);
        return TypedResults.Ok(ProjectResponse.From(project, organization));
    }
}
