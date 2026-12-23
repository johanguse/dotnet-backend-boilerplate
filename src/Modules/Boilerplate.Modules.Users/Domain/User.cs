using Boilerplate.BuildingBlocks.Domain;

namespace Boilerplate.Modules.Users.Domain;

public sealed class User : BaseEntity
{
    public required string Sub { get; set; }
    public required string Email { get; set; }
    public string? Name { get; set; }
    public string Role { get; set; } = "member";
    public string Status { get; set; } = "active";
    public bool IsActive { get; set; } = true;
    public bool IsVerified { get; set; }
    public bool IsSuperuser { get; set; }
    public int MaxTeams { get; set; } = 3;
    public string? AvatarUrl { get; set; }
    public string? Phone { get; set; }
    public string? Company { get; set; }
    public string? JobTitle { get; set; }
    public string? Country { get; set; }
    public string? Timezone { get; set; }
    public string? Bio { get; set; }
    public string? Website { get; set; }
    public string? TaxId { get; set; }
    public string? AddressStreet { get; set; }
    public string? AddressCity { get; set; }
    public string? AddressState { get; set; }
    public string? AddressPostalCode { get; set; }
    public string? CompanyName { get; set; }
    public bool OnboardingCompleted { get; set; }
    public int OnboardingStep { get; set; }
    public string? PushToken { get; set; }

    /// <summary>Set when an admin deletes the user. The row stays so the same login cannot reappear.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
}
