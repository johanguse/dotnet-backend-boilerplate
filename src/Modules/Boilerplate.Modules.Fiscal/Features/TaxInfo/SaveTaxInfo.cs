using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Fiscal.Data;
using Boilerplate.Modules.Fiscal.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Fiscal.Features;

public sealed record TaxInfoRequest
{
    [Required, RegularExpression("^[A-Za-z]{2}$")] public required string Country { get; init; }
    public required bool IsBrazilian { get; init; }
    [MaxLength(20)] public string? CpfCnpj { get; init; }
    [MaxLength(50)] public string? Nif { get; init; }
    [Required, MaxLength(255)] public required string FullName { get; init; }
    [MaxLength(255)] public string? Address { get; init; }
    [MaxLength(20)] public string? Number { get; init; }
    [MaxLength(100)] public string? Complement { get; init; }
    [MaxLength(100)] public string? Neighborhood { get; init; }
    [MaxLength(100)] public string? City { get; init; }
    [MaxLength(10)] public string? CityCode { get; init; }
    [MaxLength(2)] public string? State { get; init; }
    [MaxLength(10)] public string? PostalCode { get; init; }
    [MaxLength(500)] public string? InternationalAddress { get; init; }
}

public static class SaveTaxInfo
{
    public static void MapSaveTaxInfo(this RouteGroupBuilder mine) =>
        mine.MapPost("/tax-info", HandleAsync);

    private static async Task<Results<Created<TaxInfoResponse>, Ok<TaxInfoResponse>>> HandleAsync(
        TaxInfoRequest request, FiscalDbContext db, AccountContext account, CancellationToken ct)
    {
        if (request.IsBrazilian && (string.IsNullOrWhiteSpace(request.CpfCnpj)
            || string.IsNullOrWhiteSpace(request.Address) || string.IsNullOrWhiteSpace(request.CityCode)))
        {
            throw ApiException.BadRequest("TAX_INFO_INCOMPLETE",
                "Brazilian customers must provide CPF/CNPJ and complete address");
        }

        var userId = account.Require().Id;
        var tax = await db.TaxInfos.FirstOrDefaultAsync(t => t.UserId == userId, ct);
        var created = tax is null;
        tax ??= new TaxInfo { UserId = userId, Country = request.Country, FullName = request.FullName };
        if (created)
        {
            db.TaxInfos.Add(tax);
        }

        tax.Country = request.Country.ToUpperInvariant();
        tax.IsBrazilian = request.IsBrazilian;
        tax.FullName = request.FullName;
        tax.CpfCnpj = request.CpfCnpj ?? tax.CpfCnpj;
        tax.Nif = request.Nif ?? tax.Nif;
        tax.Address = request.Address ?? tax.Address;
        tax.Number = request.Number ?? tax.Number;
        tax.Complement = request.Complement ?? tax.Complement;
        tax.Neighborhood = request.Neighborhood ?? tax.Neighborhood;
        tax.City = request.City ?? tax.City;
        tax.CityCode = request.CityCode ?? tax.CityCode;
        tax.State = request.State ?? tax.State;
        tax.PostalCode = request.PostalCode ?? tax.PostalCode;
        tax.InternationalAddress = request.InternationalAddress ?? tax.InternationalAddress;
        await db.SaveChangesAsync(ct);

        var response = TaxInfoResponse.From(tax);
        return created ? TypedResults.Created("/api/v1/fiscal/tax-info", response) : TypedResults.Ok(response);
    }
}
