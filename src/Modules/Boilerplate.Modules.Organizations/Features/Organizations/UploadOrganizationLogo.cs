using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.BuildingBlocks.Storage;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

public sealed record LogoResponse(string? LogoUrl) : ISnakeCase;

public static class UploadOrganizationLogo
{
    public static void MapUploadOrganizationLogo(this RouteGroupBuilder organizations) =>
        organizations.MapPost("/{id:int}/logo", HandleAsync).DisableAntiforgery();

    private static async Task<Ok<LogoResponse>> HandleAsync(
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
        await OrganizationLogo.RemoveAsync(storage, previous, cancellationToken);
        return TypedResults.Ok(new LogoResponse(organization.LogoUrl));
    }
}
