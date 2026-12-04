using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261204220224_MapTrailersAsComplexCollection : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Rows written while the column was nullable must hold an empty array before it turns NOT NULL.
        migrationBuilder.Sql("UPDATE \"Medias\" SET \"Trailers\" = '[]' WHERE \"Trailers\" IS NULL;");

        migrationBuilder.AlterColumn<string>(
            name: "Trailers",
            table: "Medias",
            type: "TEXT",
            nullable: false,
            defaultValue: "[]",
            oldClrType: typeof(string),
            oldType: "TEXT",
            oldNullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "Trailers",
            table: "Medias",
            type: "TEXT",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "TEXT");
    }
}
