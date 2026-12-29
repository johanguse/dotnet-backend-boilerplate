using Boilerplate.BuildingBlocks.Api;
using Boilerplate.Modules.Users.Data;
using Boilerplate.Modules.Users.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Users.Features;

public static class ListUsers
{
    public static void MapListUsers(this RouteGroupBuilder admin) =>
        admin.MapGet("/", HandleAsync);

    private static async Task<Ok<Page<UserResponse>>> HandleAsync(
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
}
