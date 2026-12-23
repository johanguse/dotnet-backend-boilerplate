using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Auth;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Users.Data;
using Boilerplate.Modules.Users.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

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

public static class AdminUsers
{
    public static void MapAdminUsers(this RouteGroupBuilder users)
    {
        var admin = users.MapGroup("/admin/users").RequireRoles(SystemRoles.Superuser);
        admin.MapGet("/", ListAsync);
        admin.MapGet("/{id:int}", GetAsync);
        admin.MapPatch("/{id:int}", UpdateAsync);
        admin.MapDelete("/{id:int}", DeleteAsync);
    }

    private static async Task<Ok<Page<UserResponse>>> ListAsync(
        UsersDbContext db, CancellationToken cancellationToken,
        int? page = null, int? size = null, string? search = null, string? status = null, string? role = null,
        string sortBy = "createdAt", string sortOrder = "desc")
    {
        var (number, take) = Paging.Normalize(page, size);
        var query = db.Users.AsNoTracking().Where(u => u.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            query = query.Where(u => EF.Functions.ILike(u.Email, pattern) || EF.Functions.ILike(u.Name!, pattern));
        }

        if (status is not null)
        {
            query = query.Where(u => u.Status == status);
        }

        if (role is not null)
        {
            query = query.Where(u => u.Role == role);
        }

        var ascending = sortOrder == "asc";
        IOrderedQueryable<User> ordered = sortBy switch
        {
            "email" => ascending ? query.OrderBy(u => u.Email) : query.OrderByDescending(u => u.Email),
            "name" => ascending ? query.OrderBy(u => u.Name) : query.OrderByDescending(u => u.Name),
            _ => ascending ? query.OrderBy(u => u.CreatedAt) : query.OrderByDescending(u => u.CreatedAt),
        };

        var total = await query.CountAsync(cancellationToken);
        var items = await ordered.ThenBy(u => u.Id).Skip((number - 1) * take).Take(take)
            .Select(UserResponse.Projection).ToListAsync(cancellationToken);
        return TypedResults.Ok(Paging.Of(items, total, number, take));
    }

    private static async Task<Ok<UserResponse>> GetAsync(
        int id, UsersDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(await db.Users.AsNoTracking().Where(u => u.Id == id && u.DeletedAt == null)
            .Select(UserResponse.Projection).FirstOrDefaultAsync(cancellationToken) ?? throw NotFound());

    private static async Task<Ok<UserResponse>> UpdateAsync(
        int id, AdminUpdateUserRequest request, UsersDbContext db, CancellationToken cancellationToken)
    {
        var user = await FindAsync(db, id, cancellationToken);
        user.Name = request.Name ?? user.Name;
        user.Role = request.Role ?? user.Role;
        user.Status = request.Status ?? user.Status;
        user.IsActive = request.IsActive ?? user.IsActive;
        user.MaxTeams = request.MaxTeams ?? user.MaxTeams;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(UserResponse.From(user));
    }

    private static async Task<IResult> DeleteAsync(
        int id, UsersDbContext db, AccountContext account, CancellationToken cancellationToken)
    {
        if (account.Require().Id == id)
        {
            throw ApiException.BadRequest("USER_CANNOT_DELETE_SELF", "Cannot delete yourself");
        }

        var user = await FindAsync(db, id, cancellationToken);
        user.DeletedAt = DateTimeOffset.UtcNow;
        user.IsActive = false;
        user.PushToken = null;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new { success = true });
    }

    private static async Task<User> FindAsync(UsersDbContext db, int id, CancellationToken cancellationToken) =>
        await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.DeletedAt == null, cancellationToken)
        ?? throw NotFound();

    private static ApiException NotFound() => ApiException.NotFound("USER_NOT_FOUND", "User not found");
}
