using System.Text.Json;
using Boilerplate.BuildingBlocks.Persistence;
using Boilerplate.Modules.Billing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Boilerplate.Modules.Billing.Data;

public sealed class BillingDbContext(DbContextOptions<BillingDbContext> options) : ModuleDbContext(options, Schema)
{
    public const string Schema = "billing";

    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<BillingRecord> History => Set<BillingRecord>();
    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Plan>(plan =>
        {
            plan.ToTable("subscription_plans");
            plan.Property(p => p.Name).HasMaxLength(50);
            plan.HasIndex(p => p.Name).IsUnique();
            plan.Property(p => p.Features).HasColumnType("jsonb").HasConversion(
                value => JsonSerializer.Serialize(value, JsonSerializerOptions.Default),
                json => JsonSerializer.Deserialize<Dictionary<string, bool>>(json, JsonSerializerOptions.Default)!,
                new ValueComparer<Dictionary<string, bool>>(
                    (a, b) => a!.Count == b!.Count && !a.Except(b).Any(),
                    value => value.Count,
                    value => new Dictionary<string, bool>(value)));
        });
        modelBuilder.Entity<Subscription>(subscription =>
        {
            subscription.ToTable("customer_subscriptions");
            subscription.Property(s => s.Status).HasMaxLength(20);
            subscription.HasIndex(s => s.OrganizationId).IsUnique();
            subscription.HasIndex(s => s.StripeCustomerId).IsUnique();
            subscription.HasIndex(s => s.StripeSubscriptionId).IsUnique();
            subscription.HasOne<Plan>().WithMany().HasForeignKey(s => s.PlanId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<BillingRecord>(record =>
        {
            record.ToTable("billing_history");
            record.Property(r => r.Status).HasMaxLength(20);
            record.Property(r => r.Currency).HasMaxLength(3);
            record.HasIndex(r => r.StripeInvoiceId).IsUnique();
            record.HasOne<Subscription>().WithMany().HasForeignKey(r => r.SubscriptionId);
        });
        modelBuilder.Entity<WebhookEvent>(e =>
        {
            e.ToTable("stripe_webhook_events");
            e.HasKey(x => x.EventId);
            e.Property(x => x.EventId).HasMaxLength(255);
        });
    }
}
