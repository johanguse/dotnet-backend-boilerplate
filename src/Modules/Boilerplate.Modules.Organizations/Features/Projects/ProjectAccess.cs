using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Organizations.Data;
using Boilerplate.Modules.Organizations.Domain;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

internal static class ProjectAccess
{
    public static async Task<Project> FindForWriteAsync(
        OrganizationsDbContext db, int id, AccountContext account, CancellationToken cancellationToken)
    {
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == id, cancellationToken) ?? throw NotFound();
        await db.RequireAsync(project.OrganizationId, account, OrgRole.Member, cancellationToken);
        return project;
    }

    public static ApiException NotFound() => ApiException.NotFound("PROJECT_NOT_FOUND", "Project not found");
}
