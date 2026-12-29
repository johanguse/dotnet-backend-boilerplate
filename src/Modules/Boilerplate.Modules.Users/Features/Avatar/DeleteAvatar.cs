using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Storage;
using Boilerplate.Modules.Users.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Users.Features;

/// <summary>Served under both /users/profile/image and /uploads/avatar.</summary>
public static class DeleteAvatar
{
    public static void MapDeleteAvatar(this IEndpointRouteBuilder routes, string path) =>
        routes.MapDelete(path, HandleAsync);

    private static async Task<Ok<SuccessResponse>> HandleAsync(
        UsersDbContext db, AccountContext account, IFileStorage storage, CancellationToken cancellationToken)
    {
        var user = await AvatarStore.CurrentAsync(db, account, cancellationToken);
        var previous = user.AvatarUrl;
        user.AvatarUrl = null;
        await db.SaveChangesAsync(cancellationToken);
        await AvatarStore.RemoveAsync(storage, previous, cancellationToken);
        return TypedResults.Ok(new SuccessResponse(true));
    }
}
