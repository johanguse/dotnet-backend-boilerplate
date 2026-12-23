namespace Boilerplate.BuildingBlocks.Persistence;

public enum AuditAction
{
    Insert,
    Update,
    Delete,
}

public sealed class AuditLog
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OperationId { get; init; }
    public required string TableName { get; init; }
    public required string EntityId { get; init; }
    public AuditAction Action { get; init; }
    public string? Before { get; init; }
    public string? Now { get; init; }
    public string? UserId { get; init; }
    public string? Username { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
