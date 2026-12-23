using Boilerplate.BuildingBlocks.Domain;

namespace Boilerplate.Modules.Fiscal.Domain;

public sealed class TaxInfo : BaseEntity
{
    public int UserId { get; set; }
    public required string Country { get; set; }
    public bool IsBrazilian { get; set; }
    public string? CpfCnpj { get; set; }
    public string? Nif { get; set; }
    public required string FullName { get; set; }
    public string? Address { get; set; }
    public string? Number { get; set; }
    public string? Complement { get; set; }
    public string? Neighborhood { get; set; }
    public string? City { get; set; }
    public string? CityCode { get; set; }
    public string? State { get; set; }
    public string? PostalCode { get; set; }
    public string? InternationalAddress { get; set; }
}

public sealed class Nfse : BaseEntity
{
    public int UserId { get; set; }
    public int TaxInfoId { get; set; }
    public required string Reference { get; set; }
    public string? StripeSubscriptionId { get; set; }
    public required string StripeInvoiceId { get; set; }
    public string TransactionType { get; set; } = "subscription";
    public string? NfseNumber { get; set; }
    public string Status { get; set; } = "processing";
    public required string ServiceDescription { get; set; }
    public string? ProductName { get; set; }
    public decimal ValueBrl { get; set; }
    public decimal OriginalAmount { get; set; }
    public required string OriginalCurrency { get; set; }
    public decimal? ExchangeRate { get; set; }
    public decimal IssRate { get; set; }
    public decimal IssValue { get; set; }
    public required string CustomerName { get; set; }
    public required string CustomerEmail { get; set; }
    public required string CustomerCountry { get; set; }
    public string? CustomerDocument { get; set; }
    public string? PdfUrl { get; set; }
    public string? XmlUrl { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTimeOffset? IssuedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
}
