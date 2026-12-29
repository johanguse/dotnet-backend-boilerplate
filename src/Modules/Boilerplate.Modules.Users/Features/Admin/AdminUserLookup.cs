using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Users.Data;
using Boilerplate.Modules.Users.Domain;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Users.Features;

internal static class AdminUserLookup
{
    public static async Task<User> FindAsync(UsersDbContext db, int id, CancellationToken cancellationToken) =>
        await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.DeletedAt == null, cancellationToken)
        ?? throw NotFound();

    public static ApiException NotFound() => ApiException.NotFound("USER_NOT_FOUND", "User not found");
}
