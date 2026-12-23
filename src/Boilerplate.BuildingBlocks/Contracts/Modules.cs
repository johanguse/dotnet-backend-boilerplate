namespace Boilerplate.BuildingBlocks.Contracts;

// Modules never reference each other; they talk through these.

public sealed record UserSummary(int Id, string Email, string? Name, string? AvatarUrl);

public interface IUserDirectory
{
    Task<IReadOnlyDictionary<int, UserSummary>> GetAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken);

    Task<UserSummary?> FindByEmailAsync(string email, CancellationToken cancellationToken);
}

public enum OrgRole
{
    Viewer,
    Member,
    Admin,
    Owner,
}

public sealed record OrganizationBilling(
    int Id, string Name, string? StripeCustomerId, int ProjectCount, int MemberCount);

public sealed record PlanState(
    string? PlanName,
    string? Status,
    string? StripeCustomerId,
    string? StripeSubscriptionId,
    int? MaxProjects);

public interface IOrganizationDirectory
{
    /// <summary>Null when the user is not a member.</summary>
    Task<OrgRole?> GetRoleAsync(int organizationId, int userId, CancellationToken cancellationToken);

    Task<OrganizationBilling?> GetAsync(int organizationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<int>> GetOwnedIdsAsync(int userId, CancellationToken cancellationToken);

    /// <summary>Null fields are left unchanged.</summary>
    Task ApplyPlanAsync(int organizationId, PlanState state, CancellationToken cancellationToken);
}

/// <summary>Throws when something outside the organizations module forbids deleting one.</summary>
public interface IOrganizationDeletionGuard
{
    Task EnsureCanDeleteAsync(int organizationId, CancellationToken cancellationToken);
}

public sealed record BillingProfile(
    int UserId, string Email, string? Name, string? TaxId,
    string? Street, string? City, string? State, string? PostalCode, string? Country);

public interface IBillingProfileSync
{
    Task SyncAsync(BillingProfile profile, CancellationToken cancellationToken);
}

public sealed record PaidInvoice(
    int UserId,
    string Email,
    string InvoiceId,
    string? SubscriptionId,
    decimal Amount,
    string Currency,
    string PlanName,
    decimal? SettledAmountBrl);

public interface IPaymentListener
{
    bool Enabled { get; }

    Task OnInvoicePaidAsync(PaidInvoice invoice, CancellationToken cancellationToken);
}
