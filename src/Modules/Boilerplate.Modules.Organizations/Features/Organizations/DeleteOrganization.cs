using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

public static class DeleteOrganization
{
    public static void MapDeleteOrganization(this RouteGroupBuilder organizations) =>
        organizations.MapDelete("/{id:int}", HandleAsync).WithName("organizationsDelete");

    private static async Task<Ok<SuccessResponse>> HandleAsync(
        int id, OrganizationsDbContext db, AccountContext account, IEnumerable<IOrganizationDeletionGuard> guards,
        CancellationToken cancellationToken)
    {
        await db.RequireAsync(id, account, OrgRole.Owner, cancellationToken);
        foreach (var guard in guards)
        {
            await guard.EnsureCanDeleteAsync(id, cancellationToken);
        }

        // Members, invitations and projects cascade in the database.
        db.Organizations.Remove(await db.Organizations.SingleAsync(o => o.Id == id, cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new SuccessResponse(true));
    }
}
