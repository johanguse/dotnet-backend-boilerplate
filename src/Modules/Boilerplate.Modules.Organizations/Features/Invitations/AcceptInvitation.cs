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

public sealed record AcceptInvitationRequest
{
    [Required, MaxLength(128)] public required string Token { get; init; }
}

public sealed record AcceptedInvitation(int OrganizationId, string Role) : ISnakeCase;

public static class AcceptInvitation
{
    public static void MapAcceptInvitation(this RouteGroupBuilder invitations) =>
        invitations.MapPost("/accept", HandleAsync).WithName("invitationsAccept");

    private static async Task<Ok<AcceptedInvitation>> HandleAsync(
        AcceptInvitationRequest request, OrganizationsDbContext db, AccountContext account, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var user = account.Require();
        var hash = InvitationToken.Hash(request.Token);
        var invitation = await db.Invitations.FirstOrDefaultAsync(i => i.TokenHash == hash, cancellationToken);
        // The link alone is not enough: it must be used by the verified owner of the invited address.
        if (invitation is null || invitation.Status != "pending" || invitation.ExpiresAt <= clock.GetUtcNow()
            || !user.EmailVerified || !string.Equals(user.Email, invitation.Email, StringComparison.OrdinalIgnoreCase))
        {
            throw ApiException.NotFound("INVITATION_NOT_FOUND", "Invitation not found or no longer valid");
        }

        invitation.Status = "accepted";
        if (!await db.Members.AnyAsync(
                m => m.OrganizationId == invitation.OrganizationId && m.UserId == user.Id, cancellationToken))
        {
            db.Members.Add(new Member
            {
                OrganizationId = invitation.OrganizationId,
                UserId = user.Id,
                Role = invitation.Role,
            });
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw ApiException.Conflict("INVITATION_ALREADY_USED", "Invitation was already used");
        }

        return TypedResults.Ok(new AcceptedInvitation(invitation.OrganizationId, invitation.Role.Name()));
    }
}
