using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

public static class ListOrganizations
{
    public static void MapListOrganizations(this RouteGroupBuilder organizations) =>
        organizations.MapGet("/", HandleAsync).WithName("organizationsList");

    private static async Task<Ok<Page<OrganizationResponse>>> HandleAsync(
        OrganizationsDbContext db, AccountContext account, CancellationToken cancellationToken,
        int? page = null, int? size = null)
    {
        var (number, take) = Paging.Normalize(page, size);
        var userId = account.Require().Id;
        var query = db.Organizations.AsNoTracking().Join(
            db.Members.Where(m => m.UserId == userId),
            o => o.Id, m => m.OrganizationId, (o, m) => new { Organization = o, m.Role });
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(r => r.Organization.CreatedAt).ThenByDescending(r => r.Organization.Id)
            .Skip((number - 1) * take).Take(take).ToListAsync(cancellationToken);
        return TypedResults.Ok(Paging.Of(
            rows.Select(r => OrganizationResponse.From(r.Organization, r.Role)).ToList(), total, number, take));
    }
}
