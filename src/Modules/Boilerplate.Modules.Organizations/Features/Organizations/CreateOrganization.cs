using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Organizations.Data;
using Boilerplate.Modules.Organizations.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Organizations.Features;

public sealed record CreateOrganizationRequest
{
    [Required, MaxLength(100)] public required string Name { get; init; }
    [MaxLength(2000)] public string? Description { get; init; }
}

public static partial class CreateOrganization
{
    public static void MapCreateOrganization(this RouteGroupBuilder organizations) =>
        organizations.MapPost("/", HandleAsync).WithName("organizationsCreate");

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlug();

    private static async Task<Created<OrganizationResponse>> HandleAsync(
        CreateOrganizationRequest request, OrganizationsDbContext db, AccountContext account,
        CancellationToken cancellationToken)
    {
        var slug = NonSlug().Replace(request.Name.ToLowerInvariant(), "-").Trim('-');
        var organization = new Organization
        {
            Name = request.Name.Trim(),
            Slug = $"{slug[..Math.Min(slug.Length, 100)]}-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8))}",
            Description = request.Description,
        };
        db.Organizations.Add(organization);
        db.Members.Add(new Member
        {
            OrganizationId = organization.Id,
            UserId = account.Require().Id,
            Role = OrgRole.Owner,
        });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Created(
            $"/api/v1/organizations/{organization.Id}", OrganizationResponse.From(organization, OrgRole.Owner));
    }
}
