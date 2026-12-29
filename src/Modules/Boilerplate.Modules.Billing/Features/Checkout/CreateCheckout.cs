using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Boilerplate.BuildingBlocks;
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

/// <summary>Accepts both spellings the existing clients send.</summary>
public sealed record CheckoutRequest
{
    public int? OrganizationId { get; init; }
    public string? PriceId { get; init; }
    [JsonPropertyName("price_id")] public string? PriceIdSnake { get; init; }
    [MaxLength(50)] public string? Plan { get; init; }
    [AllowedValues(null, "monthly", "yearly")] public string? Cycle { get; init; }
    [AllowedValues(null, "monthly", "yearly")] public string? Interval { get; init; }
    public string? ReturnTo { get; init; }
    [JsonPropertyName("return_to")] public string? ReturnToSnake { get; init; }
    [RegularExpression("^[a-zA-Z0-9_-]{2,64}$")] public string? PromotionCode { get; init; }
    [RegularExpression("^[a-zA-Z0-9_-]{2,64}$")]
    [JsonPropertyName("promotion_code")] public string? PromotionCodeSnake { get; init; }
    [JsonPropertyName("success_url")] public string? SuccessUrl { get; init; }
    [JsonPropertyName("cancel_url")] public string? CancelUrl { get; init; }
}

public static class CreateCheckout
{
    public static void MapCreateCheckout(this RouteGroupBuilder organization) =>
        organization.MapPost("/checkout", (int organizationId, CheckoutRequest request, CheckoutHandler handler,
            CancellationToken ct) => handler.CreateAsync(organizationId, request, ct));

    public static void MapLegacyCreateCheckout(this RouteGroupBuilder subscriptions) =>
        subscriptions.MapPost("/checkout", (CheckoutRequest request, CheckoutHandler handler, CancellationToken ct) =>
            request.OrganizationId is { } id
                ? handler.CreateAsync(id, request, ct)
                : throw ApiException.BadRequest("ORGANIZATION_ID_REQUIRED", "organizationId is required"));
}

public sealed class CheckoutHandler(
    BillingDbContext db,
    BillingAccess access,
    IStripeGateway stripe,
    IOrganizationDirectory organizations,
    IOptions<FrontendOptions> frontend)
{
    internal async Task<Ok<CheckoutResponse>> CreateAsync(int organizationId, CheckoutRequest request, CancellationToken ct)
    {
        await access.RequireAsync(organizationId, OrgRole.Admin, ct);
        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.OrganizationId == organizationId, ct);
        if (row is { IsLive: true })
        {
            throw ApiException.Conflict("SUBSCRIPTION_ACTIVE",
                "This organization already has an active subscription. Use the plan change action to change plans.");
        }

        var cycle = request.Cycle ?? request.Interval ?? "monthly";
        var requested = request.PriceIdSnake ?? request.PriceId;
        if (requested is null && request.Plan is null)
        {
            throw ApiException.BadRequest("PLAN_REQUIRED", "Either price_id or plan is required");
        }

        // Only prices of an active plan can be bought, whatever the client sends.
        var plan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.IsActive && (request.Plan != null
            ? p.Name == request.Plan
            : p.StripePriceIdMonthly == requested || p.StripePriceIdYearly == requested), ct);
        var priceId = request.Plan is null && plan is not null
            ? requested
            : cycle == "yearly" ? plan?.StripePriceIdYearly : plan?.StripePriceIdMonthly;
        if (plan is null || priceId is null)
        {
            throw ApiException.Unavailable("Subscription price is not configured");
        }

        var user = access.User;
        var organization = (await organizations.GetAsync(organizationId, ct))!;
        if (row is null)
        {
            row = new Subscription { OrganizationId = organizationId, Status = "incomplete" };
            db.Subscriptions.Add(row);
        }

        row.BillingUserId = user.Id;
        row.BillingEmail = user.Email;
        row.StripeCustomerId ??= organization.StripeCustomerId
            ?? await stripe.CreateCustomerAsync(user.Email, organization.Name, organizationId, ct);
        await db.SaveChangesAsync(ct);
        await organizations.ApplyPlanAsync(
            organizationId, new PlanState(null, null, row.StripeCustomerId, null, null), ct);

        var returnTo = request.ReturnToSnake ?? request.ReturnTo;
        // "//host" and "/\host" are read by browsers as another site.
        var path = returnTo is ['/', ..] && returnTo is not ['/', '/' or '\\', ..] ? returnTo : "/settings/billing";
        var success = request.SuccessUrl is { } s && frontend.Value.Owns(s) && s.Contains("{CHECKOUT_SESSION_ID}")
            ? s
            : frontend.Value.Link($"{path}?success=true&session_id={{CHECKOUT_SESSION_ID}}");
        var cancel = request.CancelUrl is { } c && frontend.Value.Owns(c)
            ? c
            : frontend.Value.Link($"{path}?canceled=true");

        var session = await stripe.CreateCheckoutAsync(new CheckoutSpec(
            row.StripeCustomerId, priceId, success, cancel, request.PromotionCodeSnake ?? request.PromotionCode,
            new Dictionary<string, string>
            {
                ["organization_id"] = $"{organizationId}",
                ["plan_id"] = $"{plan.Id}",
                ["plan_name"] = plan.Name,
                ["billing_cycle"] = cycle,
            }), ct);
        return TypedResults.Ok(new CheckoutResponse(session.Id, session.Url));
    }
}
