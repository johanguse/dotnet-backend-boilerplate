using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Domain;

namespace Boilerplate.Modules.Organizations.Domain;

/// <summary>The tenant.</summary>
public sealed class Organization : BaseEntity
{
    public const int FreeProjectLimit = 3;

    public required string Name { get; set; }
    public required string Slug { get; set; }
    public string? Description { get; set; }
    public string? LogoUrl { get; set; }
    public string? StripeCustomerId { get; set; }
    public string? StripeSubscriptionId { get; set; }
    public string? PlanName { get; set; }
    public string? SubscriptionStatus { get; set; }
    public int MaxProjects { get; set; } = FreeProjectLimit;
    public int ActiveProjects { get; set; }
    public List<Member> Members { get; } = [];
}

public sealed class Member : BaseEntity
{
    public int OrganizationId { get; set; }
    public int UserId { get; set; }
    public OrgRole Role { get; set; }
}

public sealed class Invitation : BaseEntity
{
    public int OrganizationId { get; set; }
    public int InvitedById { get; set; }
    public required string Email { get; set; }
    public OrgRole Role { get; set; }
    public required string TokenHash { get; set; }
    public string Status { get; set; } = "pending";
    public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class Project : BaseEntity
{
    public int OrganizationId { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
}
