using System.Text.Json;
using Boilerplate.BuildingBlocks.Auth;
using Boilerplate.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Boilerplate.BuildingBlocks.Persistence;

/// <summary>
/// Stamps timestamps and versions, and writes one audit row per changed entity.
/// Bulk operations (ExecuteUpdate/ExecuteDelete) bypass this.
/// </summary>
public sealed class AuditInterceptor(ICurrentUserAccessor currentUser, TimeProvider clock) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context!);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result) =>
        throw new NotSupportedException("Use SaveChangesAsync.");

    private void Apply(DbContext context)
    {
        var now = clock.GetUtcNow();
        var operationId = Guid.CreateVersion7();
        var entries = context.ChangeTracker.Entries<BaseEntity>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        foreach (var entry in entries)
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.UpdatedAt = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }

            context.Add(new AuditLog
            {
                OperationId = operationId,
                TableName = entry.Metadata.GetTableName()!,
                EntityId = entry.Entity.Id.ToString(),
                Action = entry.State switch
                {
                    EntityState.Added => AuditAction.Insert,
                    EntityState.Deleted => AuditAction.Delete,
                    _ => AuditAction.Update,
                },
                Before = entry.State == EntityState.Added ? null : Snapshot(entry, p => p.OriginalValue),
                Now = entry.State == EntityState.Deleted ? null : Snapshot(entry, p => p.CurrentValue),
                UserId = currentUser.User?.Sub,
                Username = currentUser.User?.Username,
                CreatedAt = now,
            });
        }
    }

    private static string Snapshot(EntityEntry entry, Func<PropertyEntry, object?> value) =>
        JsonSerializer.Serialize(
            entry.Properties.ToDictionary(p => JsonNamingPolicy.CamelCase.ConvertName(p.Metadata.Name), value));
}
