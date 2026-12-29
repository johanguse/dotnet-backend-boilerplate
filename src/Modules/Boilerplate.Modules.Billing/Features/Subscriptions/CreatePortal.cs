using Boilerplate.BuildingBlocks;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Billing.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Boilerplate.Modules.Billing.Features;

public static class CreatePortal
{
    public static void MapCreatePortal(this RouteGroupBuilder organization) =>
        organization.MapPost("/portal", HandleAsync);

    private static async Task<Ok<PortalResponse>> HandleAsync(
        int organizationId, BillingDbContext db, BillingAccess access, IStripeGateway stripe,
        IOptions<FrontendOptions> frontend, CancellationToken ct,
        [Microsoft.AspNetCore.Mvc.FromQuery(Name = "return_url")] string? returnUrl = null)
    {
        await access.RequireAsync(organizationId, OrgRole.Admin, ct);
        var customer = await db.Subscriptions.AsNoTracking().Where(s => s.OrganizationId == organizationId)
            .Select(s => s.StripeCustomerId).FirstOrDefaultAsync(ct)
            ?? throw SubscriptionErrors.NotFound();
        var target = returnUrl is not null && frontend.Value.Owns(returnUrl)
            ? returnUrl
            : frontend.Value.Link("/settings/billing");
        return TypedResults.Ok(new PortalResponse(await stripe.CreatePortalAsync(customer, target, ct)));
    }
}
