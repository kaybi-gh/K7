using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace K7.Server.Infrastructure.Database.Providers.Sqlite.Migrations;

/// <inheritdoc />
public partial class _20261222093447_AddAppVersionAndUserLastSeen : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "LastSeen",
            table: "Users",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "AppVersion",
            table: "Devices",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "InstallSource",
            table: "Devices",
            type: "TEXT",
            nullable: true);

        // Best guess for the accounts that exist: their most recent device. Shared devices make it
        // approximate until the account comes back.
        migrationBuilder.Sql(
            """
            UPDATE "Users"
            SET "LastSeen" = (
                SELECT MAX(d."LastSeen")
                FROM "Devices" d
                INNER JOIN "DeviceUser" du ON du."DevicesId" = d."Id"
                WHERE du."UsersId" = "Users"."Id");
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "LastSeen",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "AppVersion",
            table: "Devices");

        migrationBuilder.DropColumn(
            name: "InstallSource",
            table: "Devices");
    }
}
