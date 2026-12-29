using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Users.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Users.Features;

public static class GetMe
{
    public static void MapGetMe(this RouteGroupBuilder users) =>
        users.MapGet("/me", HandleAsync).WithName("usersGetMe");

    private static async Task<Ok<UserResponse>> HandleAsync(
        UsersDbContext db, AccountContext account, CancellationToken cancellationToken)
    {
        var id = account.Require().Id;
        return TypedResults.Ok(await db.Users.AsNoTracking().Where(u => u.Id == id)
            .Select(UserResponse.Projection).SingleAsync(cancellationToken));
    }
}
