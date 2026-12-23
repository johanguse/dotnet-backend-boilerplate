using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Boilerplate.BuildingBlocks.Persistence;

/// <summary>Each module owns one schema, including its audit trail.</summary>
public abstract class ModuleDbContext(DbContextOptions options, string schema) : DbContext(options)
{
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(schema);
        modelBuilder.UseHiLo();
        modelBuilder.Entity<AuditLog>(log =>
        {
            log.ToTable("audit_logs");
            log.Property(l => l.Id).ValueGeneratedNever();
            log.Property(l => l.TableName).HasMaxLength(63);
            log.Property(l => l.EntityId).HasMaxLength(64);
            log.Property(l => l.Action).HasConversion<string>().HasMaxLength(10);
            log.Property(l => l.Before).HasColumnType("jsonb");
            log.Property(l => l.Now).HasColumnType("jsonb");
            log.Property(l => l.UserId).HasMaxLength(64);
            log.Property(l => l.Username).HasMaxLength(255);
            log.HasIndex(l => new { l.TableName, l.EntityId });
            log.HasIndex(l => l.OperationId);
        });
    }
}

public static class ModuleDbContextExtensions
{
    public static IServiceCollection AddModuleDbContext<TContext>(
        this IServiceCollection services, IConfiguration configuration, string schema)
        where TContext : ModuleDbContext
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<AuditInterceptor>();
        return services.AddDbContext<TContext>((provider, options) => options
            .UseNpgsql(configuration.GetConnectionString("Database"),
                npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(provider.GetRequiredService<AuditInterceptor>()));
    }
}
