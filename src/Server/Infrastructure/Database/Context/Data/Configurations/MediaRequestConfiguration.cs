using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace K7.Server.Infrastructure.Database.Context.Data.Configurations;

public class MediaRequestConfiguration : IEntityTypeConfiguration<MediaRequest>
{
    public void Configure(EntityTypeBuilder<MediaRequest> builder)
    {
        builder.Property(r => r.ProviderName).HasMaxLength(50).IsRequired();
        builder.Property(r => r.ExternalId).HasMaxLength(64).IsRequired();
        builder.Property(r => r.Title).HasMaxLength(500).IsRequired();
        builder.Property(r => r.PosterUrl).HasMaxLength(1000);
        builder.Property(r => r.Subtitle).HasMaxLength(500);
        builder.Property(r => r.ReleaseKind).HasMaxLength(20);
        builder.Property(r => r.ArtistExternalId).HasMaxLength(64);
        builder.Property(r => r.ReleaseKinds).HasMaxLength(50);
        builder.Property(r => r.DeclineReason).HasMaxLength(1000);
        builder.Property(r => r.FailureReason).HasMaxLength(1000);
        builder.Property(r => r.FulfillerName).HasMaxLength(50);
        builder.Property(r => r.FulfillerReference).HasMaxLength(100);
        builder.Property(r => r.Seasons).HasMaxLength(500);
        builder.Property(r => r.QualityProfileName).HasMaxLength(200);
        builder.Ignore(r => r.IsOpen);
        builder.Ignore(r => r.IsFollowing);
        builder.Ignore(r => r.SeasonNumbers);
        builder.Ignore(r => r.QuotaCost);
        builder.Ignore(r => r.RequesterIds);

        builder.HasIndex(r => new { r.ProviderName, r.ExternalId, r.MediaType })
            .HasDatabaseName("IX_MediaRequests_Title");

        // One title has one request at a time: pending (1), approved (2) or failed (5). Two
        // accounts asking at the same instant cannot both be written. A series (4) is asked for
        // season by season, so it may have several: the request gate keeps their seasons apart.
        builder.HasIndex(r => new { r.ProviderName, r.ExternalId, r.MediaType }, "IX_MediaRequests_OpenTitle")
            .IsUnique()
            .HasFilter("\"Status\" IN (1, 2, 5) AND \"MediaType\" <> 4");

        builder.HasIndex(r => new { r.UserId, r.MediaType, r.RequestedAt })
            .HasDatabaseName("IX_MediaRequests_UserId_MediaType_RequestedAt");

        builder.HasIndex(r => r.Status)
            .HasDatabaseName("IX_MediaRequests_Status");

        builder.HasIndex(r => r.ParentRequestId)
            .HasDatabaseName("IX_MediaRequests_ParentRequestId");

        // The albums of an artist request go with it.
        builder.HasOne(r => r.ParentRequest)
            .WithMany(r => r.ChildRequests)
            .HasForeignKey(r => r.ParentRequestId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(r => r.User)
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // The request outlives the library it was going to: it then goes to the default one.
        builder.HasOne(r => r.DestinationLibrary)
            .WithMany()
            .HasForeignKey(r => r.DestinationLibraryId)
            .OnDelete(DeleteBehavior.SetNull);

        // The request outlives the account that decided it.
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(r => r.DecidedByUserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
