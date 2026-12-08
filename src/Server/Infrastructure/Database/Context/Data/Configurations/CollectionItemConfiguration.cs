using K7.Server.Domain.Entities.Collections;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace K7.Server.Infrastructure.Database.Context.Data.Configurations;

public class CollectionItemConfiguration : IEntityTypeConfiguration<CollectionItem>
{
    public void Configure(EntityTypeBuilder<CollectionItem> builder)
    {
        builder
            .HasOne(i => i.Media)
            .WithMany()
            .HasForeignKey(i => i.MediaId)
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired(false);

        builder.Property(i => i.ProviderName).HasMaxLength(50);
        builder.Property(i => i.ExternalId).HasMaxLength(64);
        builder.Property(i => i.ExternalTitle).HasMaxLength(500);
        builder.Property(i => i.ExternalPosterUrl).HasMaxLength(1000);
        builder.Property(i => i.ExternalSubtitle).HasMaxLength(500);

        // A media, or a title of the provider, is once in a collection.
        // The filtered indexes below cannot serve every read of a collection: this one does.
        builder.HasIndex(i => i.CollectionId, "IX_CollectionItems_CollectionId");

        builder.HasIndex(i => new { i.CollectionId, i.MediaId }, "IX_CollectionItems_CollectionId_MediaId")
            .IsUnique()
            .HasFilter("\"MediaId\" IS NOT NULL");

        builder.HasIndex(i => new { i.CollectionId, i.ProviderName, i.ExternalId, i.ExternalMediaType }, "IX_CollectionItems_CollectionId_Title")
            .IsUnique()
            .HasFilter("\"ExternalId\" IS NOT NULL");

        // What arrives in the catalog is looked up by title, across every wish collection.
        builder.HasIndex(i => new { i.ProviderName, i.ExternalId, i.ExternalMediaType }, "IX_CollectionItems_Title")
            .HasFilter("\"ExternalId\" IS NOT NULL");
    }
}
