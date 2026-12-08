using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261208225427_AddMediaIssues : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MediaIssues",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                MediaId = table.Column<Guid>(type: "TEXT", nullable: true),
                MediaType = table.Column<int>(type: "INTEGER", nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                Subtitle = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                Category = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                Problem = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                TrackIndex = table.Column<int>(type: "INTEGER", nullable: true),
                TrackLabel = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                Comment = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                ClientReportId = table.Column<Guid>(type: "TEXT", nullable: true),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                ReportedAt = table.Column<string>(type: "TEXT", nullable: false),
                ResolutionNote = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                ResolvedByUserId = table.Column<Guid>(type: "TEXT", nullable: true),
                ResolvedAt = table.Column<string>(type: "TEXT", nullable: true),
                Created = table.Column<string>(type: "TEXT", nullable: false),
                CreatedBy = table.Column<string>(type: "TEXT", nullable: true),
                LastModified = table.Column<string>(type: "TEXT", nullable: false),
                LastModifiedBy = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MediaIssues", x => x.Id);
                table.ForeignKey(
                    name: "FK_MediaIssues_ClientDiagnosticArchives_ClientReportId",
                    column: x => x.ClientReportId,
                    principalTable: "ClientDiagnosticArchives",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_MediaIssues_Medias_MediaId",
                    column: x => x.MediaId,
                    principalTable: "Medias",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_MediaIssues_Users_ResolvedByUserId",
                    column: x => x.ResolvedByUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_MediaIssues_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MediaIssues_ClientReportId",
            table: "MediaIssues",
            column: "ClientReportId");

        migrationBuilder.CreateIndex(
            name: "IX_MediaIssues_MediaId",
            table: "MediaIssues",
            column: "MediaId");

        migrationBuilder.CreateIndex(
            name: "IX_MediaIssues_OpenProblem",
            table: "MediaIssues",
            columns: new[] { "UserId", "MediaId", "Problem" },
            unique: true,
            filter: "\"Status\" = 1");

        migrationBuilder.CreateIndex(
            name: "IX_MediaIssues_ResolvedByUserId",
            table: "MediaIssues",
            column: "ResolvedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_MediaIssues_Status_ReportedAt",
            table: "MediaIssues",
            columns: new[] { "Status", "ReportedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MediaIssues");
    }
}
