using Boilerplate.BuildingBlocks.Auth;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Modules;
using Boilerplate.BuildingBlocks.Persistence;
using Boilerplate.Modules.Users.Data;
using Boilerplate.Modules.Users.Domain;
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
        users.MapGetMe();
        users.MapUpdateProfile();
        users.MapRegisterPushToken();

        var admin = users.MapGroup("/admin/users").RequireRoles(SystemRoles.Superuser);
        admin.MapListUsers();
        admin.MapGetUser();
        admin.MapUpdateUser();
        admin.MapDeleteUser();

        users.MapUploadAvatar("/profile/image");
        users.MapDeleteAvatar("/profile/image");
        var uploads = routes.MapGroup("/uploads").WithTags("uploads").RequireAuthorization();
        uploads.MapUploadAvatar("/avatar");
        uploads.MapDeleteAvatar("/avatar");
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<UsersDbContext>().Database.MigrateAsync(cancellationToken);
    }

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<UsersDbContext>();

        foreach (var seed in DemoUsers())
        {
            var exists = await db.Users.AnyAsync(
                u => u.Sub == seed.Sub || u.Email == seed.Email, cancellationToken);
            if (!exists)
            {
                db.Users.Add(seed);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static User[] DemoUsers() =>
    [
        new()
        {
            Sub = "11111111-1111-4111-8111-111111111111", Email = "alice@example.com", Name = "Alice Local",
            IsVerified = true, OnboardingCompleted = true, OnboardingStep = 3,
        },
        new()
        {
            Sub = "22222222-2222-4222-8222-222222222222", Email = "bob@example.com", Name = "Bob Local",
            IsVerified = true, OnboardingCompleted = true, OnboardingStep = 3,
        },
        new()
        {
            Sub = "33333333-3333-4333-8333-333333333333", Email = "manager@example.com", Name = "Manager Local",
            IsVerified = true, OnboardingCompleted = true, OnboardingStep = 3,
        },
        new()
        {
            Sub = "44444444-4444-4444-8444-444444444444", Email = "admin@example.com", Name = "Admin Local",
            Role = "admin", IsVerified = true, IsSuperuser = true, OnboardingCompleted = true, OnboardingStep = 3,
        },
        new()
        {
            Sub = "55555555-5555-4555-8555-555555555555", Email = "guest@example.com", Name = "Guest Local",
            IsVerified = true,
        },
    ];
}
