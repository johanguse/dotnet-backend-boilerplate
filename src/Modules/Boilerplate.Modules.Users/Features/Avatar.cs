using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.BuildingBlocks.Storage;
using Boilerplate.Modules.Users.Data;
using Boilerplate.Modules.Users.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Users.Features;

/// <summary>Served under both /users/profile/image and /uploads/avatar.</summary>
public static class Avatar
{
    public static void MapAvatar(this IEndpointRouteBuilder routes, string path)
    {
        // Bearer tokens only, no cookies: there is nothing for antiforgery to protect.
        routes.MapPost(path, UploadAsync).DisableAntiforgery();
        routes.MapDelete(path, DeleteAsync);
    }

    private static async Task<IResult> UploadAsync(
        IFormFile? file, UsersDbContext db, AccountContext account, IFileStorage storage,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            throw ApiException.BadRequest("FILE_MISSING", "No file provided");
        }

        var extension = FileRules.Extension(file.ContentType, FileRules.Images);
        FileRules.EnsureSize(file.Length, FileRules.MaxImageBytes);
        var user = await CurrentAsync(db, account, cancellationToken);

        var key = FileRules.NewKey("avatars", user.Id, extension);
        await using var content = file.OpenReadStream();
        await storage.UploadAsync(key, content, file.ContentType, cancellationToken);

        var previous = user.AvatarUrl;
        user.AvatarUrl = storage.PublicUrl(key);
        await db.SaveChangesAsync(cancellationToken);
        await RemoveAsync(storage, previous, cancellationToken);
        return TypedResults.Ok(new { avatar_url = user.AvatarUrl });
    }

    private static async Task<IResult> DeleteAsync(
        UsersDbContext db, AccountContext account, IFileStorage storage, CancellationToken cancellationToken)
    {
        var user = await CurrentAsync(db, account, cancellationToken);
        var previous = user.AvatarUrl;
        user.AvatarUrl = null;
        await db.SaveChangesAsync(cancellationToken);
        await RemoveAsync(storage, previous, cancellationToken);
        return TypedResults.Ok(new { success = true });
    }

    private static Task<User> CurrentAsync(
        UsersDbContext db, AccountContext account, CancellationToken cancellationToken)
    {
        var id = account.Require().Id;
        return db.Users.SingleAsync(u => u.Id == id, cancellationToken);
    }

    private static Task RemoveAsync(IFileStorage storage, string? url, CancellationToken cancellationToken) =>
        url is not null && storage.KeyFromUrl(url) is { } key && key.StartsWith("avatars/", StringComparison.Ordinal)
            ? storage.DeleteAsync(key, cancellationToken)
            : Task.CompletedTask;
}
