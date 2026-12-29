using System.Globalization;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;

namespace Boilerplate.Api.Endpoints;

internal static class UploadRules
{
    public static readonly string[] Folders = ["avatars", "logos", "attachments", "documents"];

    /// <summary>
    /// Keys are {folder}/{ownerId}/{file}. A user reaches their own files; organization logos belong
    /// to the organization; superusers reach everything.
    /// </summary>
    public static async Task EnsureAccessAsync(
        string key, Account user, IOrganizationDirectory organizations, bool write, CancellationToken ct)
    {
        var parts = key.Split('/');
        if (parts.Length == 3 && parts.All(p => p.Length > 0 && p is not ("." or ".."))
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var owner))
        {
            if (parts[0] == "org-logos")
            {
                var role = await organizations.GetRoleAsync(owner, user.Id, ct);
                if (role >= (write ? OrgRole.Admin : OrgRole.Viewer))
                {
                    return;
                }
            }
            else if (Folders.Contains(parts[0]) && owner == user.Id)
            {
                return;
            }
        }

        if (!user.IsSuperuser)
        {
            throw ApiException.Forbidden("Access denied");
        }
    }
}
