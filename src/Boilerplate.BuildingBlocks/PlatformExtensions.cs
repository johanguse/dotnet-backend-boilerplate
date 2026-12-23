using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Email;
using Boilerplate.BuildingBlocks.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Boilerplate.BuildingBlocks;

public static class PlatformExtensions
{
    public static IServiceCollection AddPlatform(this IServiceCollection services)
    {
        services.AddOptions<FrontendOptions>().BindConfiguration(FrontendOptions.Section);
        services.AddOptions<StorageOptions>().BindConfiguration(StorageOptions.Section);
        services.AddOptions<EmailOptions>().BindConfiguration(EmailOptions.Section);
        services.AddSingleton<IFileStorage, S3FileStorage>();
        services.AddHttpClient<IEmailSender, CloudflareEmailSender>();
        services.AddScoped<AccountContext>();
        return services;
    }
}
