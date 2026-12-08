using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Postgres.Migrations;

/// <inheritdoc />
public partial class _20261208225402_AddMediaIssues : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MediaIssues",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                MediaId = table.Column<Guid>(type: "uuid", nullable: true),
                MediaType = table.Column<int>(type: "integer", nullable: false),
                Title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                Subtitle = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Problem = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                TrackIndex = table.Column<int>(type: "integer", nullable: true),
                TrackLabel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                ClientReportId = table.Column<Guid>(type: "uuid", nullable: true),
                Status = table.Column<int>(type: "integer", nullable: false),
                ReportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ResolutionNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                ResolvedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "text", nullable: true),
                LastModified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                LastModifiedBy = table.Column<string>(type: "text", nullable: true)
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
