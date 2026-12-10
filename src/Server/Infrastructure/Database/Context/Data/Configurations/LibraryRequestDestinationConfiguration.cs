using K7.Server.Domain.Entities.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace K7.Server.Infrastructure.Database.Context.Data.Configurations;

public class LibraryRequestDestinationConfiguration : IEntityTypeConfiguration<LibraryRequestDestination>
{
    public void Configure(EntityTypeBuilder<LibraryRequestDestination> builder)
    {
        builder.Property(d => d.ServiceId).HasMaxLength(50).IsRequired();
        builder.Property(d => d.RootFolderPath).HasMaxLength(1024).IsRequired();
        builder.Property(d => d.QualityProfileName).HasMaxLength(200);
        builder.Property(d => d.SeriesType).HasMaxLength(20);

        // One destination per library.
        builder.HasIndex(d => d.LibraryId, "IX_LibraryRequestDestinations_LibraryId")
            .IsUnique();

        // One default per type of library.
        builder.HasIndex(d => d.MediaType, "IX_LibraryRequestDestinations_Default")
            .IsUnique()
            .HasFilter("\"IsDefault\"");

        // A library that goes takes its destination along.
        builder.HasOne(d => d.Library)
            .WithMany()
            .HasForeignKey(d => d.LibraryId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
