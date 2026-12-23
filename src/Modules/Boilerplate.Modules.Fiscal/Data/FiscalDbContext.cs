using Boilerplate.BuildingBlocks.Persistence;
using Boilerplate.Modules.Fiscal.Domain;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Fiscal.Data;

public sealed class FiscalDbContext(DbContextOptions<FiscalDbContext> options) : ModuleDbContext(options, Schema)
{
    public const string Schema = "fiscal";

    public DbSet<TaxInfo> TaxInfos => Set<TaxInfo>();
    public DbSet<Nfse> Invoices => Set<Nfse>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<TaxInfo>(tax =>
        {
            tax.ToTable("user_tax_info");
            tax.Property(t => t.Country).HasMaxLength(2);
            tax.HasIndex(t => t.UserId).IsUnique();
        });
        modelBuilder.Entity<Nfse>(nfse =>
        {
            nfse.ToTable("nfse");
            nfse.Property(n => n.Status).HasMaxLength(50);
            nfse.HasIndex(n => n.Reference).IsUnique();
            nfse.HasIndex(n => n.StripeInvoiceId).IsUnique();
            nfse.HasIndex(n => n.UserId);
            nfse.HasOne<TaxInfo>().WithMany().HasForeignKey(n => n.TaxInfoId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
