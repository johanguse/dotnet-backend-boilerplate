using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Fiscal.Data;
using Boilerplate.Modules.Fiscal.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Boilerplate.Modules.Fiscal.Features;

internal sealed record NfseResult(string? Referencia, string? Status, string? NumeroNfse, string? UrlPdf, string? UrlXml);

internal sealed class FiscalNacionalClient(HttpClient http, IOptions<FiscalOptions> options)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public async Task<NfseResult> CreateAsync(object payload, CancellationToken ct)
    {
        var fiscal = options.Value;
        var host = fiscal.Production ? "api" : "sandbox";
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{host}.fiscalnacional.com.br/v1/nfse")
        {
            Content = JsonContent.Create(payload, options: Json),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", fiscal.ApiKey);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<NfseResult>(Json, ct)
            ?? throw new HttpRequestException("Empty response from Fiscal Nacional");
    }
}

/// <summary>Official BRL selling rate from Banco Central do Brasil.</summary>
internal sealed class PtaxClient(HttpClient http, TimeProvider clock)
{
    public async Task<decimal> GetRateAsync(string currency, CancellationToken ct)
    {
        if (currency.Length != 3 || !currency.All(char.IsAsciiLetterUpper))
        {
            throw new InvalidOperationException("Unsupported currency");
        }

        var today = clock.GetUtcNow();
        static string Date(DateTimeOffset value) => value.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture);
        var url = "https://olinda.bcb.gov.br/olinda/servico/PTAX/versao/v1/odata/"
            + "CotacaoMoedaPeriodo(moeda=@moeda,dataInicial=@dataInicial,dataFinalCotacao=@dataFinalCotacao)"
            + $"?@moeda='{currency}'&@dataInicial='{Date(today.AddDays(-7))}'&@dataFinalCotacao='{Date(today)}'&$format=json";
        var body = await http.GetFromJsonAsync<JsonElement>(url, ct);
        var quotes = body.GetProperty("value");
        return quotes.GetArrayLength() > 0
            ? quotes[quotes.GetArrayLength() - 1].GetProperty("cotacaoVenda").GetDecimal()
            : throw new InvalidOperationException($"No PTAX quote for {currency}");
    }
}

/// <summary>Turns a paid invoice into an NFS-e, at most once per invoice.</summary>
internal sealed class NfseIssuer(
    FiscalDbContext db,
    FiscalNacionalClient client,
    PtaxClient ptax,
    IOptions<FiscalOptions> options,
    ILogger<NfseIssuer> logger) : IPaymentListener
{
    public bool Enabled => options.Value is { Enabled: true, IssueOnPayment: true };

    public async Task OnInvoicePaidAsync(PaidInvoice invoice, CancellationToken ct)
    {
        var tax = await db.TaxInfos.AsNoTracking().FirstOrDefaultAsync(t => t.UserId == invoice.UserId, ct);
        if (tax is null)
        {
            logger.LogWarning("No tax information for user {UserId}; no NFS-e for {Invoice}",
                invoice.UserId, invoice.InvoiceId);
            return;
        }

        if (await db.Invoices.AnyAsync(n => n.StripeInvoiceId == invoice.InvoiceId, ct))
        {
            return;
        }

        // No guessed exchange rates: if neither source answers, this throws and Stripe redelivers.
        decimal value;
        decimal? rate = null;
        if (invoice.Currency == "BRL")
        {
            value = invoice.Amount;
        }
        else if (invoice.SettledAmountBrl is { } settled)
        {
            value = settled;
            rate = Math.Round(settled / invoice.Amount, 6);
        }
        else
        {
            rate = await ptax.GetRateAsync(invoice.Currency, ct);
            value = Math.Round(invoice.Amount * rate.Value, 2);
        }

        var company = options.Value.Company;
        var description = string.Create(CultureInfo.InvariantCulture,
            $"Serviço: {invoice.PlanName}\nValor Original: {invoice.Amount:F2} {invoice.Currency}")
            + (rate is null ? "" : string.Create(CultureInfo.InvariantCulture, $"\nTaxa de Câmbio: {rate:F4}"));
        var record = new Nfse
        {
            UserId = invoice.UserId,
            TaxInfoId = tax.Id,
            // One per invoice, so renewals never collide.
            Reference = $"user_{invoice.UserId}_inv_{invoice.InvoiceId}",
            StripeSubscriptionId = invoice.SubscriptionId,
            StripeInvoiceId = invoice.InvoiceId,
            ProductName = invoice.PlanName,
            ServiceDescription = description,
            ValueBrl = value,
            OriginalAmount = invoice.Amount,
            OriginalCurrency = invoice.Currency,
            ExchangeRate = rate,
            IssRate = company.AliquotaIss / 100,
            IssValue = Math.Round(value * company.AliquotaIss / 100, 2),
            CustomerName = tax.FullName,
            CustomerEmail = invoice.Email,
            CustomerCountry = tax.Country,
            CustomerDocument = tax.CpfCnpj ?? tax.Nif,
        };
        // Saved before the call: a crash leaves a "processing" row instead of a second document.
        db.Invoices.Add(record);
        await db.SaveChangesAsync(ct);

        try
        {
            var result = await client.CreateAsync(Payload(tax, record, company), ct);
            record.Status = result.Status ?? "processing";
            record.NfseNumber = result.NumeroNfse;
            record.PdfUrl = result.UrlPdf;
            record.XmlUrl = result.UrlXml;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogError(exception, "NFS-e for {Invoice} failed", invoice.InvoiceId);
            record.Status = "error";
            record.ErrorMessage = "Fiscal Nacional request failed";
        }

        await db.SaveChangesAsync(CancellationToken.None);
    }

    private static object Payload(TaxInfo tax, Nfse record, CompanyOptions company) => new
    {
        Prestador = new { company.Cnpj, company.InscricaoMunicipal, company.CodigoMunicipio },
        Tomador = new
        {
            CpfCnpj = tax.IsBrazilian ? tax.CpfCnpj : null,
            NomeRazaoSocial = tax.FullName,
            Email = record.CustomerEmail,
            Endereco = tax.IsBrazilian
                ? new
                {
                    Logradouro = tax.Address,
                    Numero = tax.Number,
                    Complemento = tax.Complement,
                    Bairro = tax.Neighborhood,
                    CodigoMunicipio = tax.CityCode,
                    Uf = tax.State,
                    Cep = new string([.. (tax.PostalCode ?? "").Where(char.IsAsciiDigit)]),
                }
                : null,
            Pais = tax.IsBrazilian ? null : tax.Country,
            Nif = tax.IsBrazilian ? null : tax.Nif,
            EnderecoExterior = tax.IsBrazilian
                ? null
                : tax.InternationalAddress
                    ?? string.Join(", ", new[] { tax.Address, tax.City, tax.PostalCode }.Where(p => !string.IsNullOrEmpty(p))),
        },
        Servico = new
        {
            ValorServicos = record.ValueBrl,
            company.ItemListaServico,
            company.CodigoTributacaoMunicipio,
            Discriminacao = record.ServiceDescription,
            company.CodigoCnae,
        },
        Impostos = new { IssRetido = false, company.AliquotaIss },
        ReferenciaExterna = record.Reference,
    };
}
