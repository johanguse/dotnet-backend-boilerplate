using Boilerplate.Modules.Billing.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Billing.Features;

public static class ChangePlan
{
    public static void MapChangePlan(this RouteGroupBuilder organization) =>
        organization.MapPost("/change-plan", HandleAsync);

    private static async Task<Ok<PlanChangeResponse>> HandleAsync(
        int organizationId, PlanChangeRequest request, BillingDbContext db, BillingAccess access,
        IStripeGateway stripe, IServiceProvider services, TimeProvider clock, CancellationToken ct)
    {
        var change = await PlanChanges.ComputeAsync(organizationId, request, db, access, stripe, clock, ct);
        var row = change.Row;
        var subscriptionId = row.StripeSubscriptionId!;
        await stripe.ReleaseScheduleAsync(subscriptionId, ct);
        if (row.CancelAtPeriodEnd)
        {
            await stripe.SetCancelAtPeriodEndAsync(subscriptionId, false, ct);
            row.CancelAtPeriodEnd = false;
            row.CanceledAt = null;
        }

        SubscriptionSync.ClearSchedule(row);
        // Change is closed, so the compiler reports any case missing here.
        var (result, scheduledAt) = change switch
        {
            SamePlan => await KeepAsync(),
            Downgrade downgrade => await ScheduleAsync(downgrade),
            Upgrade upgrade => await UpgradeAsync(upgrade),
        };
        return TypedResults.Ok(new PlanChangeResponse(true, result, request.Plan, request.Cycle, false, scheduledAt));

        async Task<(string, DateTimeOffset?)> KeepAsync()
        {
            await db.SaveChangesAsync(ct);
            return ("same", null);
        }

        async Task<(string, DateTimeOffset?)> ScheduleAsync(Downgrade downgrade)
        {
            await stripe.SchedulePriceChangeAsync(subscriptionId, downgrade.PriceId, ct);
            row.ScheduledPlanName = request.Plan;
            row.ScheduledBillingCycle = request.Cycle;
            row.ScheduledChangeAt = downgrade.EffectiveAt;
            await db.SaveChangesAsync(ct);
            return ("scheduled", downgrade.EffectiveAt);
        }

        async Task<(string, DateTimeOffset?)> UpgradeAsync(Upgrade upgrade)
        {
            var updated = await stripe.ChangePriceAsync(subscriptionId, upgrade.ItemId, upgrade.PriceId, ct);
            var sync = (SubscriptionSync)services.GetService(typeof(SubscriptionSync))!;
            await sync.ApplyAsync(row, updated, ct);
            return ("changed", null);
        }
    }
}
