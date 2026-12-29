using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Billing.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Billing.Features;

public static class GetSubscription
{
    public static void MapGetSubscription(this RouteGroupBuilder organization, string path) =>
        organization.MapGet(path, HandleAsync);

    private static async Task<Ok<SubscriptionResponse>> HandleAsync(
        int organizationId, BillingDbContext db, BillingAccess access, IOrganizationDirectory organizations,
        CancellationToken ct)
    {
        await access.RequireAsync(organizationId, OrgRole.Viewer, ct);
        var s = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.OrganizationId == organizationId, ct)
            ?? throw SubscriptionErrors.NotFound();
        var plan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == s.PlanId, ct);
        var organization = (await organizations.GetAsync(organizationId, ct))!;
        return TypedResults.Ok(new SubscriptionResponse(
            s.Id, s.OrganizationId, s.PlanId, s.StripeCustomerId, s.StripeSubscriptionId,
            s is { StripeCustomerId: not null, StripeSubscriptionId: not null }, s.Status, s.CurrentPeriodStart,
            s.CurrentPeriodEnd, s.CancelAtPeriodEnd, s.CanceledAt, s.TrialStart, s.TrialEnd, s.ScheduledPlanName,
            s.ScheduledBillingCycle, s.ScheduledChangeAt, organization.MemberCount, organization.ProjectCount, 0,
            s.CreatedAt, s.UpdatedAt, plan is null ? null : PlanResponse.From(plan)));
    }
}
