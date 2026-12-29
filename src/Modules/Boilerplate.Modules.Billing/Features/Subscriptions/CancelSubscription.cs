using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Billing.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Billing.Features;

public static class CancelSubscription
{
    public static void MapCancelSubscription(this RouteGroupBuilder organization) =>
        organization.MapPost("/cancel", HandleAsync);

    private static async Task<Ok<SuccessResponse>> HandleAsync(
        int organizationId, BillingDbContext db, BillingAccess access, IStripeGateway stripe, TimeProvider clock,
        CancellationToken ct)
    {
        await access.RequireAsync(organizationId, OrgRole.Admin, ct);
        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.OrganizationId == organizationId, ct);
        if (row?.StripeSubscriptionId is null || !row.IsLive)
        {
            throw SubscriptionErrors.NotFound();
        }

        // A schedule would override the cancellation, so it goes first.
        await stripe.ReleaseScheduleAsync(row.StripeSubscriptionId, ct);
        await stripe.SetCancelAtPeriodEndAsync(row.StripeSubscriptionId, true, ct);
        row.CancelAtPeriodEnd = true;
        row.CanceledAt = clock.GetUtcNow();
        SubscriptionSync.ClearSchedule(row);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new SuccessResponse(true));
    }
}
