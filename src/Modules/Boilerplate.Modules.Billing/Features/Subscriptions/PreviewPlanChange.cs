using Boilerplate.Modules.Billing.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Billing.Features;

public static class PreviewPlanChange
{
    public static void MapPreviewPlanChange(this RouteGroupBuilder organization) =>
        organization.MapPost("/change-plan/preview", HandleAsync);

    private static async Task<Ok<PreviewResponse>> HandleAsync(
        int organizationId, PlanChangeRequest request, BillingDbContext db, BillingAccess access,
        IStripeGateway stripe, TimeProvider clock, CancellationToken ct)
    {
        var change = await PlanChanges.ComputeAsync(organizationId, request, db, access, stripe, clock, ct);
        return TypedResults.Ok(new PreviewResponse(change.Kind, change.ChargeToday, change.EffectiveAt));
    }
}
