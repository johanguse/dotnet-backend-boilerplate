using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

public static class RemoveMember
{
    public static void MapRemoveMember(this RouteGroupBuilder organizations) =>
        organizations.MapDelete("/{id:int}/members/{memberId:int}", HandleAsync);

    private static async Task<Ok<SuccessResponse>> HandleAsync(
        int id, int memberId, OrganizationsDbContext db, AccountContext account,
        CancellationToken cancellationToken)
    {
        await db.RequireAsync(id, account, OrgRole.Admin, cancellationToken);
        var member = await db.Members
            .FirstOrDefaultAsync(m => m.Id == memberId && m.OrganizationId == id, cancellationToken)
            ?? throw ApiException.NotFound("MEMBER_NOT_FOUND", "Member not found");
        if (member.Role == OrgRole.Owner)
        {
            throw ApiException.BadRequest("MEMBER_IS_OWNER", "Cannot remove owner");
        }

        if (member.UserId == account.Require().Id)
        {
            throw ApiException.BadRequest("MEMBER_IS_SELF", "Cannot remove yourself");
        }

        db.Members.Remove(member);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new SuccessResponse(true));
    }
}
