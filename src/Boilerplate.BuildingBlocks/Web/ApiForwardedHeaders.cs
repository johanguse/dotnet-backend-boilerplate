using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Boilerplate.BuildingBlocks.Web;

public static class ApiForwardedHeaders
{
    public const string Section = "ForwardedHeaders";

    /// <summary>
    /// Configures reverse-proxy forwarded headers using explicit trusted proxies or CIDR networks.
    /// With nothing configured, only loopback proxies are trusted so clients cannot spoof IPs.
    /// </summary>
    public static IServiceCollection AddApiForwardedHeaders(
        this IServiceCollection services, IConfiguration configuration) =>
        services.Configure<ForwardedHeadersOptions>(options =>
            Configure(options, configuration.GetSection(Section)));

    public static void Configure(ForwardedHeadersOptions options, IConfiguration section)
    {
        options.ForwardedHeaders =
            ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;

        if (section.GetValue<int?>("ForwardLimit") is { } limit)
        {
            options.ForwardLimit = limit;
        }

        foreach (var proxy in section.GetSection("KnownProxies").Get<string[]>() ?? [])
        {
            if (!string.IsNullOrWhiteSpace(proxy))
            {
                options.KnownProxies.Add(IPAddress.Parse(proxy.Trim()));
            }
        }

        foreach (var network in section.GetSection("KnownIPNetworks").Get<string[]>() ?? [])
        {
            if (!string.IsNullOrWhiteSpace(network))
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network.Trim()));
            }
        }
    }
}
