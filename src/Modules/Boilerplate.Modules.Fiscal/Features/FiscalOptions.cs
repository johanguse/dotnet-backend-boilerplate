namespace Boilerplate.Modules.Fiscal.Features;

public sealed class FiscalOptions
{
    public const string Section = "Fiscal";

    /// <summary>Exposes the /fiscal routes.</summary>
    public bool Enabled { get; init; }

    /// <summary>Issues a real NFS-e for every paid invoice. Off unless asked for.</summary>
    public bool IssueOnPayment { get; init; }

    public bool Production { get; init; }
    public string? ApiKey { get; init; }
    public string? WebhookSecret { get; init; }
    public CompanyOptions Company { get; init; } = new();
}

public sealed class CompanyOptions
{
    public string Cnpj { get; init; } = "";
    public string InscricaoMunicipal { get; init; } = "";
    public string CodigoMunicipio { get; init; } = "";
    public string ItemListaServico { get; init; } = "";
    public string CodigoTributacaoMunicipio { get; init; } = "";
    public string CodigoCnae { get; init; } = "";

    /// <summary>Percent, e.g. 2.0.</summary>
    public decimal AliquotaIss { get; init; } = 2;
}
