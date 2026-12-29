using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261229170955_AddIgnoredDiagnostics : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "IgnoredDiagnostics",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Issue = table.Column<int>(type: "INTEGER", nullable: false),
                MediaId = table.Column<Guid>(type: "TEXT", nullable: true),
                PersonId = table.Column<Guid>(type: "TEXT", nullable: true),
                IndexedFileId = table.Column<Guid>(type: "TEXT", nullable: true),
                LibraryId = table.Column<Guid>(type: "TEXT", nullable: true),
                Path = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                Created = table.Column<string>(type: "TEXT", nullable: false),
                CreatedBy = table.Column<string>(type: "TEXT", nullable: true),
                LastModified = table.Column<string>(type: "TEXT", nullable: false),
                LastModifiedBy = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IgnoredDiagnostics", x => x.Id);
                table.ForeignKey(
                    name: "FK_IgnoredDiagnostics_IndexedFiles_IndexedFileId",
                    column: x => x.IndexedFileId,
                    principalTable: "IndexedFiles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_IgnoredDiagnostics_Libraries_LibraryId",
                    column: x => x.LibraryId,
                    principalTable: "Libraries",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_IgnoredDiagnostics_Medias_MediaId",
                    column: x => x.MediaId,
                    principalTable: "Medias",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_IgnoredDiagnostics_Persons_PersonId",
                    column: x => x.PersonId,
                    principalTable: "Persons",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_IgnoredDiagnostics_IndexedFileId",
            table: "IgnoredDiagnostics",
            column: "IndexedFileId");

        migrationBuilder.CreateIndex(
            name: "IX_IgnoredDiagnostics_LibraryId",
            table: "IgnoredDiagnostics",
            column: "LibraryId");

        migrationBuilder.CreateIndex(
            name: "IX_IgnoredDiagnostics_MediaId",
            table: "IgnoredDiagnostics",
            column: "MediaId");

        migrationBuilder.CreateIndex(
            name: "IX_IgnoredDiagnostics_PersonId",
            table: "IgnoredDiagnostics",
            column: "PersonId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "IgnoredDiagnostics");
    }
}
