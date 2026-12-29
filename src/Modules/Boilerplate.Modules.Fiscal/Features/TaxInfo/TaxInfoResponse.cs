using Boilerplate.Modules.Fiscal.Domain;

namespace Boilerplate.Modules.Fiscal.Features;

public sealed record TaxInfoResponse(
    int Id, int UserId, string Country, bool IsBrazilian, string? CpfCnpj, string? Nif, string FullName,
    string? Address, string? Number, string? Complement, string? Neighborhood, string? City, string? CityCode,
    string? State, string? PostalCode, string? InternationalAddress, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    public static TaxInfoResponse From(TaxInfo t) => new(
        t.Id, t.UserId, t.Country, t.IsBrazilian, t.CpfCnpj, t.Nif, t.FullName, t.Address, t.Number, t.Complement,
        t.Neighborhood, t.City, t.CityCode, t.State, t.PostalCode, t.InternationalAddress, t.CreatedAt, t.UpdatedAt);
}
