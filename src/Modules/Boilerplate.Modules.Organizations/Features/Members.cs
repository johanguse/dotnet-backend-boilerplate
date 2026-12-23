using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

public static class Members
{
    public static void MapMembers(this RouteGroupBuilder organizations)
    {
        organizations.MapGet("/{id:int}/members", ListAsync);
        organizations.MapDelete("/{id:int}/members/{memberId:int}", RemoveAsync);
    }

    internal static async Task<List<MemberResponse>> LoadAsync(
        OrganizationsDbContext db, IUserDirectory users, int organizationId, CancellationToken cancellationToken)
    {
        var members = await db.Members.AsNoTracking().Where(m => m.OrganizationId == organizationId)
            .OrderBy(m => m.Id).ToListAsync(cancellationToken);
        var profiles = await users.GetAsync([.. members.Select(m => m.UserId)], cancellationToken);
        return [.. members.Where(m => profiles.ContainsKey(m.UserId)).Select(m =>
        {
            var user = profiles[m.UserId];
            return new MemberResponse(
                m.Id, m.Role.Name(), new MemberUser(user.Id, user.Email, user.Name, user.AvatarUrl), m.CreatedAt);
        })];
    }

    private static async Task<Ok<MemberList>> ListAsync(
        int id, OrganizationsDbContext db, AccountContext account, IUserDirectory users,
        CancellationToken cancellationToken)
    {
        await db.RequireAsync(id, account, OrgRole.Viewer, cancellationToken);
        return TypedResults.Ok(new MemberList(await LoadAsync(db, users, id, cancellationToken)));
    }

    private static async Task<IResult> RemoveAsync(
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
        return TypedResults.Ok(new { success = true });
    }
}
