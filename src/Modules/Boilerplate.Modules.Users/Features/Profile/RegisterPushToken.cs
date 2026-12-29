using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Users.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Users.Features;

public sealed record PushTokenRequest
{
    [Required, MaxLength(4096)] public required string Token { get; init; }
}

public static class RegisterPushToken
{
    public static void MapRegisterPushToken(this RouteGroupBuilder users) =>
        users.MapPost("/me/push-token", HandleAsync).WithName("usersRegisterPushToken");

    private static async Task<NoContent> HandleAsync(
        PushTokenRequest request, UsersDbContext db, AccountContext account, CancellationToken cancellationToken)
    {
        var id = account.Require().Id;
        var user = await db.Users.SingleAsync(u => u.Id == id, cancellationToken);
        user.PushToken = request.Token;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }
}
