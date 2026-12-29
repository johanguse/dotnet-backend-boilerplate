using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Storage;

namespace Boilerplate.Api.Endpoints;

public sealed record DownloadUrlRequest
{
    [Required, MaxLength(512)] public required string Key { get; init; }
    [Range(60, 3600)] public int ExpiresIn { get; init; } = 3600;
}

public static class CreateDownloadUrl
{
    public static void MapCreateDownloadUrl(this RouteGroupBuilder uploads) =>
        uploads.MapPost("/download-url", HandleAsync);

    private static async Task<IResult> HandleAsync(
        DownloadUrlRequest request, AccountContext account, IOrganizationDirectory organizations,
        IFileStorage storage, CancellationToken ct)
    {
        await UploadRules.EnsureAccessAsync(request.Key, account.Require(), organizations, write: false, ct);
        var url = await storage.DownloadUrlAsync(request.Key, TimeSpan.FromSeconds(request.ExpiresIn));
        return TypedResults.Ok(new { download_url = url, expires_in = request.ExpiresIn });
    }
}
