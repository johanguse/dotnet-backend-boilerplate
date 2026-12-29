using Boilerplate.BuildingBlocks.Storage;

namespace Boilerplate.Modules.Organizations.Features;

internal static class OrganizationLogo
{
    public static Task RemoveAsync(IFileStorage storage, string? url, CancellationToken cancellationToken) =>
        url is not null && storage.KeyFromUrl(url) is { } key && key.StartsWith("org-logos/", StringComparison.Ordinal)
            ? storage.DeleteAsync(key, cancellationToken)
            : Task.CompletedTask;
}
