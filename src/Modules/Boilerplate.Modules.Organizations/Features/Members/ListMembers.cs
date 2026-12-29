using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Organizations.Features;

public static class ListMembers
{
    public static void MapListMembers(this RouteGroupBuilder organizations) =>
        organizations.MapGet("/{id:int}/members", HandleAsync);

    private static async Task<Ok<MemberList>> HandleAsync(
        int id, OrganizationsDbContext db, AccountContext account, IUserDirectory users,
        CancellationToken cancellationToken)
    {
        await db.RequireAsync(id, account, OrgRole.Viewer, cancellationToken);
        return TypedResults.Ok(new MemberList(await MemberLoader.LoadAsync(db, users, id, cancellationToken)));
    }
}
