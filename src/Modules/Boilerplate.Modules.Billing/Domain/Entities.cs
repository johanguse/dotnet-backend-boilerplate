using Boilerplate.BuildingBlocks.Domain;

namespace Boilerplate.Modules.Billing.Domain;

public sealed class Plan : BaseEntity
{
    public required string Name { get; set; }
    public required string DisplayName { get; set; }
    public string? Description { get; set; }
    public string? StripePriceIdMonthly { get; set; }
    public string? StripePriceIdYearly { get; set; }
    public string? StripeProductId { get; set; }
    public int PriceMonthlyUsd { get; set; }
    public int PriceYearlyUsd { get; set; }
    public int? PriceMonthlyEur { get; set; }
    public int? PriceYearlyEur { get; set; }
    public int? PriceMonthlyGbp { get; set; }
    public int? PriceYearlyGbp { get; set; }
    public int? PriceMonthlyBrl { get; set; }
    public int? PriceYearlyBrl { get; set; }
    public int MaxProjects { get; set; }
    public int MaxUsers { get; set; }
    public int MaxStorageGb { get; set; }
    public int MaxAiCreditsMonthly { get; set; }
    public List<string> AiFeaturesEnabled { get; set; } = [];
    public Dictionary<string, bool> Features { get; set; } = [];
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

public sealed class Subscription : BaseEntity
{
    public int OrganizationId { get; set; }
    public int? PlanId { get; set; }

    /// <summary>Who started checkout; invoices and tax documents are issued to them.</summary>
    public int? BillingUserId { get; set; }

    public string? BillingEmail { get; set; }
    public string? StripeCustomerId { get; set; }
    public string? StripeSubscriptionId { get; set; }
    public string Status { get; set; } = "inactive";
    public DateTimeOffset? CurrentPeriodStart { get; set; }
    public DateTimeOffset? CurrentPeriodEnd { get; set; }
    public bool CancelAtPeriodEnd { get; set; }
    public DateTimeOffset? CanceledAt { get; set; }
    public DateTimeOffset? TrialStart { get; set; }
    public DateTimeOffset? TrialEnd { get; set; }
    public string? ScheduledPlanName { get; set; }
    public string? ScheduledBillingCycle { get; set; }
    public DateTimeOffset? ScheduledChangeAt { get; set; }
    public DateTimeOffset? LastStripeEventAt { get; set; }

    public bool IsLive => Status is "active" or "trialing" or "past_due";
}

public sealed class BillingRecord : BaseEntity
{
    public int SubscriptionId { get; set; }
    public string? StripeInvoiceId { get; set; }
    public long Amount { get; set; }
    public string Currency { get; set; } = "usd";
    public required string Status { get; set; }
    public DateTimeOffset InvoiceDate { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public string? InvoiceUrl { get; set; }
    public string? InvoicePdf { get; set; }
    public string? Description { get; set; }
}

/// <summary>Idempotency record for Stripe deliveries.</summary>
public sealed class WebhookEvent
{
    public required string EventId { get; init; }
    public required string EventType { get; init; }
    public string Status { get; set; } = "received";
    public int Attempts { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string? LastError { get; set; }
}
