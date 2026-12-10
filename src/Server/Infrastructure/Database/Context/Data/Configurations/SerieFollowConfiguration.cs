using K7.Server.Domain.Entities.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace K7.Server.Infrastructure.Database.Context.Data.Configurations;

public class SerieFollowConfiguration : IEntityTypeConfiguration<SerieFollow>
{
    public void Configure(EntityTypeBuilder<SerieFollow> builder)
    {
        builder.Property(f => f.ProviderName).HasMaxLength(50).IsRequired();
        builder.Property(f => f.ExternalId).HasMaxLength(64).IsRequired();
        builder.Property(f => f.Title).HasMaxLength(500).IsRequired();
        builder.Property(f => f.PosterUrl).HasMaxLength(1000);

        // A series has one follow of each kind, whoever started it: two accounts asking at the
        // same instant cannot both be written.
        builder.HasIndex(f => new { f.ProviderName, f.ExternalId, f.Kind }, "IX_SerieFollows_SerieKind")
            .IsUnique();

        builder.HasIndex(f => f.UserId)
            .HasDatabaseName("IX_SerieFollows_UserId");

        builder.HasIndex(f => f.RequestId)
            .HasDatabaseName("IX_SerieFollows_RequestId");

        builder.HasOne(f => f.User)
            .WithMany()
            .HasForeignKey(f => f.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // The follow outlives the request it was started with, which an administrator may delete.
        builder.HasOne(f => f.Request)
            .WithMany()
            .HasForeignKey(f => f.RequestId)
            .OnDelete(DeleteBehavior.SetNull);

        // The follow outlives the library its seasons went to.
        builder.HasOne(f => f.DestinationLibrary)
            .WithMany()
            .HasForeignKey(f => f.DestinationLibraryId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
