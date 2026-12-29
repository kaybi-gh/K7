using K7.Server.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace K7.Server.Infrastructure.Database.Context.Data.Configurations;

public class IgnoredDiagnosticConfiguration : IEntityTypeConfiguration<IgnoredDiagnostic>
{
    public void Configure(EntityTypeBuilder<IgnoredDiagnostic> builder)
    {
        builder.HasOne(i => i.Media).WithMany().HasForeignKey(i => i.MediaId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(i => i.Person).WithMany().HasForeignKey(i => i.PersonId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(i => i.IndexedFile).WithMany().HasForeignKey(i => i.IndexedFileId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(i => i.Library).WithMany().HasForeignKey(i => i.LibraryId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(i => i.Path).HasMaxLength(2000);
    }
}
