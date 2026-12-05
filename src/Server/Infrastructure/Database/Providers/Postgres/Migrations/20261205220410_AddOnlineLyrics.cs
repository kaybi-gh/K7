using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Postgres.Migrations;

/// <inheritdoc />
public partial class _20261205220410_AddOnlineLyrics : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LyricsFetchAttemptedAt",
            table: "Medias",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "LyricsAutoDownloadEnabled",
            table: "Libraries",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "LyricsDownloadEnabled",
            table: "Libraries",
            type: "boolean",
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
