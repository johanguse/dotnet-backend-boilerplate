using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Organizations.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Organizations.Features;

public sealed record UpdateProjectRequest
{
    [MinLength(1), MaxLength(100)] public string? Name { get; init; }
    [MaxLength(2000)] public string? Description { get; init; }
}

public static class UpdateProject
{
    public static void MapUpdateProject(this RouteGroupBuilder projects) =>
        projects.MapPut("/{id:int}", HandleAsync).WithName("projectsUpdate");

    private static async Task<Ok<ProjectResponse>> HandleAsync(
        int id, UpdateProjectRequest request, OrganizationsDbContext db, AccountContext account,
        CancellationToken cancellationToken)
    {
        var project = await ProjectAccess.FindForWriteAsync(db, id, account, cancellationToken);
        project.Name = request.Name?.Trim() ?? project.Name;
        project.Description = request.Description ?? project.Description;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ProjectResponse.From(project));
    }
}
