using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Boilerplate.BuildingBlocks.Auth;

public sealed class KeycloakOptions
{
    public const string Section = "Keycloak";

    /// <summary>Public realm URL. Must equal the "iss" claim of the tokens.</summary>
    [Required]
    public string Authority { get; init; } = "";

    /// <summary>Set only when the API reaches Keycloak through another host (e.g. inside Docker).</summary>
    public string? MetadataAddress { get; init; }

    /// <summary>Client that owns the roles; also the required token audience.</summary>
    [Required]
    public string ClientId { get; init; } = "";

    public bool RequireHttpsMetadata { get; init; } = true;

    public string DiscoveryUrl => string.IsNullOrWhiteSpace(MetadataAddress)
        ? $"{Authority.TrimEnd('/')}/.well-known/openid-configuration"
        : MetadataAddress;
}
