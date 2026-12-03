using Auction.Shared.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Auction.Shared.Data;

public class AuctionDbContext : DbContext
{
    public AuctionDbContext(DbContextOptions<AuctionDbContext> options) : base(options)
    {
    }

    public DbSet<AuctionItem> Auctions => Set<AuctionItem>();
    public DbSet<Bid> Bids => Set<Bid>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<BidderRegistration> Registrations => Set<BidderRegistration>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        // Đảm bảo tất cả DateTime trong SQLite luôn được lưu và đọc dưới dạng UTC
        configurationBuilder.Properties<DateTime>()
            .HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<AuctionItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ItemName).IsRequired().HasMaxLength(200);
            entity.Property(e => e.StartingPrice).HasColumnType("TEXT");
            entity.Property(e => e.StepPrice).HasColumnType("TEXT");
            entity.Property(e => e.CurrentPrice).HasColumnType("TEXT");
            entity.Property(e => e.WinningBid).HasColumnType("TEXT");
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.EndTime);
        });

        modelBuilder.Entity<Bid>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Amount).HasColumnType("TEXT");
            entity.HasOne(e => e.Auction)
                  .WithMany(a => a.Bids)
                  .HasForeignKey(e => e.AuctionId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.AuctionId);
            entity.HasIndex(e => e.BidTime);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.AuctionId);
            entity.HasIndex(e => e.Timestamp);
        });
    }
}

public class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    public UtcDateTimeConverter()
        : base(
            v => v.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : v.ToUniversalTime(),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
    }
}
