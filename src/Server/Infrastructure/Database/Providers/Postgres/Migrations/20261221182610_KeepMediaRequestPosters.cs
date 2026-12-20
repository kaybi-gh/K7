using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Postgres.Migrations;

/// <inheritdoc />
public partial class _20261221182610_KeepMediaRequestPosters : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "MediaRequestId",
            table: "MetadataPictures",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_MetadataPictures_MediaRequestId",
            table: "MetadataPictures",
            column: "MediaRequestId",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_MetadataPictures_MediaRequests_MediaRequestId",
            table: "MetadataPictures",
            column: "MediaRequestId",
            principalTable: "MediaRequests",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_MetadataPictures_MediaRequests_MediaRequestId",
            table: "MetadataPictures");

        migrationBuilder.DropIndex(
            name: "IX_MetadataPictures_MediaRequestId",
            table: "MetadataPictures");

        migrationBuilder.DropColumn(
            name: "MediaRequestId",
            table: "MetadataPictures");
    }
}
