using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks;
using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Billing.Data;
using Boilerplate.Modules.Billing.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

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

public sealed record PlanChangeRequest
{
    [Required, MaxLength(50)] public required string Plan { get; init; }
    [AllowedValues("monthly", "yearly")] public string Cycle { get; init; } = "monthly";
}

public static class Subscriptions
{
    public static void MapPlans(this RouteGroupBuilder subscriptions) =>
        subscriptions.MapGet("/plans", async (BillingDbContext db, CancellationToken ct) =>
        {
            var plans = await db.Plans.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.SortOrder)
                .ToListAsync(ct);
            return TypedResults.Ok(plans.Select(PlanResponse.From).ToList());
        }).AllowAnonymous();

    /// <summary>Routes shared by the canonical paths and the older aliases.</summary>
    public static void MapOrganizationBilling(this RouteGroupBuilder organization)
    {
        organization.MapGet("/usage", UsageAsync);
        organization.MapPost("/portal", PortalAsync);
        organization.MapPost("/cancel", CancelAsync);
        organization.MapGet("/billing-history", HistoryAsync);
    }

    public static void MapPlanChanges(this RouteGroupBuilder organization)
    {
        organization.MapPost("/change-plan/preview", PreviewAsync);
        organization.MapPost("/change-plan", ChangeAsync);
    }

    internal static async Task<Ok<SubscriptionResponse>> GetAsync(
        int organizationId, BillingDbContext db, BillingAccess access, IOrganizationDirectory organizations,
        CancellationToken ct)
    {
        await access.RequireAsync(organizationId, OrgRole.Viewer, ct);
        var s = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.OrganizationId == organizationId, ct)
            ?? throw NotFound();
        var plan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == s.PlanId, ct);
        var organization = (await organizations.GetAsync(organizationId, ct))!;
        return TypedResults.Ok(new SubscriptionResponse(
            s.Id, s.OrganizationId, s.PlanId, s.StripeCustomerId, s.StripeSubscriptionId,
            s is { StripeCustomerId: not null, StripeSubscriptionId: not null }, s.Status, s.CurrentPeriodStart,
            s.CurrentPeriodEnd, s.CancelAtPeriodEnd, s.CanceledAt, s.TrialStart, s.TrialEnd, s.ScheduledPlanName,
            s.ScheduledBillingCycle, s.ScheduledChangeAt, organization.MemberCount, organization.ProjectCount, 0,
            s.CreatedAt, s.UpdatedAt, plan is null ? null : PlanResponse.From(plan)));
    }

    private static async Task<Ok<UsageResponse>> UsageAsync(
        int organizationId, BillingDbContext db, BillingAccess access, IOrganizationDirectory organizations,
        CancellationToken ct)
    {
        await access.RequireAsync(organizationId, OrgRole.Viewer, ct);
        var s = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(x => x.OrganizationId == organizationId, ct);
        var plan = s is null ? null : await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == s.PlanId, ct);
        if (s is null || plan is null)
        {
            throw NotFound();
        }

        var organization = (await organizations.GetAsync(organizationId, ct))!;
        static double Percent(int used, int max) => max > 0 ? used * 100d / max : 0;
        return TypedResults.Ok(new UsageResponse(
            organizationId, plan.Name, plan.DisplayName, s.Status, s.TrialStart, s.TrialEnd, plan.MaxProjects,
            plan.MaxUsers, plan.MaxStorageGb, organization.ProjectCount, organization.MemberCount, 0,
            Percent(organization.ProjectCount, plan.MaxProjects), Percent(organization.MemberCount, plan.MaxUsers), 0));
    }

    private static async Task<Ok<PortalResponse>> PortalAsync(
        int organizationId, BillingDbContext db, BillingAccess access, IStripeGateway stripe,
        IOptions<FrontendOptions> frontend, CancellationToken ct,
        [Microsoft.AspNetCore.Mvc.FromQuery(Name = "return_url")] string? returnUrl = null)
    {
        await access.RequireAsync(organizationId, OrgRole.Admin, ct);
        var customer = await db.Subscriptions.AsNoTracking().Where(s => s.OrganizationId == organizationId)
            .Select(s => s.StripeCustomerId).FirstOrDefaultAsync(ct)
            ?? throw NotFound();
        var target = returnUrl is not null && frontend.Value.Owns(returnUrl)
            ? returnUrl
            : frontend.Value.Link("/settings/billing");
        return TypedResults.Ok(new PortalResponse(await stripe.CreatePortalAsync(customer, target, ct)));
    }

    private static async Task<IResult> CancelAsync(
        int organizationId, BillingDbContext db, BillingAccess access, IStripeGateway stripe, TimeProvider clock,
        CancellationToken ct)
    {
        await access.RequireAsync(organizationId, OrgRole.Admin, ct);
        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.OrganizationId == organizationId, ct);
        if (row?.StripeSubscriptionId is null || !row.IsLive)
        {
            throw NotFound();
        }

        // A schedule would override the cancellation, so it goes first.
        await stripe.ReleaseScheduleAsync(row.StripeSubscriptionId, ct);
        await stripe.SetCancelAtPeriodEndAsync(row.StripeSubscriptionId, true, ct);
        row.CancelAtPeriodEnd = true;
        row.CanceledAt = clock.GetUtcNow();
        SubscriptionSync.ClearSchedule(row);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new { success = true });
    }

    private static async Task<Ok<Page<BillingRecordResponse>>> HistoryAsync(
        int organizationId, BillingDbContext db, BillingAccess access, CancellationToken ct,
        int? page = null, int? size = null)
    {
        await access.RequireAsync(organizationId, OrgRole.Admin, ct);
        var (number, take) = Paging.Normalize(page, size);
        var query = db.History.AsNoTracking().Where(h => db.Subscriptions.Any(
            s => s.Id == h.SubscriptionId && s.OrganizationId == organizationId));
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(h => h.InvoiceDate).ThenByDescending(h => h.Id)
            .Skip((number - 1) * take).Take(take)
            .Select(h => new BillingRecordResponse(h.Id, h.SubscriptionId, h.StripeInvoiceId, h.Amount, h.Currency,
                h.Status, h.InvoiceDate, h.PaidAt, h.InvoiceUrl, h.InvoicePdf, h.Description))
            .ToListAsync(ct);
        return TypedResults.Ok(Paging.Of(items, total, number, take));
    }

    private closed record Change(Subscription Row, string Kind, long ChargeToday, DateTimeOffset EffectiveAt);

    private sealed record SamePlan(Subscription Row, DateTimeOffset At) : Change(Row, "same", 0, At);

    private sealed record Downgrade(Subscription Row, string PriceId, DateTimeOffset At)
        : Change(Row, "downgrade", 0, At);

    private sealed record Upgrade(
        Subscription Row, string Kind, string PriceId, string ItemId, long ChargeToday, DateTimeOffset At)
        : Change(Row, Kind, ChargeToday, At);

    private static async Task<Change> ComputeAsync(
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

    private static async Task<Ok<PreviewResponse>> PreviewAsync(
        int organizationId, PlanChangeRequest request, BillingDbContext db, BillingAccess access,
        IStripeGateway stripe, TimeProvider clock, CancellationToken ct)
    {
        var change = await ComputeAsync(organizationId, request, db, access, stripe, clock, ct);
        return TypedResults.Ok(new PreviewResponse(change.Kind, change.ChargeToday, change.EffectiveAt));
    }

    private static async Task<Ok<PlanChangeResponse>> ChangeAsync(
        int organizationId, PlanChangeRequest request, BillingDbContext db, BillingAccess access,
        IStripeGateway stripe, IServiceProvider services, TimeProvider clock, CancellationToken ct)
    {
        var change = await ComputeAsync(organizationId, request, db, access, stripe, clock, ct);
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

    private static ApiException NotFound() =>
        ApiException.NotFound("SUBSCRIPTION_NOT_FOUND", "No subscription found");
}
