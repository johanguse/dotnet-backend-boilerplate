using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Fiscal.Features;

public sealed record BrazilianState(string Code, string Name);

public static class ListBrazilianStates
{
    public static void MapListBrazilianStates(this RouteGroupBuilder fiscal) =>
        fiscal.MapGet("/brazilian-states", () => TypedResults.Ok(
            StateDirectory.StateCodes.Select((code, i) => new BrazilianState(code, StateDirectory.StateNames[i])).ToList()));
}
