using System.Text.Json;
using Boilerplate.BuildingBlocks.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Fiscal.Features;

public sealed record BrazilianCity(string Id, string? Name);

public static class ListBrazilianCities
{
    public static void MapListBrazilianCities(this RouteGroupBuilder fiscal) =>
        fiscal.MapGet("/brazilian-cities/{stateCode}", HandleAsync);

    private static async Task<Ok<List<BrazilianCity>>> HandleAsync(string stateCode, IHttpClientFactory clients, CancellationToken ct)
    {
        var state = stateCode.ToUpperInvariant();
        if (!StateDirectory.StateCodes.Contains(state))
        {
            throw ApiException.NotFound("STATE_NOT_FOUND", "Unknown state code");
        }

        try
        {
            using var client = clients.CreateClient("ibge");
            var cities = await client.GetFromJsonAsync<JsonElement>(
                $"https://servicodados.ibge.gov.br/api/v1/localidades/estados/{state}/municipios", ct);
            return TypedResults.Ok(cities.EnumerateArray()
                .Select(c => new BrazilianCity(c.GetProperty("id").GetRawText(), c.GetProperty("nome").GetString())).ToList());
        }
        catch (HttpRequestException)
        {
            throw new ApiException("CITIES_UNAVAILABLE", 502, "Failed to fetch cities");
        }
    }
}
