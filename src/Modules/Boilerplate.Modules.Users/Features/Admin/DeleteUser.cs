using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Users.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Users.Features;

public static class DeleteUser
{
    public static void MapDeleteUser(this RouteGroupBuilder admin) =>
        admin.MapDelete("/{id:int}", HandleAsync);

    private static async Task<Ok<SuccessResponse>> HandleAsync(
        int id, UsersDbContext db, AccountContext account, CancellationToken cancellationToken)
    {
        if (account.Require().Id == id)
        {
            throw ApiException.BadRequest("USER_CANNOT_DELETE_SELF", "Cannot delete yourself");
        }

        var user = await AdminUserLookup.FindAsync(db, id, cancellationToken);
        user.DeletedAt = DateTimeOffset.UtcNow;
        user.IsActive = false;
        user.PushToken = null;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new SuccessResponse(true));
    }
}
