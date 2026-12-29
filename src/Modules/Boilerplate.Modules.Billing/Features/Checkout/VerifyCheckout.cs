using System.Text.Json.Serialization;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Billing.Features;

public sealed record VerifyCheckoutRequest
{
    public string? SessionId { get; init; }
    [JsonPropertyName("session_id")] public string? SessionIdSnake { get; init; }
}

public static class VerifyCheckout
{
    public static void MapVerifyCheckout(this RouteGroupBuilder organization) =>
        organization.MapPost("/verify-checkout", HandleAsync);

    private static async Task<Ok<VerifyResponse>> HandleAsync(
        int organizationId, VerifyCheckoutRequest request, IServiceProvider services, IStripeGateway stripe,
        BillingAccess access, CancellationToken ct)
    {
        await access.RequireAsync(organizationId, OrgRole.Admin, ct);
        var sessionId = request.SessionIdSnake ?? request.SessionId
            ?? throw ApiException.BadRequest("SESSION_ID_REQUIRED", "session_id is required");
        var session = await stripe.GetCheckoutAsync(sessionId, ct);
        if (session.Mode != "subscription" || session.Status != "complete" || session.SubscriptionId is null)
        {
            throw ApiException.Conflict("CHECKOUT_NOT_COMPLETE", "Checkout session is not complete");
        }

        if (session.Metadata?.GetValueOrDefault("organization_id") != $"{organizationId}")
        {
            throw ApiException.Forbidden("Checkout session does not belong to this organization");
        }

        var events = (StripeEvents)services.GetService(typeof(StripeEvents))!;
        var plan = await events.CompleteCheckoutAsync(session, ct);
        return TypedResults.Ok(new VerifyResponse(true, plan, session.Id));
    }
}
