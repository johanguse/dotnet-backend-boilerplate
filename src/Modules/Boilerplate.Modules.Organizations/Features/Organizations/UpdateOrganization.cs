using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

public sealed record UpdateOrganizationRequest
{
    [MinLength(1), MaxLength(100)] public string? Name { get; init; }
    [MaxLength(2000)] public string? Description { get; init; }
}

public static class UpdateOrganization
{
    public static void MapUpdateOrganization(this RouteGroupBuilder organizations) =>
        organizations.MapPut("/{id:int}", HandleAsync).WithName("organizationsUpdate");

    private static async Task<Ok<OrganizationResponse>> HandleAsync(
        int id, UpdateOrganizationRequest request, OrganizationsDbContext db, AccountContext account,
        CancellationToken cancellationToken)
    {
        var role = await db.RequireAsync(id, account, OrgRole.Admin, cancellationToken);
        var organization = await db.Organizations.SingleAsync(o => o.Id == id, cancellationToken);
        organization.Name = request.Name?.Trim() ?? organization.Name;
        organization.Description = request.Description ?? organization.Description;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(OrganizationResponse.From(organization, role));
    }
}
