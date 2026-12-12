using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Postgres.Migrations;

/// <inheritdoc />
public partial class _20261212094238_AddEpisodeMetadataSourceAndSerieLinkedMovies : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "MetadataEpisodeNumber",
            table: "Medias",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "MetadataProviderName",
            table: "Medias",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "MetadataSeasonNumber",
            table: "Medias",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "SerieLinkedMovies",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                SerieId = table.Column<Guid>(type: "uuid", nullable: false),
                TmdbMovieId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Title = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                SpecialEpisodeNumber = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SerieLinkedMovies", x => x.Id);
                table.ForeignKey(
                    name: "FK_SerieLinkedMovies_Medias_SerieId",
                    column: x => x.SerieId,
                    principalTable: "Medias",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SerieLinkedMovies_SerieId_TmdbMovieId",
            table: "SerieLinkedMovies",
            columns: new[] { "SerieId", "TmdbMovieId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SerieLinkedMovies_TmdbMovieId",
            table: "SerieLinkedMovies",
            column: "TmdbMovieId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "SerieLinkedMovies");

        migrationBuilder.DropColumn(
            name: "MetadataEpisodeNumber",
            table: "Medias");

        migrationBuilder.DropColumn(
            name: "MetadataProviderName",
            table: "Medias");

        migrationBuilder.DropColumn(
            name: "MetadataSeasonNumber",
            table: "Medias");
    }
}
