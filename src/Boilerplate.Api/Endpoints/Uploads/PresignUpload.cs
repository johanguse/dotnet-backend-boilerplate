using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Storage;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Boilerplate.Api.Endpoints;

public sealed record PresignedUploadResponse(string UploadUrl, string Key, string PublicUrl, int ExpiresIn) : ISnakeCase;

public sealed record PresignedUploadRequest
{
    [Required, MaxLength(255)] public required string Filename { get; init; }
    [Required, MaxLength(255)] public required string ContentType { get; init; }
    [AllowedValues("avatars", "logos", "attachments", "documents")] public string Folder { get; init; } = "attachments";
}

public static class PresignUpload
{
    public static void MapPresignUpload(this RouteGroupBuilder uploads) =>
        uploads.MapPost("/presigned-url", HandleAsync);

    private static async Task<Ok<PresignedUploadResponse>> HandleAsync(
        PresignedUploadRequest request, AccountContext account, IFileStorage storage)
    {
        var extension = FileRules.Extension(request.ContentType, FileRules.Documents);
        var key = FileRules.NewKey(request.Folder, account.Require().Id, extension);
        var url = await storage.UploadUrlAsync(key, request.ContentType, TimeSpan.FromHours(1));
        return TypedResults.Ok(new PresignedUploadResponse(url, key, storage.PublicUrl(key), 3600));
    }
}
