using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Users;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace K7.Server.Infrastructure.Database.Context.Data.Configurations;

public class MediaIssueConfiguration : IEntityTypeConfiguration<MediaIssue>
{
    public void Configure(EntityTypeBuilder<MediaIssue> builder)
    {
        builder.Property(i => i.Title).HasMaxLength(500).IsRequired();
        builder.Property(i => i.Subtitle).HasMaxLength(500);
        builder.Property(i => i.Category).HasMaxLength(32).IsRequired();
        builder.Property(i => i.Problem).HasMaxLength(64).IsRequired();
        builder.Property(i => i.TrackLabel).HasMaxLength(MediaIssueCatalog.MaxTrackLabelLength);
        builder.Property(i => i.Comment).HasMaxLength(MediaIssueCatalog.MaxCommentLength);
        builder.Property(i => i.ResolutionNote).HasMaxLength(MediaIssueCatalog.MaxNoteLength);
        builder.Ignore(i => i.IsOpen);

        // One open report per account, per media and per problem (open is 1): the second one
        // is refused even when two arrive at the same instant.
        builder.HasIndex(i => new { i.UserId, i.MediaId, i.Problem }, "IX_MediaIssues_OpenProblem")
            .IsUnique()
            .HasFilter("\"Status\" = 1");

        builder.HasIndex(i => new { i.Status, i.ReportedAt })
            .HasDatabaseName("IX_MediaIssues_Status_ReportedAt");

        builder.HasIndex(i => i.MediaId)
            .HasDatabaseName("IX_MediaIssues_MediaId");

        builder.HasOne(i => i.User)
            .WithMany()
            .HasForeignKey(i => i.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // The report outlives the media: its title was copied on the row.
        builder.HasOne<BaseMedia>()
            .WithMany()
            .HasForeignKey(i => i.MediaId)
            .OnDelete(DeleteBehavior.SetNull);

        // The report outlives the account that closed it.
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(i => i.ResolvedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        // The server drops old playback reports: the problem then keeps no link.
        builder.HasOne<ClientDiagnosticArchive>()
            .WithMany()
            .HasForeignKey(i => i.ClientReportId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
