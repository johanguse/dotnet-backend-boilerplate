using System.ComponentModel.DataAnnotations;
using Boilerplate.Modules.Users.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Users.Features;

/// <summary>Superuser status is a Keycloak role, so it cannot be changed here.</summary>
public sealed record AdminUpdateUserRequest
{
    [MaxLength(100)] public string? Name { get; init; }
    [MaxLength(50)] public string? Role { get; init; }
    [AllowedValues(null, "active", "invited", "suspended")] public string? Status { get; init; }
    public bool? IsActive { get; init; }
    [Range(0, 1000)] public int? MaxTeams { get; init; }
}

public static class UpdateUser
{
    public static void MapUpdateUser(this RouteGroupBuilder admin) =>
        admin.MapPatch("/{id:int}", HandleAsync);

    private static async Task<Ok<UserResponse>> HandleAsync(
        int id, AdminUpdateUserRequest request, UsersDbContext db, CancellationToken cancellationToken)
    {
        var user = await AdminUserLookup.FindAsync(db, id, cancellationToken);
        user.Name = request.Name ?? user.Name;
        user.Role = request.Role ?? user.Role;
        user.Status = request.Status ?? user.Status;
        user.IsActive = request.IsActive ?? user.IsActive;
        user.MaxTeams = request.MaxTeams ?? user.MaxTeams;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(UserResponse.From(user));
    }
}
