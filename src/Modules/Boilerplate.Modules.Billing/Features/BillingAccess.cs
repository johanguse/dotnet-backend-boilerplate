using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;

namespace Boilerplate.Modules.Billing.Features;

public sealed class BillingAccess(IOrganizationDirectory organizations, AccountContext account)
{
    public Account User => account.Require();

    public async Task RequireAsync(int organizationId, OrgRole minimum, CancellationToken ct)
    {
        var role = await organizations.GetRoleAsync(organizationId, User.Id, ct)
            ?? throw ApiException.NotFound("ORGANIZATION_NOT_FOUND", "Organization not found");
        if (role < minimum)
        {
            throw ApiException.Forbidden("Only organization admins can manage billing");
        }
    }
}
