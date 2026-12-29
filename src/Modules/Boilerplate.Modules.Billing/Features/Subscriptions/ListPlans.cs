using Boilerplate.Modules.Billing.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Billing.Features;

public static class ListPlans
{
    public static void MapListPlans(this RouteGroupBuilder subscriptions) =>
        subscriptions.MapGet("/plans", async (BillingDbContext db, CancellationToken ct) =>
        {
            var plans = await db.Plans.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.SortOrder)
                .ToListAsync(ct);
            return TypedResults.Ok(plans.Select(PlanResponse.From).ToList());
        }).AllowAnonymous();
}
