using K7.Server.Domain.Entities.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace K7.Server.Infrastructure.Database.Context.Data.Configurations;

public class MediaRequestParticipantConfiguration : IEntityTypeConfiguration<MediaRequestParticipant>
{
    public void Configure(EntityTypeBuilder<MediaRequestParticipant> builder)
    {
        // An account waits once for a request.
        builder.HasKey(p => new { p.RequestId, p.UserId });

        // The quota of an account reads its requests by account.
        builder.HasIndex(p => p.UserId)
            .HasDatabaseName("IX_MediaRequestParticipants_UserId");

        builder.HasOne(p => p.Request)
            .WithMany(r => r.Participants)
            .HasForeignKey(p => p.RequestId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(p => p.User)
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
