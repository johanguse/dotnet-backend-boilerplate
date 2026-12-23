using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Organizations.Data;
using Boilerplate.Modules.Organizations.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Features;

/// <summary>Payload for creating a project.</summary>
public sealed record CreateProjectRequest
{
    [Required, MaxLength(100)] public required string Name { get; init; }
    [MaxLength(2000)] public string? Description { get; init; }
    [Range(1, int.MaxValue)] public required int OrganizationId { get; init; }
}

/// <summary>Template for a new tenant feature: request, route, access check and handler in one file.</summary>
public static class CreateProject
{
    public static void MapCreateProject(this RouteGroupBuilder projects) =>
        projects.MapPost("/", HandleAsync)
            .WithName("projectsCreate")
            .WithSummary("Create a project")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

    private static async Task<Created<ProjectResponse>> HandleAsync(
        CreateProjectRequest request, OrganizationsDbContext db, AccountContext account,
        CancellationToken cancellationToken)
    {
        // Always check the caller's role in the target organization first.
        await db.RequireAsync(request.OrganizationId, account, OrgRole.Member, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Claim a slot atomically, so parallel requests cannot pass the limit together.
        var claimed = await db.Organizations
            .Where(o => o.Id == request.OrganizationId && o.ActiveProjects < o.MaxProjects)
            .ExecuteUpdateAsync(
                set => set.SetProperty(o => o.ActiveProjects, o => o.ActiveProjects + 1), cancellationToken);
        if (claimed == 0)
        {
            throw new ApiException(
                "PROJECT_LIMIT_REACHED", 403, "Project limit reached. Please upgrade your plan.");
        }

        var project = new Project
        {
            OrganizationId = request.OrganizationId,
            Name = request.Name.Trim(),
            Description = request.Description,
        };
        db.Projects.Add(project);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Created($"/api/v1/projects/{project.Id}", ProjectResponse.From(project));
    }
}
