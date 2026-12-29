using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Storage;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Boilerplate.Api.Endpoints;

public sealed record DeleteFileRequest
{
    [Required, MaxLength(512)] public required string Key { get; init; }
}

public static class DeleteFile
{
    public static void MapDeleteFile(this RouteGroupBuilder uploads) =>
        uploads.MapDelete("/file", HandleAsync);

    private static async Task<Ok<SuccessResponse>> HandleAsync(
        [FromBody] DeleteFileRequest request, AccountContext account, IOrganizationDirectory organizations,
        IFileStorage storage, CancellationToken ct)
    {
        await UploadRules.EnsureAccessAsync(request.Key, account.Require(), organizations, write: true, ct);
        await storage.DeleteAsync(request.Key, ct);
        return TypedResults.Ok(new SuccessResponse(true));
    }
}
