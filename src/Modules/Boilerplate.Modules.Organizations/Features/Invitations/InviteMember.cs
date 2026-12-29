using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Cryptography;
using Boilerplate.BuildingBlocks;
using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Email;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Organizations.Data;
using Boilerplate.Modules.Organizations.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Boilerplate.Modules.Organizations.Features;

public sealed record InviteMemberRequest
{
    [Required, EmailAddress, MaxLength(255)] public required string Email { get; init; }
    [AllowedValues("admin", "member", "viewer")] public string Role { get; init; } = "member";
    [MaxLength(500)] public string? Message { get; init; }
}

public sealed record InvitationResponse(
    int Id, string Email, string Role, string Status, DateTimeOffset CreatedAt, bool EmailSent) : ISnakeCase;

public static class InviteMember
{
    public static void MapInviteMember(this RouteGroupBuilder organizations) =>
        organizations.MapPost("/{id:int}/invite", HandleAsync).WithName("organizationsInvite");

    private static EmailMessage Message(
        string to, string inviter, string organization, string link, string? note)
    {
        static string E(string value) => WebUtility.HtmlEncode(value);
        var quoted = string.IsNullOrWhiteSpace(note) ? "" : $"<blockquote>{E(note)}</blockquote>";
        return new EmailMessage(
            to,
            $"You've been invited to join {organization}",
            $"<p>{E(inviter)} has invited you to join <strong>{E(organization)}</strong>.</p>{quoted}"
            + $"<p><a href=\"{E(link)}\">Accept invitation</a></p><p>This invitation expires in 7 days.</p>",
            $"{inviter} invited you to join {organization}. Accept the invitation: {link}");
    }

    private static async Task<Ok<InvitationResponse>> HandleAsync(
        int id, InviteMemberRequest request, OrganizationsDbContext db, AccountContext account,
        IUserDirectory users, IEmailSender email, IOptions<FrontendOptions> frontend, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        await db.RequireAsync(id, account, OrgRole.Admin, cancellationToken);
        var inviter = account.Require();
        var address = request.Email.Trim().ToLowerInvariant();

        if (await users.FindByEmailAsync(address, cancellationToken) is { } invitee
            && await db.Members.AnyAsync(m => m.OrganizationId == id && m.UserId == invitee.Id, cancellationToken))
        {
            throw ApiException.BadRequest("MEMBER_ALREADY_EXISTS", "User is already a member");
        }

        var now = clock.GetUtcNow();
        if (await db.Invitations.AnyAsync(
                i => i.OrganizationId == id && i.Email == address && i.Status == "pending" && i.ExpiresAt > now,
                cancellationToken))
        {
            throw ApiException.BadRequest("INVITATION_ALREADY_SENT", "Invitation already sent");
        }

        var organization = await db.Organizations.AsNoTracking().SingleAsync(o => o.Id == id, cancellationToken);
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var invitation = new Invitation
        {
            OrganizationId = id,
            InvitedById = inviter.Id,
            Email = address,
            Role = Enum.Parse<OrgRole>(request.Role, ignoreCase: true),
            TokenHash = InvitationToken.Hash(token),
            ExpiresAt = now.AddDays(7),
        };
        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(cancellationToken);

        var sent = await email.SendAsync(
            Message(address, inviter.DisplayName, organization.Name,
                frontend.Value.Link($"/invitations/accept?token={token}"), request.Message),
            cancellationToken);
        if (!sent)
        {
            // Let the inviter retry instead of being told it was already sent.
            db.Invitations.Remove(invitation);
            await db.SaveChangesAsync(cancellationToken);
            throw new ApiException("INVITATION_NOT_SENT", 502, "The invitation email could not be sent");
        }

        return TypedResults.Ok(new InvitationResponse(
            invitation.Id, invitation.Email, invitation.Role.Name(), invitation.Status, invitation.CreatedAt, sent));
    }
}
