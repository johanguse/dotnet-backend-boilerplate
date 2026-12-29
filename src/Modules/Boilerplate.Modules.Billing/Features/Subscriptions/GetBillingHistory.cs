using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Billing.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Billing.Features;

public static class GetBillingHistory
{
    public static void MapGetBillingHistory(this RouteGroupBuilder organization) =>
        organization.MapGet("/billing-history", HandleAsync);

    private static async Task<Ok<Page<BillingRecordResponse>>> HandleAsync(
        int organizationId, BillingDbContext db, BillingAccess access, CancellationToken ct,
        int? page = null, int? size = null)
    {
        await access.RequireAsync(organizationId, OrgRole.Admin, ct);
        var (number, take) = Paging.Normalize(page, size);
        var query = db.History.AsNoTracking().Where(h => db.Subscriptions.Any(
            s => s.Id == h.SubscriptionId && s.OrganizationId == organizationId));
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(h => h.InvoiceDate).ThenByDescending(h => h.Id)
            .Skip((number - 1) * take).Take(take)
            .Select(h => new BillingRecordResponse(h.Id, h.SubscriptionId, h.StripeInvoiceId, h.Amount, h.Currency,
                h.Status, h.InvoiceDate, h.PaidAt, h.InvoiceUrl, h.InvoicePdf, h.Description))
            .ToListAsync(ct);
        return TypedResults.Ok(Paging.Of(items, total, number, take));
    }
}
