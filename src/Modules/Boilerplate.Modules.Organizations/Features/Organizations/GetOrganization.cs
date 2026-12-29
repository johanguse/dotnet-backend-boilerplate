using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

public static class GetOrganization
{
    public static void MapGetOrganization(this RouteGroupBuilder organizations) =>
        organizations.MapGet("/{id:int}", HandleAsync).WithName("organizationsGet");

    private static async Task<Ok<OrganizationResponse>> HandleAsync(
        int id, OrganizationsDbContext db, AccountContext account, IUserDirectory users,
        CancellationToken cancellationToken)
    {
        var role = await db.RequireAsync(id, account, OrgRole.Viewer, cancellationToken);
        var organization = await db.Organizations.AsNoTracking().SingleAsync(o => o.Id == id, cancellationToken);
        var members = await MemberLoader.LoadAsync(db, users, id, cancellationToken);
        return TypedResults.Ok(OrganizationResponse.From(organization, role, members));
    }
}
