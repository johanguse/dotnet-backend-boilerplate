using Boilerplate.BuildingBlocks.Persistence;
using Boilerplate.Modules.Users.Domain;
using Microsoft.EntityFrameworkCore;

namespace Boilerplate.Modules.Users.Data;

public sealed class UsersDbContext(DbContextOptions<UsersDbContext> options) : ModuleDbContext(options, Schema)
{
    public const string Schema = "users";

    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<User>(user =>
        {
            user.ToTable("users");
            user.Property(u => u.Sub).HasMaxLength(64);
            user.Property(u => u.Email).HasMaxLength(255);
            user.Property(u => u.Role).HasMaxLength(50);
            user.Property(u => u.Status).HasMaxLength(20);
            user.HasIndex(u => u.Sub).IsUnique();
            user.HasIndex(u => u.Email);
        });
    }
}
