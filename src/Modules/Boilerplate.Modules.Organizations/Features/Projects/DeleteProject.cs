using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

public static class DeleteProject
{
    public static void MapDeleteProject(this RouteGroupBuilder projects) =>
        projects.MapDelete("/{id:int}", HandleAsync).WithName("projectsDelete");

    private static async Task<Ok<SuccessResponse>> HandleAsync(
        int id, OrganizationsDbContext db, AccountContext account, CancellationToken cancellationToken)
    {
        var project = await ProjectAccess.FindForWriteAsync(db, id, account, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Projects.Remove(project);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw ProjectAccess.NotFound();
        }

        await db.Organizations.Where(o => o.Id == project.OrganizationId && o.ActiveProjects > 0)
            .ExecuteUpdateAsync(
                set => set.SetProperty(o => o.ActiveProjects, o => o.ActiveProjects - 1), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(new SuccessResponse(true));
    }
}
