using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Postgres.Migrations;

/// <inheritdoc />
public partial class _20261210012519_AddMediaRequestParticipants : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "Approval",
            table: "MediaRequests",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "MediaRequestParticipants",
            columns: table => new
            {
                RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                JoinedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MediaRequestParticipants", x => new { x.RequestId, x.UserId });
                table.ForeignKey(
                    name: "FK_MediaRequestParticipants_MediaRequests_RequestId",
                    column: x => x.RequestId,
                    principalTable: "MediaRequests",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MediaRequestParticipants_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MediaRequestParticipants_UserId",
            table: "MediaRequestParticipants",
            column: "UserId");

        // Every request made so far has one account waiting for it: its author. The albums an
        // artist request brought speak through that request and get no row.
        migrationBuilder.Sql(
            """
            INSERT INTO "MediaRequestParticipants" ("RequestId", "UserId", "JoinedAt")
            SELECT "Id", "UserId", "RequestedAt"
            FROM "MediaRequests"
            WHERE "ParentRequestId" IS NULL
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Each request keeps its lead (UserId); the voices other accounts added are let go.
        migrationBuilder.DropTable(
            name: "MediaRequestParticipants");

        migrationBuilder.DropColumn(
            name: "Approval",
            table: "MediaRequests");
    }
}
