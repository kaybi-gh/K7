using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261209235957_AddLibraryRequestDestinations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "DestinationLibraryId",
            table: "SerieFollows",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "DestinationLibraryId",
            table: "MediaRequests",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "QualityProfileId",
            table: "MediaRequests",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "QualityProfileName",
            table: "MediaRequests",
            type: "TEXT",
            maxLength: 200,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "LibraryRequestDestinations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                LibraryId = table.Column<Guid>(type: "TEXT", nullable: false),
                MediaType = table.Column<int>(type: "INTEGER", nullable: false),
                ServiceId = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                RootFolderPath = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
                QualityProfileId = table.Column<int>(type: "INTEGER", nullable: false),
                QualityProfileName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                MetadataProfileId = table.Column<int>(type: "INTEGER", nullable: true),
                SeriesType = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                Created = table.Column<string>(type: "TEXT", nullable: false),
                CreatedBy = table.Column<string>(type: "TEXT", nullable: true),
                LastModified = table.Column<string>(type: "TEXT", nullable: false),
                LastModifiedBy = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LibraryRequestDestinations", x => x.Id);
                table.ForeignKey(
                    name: "FK_LibraryRequestDestinations_Libraries_LibraryId",
                    column: x => x.LibraryId,
                    principalTable: "Libraries",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SerieFollows_DestinationLibraryId",
            table: "SerieFollows",
            column: "DestinationLibraryId");

        migrationBuilder.CreateIndex(
            name: "IX_MediaRequests_DestinationLibraryId",
            table: "MediaRequests",
            column: "DestinationLibraryId");

        migrationBuilder.CreateIndex(
            name: "IX_LibraryRequestDestinations_Default",
            table: "LibraryRequestDestinations",
            column: "MediaType",
            unique: true,
            filter: "\"IsDefault\"");

        migrationBuilder.CreateIndex(
            name: "IX_LibraryRequestDestinations_LibraryId",
            table: "LibraryRequestDestinations",
            column: "LibraryId",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_MediaRequests_Libraries_DestinationLibraryId",
            table: "MediaRequests",
            column: "DestinationLibraryId",
            principalTable: "Libraries",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_SerieFollows_Libraries_DestinationLibraryId",
            table: "SerieFollows",
            column: "DestinationLibraryId",
            principalTable: "Libraries",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_MediaRequests_Libraries_DestinationLibraryId",
            table: "MediaRequests");

        migrationBuilder.DropForeignKey(
            name: "FK_SerieFollows_Libraries_DestinationLibraryId",
            table: "SerieFollows");

        migrationBuilder.DropTable(
            name: "LibraryRequestDestinations");

        migrationBuilder.DropIndex(
            name: "IX_SerieFollows_DestinationLibraryId",
            table: "SerieFollows");

        migrationBuilder.DropIndex(
            name: "IX_MediaRequests_DestinationLibraryId",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "DestinationLibraryId",
            table: "SerieFollows");

        migrationBuilder.DropColumn(
            name: "DestinationLibraryId",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "QualityProfileId",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "QualityProfileName",
            table: "MediaRequests");
    }
}
