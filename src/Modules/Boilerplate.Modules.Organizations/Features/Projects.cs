using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks.Api;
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

public sealed record UpdateProjectRequest
{
    [MinLength(1), MaxLength(100)] public string? Name { get; init; }
    [MaxLength(2000)] public string? Description { get; init; }
}

public static class Projects
{
    public static void MapProjects(this RouteGroupBuilder projects)
    {
        projects.MapGet("/", ListAsync).WithName("projectsList");
        projects.MapGet("/{id:int}", GetAsync).WithName("projectsGet");
        projects.MapPut("/{id:int}", UpdateAsync).WithName("projectsUpdate");
        projects.MapDelete("/{id:int}", DeleteAsync).WithName("projectsDelete");
    }

    private static async Task<Ok<Page<ProjectResponse>>> ListAsync(
        OrganizationsDbContext db, CancellationToken cancellationToken,
        int? page = null, int? size = null, int? organizationId = null)
    {
        var (number, take) = Paging.Normalize(page, size);
        // The tenant query filter limits this to the caller's organizations.
        var query = db.Projects.AsNoTracking();
        if (organizationId is not null)
        {
            query = query.Where(p => p.OrganizationId == organizationId);
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            .Skip((number - 1) * take).Take(take)
            .Join(db.Organizations, p => p.OrganizationId, o => o.Id,
                (p, o) => new { Project = p, Organization = new OrganizationRef(o.Id, o.Name, o.Slug) })
            .ToListAsync(cancellationToken);
        var items = rows.OrderByDescending(r => r.Project.CreatedAt).ThenByDescending(r => r.Project.Id)
            .Select(r => ProjectResponse.From(r.Project, r.Organization)).ToList();
        return TypedResults.Ok(Paging.Of(items, total, number, take));
    }

    private static async Task<Ok<ProjectResponse>> GetAsync(
        int id, OrganizationsDbContext db, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw NotFound();
        var organization = await db.Organizations.AsNoTracking().Where(o => o.Id == project.OrganizationId)
            .Select(o => new OrganizationRef(o.Id, o.Name, o.Slug)).SingleAsync(cancellationToken);
        return TypedResults.Ok(ProjectResponse.From(project, organization));
    }

    private static async Task<Ok<ProjectResponse>> UpdateAsync(
        int id, UpdateProjectRequest request, OrganizationsDbContext db, AccountContext account,
        CancellationToken cancellationToken)
    {
        var project = await FindForWriteAsync(db, id, account, cancellationToken);
        project.Name = request.Name?.Trim() ?? project.Name;
        project.Description = request.Description ?? project.Description;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ProjectResponse.From(project));
    }

    private static async Task<IResult> DeleteAsync(
        int id, OrganizationsDbContext db, AccountContext account, CancellationToken cancellationToken)
    {
        var project = await FindForWriteAsync(db, id, account, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Projects.Remove(project);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw NotFound();
        }

        await db.Organizations.Where(o => o.Id == project.OrganizationId && o.ActiveProjects > 0)
            .ExecuteUpdateAsync(
                set => set.SetProperty(o => o.ActiveProjects, o => o.ActiveProjects - 1), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(new { success = true });
    }

    private static async Task<Project> FindForWriteAsync(
        OrganizationsDbContext db, int id, AccountContext account, CancellationToken cancellationToken)
    {
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == id, cancellationToken) ?? throw NotFound();
        await db.RequireAsync(project.OrganizationId, account, OrgRole.Member, cancellationToken);
        return project;
    }

    private static ApiException NotFound() => ApiException.NotFound("PROJECT_NOT_FOUND", "Project not found");
}
