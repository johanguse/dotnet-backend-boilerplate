using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Modules;
using Boilerplate.BuildingBlocks.Persistence;
using Boilerplate.Modules.Fiscal.Data;
using Boilerplate.Modules.Fiscal.Features;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Boilerplate.Modules.Fiscal;

/// <summary>Brazilian tax information and NFS-e. Routes exist only when Fiscal:Enabled is true.</summary>
public sealed class FiscalModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<FiscalDbContext>(configuration, FiscalDbContext.Schema);
        services.AddOptions<FiscalOptions>().BindConfiguration(FiscalOptions.Section);
        services.AddHttpClient<FiscalNacionalClient>();
        services.AddHttpClient<PtaxClient>();
        services.AddHttpClient("ibge");
        services.AddScoped<IPaymentListener, NfseIssuer>();
        services.AddValidation();
    }

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        if (routes.ServiceProvider.GetRequiredService<IOptions<FiscalOptions>>().Value.Enabled)
        {
            var fiscal = routes.MapGroup("/fiscal").WithTags("fiscal");
            fiscal.MapListBrazilianStates();
            fiscal.MapListBrazilianCities();
            fiscal.MapValidateDocument();
            fiscal.MapReceiveFiscalWebhook();

            var mine = fiscal.MapGroup("").RequireAuthorization();
            mine.MapGetTaxInfo();
            mine.MapSaveTaxInfo();
            mine.MapListNfse();
            mine.MapGetNfse();
        }
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FiscalDbContext>().Database.MigrateAsync(cancellationToken);
    }
}
