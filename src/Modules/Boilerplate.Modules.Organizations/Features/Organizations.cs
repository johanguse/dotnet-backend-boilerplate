using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.BuildingBlocks.Storage;
using Boilerplate.Modules.Organizations.Data;
using Boilerplate.Modules.Organizations.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

public sealed record CreateOrganizationRequest
{
    [Required, MaxLength(100)] public required string Name { get; init; }
    [MaxLength(2000)] public string? Description { get; init; }
}

public sealed record UpdateOrganizationRequest
{
    [MinLength(1), MaxLength(100)] public string? Name { get; init; }
    [MaxLength(2000)] public string? Description { get; init; }
}

public static partial class OrganizationEndpoints
{
    public static void MapOrganizations(this RouteGroupBuilder organizations)
    {
        organizations.MapPost("/", CreateAsync).WithName("organizationsCreate");
        organizations.MapGet("/", ListAsync).WithName("organizationsList");
        organizations.MapGet("/{id:int}", GetAsync).WithName("organizationsGet");
        organizations.MapPut("/{id:int}", UpdateAsync).WithName("organizationsUpdate");
        organizations.MapDelete("/{id:int}", DeleteAsync).WithName("organizationsDelete");
        organizations.MapPost("/{id:int}/logo", UploadLogoAsync).DisableAntiforgery();
        organizations.MapDelete("/{id:int}/logo", DeleteLogoAsync);
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlug();

    private static async Task<Created<OrganizationResponse>> CreateAsync(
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

    private static async Task<Ok<Page<OrganizationResponse>>> ListAsync(
        OrganizationsDbContext db, AccountContext account, CancellationToken cancellationToken,
        int? page = null, int? size = null)
    {
        var (number, take) = Paging.Normalize(page, size);
        var userId = account.Require().Id;
        var query = db.Organizations.AsNoTracking().Join(
            db.Members.Where(m => m.UserId == userId),
            o => o.Id, m => m.OrganizationId, (o, m) => new { Organization = o, m.Role });
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(r => r.Organization.CreatedAt).ThenByDescending(r => r.Organization.Id)
            .Skip((number - 1) * take).Take(take).ToListAsync(cancellationToken);
        return TypedResults.Ok(Paging.Of(
            rows.Select(r => OrganizationResponse.From(r.Organization, r.Role)).ToList(), total, number, take));
    }

    private static async Task<Ok<OrganizationResponse>> GetAsync(
        int id, OrganizationsDbContext db, AccountContext account, IUserDirectory users,
        CancellationToken cancellationToken)
    {
        var role = await db.RequireAsync(id, account, OrgRole.Viewer, cancellationToken);
        var organization = await db.Organizations.AsNoTracking().SingleAsync(o => o.Id == id, cancellationToken);
        var members = await Members.LoadAsync(db, users, id, cancellationToken);
        return TypedResults.Ok(OrganizationResponse.From(organization, role, members));
    }

    private static async Task<Ok<OrganizationResponse>> UpdateAsync(
        int id, UpdateOrganizationRequest request, OrganizationsDbContext db, AccountContext account,
        CancellationToken cancellationToken)
    {
        var role = await db.RequireAsync(id, account, OrgRole.Admin, cancellationToken);
        var organization = await db.Organizations.SingleAsync(o => o.Id == id, cancellationToken);
        organization.Name = request.Name?.Trim() ?? organization.Name;
        organization.Description = request.Description ?? organization.Description;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(OrganizationResponse.From(organization, role));
    }

    private static async Task<IResult> DeleteAsync(
        int id, OrganizationsDbContext db, AccountContext account, IEnumerable<IOrganizationDeletionGuard> guards,
        CancellationToken cancellationToken)
    {
        await db.RequireAsync(id, account, OrgRole.Owner, cancellationToken);
        foreach (var guard in guards)
        {
            await guard.EnsureCanDeleteAsync(id, cancellationToken);
        }

        // Members, invitations and projects cascade in the database.
        db.Organizations.Remove(await db.Organizations.SingleAsync(o => o.Id == id, cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new { success = true });
    }

    private static async Task<IResult> UploadLogoAsync(
        int id, IFormFile? file, OrganizationsDbContext db, AccountContext account, IFileStorage storage,
        CancellationToken cancellationToken)
    {
        await db.RequireAsync(id, account, OrgRole.Admin, cancellationToken);
        if (file is null)
        {
            throw ApiException.BadRequest("FILE_MISSING", "No file provided");
        }

        var extension = FileRules.Extension(file.ContentType, FileRules.Images);
        FileRules.EnsureSize(file.Length, FileRules.MaxImageBytes);
        var organization = await db.Organizations.SingleAsync(o => o.Id == id, cancellationToken);

        var key = FileRules.NewKey("org-logos", id, extension);
        await using var content = file.OpenReadStream();
        await storage.UploadAsync(key, content, file.ContentType, cancellationToken);

        var previous = organization.LogoUrl;
        organization.LogoUrl = storage.PublicUrl(key);
        await db.SaveChangesAsync(cancellationToken);
        await RemoveAsync(storage, previous, cancellationToken);
        return TypedResults.Ok(new { logo_url = organization.LogoUrl });
    }

    private static async Task<IResult> DeleteLogoAsync(
        int id, OrganizationsDbContext db, AccountContext account, IFileStorage storage,
        CancellationToken cancellationToken)
    {
        await db.RequireAsync(id, account, OrgRole.Admin, cancellationToken);
        var organization = await db.Organizations.SingleAsync(o => o.Id == id, cancellationToken);
        var previous = organization.LogoUrl;
        organization.LogoUrl = null;
        await db.SaveChangesAsync(cancellationToken);
        await RemoveAsync(storage, previous, cancellationToken);
        return TypedResults.Ok(new { success = true });
    }

    private static Task RemoveAsync(IFileStorage storage, string? url, CancellationToken cancellationToken) =>
        url is not null && storage.KeyFromUrl(url) is { } key && key.StartsWith("org-logos/", StringComparison.Ordinal)
            ? storage.DeleteAsync(key, cancellationToken)
            : Task.CompletedTask;
}
