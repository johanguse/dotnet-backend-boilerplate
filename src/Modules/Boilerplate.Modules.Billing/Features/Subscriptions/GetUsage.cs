using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Billing.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Billing.Features;

public static class GetUsage
{
    public static void MapGetUsage(this RouteGroupBuilder organization) =>
        organization.MapGet("/usage", HandleAsync);

    private static async Task<Ok<UsageResponse>> HandleAsync(
        int organizationId, BillingDbContext db, BillingAccess access, IOrganizationDirectory organizations,
        CancellationToken ct)
    {
        await access.RequireAsync(organizationId, OrgRole.Viewer, ct);
        var s = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.OrganizationId == organizationId, ct);
        var plan = s is null ? null : await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == s.PlanId, ct);
        if (s is null || plan is null)
        {
            throw SubscriptionErrors.NotFound();
        }

        var organization = (await organizations.GetAsync(organizationId, ct))!;
        static double Percent(int used, int max) => max > 0 ? used * 100d / max : 0;
        return TypedResults.Ok(new UsageResponse(
            organizationId, plan.Name, plan.DisplayName, s.Status, s.TrialStart, s.TrialEnd, plan.MaxProjects,
            plan.MaxUsers, plan.MaxStorageGb, organization.ProjectCount, organization.MemberCount, 0,
            Percent(organization.ProjectCount, plan.MaxProjects), Percent(organization.MemberCount, plan.MaxUsers), 0));
    }
}
