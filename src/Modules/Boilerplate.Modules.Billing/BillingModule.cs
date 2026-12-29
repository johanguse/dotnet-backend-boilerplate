using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.BuildingBlocks.Modules;
using Boilerplate.BuildingBlocks.Persistence;
using Boilerplate.Modules.Billing.Data;
using Boilerplate.Modules.Billing.Domain;
using Boilerplate.Modules.Billing.Features;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Boilerplate.Modules.Billing;

public sealed class BillingModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<BillingDbContext>(configuration, BillingDbContext.Schema);
        services.AddOptions<StripeOptions>().BindConfiguration(StripeOptions.Section);
        services.AddScoped<IStripeGateway, StripeGateway>();
        services.AddScoped<SubscriptionSync>();
        services.AddScoped<StripeEvents>();
        services.AddScoped<CheckoutHandler>();
        services.AddScoped<BillingAccess>();
        services.AddScoped<IOrganizationDeletionGuard, BillingIntegration>();
        services.AddScoped<IBillingProfileSync, BillingIntegration>();
        services.AddValidation();
    }

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        var subscriptions = routes.MapGroup("/subscriptions").WithTags("subscriptions").RequireAuthorization();
        subscriptions.MapListPlans();
        subscriptions.MapLegacyCreateCheckout();

        var canonical = subscriptions.MapGroup("/organizations/{organizationId:int}");
        canonical.MapGetSubscription("/subscription");
        MapShared(canonical);
        canonical.MapCreateCheckout();
        canonical.MapVerifyCheckout();
        canonical.MapPreviewPlanChange();
        canonical.MapChangePlan();

        var legacy = subscriptions.MapGroup("/{organizationId:int}");
        legacy.MapGetSubscription("/");
        MapShared(legacy);

        routes.MapStripeWebhook();
    }

    /// <summary>Routes shared by the canonical paths and the older aliases.</summary>
    private static void MapShared(RouteGroupBuilder organization)
    {
        organization.MapGetUsage();
        organization.MapCreatePortal();
        organization.MapCancelSubscription();
        organization.MapGetBillingHistory();
    }

    /// <summary>Applies migrations, then ensures the plans exist with the configured Stripe price ids.</summary>
    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        await db.Database.MigrateAsync(cancellationToken);

        var existing = await db.Plans.ToDictionaryAsync(p => p.Name, cancellationToken);
        foreach (var seed in DefaultPlans())
        {
            if (!existing.TryGetValue(seed.Name, out var plan))
            {
                plan = seed;
                db.Plans.Add(plan);
            }

            plan.StripePriceIdMonthly = configuration[$"Stripe:Prices:{plan.Name}:Monthly"] ?? plan.StripePriceIdMonthly;
            plan.StripePriceIdYearly = configuration[$"Stripe:Prices:{plan.Name}:Yearly"] ?? plan.StripePriceIdYearly;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static Plan[] DefaultPlans() =>
    [
        new()
        {
            Name = "free", DisplayName = "Free", Description = "Perfect for getting started",
            MaxProjects = 3, MaxUsers = 1, MaxStorageGb = 1, MaxAiCreditsMonthly = 100, SortOrder = 1,
            AiFeaturesEnabled = ["chat"],
            Features = new() { ["api_access"] = true, ["email_support"] = false, ["analytics"] = false },
        },
        new()
        {
            Name = "pro", DisplayName = "Pro", Description = "For professionals and small teams",
            PriceMonthlyUsd = 1900, PriceYearlyUsd = 19000,
            MaxProjects = 10, MaxUsers = 5, MaxStorageGb = 10, MaxAiCreditsMonthly = 1000, SortOrder = 2,
            AiFeaturesEnabled = ["chat", "code_completion", "image_generation"],
            Features = new() { ["api_access"] = true, ["email_support"] = true, ["analytics"] = true },
        },
        new()
        {
            Name = "business", DisplayName = "Business", Description = "For growing businesses",
            PriceMonthlyUsd = 4900, PriceYearlyUsd = 49000,
            MaxProjects = 50, MaxUsers = 20, MaxStorageGb = 100, MaxAiCreditsMonthly = 10000, SortOrder = 3,
            AiFeaturesEnabled = ["chat", "code_completion", "image_generation", "voice", "video"],
            Features = new()
            {
                ["api_access"] = true, ["email_support"] = true, ["priority_support"] = true,
                ["analytics"] = true, ["sso"] = true, ["audit_logs"] = true,
            },
        },
    ];
}

internal sealed class BillingIntegration(
    BillingDbContext db, IStripeGateway stripe, IOrganizationDirectory organizations)
    : IOrganizationDeletionGuard, IBillingProfileSync
{
    public async Task EnsureCanDeleteAsync(int organizationId, CancellationToken cancellationToken)
    {
        var row = await db.Subscriptions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.OrganizationId == organizationId, cancellationToken);
        if (row is { IsLive: true, StripeSubscriptionId: not null })
        {
            // Deleting now would leave Stripe charging for an organization nobody can reach.
            throw ApiException.Conflict("SUBSCRIPTION_ACTIVE", "Cancel the subscription and let it end first");
        }
    }

    public async Task SyncAsync(BillingProfile profile, CancellationToken cancellationToken)
    {
        // Only the customers of organizations this user owns.
        var owned = await organizations.GetOwnedIdsAsync(profile.UserId, cancellationToken);
        var customers = await db.Subscriptions.AsNoTracking()
            .Where(s => owned.Contains(s.OrganizationId) && s.StripeCustomerId != null)
            .Select(s => s.StripeCustomerId!)
            .ToListAsync(cancellationToken);
        foreach (var customer in customers)
        {
            await stripe.UpdateCustomerAsync(customer, profile, cancellationToken);
        }
    }
}
