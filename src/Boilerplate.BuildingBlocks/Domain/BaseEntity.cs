namespace Boilerplate.BuildingBlocks.Domain;

/// <summary>Audited entity. Ids are assigned client-side (hi-lo), so audit rows can reference them.</summary>
public abstract class BaseEntity
{
    public int Id { get; init; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
