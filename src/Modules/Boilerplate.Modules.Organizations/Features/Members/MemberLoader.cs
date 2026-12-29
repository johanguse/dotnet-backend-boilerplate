using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

internal static class MemberLoader
{
    public static async Task<List<MemberResponse>> LoadAsync(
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
}
