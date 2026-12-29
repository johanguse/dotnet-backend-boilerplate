using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Fiscal.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Fiscal.Features;

public static class GetNfse
{
    public static void MapGetNfse(this RouteGroupBuilder mine) =>
        mine.MapGet("/nfse/{id:int}", HandleAsync);

    private static async Task<Ok<NfseResponse>> HandleAsync(int id, FiscalDbContext db, AccountContext account, CancellationToken ct)
    {
        var userId = account.Require().Id;
        // Someone else's document looks the same as a missing one.
        var record = await db.Invoices.AsNoTracking().Where(n => n.Id == id && n.UserId == userId)
            .Select(NfseResponse.Projection).FirstOrDefaultAsync(ct)
            ?? throw ApiException.NotFound("NFSE_NOT_FOUND", "NFS-e not found");
        return TypedResults.Ok(record);
    }
}
