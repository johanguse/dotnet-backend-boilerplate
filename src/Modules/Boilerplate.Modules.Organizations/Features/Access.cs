using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

internal static class Access
{
    public static ApiException OrganizationNotFound() =>
        ApiException.NotFound("ORGANIZATION_NOT_FOUND", "Organization not found");

    /// <summary>Non-members get 404 so ids cannot be probed; members below the role get 403.</summary>
    public static async Task<OrgRole> RequireAsync(
        this OrganizationsDbContext db, int organizationId, AccountContext account, OrgRole minimum,
        CancellationToken cancellationToken)
    {
        var userId = account.Require().Id;
        var role = await db.Members.AsNoTracking()
            .Where(m => m.OrganizationId == organizationId && m.UserId == userId)
            .Select(m => (OrgRole?)m.Role)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw OrganizationNotFound();

        return role >= minimum
            ? role
            : throw ApiException.Forbidden($"This action requires the {minimum.ToString().ToLowerInvariant()} role");
    }

    public static string Name(this OrgRole role) => role.ToString().ToLowerInvariant();
}
