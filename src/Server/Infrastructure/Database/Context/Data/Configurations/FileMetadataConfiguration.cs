using System.Text.Json;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
using K7.Server.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace K7.Server.Infrastructure.Database.Context.Data.Configurations;

public class FileMetadataConfiguration : IEntityTypeConfiguration<BaseFileMetadata>,
    IEntityTypeConfiguration<AudioFileMetadata>,
    IEntityTypeConfiguration<VideoFileMetadata>
{
    public void Configure(EntityTypeBuilder<BaseFileMetadata> builder)
    {
        builder
            .HasDiscriminator(m => m.Type)
            .HasValue<AudioFileMetadata>(FileType.Audio)
            .HasValue<VideoFileMetadata>(FileType.Video);
    }

    public void Configure(EntityTypeBuilder<AudioFileMetadata> builder)
    {
        builder
            .HasOne(x => x.AudioTrack)
            .WithOne()
            .HasForeignKey<AudioFileTrack>(x => x.AudioFileMetadataId)
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasMany(x => x.HlsSegments)
            .WithOne()
            .HasForeignKey(x => x.FileMetadataId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<VideoFileMetadata> builder)
    {
        builder
            .HasMany(x => x.AudioTracks)
            .WithOne()
            .HasForeignKey(x => x.VideoFileMetadataId)
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasMany(x => x.VideoTracks)
            .WithOne()
            .HasForeignKey(x => x.VideoFileMetadataId)
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasMany(x => x.SubtitleTracks)
            .WithOne()
            .HasForeignKey(x => x.VideoFileMetadataId)
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasMany(x => x.HlsSegments)
            .WithOne()
            .HasForeignKey(x => x.FileMetadataId)
            .OnDelete(DeleteBehavior.Cascade);

        var chaptersConverter = new ValueConverter<List<ChapterMarker>?, string?>(
            v => v == null ? null : JsonSerializer.Serialize(v),
            v => v == null ? null : JsonSerializer.Deserialize<List<ChapterMarker>>(v) ?? new List<ChapterMarker>());

        // Without a comparer EF compares the list by reference and misses in-place edits.
        var chaptersComparer = new ValueComparer<List<ChapterMarker>?>(
            (left, right) => SerializeChapters(left) == SerializeChapters(right),
            v => SerializeChapters(v).GetHashCode(),
            v => CloneChapters(v));

        builder.Property(x => x.Chapters)
            .HasConversion(chaptersConverter, chaptersComparer)
            .HasColumnType("text");
    }

    private static string SerializeChapters(List<ChapterMarker>? chapters) =>
        chapters is null ? string.Empty : JsonSerializer.Serialize(chapters);

    private static List<ChapterMarker>? CloneChapters(List<ChapterMarker>? chapters) =>
        chapters?.Select(c => new ChapterMarker
        {
            StartSeconds = c.StartSeconds,
            EndSeconds = c.EndSeconds,
            Title = c.Title
        }).ToList();
}
