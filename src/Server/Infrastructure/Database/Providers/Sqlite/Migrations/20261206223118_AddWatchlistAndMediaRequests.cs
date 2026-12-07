using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261206223118_AddWatchlistAndMediaRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MediaRequests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                MediaType = table.Column<int>(type: "INTEGER", nullable: false),
                ProviderName = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                ExternalId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                ReleaseYear = table.Column<int>(type: "INTEGER", nullable: true),
                PosterUrl = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                RequestedAt = table.Column<string>(type: "TEXT", nullable: false),
                DecidedAt = table.Column<string>(type: "TEXT", nullable: true),
                DecidedByUserId = table.Column<Guid>(type: "TEXT", nullable: true),
                DeclineReason = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                FailureReason = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                FulfillerName = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                FulfillerReference = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                AvailableAt = table.Column<string>(type: "TEXT", nullable: true),
                Created = table.Column<string>(type: "TEXT", nullable: false),
                CreatedBy = table.Column<string>(type: "TEXT", nullable: true),
                LastModified = table.Column<string>(type: "TEXT", nullable: false),
                LastModifiedBy = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MediaRequests", x => x.Id);
                table.ForeignKey(
                    name: "FK_MediaRequests_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "WatchlistItems",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                MediaType = table.Column<int>(type: "INTEGER", nullable: false),
                ProviderName = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                ExternalId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                ReleaseYear = table.Column<int>(type: "INTEGER", nullable: true),
                PosterUrl = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                AddedAt = table.Column<string>(type: "TEXT", nullable: false),
                Created = table.Column<string>(type: "TEXT", nullable: false),
                CreatedBy = table.Column<string>(type: "TEXT", nullable: true),
                LastModified = table.Column<string>(type: "TEXT", nullable: false),
                LastModifiedBy = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WatchlistItems", x => x.Id);
                table.ForeignKey(
                    name: "FK_WatchlistItems_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MediaRequests_Status",
            table: "MediaRequests",
            column: "Status");

        migrationBuilder.CreateIndex(
            name: "IX_MediaRequests_Title",
            table: "MediaRequests",
            columns: new[] { "ProviderName", "ExternalId", "MediaType" });

        migrationBuilder.CreateIndex(
            name: "IX_MediaRequests_UserId_MediaType_RequestedAt",
            table: "MediaRequests",
            columns: new[] { "UserId", "MediaType", "RequestedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_WatchlistItems_Title",
            table: "WatchlistItems",
            columns: new[] { "ProviderName", "ExternalId", "MediaType" });

        migrationBuilder.CreateIndex(
            name: "IX_WatchlistItems_UserId_Title",
            table: "WatchlistItems",
            columns: new[] { "UserId", "ProviderName", "ExternalId", "MediaType" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MediaRequests");

        migrationBuilder.DropTable(
            name: "WatchlistItems");
    }
}
