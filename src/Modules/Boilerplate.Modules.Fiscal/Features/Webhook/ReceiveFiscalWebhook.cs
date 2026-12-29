using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.Modules.Fiscal.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Boilerplate.Modules.Fiscal.Features;

public sealed record FiscalWebhookReceipt(bool Received);

public sealed record FiscalWebhookPayload(
    string Event, string Reference, string Status, string? Nfse_number, string? Pdf_url, string? Xml_url,
    string? Error_message, string Timestamp);

public static class ReceiveFiscalWebhook
{
    public static void MapReceiveFiscalWebhook(this RouteGroupBuilder fiscal) =>
        fiscal.MapPost("/webhook", HandleAsync);

    private static async Task<Ok<FiscalWebhookReceipt>> HandleAsync(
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

        return TypedResults.Ok(new FiscalWebhookReceipt(true));
    }
}
