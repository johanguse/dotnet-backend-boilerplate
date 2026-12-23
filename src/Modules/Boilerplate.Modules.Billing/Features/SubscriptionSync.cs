using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Billing.Data;
using Boilerplate.Modules.Billing.Domain;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Billing.Features;

/// <summary>Copies what Stripe says into the subscription row and the organization's limits.</summary>
internal sealed class SubscriptionSync(BillingDbContext db, IOrganizationDirectory organizations)
{
    public const int FreeProjectLimit = 3;

    public async Task<string?> ApplyAsync(
        Subscription row, Stripe.Subscription remote, CancellationToken cancellationToken)
    {
        var items = remote.Items?.Data ?? [];
        var priceId = items.FirstOrDefault()?.Price?.Id;
        var plan = priceId is null
            ? null
            : await db.Plans.FirstOrDefaultAsync(
                p => p.StripePriceIdMonthly == priceId || p.StripePriceIdYearly == priceId, cancellationToken);

        row.StripeSubscriptionId = remote.Id;
        row.StripeCustomerId = remote.CustomerId ?? row.StripeCustomerId;
        row.PlanId = plan?.Id ?? row.PlanId;
        row.Status = remote.Status;
        if (items.Count > 0)
        {
            row.CurrentPeriodStart = Utc(items.Min(i => i.CurrentPeriodStart));
            row.CurrentPeriodEnd = Utc(items.Max(i => i.CurrentPeriodEnd));
        }

        row.CancelAtPeriodEnd = remote.CancelAtPeriodEnd;
        row.CanceledAt = Utc(remote.CanceledAt);
        row.TrialStart = Utc(remote.TrialStart);
        row.TrialEnd = Utc(remote.TrialEnd);
        if (plan is not null && plan.Name == row.ScheduledPlanName
            && priceId == (row.ScheduledBillingCycle == "yearly" ? plan.StripePriceIdYearly : plan.StripePriceIdMonthly))
        {
            ClearSchedule(row);
        }

        await db.SaveChangesAsync(cancellationToken);
        await ApplyToOrganizationAsync(row, cancellationToken);
        return plan?.Name;
    }

    public async Task ApplyToOrganizationAsync(Subscription row, CancellationToken cancellationToken)
    {
        var plan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == row.PlanId, cancellationToken);
        // Paid limits apply while entitled, survive a late payment, and drop once the subscription ends.
        var (name, limit) = row.Status switch
        {
            "active" or "trialing" => (plan?.Name, plan?.MaxProjects),
            "canceled" or "unpaid" or "incomplete_expired" => ("free", (int?)FreeProjectLimit),
            _ => (null, null),
        };
        await organizations.ApplyPlanAsync(
            row.OrganizationId,
            new PlanState(name, row.Status, row.StripeCustomerId, row.StripeSubscriptionId, limit),
            cancellationToken);
    }

    public static void ClearSchedule(Subscription row)
    {
        row.ScheduledPlanName = null;
        row.ScheduledBillingCycle = null;
        row.ScheduledChangeAt = null;
    }

    public static DateTimeOffset? Utc(DateTime? value) =>
        value is { } time && time > DateTime.UnixEpoch
            ? new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc))
            : null;
}
