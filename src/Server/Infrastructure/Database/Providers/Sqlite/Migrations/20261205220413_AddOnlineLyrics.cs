using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261205220413_AddOnlineLyrics : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "LyricsFetchAttemptedAt",
            table: "Medias",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "LyricsAutoDownloadEnabled",
            table: "Libraries",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "LyricsDownloadEnabled",
            table: "Libraries",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "LyricsFetchAttemptedAt",
            table: "Medias");

        migrationBuilder.DropColumn(
            name: "LyricsAutoDownloadEnabled",
            table: "Libraries");

        migrationBuilder.DropColumn(
            name: "LyricsDownloadEnabled",
            table: "Libraries");
    }
}
