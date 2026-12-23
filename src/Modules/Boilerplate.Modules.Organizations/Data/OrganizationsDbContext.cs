using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.BuildingBlocks.Persistence;
using Boilerplate.Modules.Organizations.Domain;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Organizations.Data;

/// <summary>
/// Tenant isolation lives here: organizations and projects are only visible to members of the
/// current account, and nothing is visible without one. System code (billing, lookups) must say
/// IgnoreQueryFilters.
/// </summary>
public sealed class OrganizationsDbContext(DbContextOptions<OrganizationsDbContext> options, AccountContext account)
    : ModuleDbContext(options, Schema)
{
    public const string Schema = "organizations";

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<Project> Projects => Set<Project>();

    private int CurrentUserId => account.Current?.Id ?? 0;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Organization>(organization =>
        {
            organization.ToTable("organizations");
            organization.Property(o => o.Name).HasMaxLength(100);
            organization.Property(o => o.Slug).HasMaxLength(120);
            organization.Property(o => o.Description).HasMaxLength(2000);
            organization.Property(o => o.SubscriptionStatus).HasMaxLength(20);
            organization.HasIndex(o => o.Slug).IsUnique();
            organization.HasQueryFilter(o => Members.Any(m => m.OrganizationId == o.Id && m.UserId == CurrentUserId));
        });
        modelBuilder.Entity<Member>(member =>
        {
            member.ToTable("organization_members");
            member.Property(m => m.Role).HasConversion<string>().HasMaxLength(10);
            member.HasOne<Organization>().WithMany(o => o.Members).HasForeignKey(m => m.OrganizationId);
            member.HasIndex(m => new { m.OrganizationId, m.UserId }).IsUnique();
            member.HasIndex(m => m.UserId);
        });
        modelBuilder.Entity<Invitation>(invitation =>
        {
            invitation.ToTable("organization_invitations");
            invitation.Property(i => i.Email).HasMaxLength(255);
            invitation.Property(i => i.Role).HasConversion<string>().HasMaxLength(10);
            invitation.Property(i => i.Status).HasMaxLength(20).IsConcurrencyToken();
            invitation.HasOne<Organization>().WithMany().HasForeignKey(i => i.OrganizationId).IsRequired();
            invitation.HasIndex(i => i.TokenHash).IsUnique();
            invitation.HasIndex(i => new { i.OrganizationId, i.Email });
        });
        modelBuilder.Entity<Project>(project =>
        {
            project.ToTable("projects");
            project.Property(p => p.Name).HasMaxLength(100);
            project.Property(p => p.Description).HasMaxLength(2000);
            project.HasOne<Organization>().WithMany().HasForeignKey(p => p.OrganizationId).IsRequired();
            project.HasIndex(p => new { p.OrganizationId, p.CreatedAt });
            project.HasQueryFilter(p => Members.Any(
                m => m.OrganizationId == p.OrganizationId && m.UserId == CurrentUserId));
        });
    }
}
