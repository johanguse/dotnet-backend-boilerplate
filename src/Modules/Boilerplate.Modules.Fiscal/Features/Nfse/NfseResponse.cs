using System.Linq.Expressions;
using Boilerplate.Modules.Fiscal.Domain;

namespace Boilerplate.Modules.Fiscal.Features;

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
