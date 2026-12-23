using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Organizations.Domain;

namespace Boilerplate.Modules.Organizations.Features;

public sealed record RoleMetadata(string Role);

public sealed record MemberUser(int Id, string Email, string? Name, string? AvatarUrl) : ISnakeCase;

public sealed record MemberResponse(int Id, string Role, MemberUser User, DateTimeOffset CreatedAt) : ISnakeCase;

public sealed record MemberList(IReadOnlyList<MemberResponse> Items);

public sealed record OrganizationResponse(
    int Id, string Name, string Slug, string? Description, string? LogoUrl, string? PlanName,
    string? SubscriptionStatus, int MaxProjects, int ActiveProjects, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, string? MyRole, RoleMetadata? Metadata,
    IReadOnlyList<MemberResponse>? Members = null) : ISnakeCase
{
    public static OrganizationResponse From(
        Organization o, OrgRole role, IReadOnlyList<MemberResponse>? members = null) => new(
        o.Id, o.Name, o.Slug, o.Description, o.LogoUrl, o.PlanName, o.SubscriptionStatus, o.MaxProjects,
        o.ActiveProjects, o.CreatedAt, o.UpdatedAt, role.Name(), new RoleMetadata(role.Name()), members);
}

public sealed record OrganizationRef(int Id, string Name, string Slug);

public sealed record ProjectResponse(
    int Id, string Name, string? Description, int OrganizationId, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, OrganizationRef? Organization = null) : ISnakeCase
{
    public static ProjectResponse From(Project p, OrganizationRef? organization = null) =>
        new(p.Id, p.Name, p.Description, p.OrganizationId, p.CreatedAt, p.UpdatedAt, organization);
}
