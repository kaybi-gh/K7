using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Postgres.Migrations;

/// <inheritdoc />
public partial class _20261204220221_MapTrailersAsComplexCollection : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Rows written while the column was nullable must hold an empty array before it turns NOT NULL.
        migrationBuilder.Sql("UPDATE \"Medias\" SET \"Trailers\" = '[]' WHERE \"Trailers\" IS NULL;");

        migrationBuilder.AlterColumn<string>(
            name: "Trailers",
            table: "Medias",
            type: "jsonb",
            nullable: false,
            defaultValue: "[]",
            oldClrType: typeof(string),
            oldType: "jsonb",
            oldNullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "Trailers",
            table: "Medias",
            type: "jsonb",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "jsonb");
    }
}
