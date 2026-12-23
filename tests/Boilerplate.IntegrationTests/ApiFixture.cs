using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Boilerplate.BuildingBlocks.Email;
using Boilerplate.BuildingBlocks.Modules;
using Boilerplate.BuildingBlocks.Storage;
using Boilerplate.Modules.Billing;
using Boilerplate.Modules.Billing.Features;
using Boilerplate.Modules.Fiscal;
using Boilerplate.Modules.Organizations;
using Boilerplate.Modules.Users;
using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.Keycloak;
using Testcontainers.PostgreSql;

namespace Boilerplate.IntegrationTests;

/// <summary>Real PostgreSQL and Keycloak, seeded from the same realm file used locally.</summary>
public sealed class ApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17-alpine").Build();

    private readonly KeycloakContainer _keycloak = new KeycloakBuilder("quay.io/keycloak/keycloak:26.5")
        .WithResourceMapping(
            FilePath.Of(Path.Combine(AppContext.BaseDirectory, "realm.json")),
            DirectoryPath.Of("/opt/keycloak/data/import/"))
        .WithCommand("--import-realm")
        .Build();

    public const string StripeSecret = "whsec_test";
    public const string FiscalSecret = "fiscal_test";

    public FakeStorage Storage { get; } = new();
    public FakeEmail Email { get; } = new();
    public FakeStripe Stripe { get; } = new();
    public FakeInternet Internet { get; } = new();

    private string Realm => new Uri(new Uri(_keycloak.GetBaseAddress()), "realms/boilerplate").ToString();

    async Task IAsyncLifetime.InitializeAsync()
    {
        await Task.WhenAll(_database.StartAsync(), _keycloak.StartAsync());
        IModule[] modules = [new UsersModule(), new OrganizationsModule(), new BillingModule(), new FiscalModule()];
        foreach (var module in modules)
        {
            await module.MigrateAsync(Services, CancellationToken.None);
        }
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await _database.DisposeAsync();
        await _keycloak.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Database", _database.GetConnectionString());
        builder.UseSetting("Keycloak:Authority", Realm);
        builder.UseSetting("Keycloak:ClientId", "boilerplate-api");
        builder.UseSetting("Keycloak:RequireHttpsMetadata", "false");
        builder.UseSetting("RateLimit:PermitPerMinute", "10000");
        builder.UseSetting("Stripe:WebhookSecret", StripeSecret);
        foreach (var plan in new[] { "pro", "business" })
        {
            builder.UseSetting($"Stripe:Prices:{plan}:Monthly", $"price_{plan}_monthly");
            builder.UseSetting($"Stripe:Prices:{plan}:Yearly", $"price_{plan}_yearly");
        }

        builder.UseSetting("Fiscal:Enabled", "true");
        builder.UseSetting("Fiscal:IssueOnPayment", "true");
        builder.UseSetting("Fiscal:WebhookSecret", FiscalSecret);
        builder.UseSetting("Chat:ApiKey", "test-key");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IFileStorage>(Storage);
            services.AddSingleton<IEmailSender>(Email);
            services.AddSingleton<IStripeGateway>(Stripe);
            foreach (var client in new[] { "openrouter", "ibge", "FiscalNacionalClient", "PtaxClient" })
            {
                services.AddHttpClient(client).ConfigurePrimaryHttpMessageHandler(() => Internet);
            }
        });
    }

    /// <summary>A client authenticated as a realm user (password equals username).</summary>
    public async Task<HttpClient> ClientForAsync(string username)
    {
        using var http = new HttpClient();
        using var response = await http.PostAsync($"{Realm}/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["client_id"] = "boilerplate-web",
                ["username"] = username,
                ["password"] = username,
            }));
        response.EnsureSuccessStatusCode();
        var token = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("access_token").GetString();

        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
