using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Fiscal.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Fiscal.Features;

public sealed record NfseList(IReadOnlyList<NfseResponse> Items, int Total);

public static class ListNfse
{
    public static void MapListNfse(this RouteGroupBuilder mine) =>
        mine.MapGet("/nfse", HandleAsync);

    private static async Task<Ok<NfseList>> HandleAsync(FiscalDbContext db, AccountContext account, CancellationToken ct)
    {
        var userId = account.Require().Id;
        var items = await db.Invoices.AsNoTracking().Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt).Select(NfseResponse.Projection).ToListAsync(ct);
        return TypedResults.Ok(new NfseList(items, items.Count));
    }
}
