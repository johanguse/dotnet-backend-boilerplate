using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;

namespace Boilerplate.Modules.Billing.Features;

public sealed class StripeOptions
{
    public const string Section = "Stripe";

    public string? SecretKey { get; init; }
    public string? WebhookSecret { get; init; }
}

public sealed record CheckoutSpec(
    string CustomerId, string PriceId, string SuccessUrl, string CancelUrl, string? PromotionCode,
    Dictionary<string, string> Metadata);

/// <summary>Every outbound Stripe call, so tests can replace them.</summary>
public interface IStripeGateway
{
    Task<string> CreateCustomerAsync(string email, string name, int organizationId, CancellationToken ct);
    Task UpdateCustomerAsync(string customerId, BillingProfile profile, CancellationToken ct);
    Task<Session> CreateCheckoutAsync(CheckoutSpec spec, CancellationToken ct);
    Task<Session> GetCheckoutAsync(string sessionId, CancellationToken ct);
    Task<string> CreatePortalAsync(string customerId, string returnUrl, CancellationToken ct);
    Task<Stripe.Subscription> GetSubscriptionAsync(string subscriptionId, CancellationToken ct);
    Task<long?> PreviewChangeAsync(string customerId, string subscriptionId, string itemId, string priceId, CancellationToken ct);
    Task<Stripe.Subscription> ChangePriceAsync(string subscriptionId, string itemId, string priceId, CancellationToken ct);
    Task SetCancelAtPeriodEndAsync(string subscriptionId, bool cancel, CancellationToken ct);

    /// <summary>Switches price at the end of the current period.</summary>
    Task SchedulePriceChangeAsync(string subscriptionId, string priceId, CancellationToken ct);

    /// <summary>Drops a pending scheduled change, if there is one.</summary>
    Task ReleaseScheduleAsync(string subscriptionId, CancellationToken ct);

    Task<string?> FindInvoiceIdAsync(string paymentIntentId, CancellationToken ct);

    /// <summary>What Stripe actually settled for the invoice, when the account settles in BRL.</summary>
    Task<decimal?> GetSettledBrlAsync(string invoiceId, CancellationToken ct);
}

internal sealed class StripeGateway(IOptions<StripeOptions> options, ILogger<StripeGateway> logger) : IStripeGateway
{
    private StripeClient Client => string.IsNullOrWhiteSpace(options.Value.SecretKey)
        ? throw ApiException.Unavailable("Stripe is not configured")
        : new StripeClient(options.Value.SecretKey);

    public async Task<string> CreateCustomerAsync(string email, string name, int organizationId, CancellationToken ct) =>
        (await new CustomerService(Client).CreateAsync(new CustomerCreateOptions
        {
            Email = email,
            Name = name,
            Metadata = new Dictionary<string, string> { ["organization_id"] = $"{organizationId}" },
        }, cancellationToken: ct)).Id;

    public Task UpdateCustomerAsync(string customerId, BillingProfile profile, CancellationToken ct) =>
        new CustomerService(Client).UpdateAsync(customerId, new CustomerUpdateOptions
        {
            Name = profile.Name,
            Email = profile.Email,
            Address = new AddressOptions
            {
                Line1 = profile.Street,
                City = profile.City,
                State = profile.State,
                PostalCode = profile.PostalCode,
                Country = profile.Country,
            },
            Metadata = new Dictionary<string, string>
            {
                ["tax_id"] = profile.TaxId ?? "",
                ["user_id"] = $"{profile.UserId}",
            },
        }, cancellationToken: ct);

    public async Task<Session> CreateCheckoutAsync(CheckoutSpec spec, CancellationToken ct)
    {
        var service = new SessionService(Client);
        var session = new SessionCreateOptions
        {
            Customer = spec.CustomerId,
            Mode = "subscription",
            LineItems = [new SessionLineItemOptions { Price = spec.PriceId, Quantity = 1 }],
            SuccessUrl = spec.SuccessUrl,
            CancelUrl = spec.CancelUrl,
            Metadata = spec.Metadata,
            SubscriptionData = new SessionSubscriptionDataOptions { Metadata = spec.Metadata },
        };

        if (spec.PromotionCode is not null
            && await FindDiscountAsync(spec.PromotionCode, ct) is { } discount)
        {
            session.Discounts = [discount];
            try
            {
                return await service.CreateAsync(session, cancellationToken: ct);
            }
            catch (StripeException exception) when (exception.StripeError?.Param?.StartsWith("discounts", StringComparison.Ordinal) == true
                || exception.StripeError?.Code is "coupon_expired" or "promotion_code_expired")
            {
                logger.LogWarning(exception, "Promotion code rejected; continuing without it");
                session.Discounts = null;
            }
        }

        session.AllowPromotionCodes = true;
        return await service.CreateAsync(session, cancellationToken: ct);
    }

    public Task<Session> GetCheckoutAsync(string sessionId, CancellationToken ct) =>
        new SessionService(Client).GetAsync(sessionId, cancellationToken: ct);

    public async Task<string> CreatePortalAsync(string customerId, string returnUrl, CancellationToken ct) =>
        (await new Stripe.BillingPortal.SessionService(Client).CreateAsync(
            new Stripe.BillingPortal.SessionCreateOptions { Customer = customerId, ReturnUrl = returnUrl },
            cancellationToken: ct)).Url;

    public Task<Stripe.Subscription> GetSubscriptionAsync(string subscriptionId, CancellationToken ct) =>
        new SubscriptionService(Client).GetAsync(subscriptionId, cancellationToken: ct);

    public async Task<long?> PreviewChangeAsync(
        string customerId, string subscriptionId, string itemId, string priceId, CancellationToken ct)
    {
        try
        {
            var preview = await new InvoiceService(Client).CreatePreviewAsync(new InvoiceCreatePreviewOptions
            {
                Customer = customerId,
                Subscription = subscriptionId,
                SubscriptionDetails = new InvoiceSubscriptionDetailsOptions
                {
                    Items = [new InvoiceSubscriptionDetailsItemOptions { Id = itemId, Price = priceId }],
                    ProrationBehavior = "create_prorations",
                },
            }, cancellationToken: ct);
            return Math.Max(0, preview.AmountDue);
        }
        catch (StripeException exception)
        {
            logger.LogWarning(exception, "Invoice preview failed");
            return null;
        }
    }

    public Task<Stripe.Subscription> ChangePriceAsync(
        string subscriptionId, string itemId, string priceId, CancellationToken ct) =>
        new SubscriptionService(Client).UpdateAsync(subscriptionId, new SubscriptionUpdateOptions
        {
            Items = [new SubscriptionItemOptions { Id = itemId, Price = priceId }],
            ProrationBehavior = "create_prorations",
            CancelAtPeriodEnd = false,
        }, cancellationToken: ct);

    public Task SetCancelAtPeriodEndAsync(string subscriptionId, bool cancel, CancellationToken ct) =>
        new SubscriptionService(Client).UpdateAsync(
            subscriptionId, new SubscriptionUpdateOptions { CancelAtPeriodEnd = cancel }, cancellationToken: ct);

    public async Task SchedulePriceChangeAsync(string subscriptionId, string priceId, CancellationToken ct)
    {
        var schedules = new SubscriptionScheduleService(Client);
        var subscription = await GetSubscriptionAsync(subscriptionId, ct);
        var schedule = subscription.ScheduleId is { } existing
            ? await schedules.GetAsync(existing, cancellationToken: ct)
            : await schedules.CreateAsync(
                new SubscriptionScheduleCreateOptions { FromSubscription = subscriptionId }, cancellationToken: ct);
        var current = schedule.Phases[^1];

        await schedules.UpdateAsync(schedule.Id, new SubscriptionScheduleUpdateOptions
        {
            EndBehavior = "release",
            Phases =
            [
                new SubscriptionSchedulePhaseOptions
                {
                    StartDate = current.StartDate,
                    EndDate = current.EndDate,
                    Items = [.. current.Items.Select(i => new SubscriptionSchedulePhaseItemOptions
                    {
                        Price = i.PriceId,
                        Quantity = i.Quantity,
                    })],
                },
                new SubscriptionSchedulePhaseOptions
                {
                    Items = [new SubscriptionSchedulePhaseItemOptions { Price = priceId, Quantity = 1 }],
                    ProrationBehavior = "none",
                },
            ],
        }, cancellationToken: ct);
    }

    public async Task ReleaseScheduleAsync(string subscriptionId, CancellationToken ct)
    {
        if ((await GetSubscriptionAsync(subscriptionId, ct)).ScheduleId is { } schedule)
        {
            await new SubscriptionScheduleService(Client).ReleaseAsync(schedule, cancellationToken: ct);
        }
    }

    public async Task<string?> FindInvoiceIdAsync(string paymentIntentId, CancellationToken ct)
    {
        var payments = await new InvoicePaymentService(Client).ListAsync(new InvoicePaymentListOptions
        {
            Payment = new InvoicePaymentPaymentOptions { Type = "payment_intent", PaymentIntent = paymentIntentId },
            Limit = 1,
        }, cancellationToken: ct);
        return payments.Data.FirstOrDefault()?.InvoiceId;
    }

    public async Task<decimal?> GetSettledBrlAsync(string invoiceId, CancellationToken ct)
    {
        var client = Client;
        var payments = await new InvoicePaymentService(client).ListAsync(
            new InvoicePaymentListOptions { Invoice = invoiceId, Limit = 1 }, cancellationToken: ct);
        if (payments.Data.FirstOrDefault()?.Payment?.PaymentIntentId is not { } intentId)
        {
            return null;
        }

        var intent = await new PaymentIntentService(client).GetAsync(
            intentId,
            new PaymentIntentGetOptions { Expand = ["latest_charge.balance_transaction"] },
            cancellationToken: ct);
        var transaction = intent.LatestCharge?.BalanceTransaction;
        return transaction?.Currency == "brl" ? transaction.Amount / 100m : null;
    }

    private async Task<SessionDiscountOptions?> FindDiscountAsync(string code, CancellationToken ct)
    {
        try
        {
            var codes = await new PromotionCodeService(Client).ListAsync(
                new PromotionCodeListOptions { Code = code, Active = true, Limit = 1 }, cancellationToken: ct);
            if (codes.Data.FirstOrDefault() is { } promotion)
            {
                return new SessionDiscountOptions { PromotionCode = promotion.Id };
            }

            var coupon = await new CouponService(Client).GetAsync(code, cancellationToken: ct);
            return coupon.Valid ? new SessionDiscountOptions { Coupon = coupon.Id } : null;
        }
        catch (StripeException)
        {
            return null;
        }
    }
}
