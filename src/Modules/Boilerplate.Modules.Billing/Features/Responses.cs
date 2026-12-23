using Boilerplate.BuildingBlocks.Api;
using Boilerplate.Modules.Billing.Domain;

namespace Boilerplate.Modules.Billing.Features;

public sealed record PlanResponse(
    int Id, string Name, string DisplayName, string? Description, string? StripePriceIdMonthly,
    string? StripePriceIdYearly, string? StripeProductId, int PriceMonthlyUsd, int PriceYearlyUsd,
    int? PriceMonthlyEur, int? PriceYearlyEur, int? PriceMonthlyGbp, int? PriceYearlyGbp, int? PriceMonthlyBrl,
    int? PriceYearlyBrl, int MaxProjects, int MaxUsers, int MaxStorageGb, int MaxAiCreditsMonthly,
    IReadOnlyDictionary<string, bool> Features, IReadOnlyList<string> AiFeaturesEnabled, bool IsActive,
    int SortOrder, DateTimeOffset CreatedAt) : ISnakeCase
{
    public static PlanResponse From(Plan p) => new(
        p.Id, p.Name, p.DisplayName, p.Description, p.StripePriceIdMonthly, p.StripePriceIdYearly,
        p.StripeProductId, p.PriceMonthlyUsd, p.PriceYearlyUsd, p.PriceMonthlyEur, p.PriceYearlyEur,
        p.PriceMonthlyGbp, p.PriceYearlyGbp, p.PriceMonthlyBrl, p.PriceYearlyBrl, p.MaxProjects, p.MaxUsers,
        p.MaxStorageGb, p.MaxAiCreditsMonthly, p.Features, p.AiFeaturesEnabled, p.IsActive, p.SortOrder,
        p.CreatedAt);
}

public sealed record SubscriptionResponse(
    int Id, int OrganizationId, int? PlanId, string? StripeCustomerId, string? StripeSubscriptionId,
    bool StripeManaged, string Status, DateTimeOffset? CurrentPeriodStart, DateTimeOffset? CurrentPeriodEnd,
    bool CancelAtPeriodEnd, DateTimeOffset? CanceledAt, DateTimeOffset? TrialStart, DateTimeOffset? TrialEnd,
    string? ScheduledPlanName, string? ScheduledBillingCycle, DateTimeOffset? ScheduledChangeAt,
    int CurrentUsersCount, int CurrentProjectsCount, int CurrentStorageGb, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, PlanResponse? Plan) : ISnakeCase;

public sealed record UsageResponse(
    int OrganizationId, string PlanName, string PlanDisplayName, string Status, DateTimeOffset? TrialStart,
    DateTimeOffset? TrialEnd, int MaxProjects, int MaxUsers, int MaxStorageGb, int CurrentProjects,
    int CurrentUsers, int CurrentStorageGb, double ProjectsUsagePercent, double UsersUsagePercent,
    double StorageUsagePercent) : ISnakeCase;

public sealed record BillingRecordResponse(
    int Id, int SubscriptionId, string? StripeInvoiceId, long Amount, string Currency, string Status,
    DateTimeOffset InvoiceDate, DateTimeOffset? PaidAt, string? InvoiceUrl, string? InvoicePdf,
    string? Description) : ISnakeCase;

public sealed record CheckoutResponse(string SessionId, string CheckoutUrl) : ISnakeCase;

public sealed record PortalResponse(string PortalUrl) : ISnakeCase;

public sealed record VerifyResponse(bool Success, string? Plan, string SessionId) : ISnakeCase;

public sealed record PreviewResponse(string Change, long ChargeTodayCents, DateTimeOffset EffectiveAt) : ISnakeCase;

public sealed record PlanChangeResponse(
    bool Success, string Result, string Plan, string Cycle, bool CancelAtPeriodEnd,
    DateTimeOffset? ScheduledChangeAt) : ISnakeCase;
