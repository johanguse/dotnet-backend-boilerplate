using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Fiscal.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Fiscal.Features;

public static class GetTaxInfo
{
    public static void MapGetTaxInfo(this RouteGroupBuilder mine) =>
        mine.MapGet("/tax-info", HandleAsync);

    private static async Task<Ok<TaxInfoResponse>> HandleAsync(FiscalDbContext db, AccountContext account, CancellationToken ct)
    {
        var userId = account.Require().Id;
        var tax = await db.TaxInfos.AsNoTracking().FirstOrDefaultAsync(t => t.UserId == userId, ct)
            ?? throw ApiException.NotFound("TAX_INFO_NOT_FOUND", "Tax information not found");
        return TypedResults.Ok(TaxInfoResponse.From(tax));
    }
}
