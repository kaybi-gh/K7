using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261207231346_AddMusicRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Subtitle",
            table: "WatchlistItems",
            type: "TEXT",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ArtistExternalId",
            table: "MediaRequests",
            type: "TEXT",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "FollowNewReleases",
            table: "MediaRequests",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "FromFollow",
            table: "MediaRequests",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "ParentRequestId",
            table: "MediaRequests",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ReleaseKind",
            table: "MediaRequests",
            type: "TEXT",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ReleaseKinds",
            table: "MediaRequests",
            type: "TEXT",
            maxLength: 50,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "SkipBackCatalog",
            table: "MediaRequests",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "Subtitle",
            table: "MediaRequests",
            type: "TEXT",
            maxLength: 500,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_MediaRequests_ParentRequestId",
            table: "MediaRequests",
            column: "ParentRequestId");

        migrationBuilder.AddForeignKey(
            name: "FK_MediaRequests_MediaRequests_ParentRequestId",
            table: "MediaRequests",
            column: "ParentRequestId",
            principalTable: "MediaRequests",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_MediaRequests_MediaRequests_ParentRequestId",
            table: "MediaRequests");

        migrationBuilder.DropIndex(
            name: "IX_MediaRequests_ParentRequestId",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "Subtitle",
            table: "WatchlistItems");

        migrationBuilder.DropColumn(
            name: "ArtistExternalId",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "FollowNewReleases",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "FromFollow",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "ParentRequestId",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "ReleaseKind",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "ReleaseKinds",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "SkipBackCatalog",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "Subtitle",
            table: "MediaRequests");
    }
}
