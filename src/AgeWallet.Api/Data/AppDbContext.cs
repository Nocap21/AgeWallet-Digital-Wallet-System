using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using AgeWallet.Api.Entities;

namespace AgeWallet.Api.Data;

/// <summary>
/// Entity Framework Core database context for the Digital Wallet System.
/// </summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Entities.Wallet> Wallets => Set<Entities.Wallet>();
    public DbSet<Transaction> Transactions => Set<Transaction>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>()
            .HaveConversion<UtcDateTimeConverter>();
    }

    private sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
    {
        public UtcDateTimeConverter()
            : base(
                v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
                v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
        {
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("Users");
            entity.HasKey(u => u.Id);

            entity.Property(u => u.Email)
                .IsRequired()
                .HasMaxLength(256);

            entity.HasIndex(u => u.Email)
                .IsUnique();

            entity.Property(u => u.PasswordHash)
                .IsRequired()
                .HasMaxLength(512);

            entity.Property(u => u.FullName)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(u => u.Role)
                .IsRequired()
                .HasMaxLength(20);

            entity.Property(u => u.CreatedAt)
                .IsRequired();
        });

        modelBuilder.Entity<Entities.Wallet>(entity =>
        {
            entity.ToTable("Wallets", t =>
                t.HasCheckConstraint("CK_Wallets_Balance_NonNegative", "[Balance] >= 0"));

            entity.HasKey(w => w.Id);

            entity.Property(w => w.Balance)
                .HasColumnType("decimal(18,2)")
                .HasDefaultValue(0.00m);

            entity.Property(w => w.IsFrozen)
                .HasDefaultValue(false);

            entity.Property(w => w.CreatedAt)
                .IsRequired();

            entity.HasIndex(w => w.UserId)
                .IsUnique();

            entity.HasOne(w => w.User)
                .WithOne(u => u.Wallet)
                .HasForeignKey<Entities.Wallet>(w => w.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Transaction>(entity =>
        {
            entity.ToTable("Transactions");
            entity.HasKey(t => t.Id);

            entity.Property(t => t.Type)
                .IsRequired()
                .HasMaxLength(20);

            entity.Property(t => t.Amount)
                .HasColumnType("decimal(18,2)")
                .IsRequired();

            entity.Property(t => t.FromBalanceAfter)
                .HasColumnType("decimal(18,2)");

            entity.Property(t => t.ToBalanceAfter)
                .HasColumnType("decimal(18,2)");

            entity.Property(t => t.IdempotencyKey)
                .IsRequired()
                .HasMaxLength(100);

            entity.Property(t => t.CreatedAt)
                .IsRequired();

            entity.HasIndex(t => new { t.RequestedByUserId, t.IdempotencyKey })
                .IsUnique();

            entity.HasOne(t => t.FromWallet)
                .WithMany()
                .HasForeignKey(t => t.FromWalletId)
                .OnDelete(DeleteBehavior.NoAction);

            entity.HasOne(t => t.ToWallet)
                .WithMany()
                .HasForeignKey(t => t.ToWalletId)
                .OnDelete(DeleteBehavior.NoAction);

            entity.HasOne(t => t.RequestedByUser)
                .WithMany()
                .HasForeignKey(t => t.RequestedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
        });
    }
}
