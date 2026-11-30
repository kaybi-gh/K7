using K7.Server.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace K7.Server.Infrastructure.Database.Context.Data.Configurations;

public class ClientDiagnosticArchiveConfiguration : IEntityTypeConfiguration<ClientDiagnosticArchive>
{
    public void Configure(EntityTypeBuilder<ClientDiagnosticArchive> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ClientVersion).HasMaxLength(64);
        builder.Property(x => x.Platform).HasMaxLength(64);
        builder.Property(x => x.ClientZipRelativePath).HasMaxLength(512);
        builder.Property(x => x.ServerZipRelativePath).HasMaxLength(512);

        builder.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Device)
            .WithMany()
            .HasForeignKey(x => x.DeviceId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.UserId, x.CreatedAt });
    }
}
