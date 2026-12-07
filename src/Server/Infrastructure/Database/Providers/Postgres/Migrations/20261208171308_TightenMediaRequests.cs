using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Postgres.Migrations;

/// <inheritdoc />
public partial class _20261208171308_TightenMediaRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "AnnouncedAt",
            table: "WatchlistItems",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_MediaRequests_DecidedByUserId",
            table: "MediaRequests",
            column: "DecidedByUserId");

        // A title keeps one open request: where two were written before the index existed,
        // the others are closed as refused, so the index can be created.
        migrationBuilder.Sql(
            """
            UPDATE "MediaRequests" SET "Status" = 3
            WHERE "Status" IN (1, 2, 5) AND EXISTS (
                SELECT 1 FROM "MediaRequests" AS o
                WHERE o."ProviderName" = "MediaRequests"."ProviderName"
                  AND o."ExternalId" = "MediaRequests"."ExternalId"
                  AND o."MediaType" = "MediaRequests"."MediaType"
                  AND o."Status" IN (1, 2, 5)
                  AND o."Id" < "MediaRequests"."Id");
            """);

        migrationBuilder.CreateIndex(
            name: "IX_MediaRequests_OpenTitle",
            table: "MediaRequests",
            columns: new[] { "ProviderName", "ExternalId", "MediaType" },
            unique: true,
            filter: "\"Status\" IN (1, 2, 5)");

        migrationBuilder.AddForeignKey(
            name: "FK_MediaRequests_Users_DecidedByUserId",
            table: "MediaRequests",
            column: "DecidedByUserId",
            principalTable: "Users",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_MediaRequests_Users_DecidedByUserId",
            table: "MediaRequests");

        migrationBuilder.DropIndex(
            name: "IX_MediaRequests_DecidedByUserId",
            table: "MediaRequests");

        migrationBuilder.DropIndex(
            name: "IX_MediaRequests_OpenTitle",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "AnnouncedAt",
            table: "WatchlistItems");
    }
}
