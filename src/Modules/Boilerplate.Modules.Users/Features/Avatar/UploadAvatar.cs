using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.BuildingBlocks.Storage;
using Boilerplate.Modules.Users.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Users.Features;

public sealed record AvatarResponse(string? AvatarUrl) : ISnakeCase;

/// <summary>Served under both /users/profile/image and /uploads/avatar.</summary>
// Bearer tokens only, no cookies: there is nothing for antiforgery to protect.
public static class UploadAvatar
{
    public static void MapUploadAvatar(this IEndpointRouteBuilder routes, string path) =>
        routes.MapPost(path, HandleAsync).DisableAntiforgery();

    private static async Task<Ok<AvatarResponse>> HandleAsync(
        IFormFile? file, UsersDbContext db, AccountContext account, IFileStorage storage,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            throw ApiException.BadRequest("FILE_MISSING", "No file provided");
        }

        var extension = FileRules.Extension(file.ContentType, FileRules.Images);
        FileRules.EnsureSize(file.Length, FileRules.MaxImageBytes);
        var user = await AvatarStore.CurrentAsync(db, account, cancellationToken);

        var key = FileRules.NewKey("avatars", user.Id, extension);
        await using var content = file.OpenReadStream();
        await storage.UploadAsync(key, content, file.ContentType, cancellationToken);

        var previous = user.AvatarUrl;
        user.AvatarUrl = storage.PublicUrl(key);
        await db.SaveChangesAsync(cancellationToken);
        await AvatarStore.RemoveAsync(storage, previous, cancellationToken);
        return TypedResults.Ok(new AvatarResponse(user.AvatarUrl));
    }
}
