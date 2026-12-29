using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Storage;
using Boilerplate.Modules.Users.Data;
using Boilerplate.Modules.Users.Domain;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Users.Features;

internal static class AvatarStore
{
    public static Task<User> CurrentAsync(
        UsersDbContext db, AccountContext account, CancellationToken cancellationToken)
    {
        var id = account.Require().Id;
        return db.Users.SingleAsync(u => u.Id == id, cancellationToken);
    }

    public static Task RemoveAsync(IFileStorage storage, string? url, CancellationToken cancellationToken) =>
        url is not null && storage.KeyFromUrl(url) is { } key && key.StartsWith("avatars/", StringComparison.Ordinal)
            ? storage.DeleteAsync(key, cancellationToken)
            : Task.CompletedTask;
}
