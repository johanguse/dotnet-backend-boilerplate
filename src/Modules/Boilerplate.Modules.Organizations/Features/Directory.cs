using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Organizations.Data;
using Boilerplate.Modules.Organizations.Domain;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

/// <summary>What other modules may ask. Runs without a member in webhooks, hence IgnoreQueryFilters.</summary>
internal sealed class OrganizationDirectory(OrganizationsDbContext db) : IOrganizationDirectory
{
    public Task<OrgRole?> GetRoleAsync(int organizationId, int userId, CancellationToken cancellationToken) =>
        db.Members.AsNoTracking()
            .Where(m => m.OrganizationId == organizationId && m.UserId == userId)
            .Select(m => (OrgRole?)m.Role)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<OrganizationBilling?> GetAsync(int organizationId, CancellationToken cancellationToken) =>
        db.Organizations.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.Id == organizationId)
            .Select(o => new OrganizationBilling(
                o.Id, o.Name, o.StripeCustomerId, o.ActiveProjects,
                db.Members.Count(m => m.OrganizationId == o.Id)))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<int>> GetOwnedIdsAsync(int userId, CancellationToken cancellationToken) =>
        await db.Members.AsNoTracking()
            .Where(m => m.UserId == userId && m.Role == OrgRole.Owner)
            .Select(m => m.OrganizationId)
            .ToListAsync(cancellationToken);

    public async Task ApplyPlanAsync(int organizationId, PlanState state, CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(o => o.Id == organizationId, cancellationToken);
        if (organization is null)
        {
            return;
        }

        organization.PlanName = state.PlanName ?? organization.PlanName;
        organization.SubscriptionStatus = state.Status ?? organization.SubscriptionStatus;
        organization.StripeCustomerId = state.StripeCustomerId ?? organization.StripeCustomerId;
        organization.StripeSubscriptionId = state.StripeSubscriptionId ?? organization.StripeSubscriptionId;
        organization.MaxProjects = state.MaxProjects ?? organization.MaxProjects;
        await db.SaveChangesAsync(cancellationToken);
    }
}
