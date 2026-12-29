using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Boilerplate.Api;
using Boilerplate.Api.Endpoints;
using Boilerplate.BuildingBlocks;
using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Auth;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.BuildingBlocks.Modules;
using Boilerplate.BuildingBlocks.Validation;
using Boilerplate.BuildingBlocks.Web;
using Boilerplate.Modules.Billing;
using Boilerplate.Modules.Fiscal;
using Boilerplate.Modules.Organizations;
using Boilerplate.Modules.Users;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Register new modules here.
IModule[] modules = [new UsersModule(), new OrganizationsModule(), new BillingModule(), new FiscalModule()];
foreach (var module in modules)
{
    module.AddServices(builder.Services, builder.Configuration);
}

builder.Services.AddPlatform();
builder.Services.AddKeycloakAuth();
builder.Services.AddValidation();
builder.Services.AddOptions<ChatOptions>().BindConfiguration(ChatOptions.Section);
builder.Services.AddHttpClient(ChatEndpoints.Client);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddApiForwardedHeaders(builder.Configuration);
builder.Services.AddApiProblemDetails();
builder.Services.AddApiRateLimiting();
builder.Services.AddHttpClient();
builder.Services.AddApiDocs();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.TypeInfoResolver = options.SerializerOptions.TypeInfoResolver!
        .WithAddedModifier(SnakeCaseJson.Apply);
});
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.AddCors(cors => cors.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders(RequestHeaders.CorrelationId)));
builder.AddTelemetry();

var app = builder.Build();

// Migrations and sample seeding are explicit release/dev steps, never part of normal startup.
var migrate = args.Contains("--migrate");
var seed = args.Contains("--seed");
if (migrate || seed)
{
    if (seed && !SeedGuard.CanSeed(app.Environment))
    {
        throw new InvalidOperationException(
            $"Refusing to run --seed in '{app.Environment.EnvironmentName}'. Allowed only in Development and Staging.");
    }

    if (migrate)
    {
        foreach (var module in modules)
        {
            await module.MigrateAsync(app.Services, CancellationToken.None);
        }
    }

    if (seed)
    {
        foreach (var module in modules)
        {
            await module.SeedAsync(app.Services, CancellationToken.None);
        }
    }

    return;
}

app.UseForwardedHeaders();
app.UseCorrelationId();
app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseExceptionHandler();
app.UseStatusCodePages(context => context.HttpContext.Response.StatusCode == StatusCodes.Status404NotFound
    ? context.HttpContext.WriteErrorAsync(StatusCodes.Status404NotFound, ErrorCodes.GeneralNotFound)
    : Task.CompletedTask);
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAccounts();
app.UseAuthorization();

if (app.Environment.IsDevelopment() || app.Environment.IsStaging())
{
    app.MapOpenApi();
    app.MapScalarApiReference("/docs");
}

app.MapGet("/", (IHostEnvironment environment) => TypedResults.Ok(new
{
    appName = environment.ApplicationName,
    version = typeof(Program).Assembly.GetName().Version?.ToString(3),
    environment = environment.EnvironmentName,
})).ExcludeFromDescription();
app.MapGroup("/health").MapHealthEndpoints().ExcludeFromDescription();

var api = app.MapGroup("/api/v1")
    .ProducesProblem(StatusCodes.Status401Unauthorized)
    .ProducesProblem(StatusCodes.Status403Forbidden);
api.MapGroup("/health").MapHealthEndpoints().WithTags("health");
api.MapMeEndpoints();
var uploads = api.MapGroup("/uploads").WithTags("uploads").RequireAuthorization();
uploads.MapPresignUpload();
uploads.MapCreateDownloadUrl();
uploads.MapUploadFile();
uploads.MapDeleteFile();
api.MapChatEndpoints();
foreach (var module in modules)
{
    module.MapEndpoints(api);
}

await app.RunAsync();

public partial class Program;
