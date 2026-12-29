using System.Text.Json;
using Boilerplate.BuildingBlocks.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Fiscal.Features;

public static class ListBrazilianCities
{
    public static void MapListBrazilianCities(this RouteGroupBuilder fiscal) =>
        fiscal.MapGet("/brazilian-cities/{stateCode}", HandleAsync);

    private static async Task<IResult> HandleAsync(string stateCode, IHttpClientFactory clients, CancellationToken ct)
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
            return TypedResults.Ok(cities.EnumerateArray().Select(c => new
            {
                id = c.GetProperty("id").GetRawText(),
                name = c.GetProperty("nome").GetString(),
            }).ToList());
        }
        catch (HttpRequestException)
        {
            throw new ApiException("CITIES_UNAVAILABLE", 502, "Failed to fetch cities");
        }
    }
}
