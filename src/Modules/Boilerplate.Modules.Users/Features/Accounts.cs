using Boilerplate.BuildingBlocks.Auth;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Users.Data;
using Boilerplate.Modules.Users.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Boilerplate.Modules.Users.Features;

/// <summary>Creates the local profile on first sight and answers lookups from other modules.</summary>
internal sealed class Accounts(UsersDbContext db) : IAccountResolver, IUserDirectory
{
    public async Task<Account> ResolveAsync(CurrentUser current, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Sub == current.Sub, cancellationToken)
            ?? await CreateAsync(current, cancellationToken);
        if (!user.IsActive || user.DeletedAt is not null || user.Status == "suspended")
        {
            throw new ApiException(ErrorCodes.AuthAccountDisabled, 403, "This account is disabled");
        }

        // Keycloak owns identity and roles; keep the copy current. SaveChanges is a no-op when unchanged.
        user.Email = current.Email?.ToLowerInvariant() ?? user.Email;
        user.IsVerified = current.EmailVerified ?? false;
        user.IsSuperuser = current.Roles.Contains(SystemRoles.Superuser);
        await db.SaveChangesAsync(cancellationToken);

        return new Account(user.Id, user.Sub, user.Email, user.IsVerified, user.Name, user.IsSuperuser);
    }

    public async Task<IReadOnlyDictionary<int, UserSummary>> GetAsync(
        IReadOnlyCollection<int> ids, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new UserSummary(u.Id, u.Email, u.Name, u.AvatarUrl))
            .ToDictionaryAsync(u => u.Id, cancellationToken);

    public Task<UserSummary?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = email.ToLowerInvariant();
        return db.Users.AsNoTracking()
            .Where(u => u.Email == normalized && u.DeletedAt == null)
            .Select(u => new UserSummary(u.Id, u.Email, u.Name, u.AvatarUrl))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<User> CreateAsync(CurrentUser current, CancellationToken cancellationToken)
    {
        var user = new User
        {
            Sub = current.Sub,
            Email = current.Email?.ToLowerInvariant() ?? "",
            Name = current.Username,
        };
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return user;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        })
        {
            // Two first requests raced; use the row that won.
            db.ChangeTracker.Clear();
            return await db.Users.SingleAsync(u => u.Sub == current.Sub, cancellationToken);
        }
    }
}
