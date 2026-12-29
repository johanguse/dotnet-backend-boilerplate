using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Storage;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

public static class DeleteOrganizationLogo
{
    public static void MapDeleteOrganizationLogo(this RouteGroupBuilder organizations) =>
        organizations.MapDelete("/{id:int}/logo", HandleAsync);

    private static async Task<Ok<SuccessResponse>> HandleAsync(
        int id, OrganizationsDbContext db, AccountContext account, IFileStorage storage,
        CancellationToken cancellationToken)
    {
        await db.RequireAsync(id, account, OrgRole.Admin, cancellationToken);
        var organization = await db.Organizations.SingleAsync(o => o.Id == id, cancellationToken);
        var previous = organization.LogoUrl;
        organization.LogoUrl = null;
        await db.SaveChangesAsync(cancellationToken);
        await OrganizationLogo.RemoveAsync(storage, previous, cancellationToken);
        return TypedResults.Ok(new SuccessResponse(true));
    }
}
