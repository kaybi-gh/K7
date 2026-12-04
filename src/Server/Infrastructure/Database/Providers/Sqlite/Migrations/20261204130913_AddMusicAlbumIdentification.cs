using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Sqlite.Migrations;

/// <inheritdoc />
public partial class AddMusicAlbumIdentification : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "IdentificationCandidates",
            table: "Medias",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "IdentificationConfidence",
            table: "Medias",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "IdentificationReviewReason",
            table: "Medias",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<double>(
            name: "IdentificationScore",
            table: "Medias",
            type: "REAL",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "IdentificationSource",
            table: "Medias",
            type: "INTEGER",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IdentificationCandidates",
            table: "Medias");

        migrationBuilder.DropColumn(
            name: "IdentificationConfidence",
            table: "Medias");

        migrationBuilder.DropColumn(
            name: "IdentificationReviewReason",
            table: "Medias");

        migrationBuilder.DropColumn(
            name: "IdentificationScore",
            table: "Medias");

        migrationBuilder.DropColumn(
            name: "IdentificationSource",
            table: "Medias");
    }
}
