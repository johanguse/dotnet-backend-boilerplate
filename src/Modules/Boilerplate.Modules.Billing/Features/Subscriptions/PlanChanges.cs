using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Billing.Data;
using Boilerplate.Modules.Billing.Domain;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Billing.Features;

public sealed record PlanChangeRequest
{
    [Required, MaxLength(50)] public required string Plan { get; init; }
    [AllowedValues("monthly", "yearly")] public string Cycle { get; init; } = "monthly";
}

internal closed record PlanChange(Subscription Row, string Kind, long ChargeToday, DateTimeOffset EffectiveAt);

internal sealed record SamePlan(Subscription Row, DateTimeOffset At) : PlanChange(Row, "same", 0, At);

internal sealed record Downgrade(Subscription Row, string PriceId, DateTimeOffset At)
    : PlanChange(Row, "downgrade", 0, At);

internal sealed record Upgrade(
    Subscription Row, string Kind, string PriceId, string ItemId, long ChargeToday, DateTimeOffset At)
    : PlanChange(Row, Kind, ChargeToday, At);

internal static class PlanChanges
{
    public static async Task<PlanChange> ComputeAsync(
        int organizationId, PlanChangeRequest request, BillingDbContext db, BillingAccess access,
        IStripeGateway stripe, TimeProvider clock, CancellationToken ct)
    {
        await access.RequireAsync(organizationId, OrgRole.Admin, ct);
        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.OrganizationId == organizationId, ct);
        if (row is not { StripeSubscriptionId: not null, StripeCustomerId: not null, IsLive: true })
        {
            throw ApiException.Conflict("SUBSCRIPTION_NOT_ACTIVE", "No active Stripe subscription found to change");
        }

        var target = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.IsActive && p.Name == request.Plan, ct);
        var yearly = request.Cycle == "yearly";
        var priceId = (yearly ? target?.StripePriceIdYearly : target?.StripePriceIdMonthly)
            ?? throw ApiException.Unavailable("Target plan price is not configured");

        var remote = await stripe.GetSubscriptionAsync(row.StripeSubscriptionId, ct);
        var item = remote.Items.Data.FirstOrDefault()
            ?? throw ApiException.Conflict("SUBSCRIPTION_HAS_NO_ITEMS", "Subscription has no billable items");
        var now = clock.GetUtcNow();
        if (item.Price.Id == priceId)
        {
            return new SamePlan(row, now);
        }

        var currentAmount = item.Price.UnitAmount ?? 0;
        long targetAmount = yearly ? target!.PriceYearlyUsd : target!.PriceMonthlyUsd;
        var intervalUp = yearly && item.Price.Recurring?.Interval == "month" && row.PlanId == target.Id;
        if (targetAmount <= currentAmount && !intervalUp)
        {
            return new Downgrade(row, priceId,
                SubscriptionSync.Utc(item.CurrentPeriodEnd) ?? row.CurrentPeriodEnd ?? now);
        }

        var preview = await stripe.PreviewChangeAsync(
            row.StripeCustomerId, row.StripeSubscriptionId, item.Id, priceId, ct);
        return new Upgrade(row, intervalUp ? "interval_up" : "upgrade", priceId, item.Id,
            preview ?? Math.Max(0, targetAmount - currentAmount), now);
    }
}
