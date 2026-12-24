using System.Net;
using System.Reflection;
using Boilerplate.BuildingBlocks;
using Boilerplate.BuildingBlocks.Api;
using Boilerplate.BuildingBlocks.Errors;
using Boilerplate.BuildingBlocks.Modules;
using Boilerplate.BuildingBlocks.Storage;
using Boilerplate.BuildingBlocks.Web;
using Boilerplate.Modules.Organizations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Boilerplate.UnitTests;

public sealed class RulesTests
{
    [Theory]
    [InlineData("https://app.example.com/billing", true)]
    [InlineData("https://app.example.com.evil.test/billing", false)]
    [InlineData("https://app.example.com@evil.test/", false)]
    [InlineData("http://app.example.com/billing", false)]
    [InlineData("/billing", false)]
    public void Redirects_must_stay_on_the_frontend(string url, bool allowed) =>
        Assert.Equal(allowed, new FrontendOptions { Url = "https://app.example.com" }.Owns(url));

    [Fact]
    public void Uploads_take_their_extension_from_an_allowed_content_type()
    {
        Assert.Equal("png", FileRules.Extension("image/png", FileRules.Images));
        Assert.Throws<ApiException>(() => FileRules.Extension("text/html", FileRules.Documents));
        Assert.Throws<ApiException>(() => FileRules.EnsureSize(0, FileRules.MaxFileBytes));
        Assert.Throws<ApiException>(() => FileRules.EnsureSize(FileRules.MaxImageBytes + 1, FileRules.MaxImageBytes));
    }

    [Fact]
    public void Pages_are_clamped()
    {
        Assert.Equal((1, 100), Paging.Normalize(-5, 5000));
        Assert.Equal((1, 30), Paging.Normalize(null, null));
        Assert.Equal(3, Paging.Of(new[] { 1 }, 61, 1, 30).Pages);
    }

    [Fact]
    public async Task R2_urls_are_signed_for_the_configured_bucket()
    {
        using var storage = new S3FileStorage(Options.Create(new StorageOptions
        {
            Endpoint = "https://account.r2.cloudflarestorage.com",
            AccessKeyId = "key",
            SecretAccessKey = "secret",
            PublicUrl = "https://files.example.com/",
        }));

        var url = await storage.UploadUrlAsync("documents/1/a.pdf", "application/pdf", TimeSpan.FromMinutes(5));

        Assert.StartsWith("https://account.r2.cloudflarestorage.com/uploads/documents/1/a.pdf?", url, StringComparison.Ordinal);
        Assert.Contains("X-Amz-Signature=", url, StringComparison.Ordinal);
        Assert.Equal("documents/1/a.pdf", storage.KeyFromUrl(storage.PublicUrl("documents/1/a.pdf")));
        Assert.Null(storage.KeyFromUrl("https://elsewhere.test/a.pdf"));
    }

    [Fact]
    public void Modules_do_not_reference_each_other()
    {
        var references = typeof(OrganizationsModule).Assembly.GetReferencedAssemblies();
        Assert.DoesNotContain(references, a => a.Name!.StartsWith("Boilerplate.Modules.", StringComparison.Ordinal));
    }

    [Fact]
    public void Forwarded_headers_trust_only_configured_proxies_and_networks()
    {
        var empty = new ForwardedHeadersOptions();
        ApiForwardedHeaders.Configure(empty, new ConfigurationBuilder().Build());
        Assert.Equal(
            ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost,
            empty.ForwardedHeaders);
        Assert.Equal(1, empty.ForwardLimit);
        Assert.DoesNotContain(IPAddress.Parse("10.0.0.10"), empty.KnownProxies);

        var configured = new ForwardedHeadersOptions();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ForwardedHeaders:ForwardLimit"] = "2",
                ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.10",
                ["ForwardedHeaders:KnownIPNetworks:0"] = "10.0.0.0/8",
            })
            .Build();
        ApiForwardedHeaders.Configure(configured, config.GetSection(ApiForwardedHeaders.Section));

        Assert.Equal(2, configured.ForwardLimit);
        Assert.Contains(IPAddress.Parse("10.0.0.10"), configured.KnownProxies);
        Assert.Contains(System.Net.IPNetwork.Parse("10.0.0.0/8"), configured.KnownIPNetworks);
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Staging", true)]
    [InlineData("Production", false)]
    [InlineData("CustomProd", false)]
    public void Seeding_is_allowed_only_in_development_and_staging(string environment, bool allowed) =>
        Assert.Equal(allowed, SeedGuard.CanSeed(new FakeHostEnvironment(environment)));

    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Boilerplate.Api";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
