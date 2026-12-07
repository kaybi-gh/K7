using K7.Server.Domain.Entities.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace K7.Server.Infrastructure.Database.Context.Data.Configurations;

public class WatchlistItemConfiguration : IEntityTypeConfiguration<WatchlistItem>
{
    public void Configure(EntityTypeBuilder<WatchlistItem> builder)
    {
        builder.Property(i => i.ProviderName).HasMaxLength(50).IsRequired();
        builder.Property(i => i.ExternalId).HasMaxLength(64).IsRequired();
        builder.Property(i => i.Title).HasMaxLength(500).IsRequired();
        builder.Property(i => i.PosterUrl).HasMaxLength(1000);
        builder.Property(i => i.Subtitle).HasMaxLength(500);

        builder.HasIndex(i => new { i.UserId, i.ProviderName, i.ExternalId, i.MediaType })
            .IsUnique()
            .HasDatabaseName("IX_WatchlistItems_UserId_Title");

        builder.HasIndex(i => new { i.ProviderName, i.ExternalId, i.MediaType })
            .HasDatabaseName("IX_WatchlistItems_Title");

        builder.HasOne(i => i.User)
            .WithMany()
            .HasForeignKey(i => i.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
