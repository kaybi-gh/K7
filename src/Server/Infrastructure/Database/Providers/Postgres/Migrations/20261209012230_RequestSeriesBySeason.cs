using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Postgres.Migrations;

/// <inheritdoc />
public partial class _20261209012230_RequestSeriesBySeason : Migration
{
    /// <summary>
    /// Series are asked for season by season: a request keeps its seasons, a series may have
    /// several open requests (the unique index on open requests leaves series out), and a
    /// series keeps its follows. Requests made before keep no season and stand for the whole
    /// series.
    /// </summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_MediaRequests_OpenTitle",
            table: "MediaRequests");

        migrationBuilder.AddColumn<string>(
            name: "Seasons",
            table: "MediaRequests",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "WholeSeries",
            table: "MediaRequests",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "SerieFollows",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                Kind = table.Column<int>(type: "integer", nullable: false),
                ProviderName = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                ExternalId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                PosterUrl = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                ActivatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                RequestId = table.Column<Guid>(type: "uuid", nullable: true),
                Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "text", nullable: true),
                LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                LastModifiedBy = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SerieFollows", x => x.Id);
                table.ForeignKey(
                    name: "FK_SerieFollows_MediaRequests_RequestId",
                    column: x => x.RequestId,
                    principalTable: "MediaRequests",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_SerieFollows_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MediaRequests_OpenTitle",
            table: "MediaRequests",
            columns: new[] { "ProviderName", "ExternalId", "MediaType" },
            unique: true,
            filter: "\"Status\" IN (1, 2, 5) AND \"MediaType\" <> 4");

        migrationBuilder.CreateIndex(
            name: "IX_SerieFollows_RequestId",
            table: "SerieFollows",
            column: "RequestId");

        migrationBuilder.CreateIndex(
            name: "IX_SerieFollows_SerieKind",
            table: "SerieFollows",
            columns: new[] { "ProviderName", "ExternalId", "Kind" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SerieFollows_UserId",
            table: "SerieFollows",
            column: "UserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Before seasons, a series had one open request at a time: the oldest open request of
        // each series stays, the others are declined so the unique index can come back.
        migrationBuilder.Sql(
            """
            UPDATE "MediaRequests"
            SET "Status" = 3,
                "DeclineReason" = 'Closed when requests by season were undone: an older request asks for this series.'
            WHERE "MediaType" = 4
              AND "Status" IN (1, 2, 5)
              AND EXISTS (
                  SELECT 1 FROM "MediaRequests" AS older
                  WHERE older."ProviderName" = "MediaRequests"."ProviderName"
                    AND older."ExternalId" = "MediaRequests"."ExternalId"
                    AND older."MediaType" = 4
                    AND older."Status" IN (1, 2, 5)
                    AND (older."RequestedAt" < "MediaRequests"."RequestedAt"
                         OR (older."RequestedAt" = "MediaRequests"."RequestedAt" AND older."Id" < "MediaRequests"."Id")));
            """);

        migrationBuilder.DropTable(
            name: "SerieFollows");

        migrationBuilder.DropIndex(
            name: "IX_MediaRequests_OpenTitle",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "Seasons",
            table: "MediaRequests");

        migrationBuilder.DropColumn(
            name: "WholeSeries",
            table: "MediaRequests");

        migrationBuilder.CreateIndex(
            name: "IX_MediaRequests_OpenTitle",
            table: "MediaRequests",
            columns: new[] { "ProviderName", "ExternalId", "MediaType" },
            unique: true,
            filter: "\"Status\" IN (1, 2, 5)");
    }
}
