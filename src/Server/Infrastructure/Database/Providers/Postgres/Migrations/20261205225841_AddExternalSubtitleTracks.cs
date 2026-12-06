using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Postgres.Migrations;

/// <inheritdoc />
public partial class _20261205225841_AddExternalSubtitleTracks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ExternalPath",
            table: "FileTracks",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "Source",
            table: "FileTracks",
            type: "integer",
            nullable: true,
            // The subtitle tracks stored so far are streams of their video (Embedded).
            // Left null, they could not be read back into a non-nullable property.
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ExternalPath",
            table: "FileTracks");

        migrationBuilder.DropColumn(
            name: "Source",
            table: "FileTracks");
    }
}
