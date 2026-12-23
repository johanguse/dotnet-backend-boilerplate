using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Fiscal.Data;
using Boilerplate.Modules.Fiscal.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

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

public sealed record TaxInfoResponse(
    int Id, int UserId, string Country, bool IsBrazilian, string? CpfCnpj, string? Nif, string FullName,
    string? Address, string? Number, string? Complement, string? Neighborhood, string? City, string? CityCode,
    string? State, string? PostalCode, string? InternationalAddress, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    public static TaxInfoResponse From(TaxInfo t) => new(
        t.Id, t.UserId, t.Country, t.IsBrazilian, t.CpfCnpj, t.Nif, t.FullName, t.Address, t.Number, t.Complement,
        t.Neighborhood, t.City, t.CityCode, t.State, t.PostalCode, t.InternationalAddress, t.CreatedAt, t.UpdatedAt);
}

public sealed record NfseResponse(
    int Id, int UserId, int TaxInfoId, string Reference, string? StripeSubscriptionId, string StripeInvoiceId,
    string TransactionType, string? NfseNumber, string Status, string ServiceDescription, string? ProductName,
    decimal ValueBrl, decimal OriginalAmount, string OriginalCurrency, decimal? ExchangeRate, decimal IssRate,
    decimal IssValue, string CustomerName, string CustomerEmail, string CustomerCountry, string? CustomerDocument,
    string? PdfUrl, string? XmlUrl, string? ErrorMessage, DateTimeOffset? IssuedAt, DateTimeOffset? CancelledAt,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    public static readonly Expression<Func<Nfse, NfseResponse>> Projection = n => new NfseResponse(
        n.Id, n.UserId, n.TaxInfoId, n.Reference, n.StripeSubscriptionId, n.StripeInvoiceId, n.TransactionType,
        n.NfseNumber, n.Status, n.ServiceDescription, n.ProductName, n.ValueBrl, n.OriginalAmount,
        n.OriginalCurrency, n.ExchangeRate, n.IssRate, n.IssValue, n.CustomerName, n.CustomerEmail,
        n.CustomerCountry, n.CustomerDocument, n.PdfUrl, n.XmlUrl, n.ErrorMessage, n.IssuedAt, n.CancelledAt,
        n.CreatedAt, n.UpdatedAt);
}

public sealed record NfseList(IReadOnlyList<NfseResponse> Items, int Total);

public sealed record FiscalWebhookPayload(
    string Event, string Reference, string Status, string? Nfse_number, string? Pdf_url, string? Xml_url,
    string? Error_message, string Timestamp);

public static class FiscalEndpoints
{
    private static readonly string[] StateCodes =
    [
        "AC", "AL", "AP", "AM", "BA", "CE", "DF", "ES", "GO", "MA", "MT", "MS", "MG", "PA",
        "PB", "PR", "PE", "PI", "RJ", "RN", "RS", "RO", "RR", "SC", "SP", "SE", "TO",
    ];

    private static readonly string[] StateNames =
    [
        "Acre", "Alagoas", "Amapá", "Amazonas", "Bahia", "Ceará", "Distrito Federal", "Espírito Santo", "Goiás",
        "Maranhão", "Mato Grosso", "Mato Grosso do Sul", "Minas Gerais", "Pará", "Paraíba", "Paraná",
        "Pernambuco", "Piauí", "Rio de Janeiro", "Rio Grande do Norte", "Rio Grande do Sul", "Rondônia",
        "Roraima", "Santa Catarina", "São Paulo", "Sergipe", "Tocantins",
    ];

    public static void MapFiscal(this RouteGroupBuilder fiscal)
    {
        fiscal.MapGet("/brazilian-states", () =>
            TypedResults.Ok(StateCodes.Select((code, i) => new { code, name = StateNames[i] }).ToList()));
        fiscal.MapGet("/brazilian-cities/{stateCode}", CitiesAsync);
        fiscal.MapGet("/validate-cpf-cnpj/{document}", Validate);
        fiscal.MapPost("/webhook", WebhookAsync);

        var mine = fiscal.MapGroup("").RequireAuthorization();
        mine.MapGet("/tax-info", GetTaxInfoAsync);
        mine.MapPost("/tax-info", SaveTaxInfoAsync);
        mine.MapGet("/nfse", ListAsync);
        mine.MapGet("/nfse/{id:int}", GetAsync);
    }

    private static async Task<IResult> CitiesAsync(string stateCode, IHttpClientFactory clients, CancellationToken ct)
    {
        var state = stateCode.ToUpperInvariant();
        if (!StateCodes.Contains(state))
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

    private static IResult Validate(string document)
    {
        var digits = new string([.. document.Where(char.IsAsciiDigit)]);
        if (digits.Length is not (11 or 14))
        {
            return TypedResults.Ok(new { valid = false, message = "Document must be 11 digits (CPF) or 14 digits (CNPJ)" });
        }

        var type = digits.Length == 11 ? "cpf" : "cnpj";
        if (digits.Distinct().Count() == 1)
        {
            return TypedResults.Ok(new { valid = false, type, message = "Invalid document" });
        }

        var formatted = type == "cpf"
            ? $"{digits[..3]}.{digits[3..6]}.{digits[6..9]}-{digits[9..]}"
            : $"{digits[..2]}.{digits[2..5]}.{digits[5..8]}/{digits[8..12]}-{digits[12..]}";
        return TypedResults.Ok(new { valid = true, type, formatted });
    }

    private static async Task<IResult> GetTaxInfoAsync(FiscalDbContext db, AccountContext account, CancellationToken ct)
    {
        var userId = account.Require().Id;
        var tax = await db.TaxInfos.AsNoTracking().FirstOrDefaultAsync(t => t.UserId == userId, ct)
            ?? throw ApiException.NotFound("TAX_INFO_NOT_FOUND", "Tax information not found");
        return TypedResults.Ok(TaxInfoResponse.From(tax));
    }

    private static async Task<IResult> SaveTaxInfoAsync(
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

    private static async Task<IResult> ListAsync(FiscalDbContext db, AccountContext account, CancellationToken ct)
    {
        var userId = account.Require().Id;
        var items = await db.Invoices.AsNoTracking().Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt).Select(NfseResponse.Projection).ToListAsync(ct);
        return TypedResults.Ok(new NfseList(items, items.Count));
    }

    private static async Task<IResult> GetAsync(int id, FiscalDbContext db, AccountContext account, CancellationToken ct)
    {
        var userId = account.Require().Id;
        // Someone else's document looks the same as a missing one.
        var record = await db.Invoices.AsNoTracking().Where(n => n.Id == id && n.UserId == userId)
            .Select(NfseResponse.Projection).FirstOrDefaultAsync(ct)
            ?? throw ApiException.NotFound("NFSE_NOT_FOUND", "NFS-e not found");
        return TypedResults.Ok(record);
    }

    private static async Task<IResult> WebhookAsync(
        HttpRequest request, FiscalDbContext db, IOptions<FiscalOptions> options, TimeProvider clock,
        CancellationToken ct)
    {
        using var reader = new StreamReader(request.Body);
        var body = await reader.ReadToEndAsync(ct);
        var secret = options.Value.WebhookSecret;
        var received = Encoding.UTF8.GetBytes(request.Headers["X-Fiscal-Signature"].ToString());
        if (string.IsNullOrEmpty(secret) || !CryptographicOperations.FixedTimeEquals(received, Encoding.UTF8.GetBytes(
                Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body))))))
        {
            throw new ApiException("WEBHOOK_INVALID_SIGNATURE", 401, "Invalid signature");
        }

        FiscalWebhookPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<FiscalWebhookPayload>(body, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            payload = null;
        }

        if (payload?.Reference is null || payload.Status is null)
        {
            throw ApiException.BadRequest(ErrorCodes.GeneralValidationError, "Invalid payload");
        }

        var record = await db.Invoices.FirstOrDefaultAsync(n => n.Reference == payload.Reference, ct);
        if (record is not null)
        {
            record.Status = payload.Status;
            if (payload.Status == "authorized")
            {
                record.IssuedAt = clock.GetUtcNow();
                record.NfseNumber = payload.Nfse_number ?? record.NfseNumber;
                record.PdfUrl = payload.Pdf_url ?? record.PdfUrl;
                record.XmlUrl = payload.Xml_url ?? record.XmlUrl;
                record.ErrorMessage = null;
            }
            else if (payload.Status == "error")
            {
                record.ErrorMessage = payload.Error_message ?? "Unknown error";
            }
            else if (payload.Status == "cancelled")
            {
                record.CancelledAt = clock.GetUtcNow();
            }

            await db.SaveChangesAsync(ct);
        }

        return TypedResults.Ok(new { received = true });
    }
}
