using Boilerplate.Modules.Users.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Users.Features;

public static class GetUser
{
    public static void MapGetUser(this RouteGroupBuilder admin) =>
        admin.MapGet("/{id:int}", HandleAsync);

    private static async Task<Ok<UserResponse>> HandleAsync(
        int id, UsersDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(await db.Users.AsNoTracking().Where(u => u.Id == id && u.DeletedAt == null)
            .Select(UserResponse.Projection).FirstOrDefaultAsync(cancellationToken) ?? throw AdminUserLookup.NotFound());
}
