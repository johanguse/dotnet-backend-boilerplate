using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Modules;
using Boilerplate.BuildingBlocks.Persistence;
using Boilerplate.Modules.Users.Data;
using Boilerplate.Modules.Users.Features;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Boilerplate.Modules.Users;

public sealed class UsersModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<UsersDbContext>(configuration, UsersDbContext.Schema);
        services.AddScoped<Accounts>();
        services.AddScoped<IAccountResolver>(p => p.GetRequiredService<Accounts>());
        services.AddScoped<IUserDirectory>(p => p.GetRequiredService<Accounts>());
        services.AddValidation();
    }

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        var users = routes.MapGroup("/users").WithTags("users").RequireAuthorization();
        users.MapProfile();
        users.MapAdminUsers();
        users.MapAvatar("/profile/image");
        routes.MapGroup("/uploads").WithTags("uploads").RequireAuthorization().MapAvatar("/avatar");
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<UsersDbContext>().Database.MigrateAsync(cancellationToken);
    }
}
