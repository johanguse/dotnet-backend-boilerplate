using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.BuildingBlocks.Storage;
using Microsoft.AspNetCore.Mvc;

namespace Boilerplate.Api.Endpoints;

public sealed record PresignedUploadRequest
{
    [Required, MaxLength(255)] public required string Filename { get; init; }
    [Required, MaxLength(255)] public required string ContentType { get; init; }
    [AllowedValues("avatars", "logos", "attachments", "documents")] public string Folder { get; init; } = "attachments";
}

public sealed record DownloadUrlRequest
{
    [Required, MaxLength(512)] public required string Key { get; init; }
    [Range(60, 3600)] public int ExpiresIn { get; init; } = 3600;
}

public sealed record DeleteFileRequest
{
    [Required, MaxLength(512)] public required string Key { get; init; }
}

public static class UploadEndpoints
{
    private static readonly string[] Folders = ["avatars", "logos", "attachments", "documents"];

    public static void MapUploadEndpoints(this IEndpointRouteBuilder routes)
    {
        var uploads = routes.MapGroup("/uploads").WithTags("uploads").RequireAuthorization();
        uploads.MapPost("/presigned-url", PresignAsync);
        uploads.MapPost("/download-url", DownloadAsync);
        uploads.MapPost("/file", UploadAsync).DisableAntiforgery();
        uploads.MapDelete("/file", DeleteAsync);
    }

    private static async Task<IResult> PresignAsync(
        PresignedUploadRequest request, AccountContext account, IFileStorage storage)
    {
        var extension = FileRules.Extension(request.ContentType, FileRules.Documents);
        var key = FileRules.NewKey(request.Folder, account.Require().Id, extension);
        var url = await storage.UploadUrlAsync(key, request.ContentType, TimeSpan.FromHours(1));
        return TypedResults.Ok(new { upload_url = url, key, public_url = storage.PublicUrl(key), expires_in = 3600 });
    }

    private static async Task<IResult> DownloadAsync(
        DownloadUrlRequest request, AccountContext account, IOrganizationDirectory organizations,
        IFileStorage storage, CancellationToken ct)
    {
        await EnsureAccessAsync(request.Key, account.Require(), organizations, write: false, ct);
        var url = await storage.DownloadUrlAsync(request.Key, TimeSpan.FromSeconds(request.ExpiresIn));
        return TypedResults.Ok(new { download_url = url, expires_in = request.ExpiresIn });
    }

    private static async Task<IResult> UploadAsync(
        IFormFile? file, [FromForm] string? folder, AccountContext account, IFileStorage storage, CancellationToken ct)
    {
        if (file is null)
        {
            throw ApiException.BadRequest("FILE_MISSING", "No file provided");
        }

        folder ??= "attachments";
        if (!Folders.Contains(folder))
        {
            throw ApiException.BadRequest("FOLDER_NOT_ALLOWED", "Folder not allowed");
        }

        var extension = FileRules.Extension(file.ContentType, FileRules.Documents);
        FileRules.EnsureSize(file.Length, FileRules.MaxFileBytes);
        var key = FileRules.NewKey(folder, account.Require().Id, extension);
        await using var content = file.OpenReadStream();
        await storage.UploadAsync(key, content, file.ContentType, ct);
        return TypedResults.Ok(new
        {
            key,
            url = storage.PublicUrl(key),
            size = file.Length,
            content_type = file.ContentType,
            filename = file.FileName,
        });
    }

    private static async Task<IResult> DeleteAsync(
        [FromBody] DeleteFileRequest request, AccountContext account, IOrganizationDirectory organizations,
        IFileStorage storage, CancellationToken ct)
    {
        await EnsureAccessAsync(request.Key, account.Require(), organizations, write: true, ct);
        await storage.DeleteAsync(request.Key, ct);
        return TypedResults.Ok(new { success = true });
    }

    /// <summary>
    /// Keys are {folder}/{ownerId}/{file}. A user reaches their own files; organization logos belong
    /// to the organization; superusers reach everything.
    /// </summary>
    private static async Task EnsureAccessAsync(
        string key, Account user, IOrganizationDirectory organizations, bool write, CancellationToken ct)
    {
        var parts = key.Split('/');
        if (parts.Length == 3 && parts.All(p => p.Length > 0 && p is not ("." or ".."))
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var owner))
        {
            if (parts[0] == "org-logos")
            {
                var role = await organizations.GetRoleAsync(owner, user.Id, ct);
                if (role >= (write ? OrgRole.Admin : OrgRole.Viewer))
                {
                    return;
                }
            }
            else if (Folders.Contains(parts[0]) && owner == user.Id)
            {
                return;
            }
        }

        if (!user.IsSuperuser)
        {
            throw ApiException.Forbidden("Access denied");
        }
    }
}
