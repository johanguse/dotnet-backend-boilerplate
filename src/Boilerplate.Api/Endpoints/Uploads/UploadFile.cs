using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.BuildingBlocks.Storage;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Boilerplate.Api.Endpoints;

public sealed record UploadedFileResponse(
    string Key, string Url, long Size, string ContentType, string Filename) : ISnakeCase;

public static class UploadFile
{
    public static void MapUploadFile(this RouteGroupBuilder uploads) =>
        uploads.MapPost("/file", HandleAsync).DisableAntiforgery();

    private static async Task<Ok<UploadedFileResponse>> HandleAsync(
        IFormFile? file, [FromForm] string? folder, AccountContext account, IFileStorage storage, CancellationToken ct)
    {
        if (file is null)
        {
            throw ApiException.BadRequest("FILE_MISSING", "No file provided");
        }

        folder ??= "attachments";
        if (!UploadRules.Folders.Contains(folder))
        {
            throw ApiException.BadRequest("FOLDER_NOT_ALLOWED", "Folder not allowed");
        }

        var extension = FileRules.Extension(file.ContentType, FileRules.Documents);
        FileRules.EnsureSize(file.Length, FileRules.MaxFileBytes);
        var key = FileRules.NewKey(folder, account.Require().Id, extension);
        await using var content = file.OpenReadStream();
        await storage.UploadAsync(key, content, file.ContentType, ct);
        return TypedResults.Ok(new UploadedFileResponse(
            key, storage.PublicUrl(key), file.Length, file.ContentType, file.FileName));
    }
}
