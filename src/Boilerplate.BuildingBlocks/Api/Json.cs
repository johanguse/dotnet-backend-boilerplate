using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Boilerplate.BuildingBlocks.Api;

/// <summary>Marks a response whose JSON properties are snake_case, the contract the frontend expects.</summary>
public interface ISnakeCase;

public static class SnakeCaseJson
{
    public static void Apply(JsonTypeInfo type)
    {
        if (type.Kind != JsonTypeInfoKind.Object || !typeof(ISnakeCase).IsAssignableFrom(type.Type))
        {
            return;
        }

        foreach (var property in type.Properties)
        {
            property.Name = JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name);
        }
    }
}

public sealed record Page<T>(IReadOnlyList<T> Items, int Total, int PageNumber, int Size, int Pages)
{
    [System.Text.Json.Serialization.JsonPropertyName("page")]
    public int PageNumber { get; init; } = PageNumber;
}

public static class Paging
{
    public static (int Page, int Size) Normalize(int? page, int? size) =>
        (Math.Clamp(page ?? 1, 1, 1_000_000), Math.Clamp(size ?? 30, 1, 100));

    public static Page<T> Of<T>(IReadOnlyList<T> items, int total, int page, int size) =>
        new(items, total, page, size, (total + size - 1) / size);
}
